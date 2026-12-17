// HEADER: Description = "Unity game mount surface";

#include "sbox/pass.slangh"
Mode( Forward );
Mode( Depth, S_MODE_DEPTH );
Feature( F_ALPHA_TEST, 0..1, "Transparency" );
Feature( F_TRANSLUCENT, 0..1, "Transparency" );
Feature( F_DOUBLE_SIDED, 0..1, "Transparency" );
Feature( F_UNITY_LIGHTMAP, 0..1, "Lighting" );
#define CUSTOM_MATERIAL_INPUTS
StaticCombo( S_RENDER_BACKFACES, F_DOUBLE_SIDED, Sys( ALL ) );
#include "sbox/shared.slangh"

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
	float2 vUnityLightmapUv : TEXCOORD16;
};

#if PROGRAM == VFX_PROGRAM_VS
#include "sbox/vertex.slangh"

[shader( "vertex" )] PixelInput MainVs( VertexInput v )
{
	PixelInput i = ProcessVertex( v );
	i.vUnityLightmapUv = v.vTexCoord2.xy;
	return FinalizeVertex( i );
}
#endif

#if PROGRAM == VFX_PROGRAM_PS
StaticCombo( S_ALPHA_TEST, F_ALPHA_TEST, Sys( ALL ) );
StaticCombo( S_TRANSLUCENT, F_TRANSLUCENT, Sys( ALL ) );
StaticCombo( S_UNITY_LIGHTMAP, F_UNITY_LIGHTMAP, Sys( ALL ) );
#include "sbox/pixel.slangh"

BoolAttribute( renderbackfaces, F_DOUBLE_SIDED != 0 );
#if S_TRANSLUCENT
	RenderState( BlendEnable, true );
	RenderState( SrcBlend, SRC_ALPHA );
	RenderState( DstBlend, INV_SRC_ALPHA );
	RenderState( DepthWriteEnable, false );
#endif

