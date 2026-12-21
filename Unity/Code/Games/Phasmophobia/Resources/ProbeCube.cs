using Sandbox;
using System;
using System.Buffers.Binary;
using UnityMount.Formats;

namespace UnityMount.Resources;

internal static class ProbeCube
{
	// Unity stores a descending mip chain per face. TextureCubeBuilder expects
	// all six faces of the smallest mip first, then progressively larger mips.
	internal static Texture Upload( TextureAsset image, string path )
	{
		var bytes = image.Format == 10 ? 8 : 16;
		if ( image.Format is not (10 or 12) || image.Width != image.Height ||
			!int.IsPow2( image.Width ) || image.Width > 512 || image.MipCount is < 1 or > 10 ) return null;
		var stride = image.Data.Length / 6;
		int[] faces = [4, 5, 1, 0, 2, 3];
		var length = 0;
		for ( var mip = 0; mip < image.MipCount; mip++ )
		{
			var size = Math.Max( 1, image.Width >> mip );
			length += size * size * 6 * 8;
		}
		var data = new byte[length];
		var offset = 0;
		for ( var mip = 0; mip < image.MipCount; mip++ )
		{
			var size = Math.Max( 1, image.Width >> mip );
			var blocks = Math.Max( 1, size / 4 );
			if ( offset + blocks * blocks * bytes > stride ) return null;
			length -= size * size * 6 * 8;
			for ( var face = 0; face < 6; face++ )
			for ( var y = 0; y < size; y++ )
			for ( var x = 0; x < size; x++ )
			{
				// A Source ray (x,y,z) samples Unity (-y,z,x).
				var (u, v) = face switch
				{
					1 => (size - 1 - y, size - 1 - x),
					2 => (x, size - 1 - y),
					3 => (size - 1 - x, y),
					_ => (y, x)
				};
				var block = (v / 4 * blocks + u / 4) * bytes;
				var src = image.Data.AsSpan( faces[face] * stride + offset + block, bytes );
				var dst = data.AsSpan( length + ((face * size + y) * size + x) * 8, 8 );
				Decode( src, (v % 4) * 4 + u % 4, image.Usage == 5, dst );
			}
			offset += blocks * blocks * bytes;
		}
		return Texture.CreateCube( image.Width, image.Height, ImageFormat.RGBA16161616F )
			.WithName( path ).WithMips( image.MipCount ).WithStaticUsage().WithData( data ).Finish();
	}

	// Reflection captures use BC3 RGBM. The RGB channels alone contain
	// normalized chroma, often near white even in an unlit room.
	internal static void Decode( ReadOnlySpan<byte> block, int pixel, bool rgbm, Span<byte> output, float multiplier = 1 )
	{
		if ( rgbm && block.Length == 16 )
		{
			int a = block[0], b = block[1];
			var index = (int)(BinaryPrimitives.ReadUInt64LittleEndian( block ) >> (16 + pixel * 3) & 7);
			var steps = a > b ? 7 : 5;
			var alpha = index switch
			{
				0 => a, 1 => b,
				6 when a <= b => 0, 7 when a <= b => 255,
				_ => ((steps + 1 - index) * a + (index - 1) * b) / steps
			};
			multiplier = MathF.Pow( 5f * alpha / 255f, 2.2f );
		}
		for ( var channel = 0; channel < 3; channel++ )
		{
			var value = BlockColor.Channel( block, pixel, channel );
			BinaryPrimitives.WriteHalfLittleEndian( output[(channel * 2)..], (Half)(UnitySurfaces.ToLinear( value ) * multiplier) );
		}
		BinaryPrimitives.WriteHalfLittleEndian( output[6..], (Half)1 );
	}
}
