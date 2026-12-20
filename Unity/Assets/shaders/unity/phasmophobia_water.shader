// HEADER: Description = "Phasmophobia lake and ocean";
#include "sbox/pass.slangh"
Mode( Forward );
Mode( Depth, "depth_only.shader" );
#include "sbox/common_features.slangh"
#include "sbox/shared.slangh"

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
};
struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
};

#include "sbox/vertex.slangh"
[shader( "vertex" )] PixelInput MainVs( VertexInput v )
{
	return FinalizeVertex( ProcessVertex( v ) );
}

#include "sbox/pixel.slangh"
BoolAttribute( translucent, true );
BoolAttribute( bWantsFBCopyTexture, true );
BoolAttribute( renderbackfaces, true );
RenderState( CullMode, NONE );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, SRC_ALPHA );
RenderState( DstBlend, INV_SRC_ALPHA );

Texture2D g_tWaterNormal < SrgbRead( false ); >;
Texture2D g_tFoam < SrgbRead( false ); >;
Texture2D g_tScene < Attribute( "FrameBufferCopyTexture" ); SrgbRead( false ); >;
float4 g_vCopy < Attribute( "FrameBufferCopyRectangle" ); Default4( 0, 0, 1, 1 ); >;
float4 g_vShallow < Default4( 0.04, 0.02, 0.01, 0.25 ); >;
float4 g_vMid < Default4( 0.01, 0.04, 0.04, 1 ); >;
float4 g_vDeep < Default4( 0.01, 0.02, 0.01, 0.42 ); >;
float4 g_vFlow < Default4( 10, 10, 0.5, 0.4 ); >;
float4 g_vOptics < Default4( 66, 0.069, 0.03, 0.015 ); >;
float4 g_vShore < Default4( 10, 10, 0.2, 0.5 ); >;
float g_flNormalAlpha < Default( 0 ); >;
float g_flUnitsPerMeter < Default( 41.34 ); >;

float2 Ripple( float2 uv )
{
	float4 texel = g_tWaterNormal.Sample( g_sTrilinearWrap, uv );
	return float2( lerp( texel.r, texel.a, g_flNormalAlpha ), texel.g ) * 2 - 1;
}

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	Material m = Material::Init( i );
	float2 metres = float2( -m.WorldPosition.y, m.WorldPosition.x ) / g_flUnitsPerMeter;
	float2 uv = metres * (0.05 * g_vFlow.xy);
	float phase = g_flTime * g_vFlow.z;
	float2 wave = Ripple( uv + phase * float2( 0.041, 0.026 ) )
	            + Ripple( uv.yx * 1.73 + phase * float2( -0.03, 0.052 ) ).yx;
	// SmallWaves has a narrow range around neutral. Preserve the fine
	// normals under a moving flashlight even when the sky probe is dark.
	float2 slope = wave * (g_vFlow.w * 1.1);
	m.Normal = normalize( float3( slope, 1 ) );
	m.Roughness = lerp( 0.23, 0.13, saturate( g_vOptics.z ) );

	float column = max( m.WorldPosition.z - Depth::GetWorldPosition( i.vPositionSs.xy ).z, 0 );
	// An empty depth buffer is open water. Only form foam at a real
	// intersection, never against the sky or a coplanar depth sample.
	float depth = column > 0.05 && Depth::Get( i.vPositionSs.xy ) > 0 ? saturate( column / max( g_vOptics.x, 1 ) ) : 1;
	float4 tint = lerp( g_vShallow, g_vDeep, depth );
	tint.rgb = lerp( g_vMid.rgb, g_vDeep.rgb, smoothstep( 0.1, 1, depth ) );
	tint.rgb = lerp( g_vShallow.rgb, tint.rgb, smoothstep( 0, 0.055, depth ) );
	float2 screen = CalculateViewportUv( i.vPositionSs.xy );
	float2 bent = saturate( screen + m.Normal.xy * (g_vOptics.w * depth) );
	if ( Depth::Get( bent * g_vViewportSize + g_vViewportOffset ) > i.vPositionSs.z ) bent = screen;
	float3 bottom = g_tScene.SampleLevel( g_sBilinearClamp, bent * g_vCopy.zw, 0 ).rgb;

	float2 shoreUv = metres * g_vShore.xy * 0.05 + wave * 0.035 + g_flTime * g_vShore.z * 0.08;
	float foam = g_tFoam.Sample( g_sTrilinearWrap, shoreUv ).r;
	foam = smoothstep( 0.72, 0.98, foam ) * g_vShore.w * (1 - smoothstep( 0, 0.045, depth )) * 0.22;
	float luminance = dot( tint.rgb, float3( 0.2126, 0.7152, 0.0722 ) );
	float3 muted = lerp( luminance.xxx, tint.rgb, 0.28 ) * 0.68;
	m.Albedo = lerp( muted, float3( 0.3, 0.32, 0.31 ), foam );
	CombinerInput input = ShadingModelStandard::MaterialToCombinerInput( m );
	LightingTerms_t lighting = InitLightingTerms();
	ComputeDirectLighting( lighting, input );
	CalculateIndirectLighting( lighting, input );
	float3 lit = m.Albedo * (lighting.vDiffuse.rgb + lighting.vIndirectDiffuse.rgb);
	float3 view = normalize( g_vCameraPositionWs - m.WorldPosition );
	float grazing = pow( 1 - saturate( dot( view, m.Normal ) ), 5 );
	float3 reflected = EnvMap::From( m.WorldPosition, m.ScreenPosition, m.Normal, m.Roughness.xx );
	// Leave some of the real framebuffer visible.
	float opacity = saturate( tint.a + 0.35 * depth + foam );
	float3 water = lit + reflected * (g_vOptics.y + 0.14 * grazing) + lighting.vSpecular.rgb * max( g_vOptics.z, 0.22 );
	if ( g_bFogEnabled ) water = Fog::Apply( m.WorldPosition, m.ScreenPosition.xy, water );
	float refraction = (1 - opacity) * 0.55;
	float alpha = opacity + refraction;
	return float4( (bottom * refraction + water * opacity) / max( alpha, 0.001 ), alpha );
}
