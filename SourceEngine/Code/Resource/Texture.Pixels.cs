using System;
using System.Buffers;

namespace Source1;

internal sealed partial class TextureLoader
{
	private readonly record struct TexturePixels( ImageFormat Format, byte[] Data, int Length, int MipCount, bool Rented = false ) : IDisposable
	{
		public void Dispose()
		{
			if ( Rented ) ArrayPool<byte>.Shared.Return( Data );
		}
	}

	internal static (ImageFormat Format, bool Convert, bool Decompress) OutputFormat( VtfFormat source, bool linear, bool mipmappedCube = false )
	{
		var (format, convert) = GetImageFormat( source );
		// Mipmapped cubes need a renderable format. Linear DXT needs an explicit linear output.
		bool decompress = (linear || mipmappedCube) && source is VtfFormat.DXT1 or VtfFormat.DXT1_ONEBITALPHA or VtfFormat.DXT3 or VtfFormat.DXT5;
		if ( decompress ) format = ImageFormat.RGBA8888;
		if ( linear && format == ImageFormat.RGBA8888 ) format = ImageFormat.RGBA8888_LINEAR;
		if ( linear && format == ImageFormat.BGRA8888 ) format = ImageFormat.BGRA8888_LINEAR;
		return (format, convert || decompress, decompress);
	}

	private static TexturePixels ReadTextureData( VtfFile vtf, int? frame, bool linear )
	{
		var width = vtf.Header.Width;
		var height = vtf.Header.Height;
		var sourceFormat = vtf.Header.HiResFormat;
		var mipCount = vtf.GetTextureMipmapCount();
		var isCube = vtf.FaceCount > 1;
		var (format, needsConversion, decompress) = OutputFormat( sourceFormat, linear, isCube && mipCount > 1 );
		if ( format == ImageFormat.None ) return new( format, null, 0, 0 );

		var faceCount = isCube ? 6 : 1;
		var imageCount = faceCount * (frame.HasValue ? 1 : vtf.FrameCount);
		if ( !needsConversion && vtf.GetTexturePixelData( mipCount, faceCount ) is { } pixels )
			return new( format, pixels, pixels.Length, mipCount );

		var convertedPixelSize = format == ImageFormat.RGBA32323232F ? 16 : 4;
		var totalSize = 0;
		for ( var mip = 0; mip < mipCount; mip++ )
		{
			var length = needsConversion
				? checked(Math.Max( 1, width >> mip ) * Math.Max( 1, height >> mip ) * convertedPixelSize)
				: vtf.GetHiResPixelDataLength( mip );
			totalSize = checked(totalSize + checked(imageCount * length));
		}

		var data = ArrayPool<byte>.Shared.Rent( totalSize );
		try
		{
			var offset = 0;
			for ( var mip = mipCount - 1; mip >= 0; mip-- )
			{
				var mipWidth = Math.Max( 1, width >> mip );
				var mipHeight = Math.Max( 1, height >> mip );
				var length = needsConversion ? checked(mipWidth * mipHeight * convertedPixelSize)
					: vtf.GetHiResPixelDataLength( mip );
				for ( var image = 0; image < imageCount; image++ )
				{
					var source = vtf.GetHiResPixelData( mip, frame: frame ?? image, face: isCube ? image : 0 );
					var destination = data.AsSpan( offset, length );
					if ( decompress )
						VtfFile.DecompressDxt( source, destination, sourceFormat, mipWidth, mipHeight );
					else if ( needsConversion )
						VtfFile.ConvertPixels( source, destination, sourceFormat );
					else
						source.CopyTo( destination );
					offset += length;
				}
			}
			return new( format, data, totalSize, mipCount, Rented: true );
		}
		catch
		{
			ArrayPool<byte>.Shared.Return( data );
			throw;
		}
	}

	internal static (ImageFormat Format, bool NeedsConversion) GetImageFormat( VtfFormat format ) => format switch
	{
		VtfFormat.DXT1 => (ImageFormat.DXT1, false),
		VtfFormat.DXT1_ONEBITALPHA => (ImageFormat.DXT1_ONEBITALPHA, false),
		VtfFormat.DXT3 => (ImageFormat.DXT3, false),
		VtfFormat.DXT5 => (ImageFormat.DXT5, false),
		VtfFormat.RGBA8888 or VtfFormat.UVWQ8888
			or VtfFormat.UVLX8888 => (ImageFormat.RGBA8888, false),
		VtfFormat.BGRA8888 => (ImageFormat.BGRA8888, false),
		VtfFormat.RGBA16161616F => (ImageFormat.RGBA16161616F, false),
		VtfFormat.RGBA16161616 => (ImageFormat.RGBA16161616, false),
		VtfFormat.R32F => (ImageFormat.R32F, false),
		VtfFormat.RGB323232F => (ImageFormat.RGBA32323232F, true),
		VtfFormat.RGBA32323232F => (ImageFormat.RGBA32323232F, false),
		VtfFormat.BGR888 or VtfFormat.RGB888 or VtfFormat.ARGB8888
			or VtfFormat.ABGR8888 or VtfFormat.BGRX8888
			or VtfFormat.RGB565 or VtfFormat.BGR565 or VtfFormat.BGRA4444
			or VtfFormat.BGRX5551 or VtfFormat.BGRA5551
			or VtfFormat.RGB888_BLUESCREEN or VtfFormat.BGR888_BLUESCREEN
			or VtfFormat.I8 or VtfFormat.IA88 or VtfFormat.A8
			or VtfFormat.UV88 => (ImageFormat.RGBA8888, true),
		_ => (ImageFormat.None, false)
	};
}
