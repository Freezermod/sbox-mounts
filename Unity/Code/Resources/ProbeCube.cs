using Sandbox;
using System;
using System.Buffers.Binary;
using UnityMount.Formats;

namespace UnityMount.Resources;

internal static class ProbeCube
{
	// Reorient all six faces and their roughness mips without recompressing BC1/BC3.
	// A Source ray (x,y,z) samples Unity (-y,z,x). Rotate both the block grid
	// and the colour/alpha indices inside each block, retaining the endpoints.
	internal static Texture Upload( TextureAsset image, string path )
	{
		var bytes = image.Format == 10 ? 8 : 16;
		if ( image.Format is not (10 or 12) || image.Width != image.Height ||
			!int.IsPow2( image.Width ) || image.Width > 1024 || image.MipCount is < 1 or > 11 ) return null;
		var stride = image.Data.Length / 6;
		var data = new byte[image.Data.Length];
		int[] faces = [4, 5, 1, 0, 2, 3];
		var offset = 0;
		for ( var mip = 0; mip < image.MipCount; mip++ )
		{
			var size = Math.Max( 1, image.Width >> mip );
			var blocks = Math.Max( 1, size / 4 );
			if ( offset + blocks * blocks * bytes > stride ) return null;
			for ( var face = 0; face < 6; face++ )
			for ( var y = 0; y < blocks; y++ )
			for ( var x = 0; x < blocks; x++ )
			{
				var index = Index( face, x, y, blocks );
				var src = image.Data.AsSpan( faces[face] * stride + offset + index * bytes, bytes );
				var dst = data.AsSpan( face * stride + offset + (y * blocks + x) * bytes, bytes );
				src.CopyTo( dst );
				var colors = BinaryPrimitives.ReadUInt32LittleEndian( src[^4..] );
				var alpha = bytes == 16 ? BinaryPrimitives.ReadUInt64LittleEndian( src ) >> 16 : 0;
				uint rgb = 0;
				ulong a = 0;
				for ( var pixel = 0; pixel < 16; pixel++ )
				{
					var source = Index( face, pixel % 4, pixel / 4, Math.Min( size, 4 ), 4 );
					rgb |= ((colors >> (source * 2)) & 3) << (pixel * 2);
					a |= ((alpha >> (source * 3)) & 7) << (pixel * 3);
				}
				BinaryPrimitives.WriteUInt32LittleEndian( dst[^4..], rgb );
				if ( bytes == 16 ) BinaryPrimitives.WriteUInt64LittleEndian( dst, (a << 16) | BinaryPrimitives.ReadUInt16LittleEndian( src ) );
			}
			offset += blocks * blocks * bytes;
		}
		return Texture.CreateCube( image.Width, image.Height, bytes == 8 ? ImageFormat.DXT1 : ImageFormat.DXT5 )
			.WithName( path ).WithMips( image.MipCount ).WithStaticUsage().WithData( data ).Finish();
	}

	static int Index( int face, int x, int y, int size, int pitch = 0 )
	{
		pitch = pitch == 0 ? size : pitch;
		if ( x >= size || y >= size ) return 0;
		return face switch
		{
			1 => (size - 1 - x) * pitch + size - 1 - y,
			2 => (size - 1 - y) * pitch + x,
			3 => y * pitch + size - 1 - x,
			_ => x * pitch + y
		};
	}
}
