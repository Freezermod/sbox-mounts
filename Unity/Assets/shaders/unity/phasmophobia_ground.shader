// HEADER: Description = "Unity terrain and vertex-painted ground";

#include "sbox/pass.slangh"
Mode( Forward );
Mode( Depth, S_MODE_DEPTH );
Feature( F_TERRAIN_CONTROL, 0..1, "Terrain control maps" );
Feature( F_UNITY_LIGHTMAP, 0..1, "Lighting" );
#define CUSTOM_MATERIAL_INPUTS
#include "sbox/shared.slangh"

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
	float4 vPaint : COLOR0 < Semantic( Color ); >;
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
	float2 vControlUv : TEXCOORD16;
	float3 vPaint : TEXCOORD17;
};

#if PROGRAM == VFX_PROGRAM_VS
#include "sbox/vertex.slangh"

[shader( "vertex" )] PixelInput MainVs( VertexInput v )
{
	PixelInput i = ProcessVertex( v );
	i.vControlUv = v.vTexCoord2;
	i.vPaint = v.vPaint.rgb;
	return FinalizeVertex( i );
}
#endif

#if PROGRAM == VFX_PROGRAM_PS
StaticCombo( S_TERRAIN_CONTROL, F_TERRAIN_CONTROL, Sys( ALL ) );
StaticCombo( S_UNITY_LIGHTMAP, F_UNITY_LIGHTMAP, Sys( ALL ) );
#include "phasmophobia_shadows.slangh"
#include "phasmophobia_lightmap.slangh"

