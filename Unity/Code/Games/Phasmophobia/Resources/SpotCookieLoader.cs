using Sandbox;
using Sandbox.Mounting;
using System;
using System.IO;
using UnityMount.Formats;
using UnityMount.Phasmophobia;

namespace UnityMount.Resources;

// s&box replaces the cone with cookie RGB * alpha. Unity applies a squared
// cosine ramp as well, so each distinct texture and cone pair needs one resource.
internal sealed class SpotCookieLoader( Asset source, float inner, float outer ) : ResourceLoader<PhasmophobiaMount>
{
	internal static string ResourcePath( Asset source, UnityScene.Light light ) =>
		$"textures/lights/{PhasmophobiaMount.ResourceName( source.File.Name )}/{source.Id}_{BitConverter.SingleToInt32Bits( light.Inner ):x8}_{BitConverter.SingleToInt32Bits( light.Outer ):x8}";

	protected override object Load()
	{
		try
		{
			if ( TextureAsset.Read( source ) is not { } image || SpotCookie.Decode( image, inner, outer ) is not { } pixels ) return null;
			return Texture.Create( image.Width, image.Height, ImageFormat.RGBA8888_LINEAR )
				.WithName( Path ).WithStaticUsage().WithData( pixels ).Finish();
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			Log.Warning( $"Could not read spot cookie {Path}. {error.Message}" );
			return null;
		}
	}
}
