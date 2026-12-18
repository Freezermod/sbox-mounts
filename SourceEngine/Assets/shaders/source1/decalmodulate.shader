// Source's DecalModulate: what's behind it times twice its texture, pulled off the surface it lies on.
import sbox.surface.v1;

#include "source_surface.slangh"

[VertexLayout( VertexLayout.Common ), Blend( BlendMode.Mod2x ), NoDepthWrite, DepthBias( 250, 0.5 )]
public struct DecalModulate : ISurface
{
	[Srgb( false )] Texture2D Color;
	Texture2D SourceProxyProgram;

	[Feature] bool Translucent;
	[Feature] bool SourceProxies;

	// The texture's sampling (SourceSample), and its frames by bindless slot when it animates
	int ColorSampling;
	int SourceColorFrames;
	[Attribute( "SourceEntityHeat" )] float SourceEntityHeat;

	float3 SourceBaseTransformU = float3( 1, 0, 0 );
	float3 SourceBaseTransformV = float3( 0, 1, 0 );
	float3 SourceBaseScroll = float3( 0, 0, 1 );
	bool FogEnabled = true;

	// frames.hlsl's: more than one frame (y) animates the texture
	float4 SourceTextureAnimation;

	float SourceProxyCount;
	float SourceFrameProxy = -1;
	float3 SourceBaseProxyU = -1;
	float3 SourceBaseProxyV = -1;

#define SOURCE_SURFACE_FRAMES 1
#include "source_surface_methods.slangh"

	float4 Texel( SurfaceInput i )
	{
		float time = i.Time;
		float2 uv = SourceUv( i.Uv, SourceBaseTransformU, SourceBaseTransformV, SourceBaseScroll, SourceBaseProxyU, SourceBaseProxyV, time );
		if ( SourceTextureAnimation.y > 1 )
			return SourceSampleFrames( Bindless::GetTexture2DArray( SourceColorFrames ), float3( uv, FrameOf( time ) ), ColorSampling );
		return SourceSample( Color, uv, ColorSampling );
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float4 texel = Texel( i );
		o.Albedo = texel.rgb;
		o.Opacity = texel.a;
		o.Unlit = true;
		o.Fog = false;
	}

	// Nothing where the texture has no alpha; fog fades it towards half gray, which leaves what's behind it as it is
	public float4 Shade<L : ISurfaceLighting>( SurfaceInput i, L lighting, inout SurfaceOutput o )
	{
#if PROGRAM != VFX_PROGRAM_VS
		float4 texel = Texel( i );
		if ( texel.a <= 0 ) discard;
		if ( FogEnabled && lighting.FogEnabled() )
		{
			float visibility = Fog::ModulationTransmittance( i.Position, i.ScreenPosition.xy );
			texel.rgb = lerp( texel.rgb, 0.5, pow( saturate( 1 - visibility ), 0.4 ) );
		}
		return texel;
#else
		return 0;
#endif
	}
}
