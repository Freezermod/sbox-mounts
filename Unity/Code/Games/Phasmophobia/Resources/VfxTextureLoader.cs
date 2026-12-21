using Sandbox.Mounting;
using System;
using System.IO;
using UnityMount.Formats;
using UnityMount.Phasmophobia;

namespace UnityMount.Resources;

internal sealed class VfxTextureLoader( Lazy<TextureAsset> asset, UnityParticles.Sheet sheet, int frame ) : ResourceLoader<PhasmophobiaMount>
{
	internal static string ResourcePath( Asset asset, UnityParticles.Sheet sheet, int frame ) =>
		$"textures/vfx/{PhasmophobiaMount.ResourceName( asset.File.Name )}/{asset.Id}_{sheet.Columns}x{sheet.Rows}_{frame}";

	internal static TextureAsset ReadAtlas( Asset asset, UnityParticles.Sheet sheet )
	{
		var texture = TextureAsset.Read( asset );
		if ( texture is null || (sheet.Columns == 1 && sheet.Rows == 1) || texture.Format is not (10 or 12 or 25 or 26 or 27) ||
			(texture.Width % (4 * sheet.Columns) == 0 && texture.Height % (4 * sheet.Rows) == 0) ) return texture;

		// Unity's UV grid can cut through compressed blocks, as on the
		// 5-by-5 splash atlas. Decode the shared atlas once before cropping.
		using var atlas = UnitySurfaces.Upload( texture with { MipCount = 1 }, $"{ResourcePath( asset, sheet, 0 )}/atlas" );
		if ( atlas is not { IsError: false } ) return null;
		var pixels = new byte[checked(texture.Width * texture.Height * 4)];
		var format = texture.Srgb ? ImageFormat.RGBA8888 : ImageFormat.RGBA8888_LINEAR;
		atlas.GetPixels<byte>( (0, 0, texture.Width, texture.Height), 0, 0, pixels.AsSpan(), format, (texture.Width, texture.Height) );
		return texture with { Format = 4, Usage = 0, MipCount = 1, Data = pixels };
	}

	protected override object Load()
	{
		try
		{
			if ( asset.Value is not { } texture ) return null;
			if ( sheet.Columns > 1 || sheet.Rows > 1 ) texture = Tile( texture, sheet, frame );
			return texture is null ? null : UnitySurfaces.Upload( texture, Path );
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			Log.Warning( $"Could not load Phasmophobia particle texture {Path}. {error.Message}" );
			return null;
		}
	}

	static TextureAsset Tile( TextureAsset texture, UnityParticles.Sheet sheet, int frame )
	{
		// Copy complete blocks for Unity's compressed atlases, or individual pixels for raw formats.
		var (blockSize, bytesPerBlock) = texture.Format switch
		{
			10 or 26 => (4, 8),
			12 or 25 or 27 => (4, 16),
			1 => (1, 1),
			3 => (1, 3),
			4 or 5 => (1, 4),
			17 => (1, 8),
			_ => (0, 0)
		};
		var width = texture.Width / sheet.Columns;
		var height = texture.Height / sheet.Rows;
		if ( blockSize == 0 || width <= 0 || height <= 0 ) return null;

		var row = sheet.Rows - 1 - frame / sheet.Columns; // Unity's tile order starts at the top of the texture.
		var col = frame % sheet.Columns;
		var widthBlocks = width / blockSize;
		var heightBlocks = height / blockSize;
		var tileStride = widthBlocks * bytesPerBlock;
		var atlasStride = texture.Width / blockSize * bytesPerBlock;
		if ( texture.Data.Length < (long)atlasStride * (texture.Height / blockSize) ) return null;
		var data = new byte[tileStride * heightBlocks];
		var x = col * texture.Width / sheet.Columns / blockSize;
		var yOffset = row * texture.Height / sheet.Rows / blockSize;
		var start = yOffset * atlasStride + x * bytesPerBlock;
		for ( var y = 0; y < heightBlocks; y++ )
			texture.Data.AsSpan( start + y * atlasStride, tileStride ).CopyTo( data.AsSpan( y * tileStride ) );
		return texture with { Width = width, Height = height, MipCount = 1, Data = data };
	}
}