SamplerState g_sWrap < Filter( ANISO ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState g_sClamp < Filter( MIN_MAG_MIP_LINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;
CreateInputTexture2D( ColorMap, Srgb, 8, "None", "_color", "Material", Default4( 1, 1, 1, 1 ) );
CreateInputTexture2D( NormalMap, Linear, 8, "None", "_normal", "Material", Default4( 0.5, 0.5, 1, 0.5 ) );
CreateInputTexture2D( PbrMap, Linear, 8, "None", "_pbr", "Material", Default4( 0, 0, 0, 0 ) );
CreateInputTexture2D( EmissionMap, Srgb, 8, "None", "_emission", "Material", Default4( 1, 1, 1, 1 ) );
CreateInputTexture2D( Lightmap, Linear, 8, "None", "_light", "Material", Default4( 0, 0, 0, 1 ) );
Texture2D g_tColor < Channel( RGBA, Box( ColorMap ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tNormal < Channel( RGBA, Box( NormalMap ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
Texture2D g_tUnityPbr < Channel( RGBA, Box( PbrMap ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
Texture2D g_tUnityLightmap < Channel( RGBA, Box( Lightmap ), Linear ); OutputFormat( RGBA8888 ); SrgbRead( false ); >;
Texture2D g_tUnityEmission < Channel( RGBA, Box( EmissionMap ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
float4 g_vUnityScreenNoise < Default4( 0, 0, 0, 0 ); >;
float4 g_vUnityEmissionTint < Default4( 0, 0, 0, 0 ); >;
float4 g_vUnityEmissionUv < Default4( 1, 1, 0, 0 ); >;
float g_flUnityFixtureEmission < Attribute( "UnityFixtureEmission" ); Default( -1 ); >;
float g_flUnityShadeTransmission < Default( 0 ); >;
float g_flUnityShadeStrength < Attribute( "UnityShadeStrength" ); Default( 0 ); >;
float4 g_vUnityShadeBulb < Attribute( "UnityShadeBulb" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vUnityShadeBulbColor < Attribute( "UnityShadeBulbColor" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vUnityTint < Default4( 1, 1, 1, 1 ); >;
float4 g_vUnityUv < Default4( 1, 1, 0, 0 ); >;
float g_flUnityWorldTile < Default( 0 ); >;
float g_flUnityPbrMode < Default( 0 ); >;
float g_flNormalMode < Default( 0 ); >;
float g_flNormalStrength < Default( 1 ); >;
float g_flUnityRoughness < Default( 0.8 ); >;
float g_flUnityMetalness < Default( 0 ); >;
int g_nMirrorTexture < Attribute( "UnityMirrorTexture" ); Default( 0 ); >;
float4 g_vMirrorViewport < Attribute( "UnityMirrorViewport" ); Default4( 0, 0, 1, 1 ); >;
bool g_bMirrorActive < Attribute( "UnityMirrorActive" ); Default( 0 ); >;
float g_flAlphaCutoff < Default( 0.5 ); >;

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	float2 baseUv = i.vTextureCoords.xy;
	if ( g_flUnityWorldTile > 0 )
	{
		float3 world = i.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz;
		baseUv = float2( -world.y, world.x ) / g_flUnityWorldTile;
	}
	float2 uv = baseUv * g_vUnityUv.xy + g_vUnityUv.zw;
	float4 color = g_tColor.Sample( g_sWrap, uv ) * g_vUnityTint;
#if S_ALPHA_TEST
	clip( color.a - g_flAlphaCutoff );
#endif

	Material m = Material::Init();
	m.Albedo = color.rgb;
	m.GeometricNormal = m.Normal = normalize( i.vNormalWs );
	if ( g_flNormalMode > 0 )
	{
		float4 encoded = g_tNormal.Sample( g_sWrap, uv );
		float2 xy = (float2( g_flNormalMode > 1.5 ? encoded.a : encoded.r, encoded.g ) * 2 - 1) * g_flNormalStrength;
		float3 tangentNormal = float3( xy, sqrt( saturate( 1 - dot( xy, xy ) ) ) );
		m.Normal = normalize( tangentNormal.x * i.vTangentUWs + tangentNormal.y * i.vTangentVWs + tangentNormal.z * m.Normal );
	}
	m.WorldTangentU = i.vTangentUWs;
	m.WorldTangentV = i.vTangentVWs;
	m.TextureCoords = uv;
	m.Roughness = g_flUnityRoughness;
	m.Metalness = g_flUnityMetalness;
	if ( g_flUnityPbrMode > 0 )
	{
		float4 packed = g_tUnityPbr.Sample( g_sWrap, uv );
		if ( g_flUnityPbrMode > 1.5 )
			m.Roughness = packed.r;
		else
		{
			m.Metalness = packed.r;
			m.Roughness = 1 - packed.a * (1 - g_flUnityRoughness);
		}
	}
	m.Roughness = max( 0.08, m.Roughness );
#if S_TRANSLUCENT
	m.Opacity = color.a;
#endif
#if S_UNITY_LIGHTMAP
	m.Emission = color.rgb * g_tUnityLightmap.Sample( g_sClamp, i.vUnityLightmapUv ).rgb;
#endif
	float emission = g_flUnityFixtureEmission < 0 ? g_vUnityEmissionTint.a : g_flUnityFixtureEmission;
	if ( emission > 0 && any( g_vUnityEmissionTint.rgb > 0 ) )
	{
		float2 emissionUv = baseUv * g_vUnityEmissionUv.xy + g_vUnityEmissionUv.zw;
		float3 glow = g_tUnityEmission.Sample( g_sWrap, emissionUv ).rgb;
		if ( g_vUnityScreenNoise.x > 0 )
		{
			// Hash the screen UVs at video rate so the grain stays on the glass.
			float2 cell = floor( baseUv * g_vUnityScreenNoise.xy * 64.0 );
			cell += floor( g_flTime * 30.0 ) * g_vUnityScreenNoise.zw;
			float3 seed = frac( cell.xyx * float3( 0.1031, 0.1030, 0.0973 ) );
			seed += dot( seed, seed.yzx + 33.33 );
			float grain = frac( (seed.x + seed.y) * seed.z );
			glow *= 0.04 + grain * grain;
		}
		m.Emission += glow * g_vUnityEmissionTint.rgb * emission;
	}
	float fabric = max( g_flUnityShadeTransmission, g_flUnityShadeStrength );
	if ( emission > 0 && fabric > 0 && g_vUnityShadeBulb.w > 0 )
	{
		float3 toBulb = g_vUnityShadeBulb.xyz - (i.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz);
		float distanceSquared = max( dot( toBulb, toBulb ), 1 );
		float backlight = 0.25 + 0.75 * abs( dot( m.GeometricNormal, toBulb * rsqrt( distanceSquared ) ) );
		float falloff = 144 / (144 + distanceSquared);
		m.Emission += color.rgb * g_vUnityShadeBulbColor.rgb * fabric * backlight * falloff * g_vUnityShadeBulb.w * emission;
	}
	float4 shaded = ShadingModelStandard::Shade( i, m );
#if !S_MODE_DEPTH
	if ( g_bMirrorActive )
	{
		float2 screen = CalculateViewportUv( i.vPositionSs.xy );
		float2 distortion = (m.Normal - m.GeometricNormal).xy * 0.015;
		float2 mirrorUv = g_vMirrorViewport.xy + saturate( screen + distortion ) * g_vMirrorViewport.zw;
		float3 reflection = Bindless::GetTexture2D( g_nMirrorTexture ).SampleLevel( g_sClamp, mirrorUv, 0 ).rgb;
		// Keep the Unity surface visible through tarnish, scratches and dirt.
		float polish = saturate( 1 - m.Roughness );
		float strength = lerp( 0.34, 0.90, polish ) * lerp( 0.65, 1, m.Metalness );
		shaded.rgb = lerp( shaded.rgb, reflection * lerp( 0.7, 1.0, saturate( color.rgb ) ), strength );
	}
#endif
	return shaded;
}
#endif
