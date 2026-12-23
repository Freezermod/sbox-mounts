using System.Numerics;

namespace Unity;

/// <summary>A single face of block-compressed Unity texture data, with its largest mip stored first.</summary>
internal sealed class TextureMipSource
{
	readonly record struct Mip( int Width, int Height, FileRange Range );
	readonly Mip[] levels;
	readonly ImageFormat format;
	readonly FileRange payload;

	TextureMipSource( Mip[] levels, ImageFormat format, FileRange payload )
	{
		this.levels = levels;
		this.format = format;
		this.payload = payload;
	}

	public static TextureMipSource TryCreate( int width, int height, int mipCount, TextureFormat format, FileRange payload )
	{
		if ( width is < 1 or > 32768 || height is < 1 or > 32768 || !payload.Fits( long.MaxValue ) ) return null;
		if ( mipCount < 2 || mipCount > BitOperations.Log2( (uint)Math.Max( width, height ) ) + 1 ) return null;

		var (imageFormat, blockSize) = format switch
		{
			TextureFormat.DXT1 => (ImageFormat.DXT1, 8),
			TextureFormat.DXT5 => (ImageFormat.DXT5, 16),
			TextureFormat.BC4 => (ImageFormat.ATI1N, 8),
			TextureFormat.BC5 => (ImageFormat.ATI2N, 16),
			TextureFormat.BC6H => (ImageFormat.BC6H, 16),
			TextureFormat.BC7 => (ImageFormat.BC7, 16),
			_ => (ImageFormat.None, 0)
		};
		if ( blockSize == 0 ) return null;

		var levels = new Mip[mipCount];
		long offset = 0;
		for ( var i = 0; i < levels.Length; i++ )
		{
			var size = ((width + 3) / 4) * ((height + 3) / 4) * blockSize;
			if ( size > payload.Size - offset ) return null;
			levels[i] = new( width, height, new( payload.Offset + offset, size ) );
			offset += size;
			width = Math.Max( 1, width >> 1 );
			height = Math.Max( 1, height >> 1 );
		}
		return new( levels, imageFormat, payload );
	}

	public int TopSize( int limit )
	{
		var top = levels[FirstLevel( limit )];
		return Math.Max( top.Width, top.Height );
	}

	public long ByteCount( int limit )
	{
		var last = levels[^1].Range;
		return last.Offset + last.Size - levels[FirstLevel( limit )].Range.Offset;
	}

	// Unity stores largest first. Read only the selected tail, placing each
	// level directly into s&box's smallest-first static upload buffer.
	public Texture CreateResident( string name, int limit, string path, Func<string, Stream> open )
	{
		var first = FirstLevel( limit );
		var top = levels[first];
		var pixels = new byte[checked((int)ByteCount( limit ))];
		using var stream = open( path );
		payload.Validate( stream.Length, path );
		var end = pixels.Length;
		for ( var i = first; i < levels.Length; i++ )
		{
			var range = levels[i].Range;
			end -= (int)range.Size;
			range.Read( stream, pixels.AsSpan( end, (int)range.Size ), path );
		}
		return Texture.Create( top.Width, top.Height, format ).WithName( $"{name}/resident_{first}" )
			.WithMips( levels.Length - first ).WithStaticUsage().WithData( pixels ).Finish();
	}

	int FirstLevel( int limit )
	{
		var first = 0;
		while ( first + 1 < levels.Length && Math.Max( levels[first].Width, levels[first].Height ) > limit ) first++;
		return first;
	}

	public Texture CreateTexture( string name, int limit, string path, Func<string, Stream> open ) =>
		CreateTexture( name, limit, (first, request) =>
		{
			using var stream = open( path );
			payload.Validate( stream.Length, path );
			foreach ( var mip in request )
				RequestedRange( first, mip.Level, mip.Data.Length, path ).Read( stream, mip.Data, path );
		} );

	public Texture CreateTexture( string name, int limit, string path, UnityData data )
	{
		payload.Validate( data.Length( path ), path );
		return CreateTexture( name, limit, (first, request) =>
		{
			foreach ( var mip in request )
			{
				var range = RequestedRange( first, mip.Level, mip.Data.Length, path );
				data.ReadFile( path, range.Offset, mip.Data );
			}
		} );
	}

	Texture CreateTexture( string name, int limit, Action<int, TextureMipRequest> fill )
	{
		var first = FirstLevel( limit );
		var top = levels[first];
		return Texture.Create( top.Width, top.Height, format ).WithName( $"{name}/mip_{first}" )
			.WithMipSource( levels.Length - first, request =>
			{
				try
				{
					fill( first, request );
				}
				catch ( InvalidDataException error )
				{
					throw new IOException( error.Message, error );
				}
			} ).Finish();
	}

	FileRange RequestedRange( int first, int level, int size, string path )
	{
		if ( (uint)level >= (uint)(levels.Length - first) || size != levels[first + level].Range.Size )
			throw new InvalidDataException( $"Invalid Unity texture mip in {path}." );
		return levels[first + level].Range;
	}
}
