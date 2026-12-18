// HEADER: Description = "BeamNG.drive PBR surface";

#include "sbox/pass.slangh"
Mode( Forward );
Mode( Depth, S_MODE_DEPTH );
Feature( F_TRANSLUCENT, 0..1, "Blended" );
StaticCombo( S_TRANSLUCENT, F_TRANSLUCENT, Sys( ALL ) );
Feature( F_ALPHA_TEST, 0..1, "Cutout" );
Feature( F_RENDER_BACKFACES, 0..1, "Rendering" );
StaticCombo( S_ALPHA_TEST, F_ALPHA_TEST, Sys( ALL ) );
StaticCombo( S_RENDER_BACKFACES, F_RENDER_BACKFACES, Sys( ALL ) );
#define CUSTOM_MATERIAL_INPUTS
#include "sbox/shared.slangh"

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
	float4 paint : COLOR0 < Semantic( Color ); >;
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
	float4 paint : COLOR0;
	float2 weatherUv : TEXCOORD12;
};

#if PROGRAM == VFX_PROGRAM_VS
#include "sbox/vertex.slangh"
[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	PixelInput output = ProcessVertex( input );
	output.paint = input.paint;
	output.weatherUv = input.vTexCoord2;
	return FinalizeVertex( output );
}
#endif

#if PROGRAM == VFX_PROGRAM_PS
#if S_ALPHA_TEST
// Give the engine the coverage texture dimensions for mip compensation in both passes.
#define MATERIAL_ALPHA_TEXTURE g_tBeamMask
#endif
#include "sbox/pixel.slangh"
SamplerState g_sBeamSurface < Filter( ANISO ); AddressU( WRAP ); AddressV( WRAP ); >;
Texture2D g_tColor < SrgbRead( true ); Default( 1.0 ); >;
#if S_ALPHA_TEST || S_TRANSLUCENT
Texture2D g_tBeamMask < SrgbRead( false ); Default( 1.0 ); >;
float g_flSeparateMask < Default( 0 ); >;
float g_flBeamOpacity < Default( 1 ); >;
float g_flBeamClip < Default( 0 ); >;
#endif
Texture2D g_tAmbientOcclusion < SrgbRead( false ); Default( 1.0 ); >;
Texture2D g_tBeamNormal < SrgbRead( false ); >;
Texture2D g_tBeamRoughness < SrgbRead( false ); Default( 1.0 ); >;
Texture2D g_tBeamMetallic < SrgbRead( false ); Default( 1.0 ); >;
Texture2D g_tBeamDetail < SrgbRead( false ); Default( 0.5 ); >;
Texture2D g_tBeamDetailNormal < SrgbRead( false ); >;
float4 g_vBeamDetail < Default4( 1, 1, 0, 0 ); >;
Texture2D g_tWeatherColor < SrgbRead( true ); Default( 1.0 ); >;
Texture2D g_tWeatherMask < SrgbRead( false ); Default( 0.0 ); >;
Texture2D g_tWeatherRoughness < SrgbRead( false ); Default( 1.0 ); >;
float4 g_vWeather < Default4( 0, 0, 0, 0 ); >;
float3 g_vColorTint < Default3( 1, 1, 1 ); >;
float4 g_vBeamFactors < Default4( 0, 0.8, 0, 0 ); >;

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float2 uv = input.vTextureCoords.xy;
	Material m = Material::Init();
	float4 color = g_tColor.Sample( g_sBeamSurface, uv );
#if S_ALPHA_TEST || S_TRANSLUCENT
	m.Opacity = saturate( lerp( color.a, g_tBeamMask.Sample( g_sBeamSurface, uv ).r, g_flSeparateMask ) * g_flBeamOpacity );
#endif
#if S_TRANSLUCENT
	// Some BeamNG materials request both clipping and fractional coverage.
	if ( g_flBeamClip > 0 )
	{
		float edge = clamp( fwidth( m.Opacity ), 1.0 / 255, 0.08 );
		m.Opacity *= smoothstep( g_flBeamClip - edge, min( 1.0, g_flBeamClip + edge ), m.Opacity );
	}
	m.Opacity *= g_flOpacityScale;
#endif
	m.Albedo = color.rgb * g_vColorTint * lerp( 1.0.xxx, input.paint.rgb, g_vBeamFactors.w );
	m.AmbientOcclusion = g_tAmbientOcclusion.Sample( g_sBeamSurface, uv ).r;
	m.Roughness = clamp( g_tBeamRoughness.Sample( g_sBeamSurface, uv ).r * g_vBeamFactors.y, 0.05, 1 );
	if ( g_vWeather.x > 0 && input.weatherUv.x > -1024 )
	{
		float coverage = saturate( g_tWeatherMask.Sample( g_sBeamSurface, input.weatherUv ).r * g_vWeather.x );
		float3 weather = g_tWeatherColor.Sample( g_sBeamSurface, input.weatherUv ).rgb;
		m.Albedo = lerp( m.Albedo, weather * lerp( 1.0.xxx, input.paint.rgb, g_vWeather.z ), coverage );
		if ( g_vWeather.y > 0 )
			m.Roughness = lerp( m.Roughness, g_tWeatherRoughness.Sample( g_sBeamSurface, input.weatherUv ).r, coverage );
	}
	m.Metalness = saturate( g_tBeamMetallic.Sample( g_sBeamSurface, uv ).r * g_vBeamFactors.z );
	float2 xy = (g_tBeamNormal.Sample( g_sBeamSurface, uv ).rg * 2 - 1) * g_vBeamFactors.x;
	float2 detailUv = uv * g_vBeamDetail.xy;
	if ( g_vBeamDetail.z > 0 )
	{
		float detail = g_tBeamDetail.Sample( g_sBeamSurface, detailUv ).r;
		m.Albedo *= max( 0.0, 1.0 + (2 * detail - 1) * g_vBeamDetail.z );
	}
	if ( g_vBeamDetail.w > 0 )
		xy += (g_tBeamDetailNormal.Sample( g_sBeamSurface, detailUv ).rg * 2 - 1) * g_vBeamDetail.w;
	m.GeometricNormal = normalize( input.vNormalWs );
	m.WorldTangentU = input.vTangentUWs;
	m.WorldTangentV = input.vTangentVWs;
	m.Normal = normalize( normalize( m.WorldTangentU ) * xy.x + normalize( m.WorldTangentV ) * xy.y +
		m.GeometricNormal * sqrt( saturate( 1 - dot( xy, xy ) ) ) );
	m.TextureCoords = uv;
	return ShadingModelStandard::Shade( input, m );
}
#endif
