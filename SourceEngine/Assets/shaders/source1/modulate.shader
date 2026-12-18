// Source's Modulate: what's behind it times its texture (twice it with $mod2x), faded towards no change by its alpha.
import sbox.surface.v1;

#include "source_surface.slangh"

[VertexLayout( VertexLayout.Common ), Stream( Stream.Color ), Blend( BlendMode.Multiply ), NoDepthWrite]
public struct Modulate : ISurface
{
	typealias Varyings = SourceColorVaryings;

	[Srgb( false )] Texture2D Color;
	Texture2D SourceProxyProgram;

	[Feature] bool Translucent;
	[Feature, Blend( BlendMode.Mod2x )] bool SourceMod2x;
	[Feature, ParameterKey( "SourceWritez" ), DepthWrite] bool SourceWriteDepth;
	[Feature, TwoSided] bool RenderBackfaces;
	[Feature] bool SourceProxies;

	// The texture's sampling (SourceSample), and its frames by bindless slot when it animates
	int ColorSampling;
	int SourceColorFrames;
	[Attribute( "SourceEntityHeat" )] float SourceEntityHeat;

	float3 SourceColorTint = 1;
	float SourceVertexColor;
	float SourceTextureAlphaPresent = 1;
	float3 SourceBaseTransformU = float3( 1, 0, 0 );
	float3 SourceBaseTransformV = float3( 0, 1, 0 );
	float3 SourceBaseScroll = float3( 0, 0, 1 );
	bool FogEnabled = true;

	// alpha.hlsl's and frames.hlsl's: a wave with a period (x) waves the alpha; more than one frame (y) animates the texture
	float SourceAlpha = 1;
	float4 SourceAlphaSine;
	float4 SourceTextureAnimation;

	float SourceProxyCount;
	float SourceAlphaProxy = -1;
	float SourceFrameProxy = -1;
	float3 SourceColorTintProxy = -1;
	float3 SourceBaseProxyU = -1;
	float3 SourceBaseProxyV = -1;

#define SOURCE_SURFACE_ALPHA 1
#define SOURCE_SURFACE_FRAMES 1
#include "source_surface_methods.slangh"

	// The colour the destination is multiplied by: the texture times the tint, alpha and optionally the vertex colour, with
	// both blend modes mixing it against half gray by its alpha
	float4 Modulation( SurfaceInput<Varyings> i )
	{
		float time = i.Time;
		float2 uv = SourceUv( i.Uv, SourceBaseTransformU, SourceBaseTransformV, SourceBaseScroll, SourceBaseProxyU, SourceBaseProxyV, time );
		float4 texel;
		if ( SourceTextureAnimation.y > 1 )
			texel = SourceSampleFrames( Bindless::GetTexture2DArray( SourceColorFrames ), float3( uv, FrameOf( time ) ), ColorSampling );
		else
			texel = SourceSample( Color, uv, ColorSampling );
		texel.a = lerp( 1, texel.a, SourceTextureAlphaPresent );
		float4 modulation = float4( ProxyVector( SourceColorTint, SourceColorTintProxy, time ), AlphaOf( time ) )
			* lerp( float4( 1, 1, 1, 1 ), i.Varyings.Color, SourceVertexColor );
		float4 result = saturate( texel * modulation );
		result.rgb = lerp( float3( 0.5, 0.5, 0.5 ), result.rgb, result.a );
		return result;
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float4 result = Modulation( i );
		o.Albedo = result.rgb;
		o.Opacity = result.a;
		o.Unlit = true;
		o.Fog = false;
	}

	// Fog fades the modulation towards the colour that leaves what's behind it as it is
	public float4 Shade<L : ISurfaceLighting>( SurfaceInput<Varyings> i, L lighting, inout SurfaceOutput o )
	{
#if PROGRAM != VFX_PROGRAM_VS
		float4 result = Modulation( i );
		if ( FogEnabled && lighting.FogEnabled() )
		{
			float visibility = Fog::ModulationTransmittance( i.Position, i.ScreenPosition.xy );
			result.rgb = lerp( SourceMod2x ? 0.5 : 1.0, result.rgb, saturate( visibility ) );
		}
		return result;
#else
		return 0;
#endif
	}
}
