using Sandbox;
using System;
using System.Buffers.Binary;

namespace UnityMount.Phasmophobia;

public sealed class MountedFogAmbient : VolumetricFogController, Component.ExecuteInEditor
{
	[Property] public float Irradiance { get; set; }

	protected override void OnEnabled()
	{
		if ( Application.IsHeadless ) return;

		// Mounted scenes have no baked fog irradiance. Give the outdoor fog
		// diffuse night light so it scatters in shade as well as near fixtures.
		// The renderer still uses the authored volumes for density and cutouts.
		const int size = 4;
		var pixels = new byte[size * size * size * 8];
		// The volume already supplies the hue. Use neutral illumination
		// so the profile's tint is applied only once.
		var value = (Half)Math.Clamp( Irradiance, 0, (float)Half.MaxValue );
		for ( var offset = 0; offset < pixels.Length; offset += 8 )
		{
			BinaryPrimitives.WriteHalfLittleEndian( pixels.AsSpan( offset ), value );
			BinaryPrimitives.WriteHalfLittleEndian( pixels.AsSpan( offset + 2 ), value );
			BinaryPrimitives.WriteHalfLittleEndian( pixels.AsSpan( offset + 4 ), value );
			BinaryPrimitives.WriteHalfLittleEndian( pixels.AsSpan( offset + 6 ), (Half)1f );
		}
		BakedFogTexture = Texture.CreateVolume( size, size, size, ImageFormat.RGBA16161616F )
			.WithStaticUsage().WithData( pixels ).Finish();
	}

	protected override void OnDisabled() => BakedFogTexture = null;
}
