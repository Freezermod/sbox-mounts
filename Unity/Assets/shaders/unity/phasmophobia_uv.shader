// HEADER: Description = "Unity fluorescent reveal";
#include "sbox/pass.slangh"
Mode( Forward );
Mode( Depth, S_MODE_DEPTH );
#include "sbox/common_features.slangh"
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

// Match individual lights before accumulation. White room lighting must neither
// reveal nor wash out the UV response. Engine attenuation includes the cookie.
#define SURFACE_LIGHT_HOOK
static float3 uvNormal;
static float uvResponse = 0;
static float weight = 1;
float4 g_vRevealLight < Default4( 0, 0, 1, 0 ); >;
float4 g_vRevealTint < Default4( 1, 1, 1, 1 ); >;
float4 g_vRevealOptions < Default4( 1, 1, 1, 0 ); >;
float4 g_vRevealUv < Default4( 1, 1, 0, 0 ); >;
void SurfaceLightScale( float value ) { weight = value; }
float3 SurfaceLightTotal() { return float3( 0, 0, 0 ); }

void SurfaceLightHook( float3 direction, float3 color, float attenuation, float visibility, bool sun )
{
	float peak = max( color.r, max( color.g, color.b ) );
	float3 delta = color / max( peak, 0.00001 ) - g_vRevealLight.rgb;
	float match = 1 - smoothstep( 0.0025, 0.04, dot( delta, delta ) );
	float cosine = dot( uvNormal, direction );
	if ( g_vRevealOptions.y > 0 ) cosine = abs( cosine );
	float facing = g_vRevealOptions.x > 0 ? saturate( cosine ) : 1;
	uvResponse += weight * peak * attenuation * visibility * match * facing;
}

#include "sbox/pixel.slangh"
BoolAttribute( renderbackfaces, true );

Texture2D g_tReveal < SrgbRead( true ); >;

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	Material m = Material::Init( i );
	uvNormal = normalize( i.vNormalWs );
	float2 uv = i.vTextureCoords.xy * g_vRevealUv.xy + g_vRevealUv.zw;
	float4 mask = g_tReveal.Sample( g_sTrilinearWrap, uv );
	CombinerInput input = ShadingModelStandard::MaterialToCombinerInput( m );
	LightingTerms_t lighting = InitLightingTerms();
	ComputeDirectLighting( lighting, input );
	float amount = saturate( uvResponse * g_vRevealOptions.z + g_vRevealLight.w );
	float alpha = amount * mask.a * g_vRevealTint.a;
	clip( alpha - 0.001 );
	float3 rgb = mask.rgb * g_vRevealTint.rgb;
	if ( g_bFogEnabled ) rgb = Fog::Apply( m.WorldPosition, m.ScreenPosition.xy, rgb );
	return float4( rgb, alpha );
}
#endif
