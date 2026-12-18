// Source's Cloud: a scrolling cloud texture masked by a second one on the second uv set, faded out in fog.
import sbox.surface.v1;

#include "source_surface.slangh"

[VertexLayout( VertexLayout.Common ), Stream( Stream.SecondaryUv ), Blend( BlendMode.Alpha ), NoDepthWrite]
public struct Cloud : ISurface
{
	[Srgb] Texture2D Color;
	[Srgb] Texture2D Mask;
	Texture2D SourceProxyProgram;

	[Feature] bool Translucent;
	// Source adds it (one, one): drawn additively with an opacity of one
	[Feature, Blend( BlendMode.Additive )] bool AdditiveBlend;
	[Feature, TwoSided] bool RenderBackfaces;
	[Feature] bool SourceProxies;

	int ColorSampling;
	int MaskSampling;
	[Attribute( "SourceEntityHeat" )] float SourceEntityHeat;

	float2 CloudScale = 1;
	float2 MaskScale = 1;
	float3 SourceBaseTransformU = float3( 1, 0, 0 );
	float3 SourceBaseTransformV = float3( 0, 1, 0 );
	float3 SourceBaseScroll = float3( 0, 0, 1 );

	float SourceProxyCount;
	float3 SourceBaseProxyU = -1;
	float3 SourceBaseProxyV = -1;

#include "source_surface_methods.slangh"

	float4 CloudColor( SurfaceInput i )
	{
		float2 uv = SourceUv( i.Uv, SourceBaseTransformU, SourceBaseTransformV, SourceBaseScroll, SourceBaseProxyU, SourceBaseProxyV, i.Time ) * CloudScale;
		return SourceSample( Color, uv, ColorSampling ) * SourceSample( Mask, i.Uv2 * MaskScale, MaskSampling );
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float4 cloud = CloudColor( i );
		o.Albedo = cloud.rgb;
		o.Opacity = AdditiveBlend ? 1 : cloud.a;
		o.Unlit = true;
		o.Fog = false;
	}

	// Fog thins the clouds rather than colouring them
	public float4 Shade<L : ISurfaceLighting>( SurfaceInput i, L lighting, inout SurfaceOutput o )
	{
#if PROGRAM != VFX_PROGRAM_VS
		float4 cloud = CloudColor( i );
		cloud.a *= 2 * smoothstep( 0.3, 0.6, Fog::Transmittance( i.Position, i.ScreenPosition.xy ) );
		return AdditiveBlend ? float4( cloud.rgb, 1 ) : cloud;
#else
		return 0;
#endif
	}
}
