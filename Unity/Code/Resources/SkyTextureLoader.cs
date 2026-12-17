using Sandbox;
using Sandbox.Mounting;
using System;
using System.IO;
using UnityMount.Formats;
using UnityMount.Phasmophobia;

namespace UnityMount.Resources;

internal sealed class SkyTextureLoader( Asset asset, bool reflection ) : ResourceLoader<PhasmophobiaMount>
{
	internal static string ResourcePath( Asset source ) =>
		$"textures/sky/{PhasmophobiaMount.ResourceName( source.File.Name )}/{source.Id}";

	protected override object Load()
	{
		try
		{
			if ( TextureAsset.Read( asset ) is not { } image ) return null;
			if ( asset.Entry.Class != UnityClass.Cubemap ) return UnitySurfaces.Upload( image, Path );
			if ( reflection ) return ProbeCube.Upload( image, Path );

			// Unity stores a complete mip chain per face. Use the 1024px mip of
			// the DXT5 starfield to avoid shimmering and keep the cube at 6 MiB.
			if ( image.Format != 12 || image.Width != image.Height || image.Width > 4096 ||
				!int.IsPow2( image.Width ) || image.Data.Length % 6 != 0 ) return null;
			var size = image.Width;
			var stride = image.Data.Length / 6;
			var offset = 0;
			for ( var level = 1; size > 1024 && level < image.MipCount; level++ )
			{
				offset += size * size;
				size /= 2;
			}
			if ( size < 4 || offset + size * size > stride ) return null;
			var faces = new byte[6 * size * size];
			for ( var face = 0; face < 6; face++ )
				image.Data.AsSpan( face * stride + offset, size * size ).CopyTo( faces.AsSpan( face * size * size ) );

			return Texture.CreateCube( size, size, ImageFormat.DXT5 )
				.WithName( Path ).WithStaticUsage().WithData( faces ).Finish();
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			Log.Warning( $"Could not read sky texture {Path}. {error.Message}" );
			return null;
		}
	}
}