SamplerState g_sGroundTile < Filter( ANISO ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState g_sGroundControl < Filter( MIN_MAG_MIP_LINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

Texture2D g_tGroundColor0 < SrgbRead( true ); >;
Texture2D g_tGroundNormal0 < SrgbRead( false ); >;
float4 g_vGroundUv0 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface0 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor1 < SrgbRead( true ); >;
Texture2D g_tGroundNormal1 < SrgbRead( false ); >;
float4 g_vGroundUv1 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface1 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor2 < SrgbRead( true ); >;
Texture2D g_tGroundNormal2 < SrgbRead( false ); >;
float4 g_vGroundUv2 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface2 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor3 < SrgbRead( true ); >;
Texture2D g_tGroundNormal3 < SrgbRead( false ); >;
float4 g_vGroundUv3 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface3 < Default4( 0, 1, 0.8, -1 ); >;

#if S_TERRAIN_CONTROL
Texture2D g_tGroundColor4 < SrgbRead( true ); >;
Texture2D g_tGroundNormal4 < SrgbRead( false ); >;
float4 g_vGroundUv4 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface4 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor5 < SrgbRead( true ); >;
Texture2D g_tGroundNormal5 < SrgbRead( false ); >;
float4 g_vGroundUv5 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface5 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor6 < SrgbRead( true ); >;
Texture2D g_tGroundNormal6 < SrgbRead( false ); >;
float4 g_vGroundUv6 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface6 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor7 < SrgbRead( true ); >;
Texture2D g_tGroundNormal7 < SrgbRead( false ); >;
float4 g_vGroundUv7 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface7 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor8 < SrgbRead( true ); >;
Texture2D g_tGroundNormal8 < SrgbRead( false ); >;
float4 g_vGroundUv8 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface8 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor9 < SrgbRead( true ); >;
Texture2D g_tGroundNormal9 < SrgbRead( false ); >;
float4 g_vGroundUv9 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface9 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor10 < SrgbRead( true ); >;
Texture2D g_tGroundNormal10 < SrgbRead( false ); >;
float4 g_vGroundUv10 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface10 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor11 < SrgbRead( true ); >;
Texture2D g_tGroundNormal11 < SrgbRead( false ); >;
float4 g_vGroundUv11 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface11 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor12 < SrgbRead( true ); >;
Texture2D g_tGroundNormal12 < SrgbRead( false ); >;
float4 g_vGroundUv12 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface12 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor13 < SrgbRead( true ); >;
Texture2D g_tGroundNormal13 < SrgbRead( false ); >;
float4 g_vGroundUv13 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface13 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor14 < SrgbRead( true ); >;
Texture2D g_tGroundNormal14 < SrgbRead( false ); >;
float4 g_vGroundUv14 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface14 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundColor15 < SrgbRead( true ); >;
Texture2D g_tGroundNormal15 < SrgbRead( false ); >;
float4 g_vGroundUv15 < Default4( 1, 1, 0, 0 ); >;
float4 g_vGroundSurface15 < Default4( 0, 1, 0.8, -1 ); >;

Texture2D g_tGroundControl0 < SrgbRead( false ); Default( 0.0 ); >;
Texture2D g_tGroundControl1 < SrgbRead( false ); Default( 0.0 ); >;
Texture2D g_tGroundControl2 < SrgbRead( false ); Default( 0.0 ); >;
Texture2D g_tGroundControl3 < SrgbRead( false ); Default( 0.0 ); >;
float4 g_vGroundHasControls < Default4( 0, 0, 0, 0 ); >;
#else
Texture2D g_tGroundPbr0 < SrgbRead( false ); Default( 0.0 ); >;
Texture2D g_tGroundPbr1 < SrgbRead( false ); Default( 0.0 ); >;
Texture2D g_tGroundPbr2 < SrgbRead( false ); Default( 0.0 ); >;
Texture2D g_tGroundPbr3 < SrgbRead( false ); Default( 0.0 ); >;
float4 g_vGroundPacked < Default4( 0, 0, 0, 0 ); >;
float g_flGroundWorldUv < Default( 0 ); >;
#endif

#if S_UNITY_LIGHTMAP
Texture2D g_tUnityLightmap < SrgbRead( true ); >;
#endif

struct GroundSample
{
	float3 Albedo;
	float3 Normal;
	float Roughness;
	float Metalness;
	float Weight;
};

void BlendLayer( inout GroundSample s, float weight, float2 uv, float4 uvTransform, float4 surface,
	Texture2D color, Texture2D normal
#if !S_TERRAIN_CONTROL
	, Texture2D pbr, float packed
#endif
)
{
	if ( weight <= 0.001 || surface.w < 0 ) return;
	uv = uv * uvTransform.xy + uvTransform.zw;
	float3 tangentNormal = float3( 0, 0, 1 );
	if ( surface.x > 0 )
	{
		float4 texel = normal.Sample( g_sGroundTile, uv );
		float2 xy = (float2( surface.x > 1.5 ? texel.a : texel.r, texel.g ) * 2 - 1) * surface.y;
		tangentNormal = float3( xy, sqrt( saturate( 1 - dot( xy, xy ) ) ) );
	}

	float roughness = surface.z;
	float metalness = surface.w;
#if !S_TERRAIN_CONTROL
	if ( packed > 0 )
	{
		float4 texel = pbr.Sample( g_sGroundTile, uv );
		roughness = packed > 1.5 ? texel.r : 1 - texel.a * (1 - roughness);
		metalness = packed > 1.5 ? 0 : texel.r;
	}
#endif
	s.Albedo += color.Sample( g_sGroundTile, uv ).rgb * weight;
	s.Normal += tangentNormal * weight;
	s.Roughness += roughness * weight;
	s.Metalness += metalness * weight;
	s.Weight += weight;
}

#if S_TERRAIN_CONTROL
#define BLEND( n, w ) BlendLayer( s, w, uv, g_vGroundUv##n, g_vGroundSurface##n, g_tGroundColor##n, g_tGroundNormal##n )
#else
#define BLEND( n, w ) BlendLayer( s, w, uv, g_vGroundUv##n, g_vGroundSurface##n, g_tGroundColor##n, g_tGroundNormal##n, g_tGroundPbr##n, g_vGroundPacked[n] )
#endif

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	float2 uv = i.vTextureCoords.xy;
	GroundSample s = {};
#if S_TERRAIN_CONTROL
	float4 w0 = g_tGroundControl0.Sample( g_sGroundControl, i.vControlUv ) * g_vGroundHasControls[0];
	float4 w1 = g_tGroundControl1.Sample( g_sGroundControl, i.vControlUv ) * g_vGroundHasControls[1];
	float4 w2 = g_tGroundControl2.Sample( g_sGroundControl, i.vControlUv ) * g_vGroundHasControls[2];
	float4 w3 = g_tGroundControl3.Sample( g_sGroundControl, i.vControlUv ) * g_vGroundHasControls[3];
	BLEND( 0, w0.x );
	BLEND( 1, w0.y );
	BLEND( 2, w0.z );
	BLEND( 3, w0.w );
	BLEND( 4, w1.x );
	BLEND( 5, w1.y );
	BLEND( 6, w1.z );
	BLEND( 7, w1.w );
	BLEND( 8, w2.x );
	BLEND( 9, w2.y );
	BLEND( 10, w2.z );
	BLEND( 11, w2.w );
	BLEND( 12, w3.x );
	BLEND( 13, w3.y );
	BLEND( 14, w3.z );
	BLEND( 15, w3.w );
#else
	if ( g_flGroundWorldUv > 0 )
	{
		float3 world = i.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz;
		uv = float2( -world.y, world.x ) * g_flGroundWorldUv;
	}
	float3 paint = saturate( i.vPaint );
	BLEND( 0, (1 - paint.r) * (1 - paint.g) * (1 - paint.b) );
	BLEND( 1, paint.r * (1 - paint.g) * (1 - paint.b) );
	BLEND( 2, paint.g * (1 - paint.b) );
	BLEND( 3, paint.b );
#endif

	if ( s.Weight <= 0.001 ) BLEND( 0, 1 );
	float scale = rcp( max( s.Weight, 0.001 ) );
	Material m = Material::Init();
	m.Albedo = s.Weight > 0 ? s.Albedo * scale : float3( 0.23, 0.24, 0.18 );
	m.GeometricNormal = normalize( i.vNormalWs );
	float3 n = s.Weight > 0 ? s.Normal * scale : float3( 0, 0, 1 );
	m.Normal = normalize( n.x * normalize( i.vTangentUWs ) + n.y * normalize( i.vTangentVWs ) + n.z * m.GeometricNormal );
	m.WorldTangentU = i.vTangentUWs;
	m.WorldTangentV = i.vTangentVWs;
	m.TextureCoords = uv;
	m.Roughness = s.Weight > 0 ? max( 0.08, s.Roughness * scale ) : 0.8;
	m.Metalness = s.Metalness * scale;
#if S_UNITY_LIGHTMAP
	m.Emission = m.Albedo * UnityLightmap( g_tUnityLightmap.Sample( g_sGroundControl, i.vControlUv ) );
#endif
	return ShadingModelStandard::Shade( i, m );
}
#endif
