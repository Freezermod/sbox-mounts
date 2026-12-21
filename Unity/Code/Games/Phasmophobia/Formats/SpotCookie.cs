using System;
using System.Buffers.Binary;

namespace UnityMount.Formats;

internal static class SpotCookie
{
	internal static byte[] Decode( TextureAsset image, float inner, float outer )
	{
		int width = image.Width, height = image.Height;
		if ( width is < 1 or > 4096 || height is < 1 or > 4096 || !float.IsFinite( inner + outer ) || outer <= 0 ) return null;
		var blocks = (width + 3) / 4;
		var bytes = image.Format switch
		{
			1 => width * height, // Alpha8
			4 => width * height * 4,
			10 or 12 => blocks * ((height + 3) / 4) * (image.Format == 10 ? 8 : 16),
			_ => 0
		};
		if ( bytes == 0 || image.Data.Length < bytes ) return null;

		var halfAngle = Math.Clamp( outer, 2, 178 ) * (MathF.PI / 360);
		var extent = MathF.Tan( halfAngle );
		var cutoff = MathF.Cos( halfAngle );
		var ramp = MathF.Max( 0.001f, MathF.Cos( Math.Clamp( inner, 0, outer ) * (MathF.PI / 360) ) - cutoff );
		var pixels = new byte[width * height * 4];
		Span<byte> linear = stackalloc byte[256];
		for ( var i = 0; i < linear.Length; i++ )
		{
			var value = i / 255f;
			linear[i] = image.Srgb ? (byte)MathF.Round( 255 * (value <= 0.04045f ? value / 12.92f : MathF.Pow( (value + 0.055f) / 1.055f, 2.4f )) ) : (byte)i;
		}

		for ( var y = 0; y < height; y++ )
		for ( var x = 0; x < width; x++ )
		{
			// Unity local right/up correspond to minus left/up in the cookie projection.
			var sx = width - 1 - x;
			var sy = height - 1 - y;
			var index = sy * width + sx;
			var dst = pixels.AsSpan( (y * width + x) * 4, 4 );
			if ( image.Format == 1 )
				dst[..3].Fill( image.Data[index] );
			else if ( image.Format == 4 )
			{
				for ( var c = 0; c < 3; c++ ) dst[c] = linear[image.Data[index * 4 + c]];
			}
			else
			{
				var stride = image.Format == 10 ? 8 : 16;
				var block = image.Data.AsSpan( (sy / 4 * blocks + sx / 4) * stride, stride );
				for ( var c = 0; c < 3; c++ )
					dst[c] = linear[BlockColor.Channel( block, sy % 4 * 4 + sx % 4, c )];
			}
			var u = ((2 * x + 1f) / width - 1) * extent;
			var v = ((2 * y + 1f) / height - 1) * extent;
			var cosine = 1 / MathF.Sqrt( 1 + u * u + v * v );
			var weight = Math.Clamp( (cosine - cutoff) / ramp, 0, 1 );
			dst[3] = (byte)MathF.Round( weight * weight * 255 );
		}
		return pixels;
	}
}

// BC1 and the colour half of BC3 share RGB565 endpoints.
internal static class BlockColor
{
	internal static byte Channel( ReadOnlySpan<byte> block, int pixel, int channel )
	{
		var first = BinaryPrimitives.ReadUInt16LittleEndian( block[^8..] );
		var second = BinaryPrimitives.ReadUInt16LittleEndian( block[^6..] );
		var code = BinaryPrimitives.ReadUInt32LittleEndian( block[^4..] ) >> (pixel * 2) & 3;
		var shift = channel == 0 ? 11 : channel == 1 ? 5 : 0;
		var mask = channel == 1 ? 63 : 31;
		var a = ((first >> shift) & mask) * 255 / mask;
		var b = ((second >> shift) & mask) * 255 / mask;
		var opaque = block.Length == 16 || first > second;
		return (byte)(code switch
		{
			0 => a, 1 => b, 2 => opaque ? (2 * a + b) / 3 : (a + b) / 2,
			_ => opaque ? (a + 2 * b) / 3 : 0
		});
	}
}
