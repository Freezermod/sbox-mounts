using System;

namespace Source1;

internal sealed class SourceTexture : IDisposable
{
	private readonly VtfFile metadata;
	private readonly SourceGameMount.SourceFile file;
	private readonly string texturePath;
	private readonly object frameLock = new();
	private readonly Dictionary<int, VtfFile> decodedFrames = [];
	private readonly Dictionary<int, Texture> frameTextures = [];
	private bool disposed;
	private VtfSheet sheet;
	private bool sheetLoaded;
	private Texture linearSprite;

	internal VtfSheet Sheet
	{
		get
		{
			lock ( frameLock )
			{
				ObjectDisposedException.ThrowIf( disposed, this );
				if ( sheetLoaded ) return sheet;
				if ( metadata.SheetOffset is { } offset )
				{
					using var stream = file.Open();
					sheet = VtfSheet.Read( stream, offset );
				}
				sheetLoaded = true;
				return sheet;
			}
		}
	}

	internal SourceTexture( VtfFile metadata, SourceGameMount.SourceFile file, string texturePath )
	{
		this.metadata = metadata;
		this.file = file;
		this.texturePath = texturePath;
	}

	internal static SourceTexture Read( SourceGameMount.SourceFile file, string texturePath )
	{
		using var stream = file.Open();
		return new SourceTexture( new VtfFile( stream, onlyHeader: true ), file, texturePath );
	}

	public VtfHeader Header => metadata.Header;
	public int FrameCount => metadata.FrameCount;
	public int FaceCount => metadata.FaceCount;
	public int Depth => metadata.ZSliceCount;

	public Texture GetFrame( int frame )
	{
		ObjectDisposedException.ThrowIf( disposed, this );
		if ( (uint)frame >= FrameCount )
			throw new ArgumentOutOfRangeException( nameof( frame ), frame, $"VTF frame must be between 0 and {FrameCount - 1}." );
		return frame == 0 ? Texture.Load( texturePath, false ) : GetFrameTexture( frame );
	}

	internal Texture GetLinearSprite()
	{
		lock ( frameLock )
		{
			ObjectDisposedException.ThrowIf( disposed, this );
			return linearSprite ??= CreateTexture( texturePath + ".linear", 0, linear: true );
		}
	}

	public Texture GetAnimationFrames()
	{
		ObjectDisposedException.ThrowIf( disposed, this );
		if ( FaceCount > 1 )
			throw new NotSupportedException( $"Animated cubemap VTF textures are not supported: {texturePath}" );
		return FrameCount == 1 ? GetFrame( 0 ) : GetFrameTexture( null );
	}

	// Built here rather than registered as mount resources so mounting doesn't read every VTF header.
	private Texture GetFrameTexture( int? frame )
	{
		lock ( frameLock )
		{
			ObjectDisposedException.ThrowIf( disposed, this );
			var key = frame ?? -1;
			if ( frameTextures.TryGetValue( key, out var texture ) && texture.IsValid )
				return texture;
			var name = frame is null ? $"{texturePath[..^5]}.animation.vtex" : $"{texturePath[..^5]}.frame_{frame}.vtex";
			texture = CreateTexture( name, frame );
			if ( texture is null || !texture.IsValid || texture.IsError )
				throw new InvalidDataException( $"Texture '{name}' could not be loaded." );
			frameTextures[key] = texture;
			return texture;
		}
	}

	internal Texture CreateTexture( string name, int? frame, bool linear = false )
	{
		if ( frame.HasValue && FaceCount == 1 && Depth == 1 && Sheet is not { Sequences.Length: > 0 } )
			return metadata.CreateTexture( file, name, frame.Value, linear );

		return TextureLoader.CreateTexture( ReadTexture( frame ), name, frame, Sheet, linear );
	}

	public VtfFile ReadFrame( int? frame = null )
	{
		lock ( frameLock )
		{
			ObjectDisposedException.ThrowIf( disposed, this );
			if ( frame.HasValue && (uint)frame.Value >= FrameCount )
				throw new ArgumentOutOfRangeException( nameof( frame ), frame, $"VTF frame must be between 0 and {FrameCount - 1}." );
			var key = frame ?? -1;
			if ( decodedFrames.TryGetValue( key, out var decoded ) ) return decoded;
			using var stream = file.Open();
			decoded = new VtfFile( stream, metadata, frame );
			decodedFrames.Add( key, decoded );
			return decoded;
		}
	}

	internal VtfFile ReadTexture( int? frame )
	{
		lock ( frameLock )
		{
			ObjectDisposedException.ThrowIf( disposed, this );
			if ( frame.HasValue && (uint)frame.Value >= FrameCount )
				throw new ArgumentOutOfRangeException( nameof( frame ), frame, $"VTF frame must be between 0 and {FrameCount - 1}." );
			if ( decodedFrames.TryGetValue( frame ?? -1, out var decoded ) )
				return decoded;
			using var stream = file.Open();
			return new VtfFile( stream, metadata, frame, textureData: true );
		}
	}

	public void Dispose()
	{
		lock ( frameLock )
		{
			disposed = true;
			decodedFrames.Clear();
			frameTextures.Clear();
			linearSprite = null;
		}
	}
}
