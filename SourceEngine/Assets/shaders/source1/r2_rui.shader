// A Titanfall 2 gun's RUI screen (AmmoCounter): the canvas it's painted to, premultiplied, its colour through as emissive
// and its alpha as coverage, drawn over everything so it never fights the gun's own screen it lies on.
import sbox.surface.v1;

#include "sbox/engine.slangh"

[VertexLayout( VertexLayout.Common ), Blend( BlendMode.Premultiplied ), NoDepthWrite, NoDepthTest, TwoSided]
public struct R2Rui : ISurface
{
	Texture2D Color;
	bool FogEnabled = true;

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float4 canvas = i.Sample( Color, i.Uv );
		o.Albedo = 0;
		o.Emission = canvas.rgb;
		o.Opacity = canvas.a;
		o.Unlit = true;
		o.Fog = false;
	}

	// r2_model's unlit translucent path with a black albedo: the fog's own colour by coverage, then the canvas added
	public float4 Shade<L : ISurfaceLighting>( SurfaceInput i, L lighting, inout SurfaceOutput o )
	{
#if PROGRAM != VFX_PROGRAM_VS
		float4 canvas = i.Sample( Color, i.Uv );
		float3 fog = FogEnabled && lighting.FogEnabled() ? Fog::Apply( i.Position, i.ScreenPosition.xy, 0 ) : 0;
		return float4( fog * canvas.a + canvas.rgb, canvas.a );
#else
		return 0;
#endif
	}
}
