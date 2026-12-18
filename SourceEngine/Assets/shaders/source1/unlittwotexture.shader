// Source's UnlitTwoTexture: two textures multiplied, tinted and unlit. Its screen overlay form (a blit) is
// unlittwotexture_overlay.shader.
import sbox.surface.v1;

#include "source_surface.slangh"

[VertexLayout( VertexLayout.Common )]
public struct UnlitTwoTexture : ISurface
{
	[Srgb] Texture2D Color;
	[Srgb] Texture2D Texture2;
	Texture2D SourceProxyProgram;

	// Translucent blends by the colour's alpha where Source blends by it (SourceAlphaBlend), else adds or replaces with an
	// alpha of one
	[Feature, Blend( BlendMode.Alpha )] bool Translucent;
	[Feature, Blend( BlendMode.Additive )] bool AdditiveBlend;
	[Feature] bool SourceAlphaBlend;
	[Feature, TwoSided] bool RenderBackfaces;
	[Feature] bool SourceProxies;

	// Each texture's sampling (SourceSample), and the animated base texture's frames by bindless slot
	int ColorSampling;
	int Texture2Sampling;
	int SourceColorFrames;
	[Attribute( "SourceEntityHeat" )] float SourceEntityHeat;

	float3 SourceColorTint = 1;
	float3 SourceBaseTransformU = float3( 1, 0, 0 );
	float3 SourceBaseTransformV = float3( 0, 1, 0 );
	float3 SourceTexture2TransformU = float3( 1, 0, 0 );
	float3 SourceTexture2TransformV = float3( 0, 1, 0 );
	float3 SourceBaseScroll = float3( 0, 0, 1 );
	float3 SourceTexture2Scroll = float3( 0, 0, 1 );
	bool FogEnabled = true;

	// frames.hlsl's: more than one frame (y) animates the base texture
	float SourceAlpha = 1;
	float4 SourceTextureAnimation;

	float SourceProxyCount;
	float SourceAlphaProxy = -1;
	float SourceFrameProxy = -1;
	float3 SourceColorTintProxy = -1;
	float3 SourceBaseProxyU = -1;
	float3 SourceBaseProxyV = -1;
	float3 SourceTexture2ProxyU = -1;
	float3 SourceTexture2ProxyV = -1;

#define SOURCE_SURFACE_FRAMES 1
#include "source_surface_methods.slangh"

	float4 TwoTexture( SurfaceInput i )
	{
		float time = i.Time;
		float2 uv = SourceUv( i.Uv, SourceBaseTransformU, SourceBaseTransformV, SourceBaseScroll, SourceBaseProxyU, SourceBaseProxyV, time );
		float2 uv2 = SourceUv( i.Uv, SourceTexture2TransformU, SourceTexture2TransformV, SourceTexture2Scroll, SourceTexture2ProxyU, SourceTexture2ProxyV, time );
		// Color reads as sRGB: its frames through their sRGB view, the slot after the linear one
		float4 base;
		if ( SourceTextureAnimation.y > 1 )
			base = SourceSampleFrames( Bindless::GetTexture2DArray( SourceColorFrames + 1 ), float3( uv, FrameOf( time ) ), ColorSampling );
		else
			base = SourceSample( Color, uv, ColorSampling );
		// The draw's tint, as the .shader's vertex stage took it to linear (HDR values above one as they are)
		float4 tint = i.VertexTint;
		tint.rgb = select( tint.rgb > 1, tint.rgb, pow( max( tint.rgb, 0 ), 2.2 ) );
		float4 color = base * SourceSample( Texture2, uv2, Texture2Sampling )
			* float4( ProxyVector( SourceColorTint, SourceColorTintProxy, time ), saturate( ProxyScalar( SourceAlpha, SourceAlphaProxy, time ) ) ) * tint;
		if ( !SourceAlphaBlend ) color.a = 1;
		return color;
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float4 color = TwoTexture( i );
		o.Albedo = color.rgb;
		o.Opacity = color.a;
		o.Unlit = true;
		o.Additive = AdditiveBlend;
		o.Fog = FogEnabled;
	}

	// Fog colours it, or thins it where it's added
	public float4 Shade<L : ISurfaceLighting>( SurfaceInput i, L lighting, inout SurfaceOutput o )
	{
#if PROGRAM != VFX_PROGRAM_VS
		float4 color = TwoTexture( i );
		if ( FogEnabled && lighting.FogEnabled() )
		{
			if ( AdditiveBlend )
				color.rgb *= Fog::Transmittance( i.Position, i.ScreenPosition.xy );
			else
				color.rgb = Fog::Apply( i.Position, i.ScreenPosition.xy, color.rgb );
		}
		return color;
#else
		return 0;
#endif
	}
}
