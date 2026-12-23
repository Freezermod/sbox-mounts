// HEADER: Description = "Phasmophobia sink, lake and ocean water";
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

#include "sbox/pixel.slangh"
BoolAttribute( bWantsFBCopyTexture, true );
BoolAttribute( renderbackfaces, true );

Texture2D g_tWaterNormal < SrgbRead( false ); >;
Texture2D g_tFoam < SrgbRead( false ); >;
Texture2D g_tScene < Attribute( "FrameBufferCopyTexture" ); SrgbRead( false ); >;
float4 g_vCopy < Attribute( "FrameBufferCopyRectangle" ); Default4( 0, 0, 1, 1 ); >;
float4 g_vShallow < Default4( 0.08, 0.05, 0.03, 1 ); >;
float4 g_vDeep < Default4( 0.01, 0.02, 0.01, 1 ); >;
float4 g_vNormalUv < Default4( 1, 1, 0, 0 ); >;
float4 g_vFoamUv < Default4( 1, 1, 0, 0 ); >;
float4 g_vOptics < Default4( 1, 0, 0.04, 1 ); >;
float4 g_vDepthFalloff < Default4( 1.6, -1.8, 1.4, -4 ); >;
float4 g_vFlow < Default4( -0.03, 0, 0.04, 0.04 ); >;
float4 g_vTransmission < Default4( 1, 1, 0, 0 ); >;
float4 g_vAppearance < Default4( 1, 0, 0, 0 ); >;
float4 g_vUnityImpact < Attribute( "UnityImpact" ); Default4( 0, 0, 0, 0 ); >;
float g_flNormalAlpha < Default( 0 ); >;
float g_flFoamTexture < Default( 0 ); >;
float g_flUnitsPerMeter < Default( 41.34 ); >;

float3 Ripple( float2 uv )
{
	float4 texel = g_tWaterNormal.Sample( g_sTrilinearWrap, uv );
	float2 slope = float2( lerp( texel.r, texel.r * texel.a, g_flNormalAlpha ), texel.g ) * 2 - 1;
	float z = sqrt( 1 - saturate( dot( slope, slope ) ) );
	return float3( slope * g_vOptics.x, lerp( 1, z, saturate( g_vOptics.x ) ) );
}

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	Material m = Material::Init( i );
	float2 uv = i.vTextureCoords.xy * g_vNormalUv.xy + g_vNormalUv.zw;
	float3 a = Ripple( uv + g_flTime * g_vFlow.xy );
	float3 b = Ripple( uv + g_flTime * g_vFlow.zw );
	float3 wave = normalize( float3( a.xy * b.z + b.xy * a.z, a.z * b.z ) );
	if ( g_vUnityImpact.z > 0 && g_vUnityImpact.w > 0 )
	{
		float2 delta = (m.WorldPosition.xy - g_vUnityImpact.xy) / g_vUnityImpact.z;
		float r = max( length( delta ), 0.001 );
		wave.xy += delta / r * (0.16 * exp( -9 * r ) * sin( r * 145 - g_flTime * 21 ));
	}
	m.Normal = normalize( m.WorldTangentU * wave.x + m.WorldTangentV * wave.y + m.Normal * wave.z );

	float2 pixel = i.vPositionSs.xy;
	float sceneDepth = Depth::Get( pixel );
	float metres = sceneDepth > 0 ? abs( Depth::Linearize( Depth::Normalize( sceneDepth ), pixel ) - Depth::Linearize( i.vPositionSs.z, pixel ) ) / g_flUnitsPerMeter : 10000;
	float shallow = saturate( pow( max( metres + g_vDepthFalloff.x, 0.001 ), g_vDepthFalloff.y ) );
	float foam = 0;
	if ( g_flFoamTexture > 0 )
	{
		float2 foamUv = i.vTextureCoords.xy * g_vFoamUv.xy + g_vFoamUv.zw + g_flTime * float2( -0.01, 0.01 );
		foam = g_tFoam.Sample( g_sTrilinearWrap, foamUv ).r * saturate( pow( max( metres + g_vDepthFalloff.z, 0.001 ), g_vDepthFalloff.w ) );
	}

	float2 screen = CalculateViewportUv( pixel );
	float2 bent = saturate( screen + wave.xy * g_vOptics.y * shallow );
	if ( Depth::Get( bent * g_vViewportSize + g_vViewportOffset ) > i.vPositionSs.z ) bent = screen;
	float3 bottom = g_tScene.SampleLevel( g_sBilinearClamp, bent * g_vCopy.zw, 0 ).rgb;
	// Approximate the colour of the water column using surface scatter
	// plus the transmitted contribution from the bed. Keep the falloff
	// offset separate from the distance used for refraction.
	float tintWeight = shallow;
	if ( g_vTransmission.z > 0 )
	{
		float surface = saturate( pow( max( g_vTransmission.w, 1 ), g_vDepthFalloff.y ) );
		tintWeight = lerp( surface, 1, shallow );
	}
	m.Albedo = lerp( lerp( g_vDeep.rgb, g_vShallow.rgb, tintWeight ), 1, foam );
	m.Metalness = g_vAppearance.w > 0 ? saturate( g_vOptics.z ) : 0;
	m.Roughness = max( 0.08, 1 - saturate( lerp( g_vOptics.w, g_vAppearance.z, foam ) ) );
	CombinerInput input = ShadingModelStandard::MaterialToCombinerInput( m );
	LightingTerms_t lighting = InitLightingTerms();
	ComputeDirectLighting( lighting, input );
	CalculateIndirectLighting( lighting, input );
	float3 water = m.Albedo * (lighting.vDiffuse.rgb + lighting.vIndirectDiffuse.rgb);
	if ( g_vTransmission.z > 0 )
	{
		// Only the scattered portion of incident light returns as water colour.
		// The framebuffer supplies the refracted bed, including submerged props.
		float opacity = lerp( g_vTransmission.x, g_vTransmission.y, shallow );
		// Treat opacity as the loss over one metre. The depth falloff
		// controls the shoreline tint, not the optical unit of distance.
		float extinction = -log( max( 1 - saturate( opacity ), 0.001 ) );
		float opticalDepth = extinction * metres;
		float transmission = exp( -opticalDepth );
		// The light illuminating the suspended colour also travels through
		// water. Average its attenuation over the first metre of the column.
		float layer = min( opticalDepth, extinction );
		float incident = layer > 0.001 ? (1 - exp( -layer )) / layer : 1;
		water *= saturate( opacity * (1 - shallow) ) * incident;
		shallow = transmission;
	}
	float3 view = normalize( g_vCameraPositionWs - m.WorldPosition );
	float specular = g_vAppearance.w > 0 ? 0.04 : max( 0.02, g_vOptics.z );
	specular = saturate( lerp( specular, g_vAppearance.y, foam ) );
	float fresnel = specular + (1 - specular) * pow( 1 - saturate( dot( view, m.Normal ) ), 5 );
	float3 reflected = EnvMap::From( m.WorldPosition, m.ScreenPosition, m.Normal, m.Roughness.xx );
	water += min( lighting.vSpecular.rgb, 4 ) + reflected * fresnel;
	if ( g_bFogEnabled ) water = Fog::Apply( m.WorldPosition, m.ScreenPosition.xy, water );
	float transmission = shallow * (1 - fresnel);
	if ( g_vTransmission.z > 0 )
		return float4( water + bottom * transmission, 1 );
	return float4( lerp( water, bottom, transmission ), saturate( g_vAppearance.x ) );
}
#endif
