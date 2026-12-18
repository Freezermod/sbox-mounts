// Titanfall 2 layered UnlitTwoTexture: two tinted, fresnel-weighted textures added, the second optionally a sky cubemap.
import sbox.surface.v1;

#include "sbox/engine.slangh"

[VertexLayout( VertexLayout.Common )]
public struct R2Layers : ISurface
{
	[Srgb] Texture2D Color;
	[Srgb] Texture2D Texture2;
	[Srgb] TextureCube Texture2Cube;

	// Translucent layers are added over what's behind them (premultiplied, nothing covered); additive ones add (one, one)
	[Feature, Blend( BlendMode.Premultiplied )] bool Translucent;
	[Feature, Blend( BlendMode.Additive )] bool Additive;
	[Feature, TwoSided] bool DoubleSided;
	[Feature, ParameterKey( "Texture2Cube" )] bool UseTexture2Cube;

	float3 Layer1Color = 1;
	float3 Layer2Color = 1;
	// Sharpness, strength facing the view, strength at grazing angles
	float3 Layer1Fresnel = 1;
	float3 Layer2Fresnel = 1;
	bool FogEnabled = true;

	float Fresnel( float3 fresnel, float facing )
	{
		return lerp( fresnel.y, fresnel.z, pow( facing, fresnel.x ) );
	}

	float3 Layers( SurfaceInput i )
	{
		// The game samples the sky along the camera-relative position (unlittwotexture_vs40's TEXCOORD7)
		float3 view = -i.View;
		float facing = saturate( abs( dot( i.Normal, view ) ) );
		float3 layer2 = UseTexture2Cube ? i.Sample( Texture2Cube, view ).rgb : i.Sample( Texture2, i.Uv ).rgb;
		return i.Sample( Color, i.Uv ).rgb * Layer1Color * Fresnel( Layer1Fresnel, facing )
			+ layer2 * Layer2Color * Fresnel( Layer2Fresnel, facing );
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		o.Albedo = 0;
		o.Emission = Layers( i );
		o.Opacity = Translucent && !Additive ? 0 : 1;
		o.Unlit = true;
		o.Additive = Additive;
		o.Fog = FogEnabled;
	}

	public float4 Shade<L : ISurfaceLighting>( SurfaceInput i, L lighting, inout SurfaceOutput o )
	{
#if PROGRAM != VFX_PROGRAM_VS
		float3 color = Layers( i );
		if ( FogEnabled && lighting.FogEnabled() )
		{
			if ( Additive )
				color *= Fog::Transmittance( i.Position, i.ScreenPosition.xy );
			else
				color = Fog::Apply( i.Position, i.ScreenPosition.xy, color );
		}
		return float4( color, Translucent && !Additive ? 0 : 1 );
#else
		return 0;
#endif
	}
}
