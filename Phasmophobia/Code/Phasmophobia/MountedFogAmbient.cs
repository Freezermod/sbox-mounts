using Sandbox;
using System;
using System.Buffers.Binary;

namespace UnityMount.Phasmophobia;

public sealed class MountedFogAmbient : VolumetricFogController, Component.ExecuteInEditor
{
	protected override void OnEnabled()
	{
		if ( Application.IsHeadless ) return;

		// Mounted scenes have no baked fog irradiance. Give the outdoor fog
		// diffuse night light so it scatters in shade as well as near fixtures.
		// The renderer still uses the authored volumes for density and cutouts.
		const int size = 4;
		var pixels = new byte[size * size * size * 8];
		for ( var offset = 0; offset < pixels.Length; offset += 8 )
		{
			BinaryPrimitives.WriteHalfLittleEndian( pixels.AsSpan( offset ), (Half)0.032f );
			BinaryPrimitives.WriteHalfLittleEndian( pixels.AsSpan( offset + 2 ), (Half)0.04f );
			BinaryPrimitives.WriteHalfLittleEndian( pixels.AsSpan( offset + 4 ), (Half)0.06f );
			BinaryPrimitives.WriteHalfLittleEndian( pixels.AsSpan( offset + 6 ), (Half)1f );
		}
		BakedFogTexture = Texture.CreateVolume( size, size, size, ImageFormat.RGBA16161616F )
			.WithStaticUsage().WithData( pixels ).Finish();
	}

	protected override void OnDisabled() => BakedFogTexture = null;
}
