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
		if ( blockSize == 0 || width <= 0 || height <= 0 || width % blockSize != 0 || height % blockSize != 0 ||
			width * sheet.Columns != texture.Width || height * sheet.Rows != texture.Height ) return null;

		var row = sheet.Rows - 1 - frame / sheet.Columns; // Unity's tile order starts at the top of the texture.
		var col = frame % sheet.Columns;
		var widthBlocks = width / blockSize;
		var heightBlocks = height / blockSize;
		var tileStride = widthBlocks * bytesPerBlock;
		var atlasStride = texture.Width / blockSize * bytesPerBlock;
		if ( texture.Data.Length < (long)atlasStride * (texture.Height / blockSize) ) return null;
		var data = new byte[tileStride * heightBlocks];
		var start = row * heightBlocks * atlasStride + col * tileStride;
		for ( var y = 0; y < heightBlocks; y++ )
			texture.Data.AsSpan( start + y * atlasStride, tileStride ).CopyTo( data.AsSpan( y * tileStride ) );
		return texture with { Width = width, Height = height, MipCount = 1, Data = data };
	}
}
