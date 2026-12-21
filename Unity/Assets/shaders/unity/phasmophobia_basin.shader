// HEADER: Description = "Phasmophobia clean sink water";
#include "sbox/pass.slangh"
Mode( Forward );
Mode( Depth, S_MODE_DEPTH );
#include "sbox/common_features.slangh"
#define CUSTOM_MATERIAL_INPUTS
Feature( F_TRANSLUCENT, 0..1, "Transparency" );
Feature( F_DOUBLE_SIDED, 0..1, "Transparency" );
StaticCombo( S_RENDER_BACKFACES, F_DOUBLE_SIDED, Sys( ALL ) );
#include "sbox/shared.slangh"

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
};
struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
};

#if PROGRAM == VFX_PROGRAM_VS
#include "sbox/vertex.slangh"
[shader( "vertex" )] PixelInput MainVs( VertexInput v )
{
	return FinalizeVertex( ProcessVertex( v ) );
}
#endif

#if PROGRAM == VFX_PROGRAM_PS
StaticCombo( S_TRANSLUCENT, F_TRANSLUCENT, Sys( ALL ) );
#include "sbox/pixel.slangh"
BoolAttribute( renderbackfaces, true );
Texture2D g_tWaterNormal < SrgbRead( false ); >;
float4 g_vShallow < Default4( 1, 1, 1, 1 ); >;
float4 g_vNormalUv < Default4( 1, 1, 0, 0 ); >;
float4 g_vUnityImpact < Attribute( "UnityImpact" ); Default4( 0, 0, 0, 0 ); >;
float g_flNormalAlpha < Default( 0 ); >;
float g_flNormalScale < Default( 1 ); >;
float g_flWaterDepth < Default( 1 ); >;
float g_flSmoothness < Default( 1 ); >;
float g_flOpacity < Default( 1 ); >;

float2 Slope( float2 uv )
{
	float4 t = g_tWaterNormal.Sample( g_sTrilinearWrap, uv );
	return float2( lerp( t.r, t.r * t.a, g_flNormalAlpha ), t.g ) * 2 - 1;
}

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	Material m = Material::Init( i.vPositionWithOffsetWs.xyz, i.vPositionSs );
	m.GeometricNormal = normalize( i.vNormalWs );
	float2 uv = i.vTextureCoords.xy * g_vNormalUv.xy + g_vNormalUv.zw;
	float2 wave = Slope( uv + g_flTime * float2( -0.03, 0 ) ) + Slope( uv + g_flTime * float2( 0.04, 0.04 ) );
	float2 delta = (m.WorldPosition.xy - g_vUnityImpact.xy) / max( g_vUnityImpact.z, 1 );
	float radius = max( length( delta ), 0.001 );
	float2 ring = delta / radius * (0.16 * exp( -9 * radius ) * sin( radius * 145 - g_flTime * 21 ));
	float3 perturbation = i.vTangentUWs * wave.x + i.vTangentVWs * wave.y;
	m.Normal = normalize( m.GeometricNormal + (perturbation * g_flNormalScale * 0.25 + float3( ring, 0 )) * g_vUnityImpact.w );
	m.Roughness = max( 0.08, 1 - saturate( g_flSmoothness ) );
	m.Albedo = g_vShallow.rgb;
	CombinerInput input = ShadingModelStandard::MaterialToCombinerInput( m );
	LightingTerms_t light = InitLightingTerms();
	ComputeDirectLighting( light, input );

	// Use the depth of the actual bowl and keep the drain visible through
	// alpha blending. No dependency on a framebuffer copy in secondary views.
	float2 pixel = i.vPositionSs.xy;
	float depth = Depth::Linearize( Depth::GetNormalized( pixel ), pixel ) - Depth::Linearize( i.vPositionSs.z, pixel );
	float path = saturate( depth / max( g_flWaterDepth, 0.001 ) );
	float3 transmission = pow( clamp( g_vShallow.rgb, 0.001, 1 ), path );
	float loss = 1 - dot( transmission, float3( 0.2126, 0.7152, 0.0722 ) );
	float scatter = loss * loss * g_flOpacity;
	float3 view = normalize( g_vCameraPositionWs - m.WorldPosition );
	float fresnel = 0.02 + 0.98 * pow( 1 - saturate( dot( view, m.Normal ) ), 5 );
	float alpha = lerp( scatter, 1, fresnel );
	float3 reflected = EnvMap::From( m.WorldPosition, m.ScreenPosition, m.Normal, m.Roughness.xx );
	float3 result = m.Albedo * light.vDiffuse.rgb * (scatter * (1 - fresnel)) +
		reflected * fresnel + light.vSpecular.rgb;
	return float4( result / max( alpha, 0.001 ), alpha );
}
#endif
