using System;
using System.Buffers.Binary;
using System.Numerics;

namespace SeriousEngine3;

public sealed class TextureLoader( string name ) : ResourceLoader<GameMount>
{
	enum TextureFormat
	{
		Opaque = 2,
		Translucent = 3,
		GrayscaleTranslucent = 6,
		AlphaOnly = 8,
		CompressedOpaque = 9,
		CompressedTranslucent = 10
	}

	protected override object Load()
	{
		var archive = Host.Archive;
		var path = name;
		var obj = FindTextureObject( CTSEMeta.Read( GameMount.GetBytes( archive, path ) ) );
		if ( obj is null ) return Texture.Black;
		var members = obj.Value.Struct.Base.Struct.Members;
		int width = members[0].SLONG, height = members[1].SLONG;
		if ( width <= 0 || height <= 0 ) return Texture.Black;
		var type = (TextureFormat)members[3].SLONGEnum;
		var format = type switch
		{
			TextureFormat.Opaque or TextureFormat.Translucent or TextureFormat.GrayscaleTranslucent => ImageFormat.RGBA8888,
			TextureFormat.AlphaOnly => ImageFormat.A8,
			TextureFormat.CompressedOpaque => ImageFormat.DXT1,
			TextureFormat.CompressedTranslucent => ImageFormat.DXT5,
			_ => ImageFormat.None
		};
		if ( format == ImageFormat.None ) return Texture.Black;
		bool compressed = format is ImageFormat.DXT1 or ImageFormat.DXT5;
		int count = compressed ? Math.Max( 1, BitOperations.Log2( (uint)Math.Min( width, height ) ) - 1 )
			: BitOperations.Log2( (uint)Math.Max( width, height ) ) + 1;
		var initial = Bytes( obj );
		int offset = members[4].BulkOffset, length = initial.Length;
		return Texture.Create( width, height, format ).WithMipSource( count, ReadMips ).Finish();

		void ReadMips( TextureMipRequest request )
		{
			// A zipped entry still needs inflation, but its bulk array has a stable byte range.
			// Only the older element-by-element representation needs to be parsed again.
			ReadOnlySpan<byte> bytes = System.Threading.Interlocked.Exchange( ref initial, null );
			if ( bytes.IsEmpty )
			{
				var entry = GameMount.GetBytes( archive, path );
				bytes = offset > 0 ? entry.AsSpan( offset, length ) : Bytes( FindTextureObject( CTSEMeta.Read( entry ) ) );
			}
			int start = 0;
			for ( int i = 0; i < request[0].Level; i++ )
			{
				int w = Math.Max( 1, width >> i ), h = Math.Max( 1, height >> i );
				start += compressed ? ((w + 3) / 4) * ((h + 3) / 4) : w * h;
			}
			if ( compressed ) ReadBlocks( request, bytes, start, format == ImageFormat.DXT5 );
			else ReadPixels( request, bytes, start, type );
		}
	}

	static byte[] Bytes( InternalObject obj )
	{
		if ( obj is null ) throw new System.IO.InvalidDataException( "Missing CTSE texture." );
		var data = obj.Value.Struct.Base.Struct.Members[4];
		return data.BulkBytes ?? data.Elements.Select( b => b.UBYTE ).ToArray();
	}

	static InternalObject FindTextureObject( CTSEMeta meta )
	{
		foreach ( var typeName in TextureTypes )
		{
			var list = meta.GetObjectsOfType( typeName );
			if ( list.Count > 0 ) return list[0];
		}
		return null;
	}

	static readonly string[] TextureTypes = { "CStaticTexture", "CAnimTexture" };

	// Each channel is a delta-encoded plane. Sum the skipped prefix without expanding it.
	static void ReadPixels( TextureMipRequest request, ReadOnlySpan<byte> src, int start, TextureFormat type )
	{
		int channels = type switch { TextureFormat.AlphaOnly => 1, TextureFormat.GrayscaleTranslucent => 2, TextureFormat.Opaque => 3, _ => 4 };
		int stride = src.Length / channels;
		for ( int c = 0; c < channels; c++ )
		{
			var plane = src.Slice( c * stride, stride );
			byte value = 0;
			for ( int i = 0; i < start; i++ ) value += plane[i];
			int pos = start;
			foreach ( var mip in request.Mips )
			{
				for ( int i = 0; i < mip.Width * mip.Height; i++ )
				{
					value += plane[pos++];
					if ( channels == 1 ) mip.Data[i] = value;
					else if ( channels == 2 && c == 0 ) mip.Data.Slice( i * 4, 3 ).Fill( value );
					else mip.Data[i * 4 + (channels == 2 ? 3 : c)] = value;
					if ( channels == 3 && c == 0 ) mip.Data[i * 4 + 3] = 255;
				}
			}
		}
	}

	// Two delta-coded colour planes, a lookup plane and optional DXT5 alpha blocks.
	static void ReadBlocks( TextureMipRequest request, ReadOnlySpan<byte> src, int start, bool alpha )
	{
		int blockSize = alpha ? 16 : 8;
		int plane = src.Length / blockSize * 2;
		ushort a = 0, b = 0;
		int entry = 0;
		for ( ; entry < start; entry++ )
		{
			a += BinaryPrimitives.ReadUInt16LittleEndian( src[(entry * 2)..] );
			b += BinaryPrimitives.ReadUInt16LittleEndian( src[(plane + entry * 2)..] );
		}
		foreach ( var mip in request.Mips )
		{
			for ( var dst = mip.Data; !dst.IsEmpty; entry++ )
			{
				a += BinaryPrimitives.ReadUInt16LittleEndian( src[(entry * 2)..] );
				b += BinaryPrimitives.ReadUInt16LittleEndian( src[(plane + entry * 2)..] );
				if ( alpha )
				{
					src.Slice( src.Length / 2 + entry * 8, 8 ).CopyTo( dst );
					dst = dst[8..];
				}
				BinaryPrimitives.WriteUInt16LittleEndian( dst, a );
				BinaryPrimitives.WriteUInt16LittleEndian( dst[2..], b );
				src.Slice( plane * 2 + entry * 4, 4 ).CopyTo( dst[4..] );
				dst = dst[8..];
			}
		}
	}
}
