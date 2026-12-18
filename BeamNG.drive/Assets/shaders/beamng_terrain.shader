// HEADER: Description = "BeamNG.drive terrain with authored material layers";

#include "sbox/pass.slangh"
Mode( Forward );
Mode( Depth, S_MODE_DEPTH );
#define CUSTOM_MATERIAL_INPUTS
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
[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	return FinalizeVertex( ProcessVertex( input ) );
}
#endif

#if PROGRAM == VFX_PROGRAM_PS
#include "sbox/pixel.slangh"

SamplerState g_sBeamBase < Filter( MIN_MAG_MIP_LINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;
SamplerState g_sBeamDetail < Filter( ANISO ); AddressU( WRAP ); AddressV( WRAP ); >;
Texture2D g_tBeamBase < SrgbRead( true ); Default( 1.0 ); >;
Texture2D g_tBeamOcclusion < SrgbRead( false ); Default( 1.0 ); >;
Texture2D g_tBeamLayerIds < SrgbRead( false ); >;
Texture2D g_tBeamLayerSettings < SrgbRead( false ); >;
Texture2DArray g_tBeamMacro < SrgbRead( false ); >;
Texture2DArray g_tBeamDetailColor < SrgbRead( false ); >;
Texture2DArray g_tBeamDetailSurface < SrgbRead( false ); >;
float g_flBeamExtentMeters < Default( 1024.0 ); >;
int g_nBeamLayerCount < Default( 1 ); >;

struct SurfaceDetail
{
	float3 color;
	float2 normal;
	float roughness;
};

void BlendDetail( inout SurfaceDetail detail, int2 cell, int2 last, float weight, float2 uv, float distanceMeters )
{
	if ( weight <= 0 ) return;
	int layer = int( round( g_tBeamLayerIds.Load( int3( clamp( cell, int2( 0, 0 ), last ), 0 ) ).r * 255 ) );
	if ( layer >= g_nBeamLayerCount )
	{
		detail.color += weight;
		detail.roughness += 0.8 * weight;
		return;
	}
	float4 scales = g_tBeamLayerSettings.Load( int3( layer, 0, 0 ) );
	float4 nearStrength = g_tBeamLayerSettings.Load( int3( layer, 1, 0 ) );
	float4 farStrength = g_tBeamLayerSettings.Load( int3( layer, 2, 0 ) );
	float4 ranges = g_tBeamLayerSettings.Load( int3( layer, 3, 0 ) );
	float2 fade = smoothstep( ranges.xz, ranges.yw, distanceMeters.xx );
	float4 strength = lerp( nearStrength, farStrength, fade.xxxy );
	float3 tint = 1;
	float roughness = 0.8;
	if ( any( strength.xyz > 0 ) || fade.x < 1 )
	{
		float3 coords = float3( uv * scales.x, layer );
		float3 color = g_tBeamDetailColor.Sample( g_sBeamDetail, coords ).rgb;
		float4 surface = g_tBeamDetailSurface.Sample( g_sBeamDetail, coords );
		// Recover the subtle colour differences in the neutral detail tiles
		// without increasing the brightness of the terrain base.
		float gray = dot( color, float3( 0.21, 0.72, 0.07 ) );
		color = saturate( gray + (color - gray) * 1.85 );
		tint *= max( 0.08, 1 + (color * 2 - 1) * strength.x * 1.75 );
		tint *= lerp( 1, surface.a, 0.75 * (1 - fade.x) );
		detail.normal += (surface.rg * 2 - 1) * (strength.y * weight);
		roughness = lerp( roughness, surface.b, strength.z );
	}
	if ( scales.z > 0 )
	{
		float4 macro = g_tBeamMacro.Sample( g_sBeamDetail, float3( uv * scales.y, layer ) );
		tint *= max( 0.1, 1 + (macro.rgb * 2 - 1) * strength.w );
		tint *= lerp( 1, macro.a, 0.5 * scales.w );
	}
	detail.color += tint * weight;
	detail.roughness += roughness * weight;
}

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float2 uv = input.vTextureCoords.xy;
	int width, height;
	g_tBeamLayerIds.GetDimensions( width, height );
	int2 last = int2( width, height ) - 1;
	float2 grid = float2( uv.x, 1 - uv.y ) * float2( width, height ) - 0.5;
	int2 cell = int2( floor( grid ) );
	float2 blend = frac( grid );
	float3 world = input.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz;
	float distanceMeters = distance( world, g_vCameraPositionWs.xyz ) * 0.0254;
	float2 tileUv = uv * g_flBeamExtentMeters;
	SurfaceDetail detail = {};
	BlendDetail( detail, cell, last, (1 - blend.x) * (1 - blend.y), tileUv, distanceMeters );
	BlendDetail( detail, cell + int2( 1, 0 ), last, blend.x * (1 - blend.y), tileUv, distanceMeters );
	BlendDetail( detail, cell + int2( 0, 1 ), last, (1 - blend.x) * blend.y, tileUv, distanceMeters );
	BlendDetail( detail, cell + int2( 1, 1 ), last, blend.x * blend.y, tileUv, distanceMeters );

	Material material = Material::Init();
	material.Albedo = g_tBeamBase.Sample( g_sBeamBase, uv ).rgb * detail.color;
	material.AmbientOcclusion = g_tBeamOcclusion.Sample( g_sBeamBase, uv ).r;
	material.GeometricNormal = normalize( input.vNormalWs );
	material.Normal = normalize( normalize( input.vTangentUWs ) * detail.normal.x + normalize( input.vTangentVWs ) * detail.normal.y +
		material.GeometricNormal * sqrt( saturate( 1 - dot( detail.normal, detail.normal ) ) ) );
	material.WorldTangentU = input.vTangentUWs;
	material.WorldTangentV = input.vTangentVWs;
	material.TextureCoords = uv;
	material.Roughness = max( 0.15, detail.roughness );
	return ShadingModelStandard::Shade( input, material );
}
#endif
