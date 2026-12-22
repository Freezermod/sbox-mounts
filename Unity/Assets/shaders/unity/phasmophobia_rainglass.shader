// HEADER: Description = "Phasmophobia window rain";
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
BoolAttribute( renderbackfaces, F_DOUBLE_SIDED != 0 );
BoolAttribute( bWantsFBCopyTexture, true );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, SRC_ALPHA );
RenderState( DstBlend, INV_SRC_ALPHA );

Texture2D g_tDrips < SrgbRead( true ); >;
Texture2D g_tScene < Attribute( "FrameBufferCopyTexture" ); SrgbRead( false ); >;
float4 g_vCopy < Attribute( "FrameBufferCopyRectangle" ); Default4( 0, 0, 1, 1 ); >;
float4 g_vDrips < Default4( 1, 1, 0, 0 ); >;
float4 g_vFilm < Default4( 0, 0, 0, 0 ); >;

float Trail( float2 uv )
{
	// Red is the tapered drop, green staggers neighbouring trails.
	float2 mask = g_tDrips.Sample( g_sTrilinearWrap, uv ).rg;
	float phase = frac( g_flTime * g_vDrips.y + mask.g );
	return mask.r * smoothstep( 0, 0.3, phase ) * (1 - smoothstep( 0.55, 1, phase ));
}

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	Material m = Material::Init( i.vPositionWithOffsetWs.xyz, i.vPositionSs );
	m.GeometricNormal = normalize( i.vNormalWs );
	float2 uv = i.vTextureCoords.xy * g_vDrips.x;
	// Offset repeated columns so adjacent trails do not fall in lockstep.
	uv.y += g_flTime * g_vDrips.y + frac( floor( uv.x ) * 0.618034 );
	float height = Trail( uv );
	float2 slope = float2( Trail( uv + float2( 0.004, 0 ) ), Trail( uv + float2( 0, 0.004 ) ) ) - height;
	float cover = saturate( height + length( slope ) );
	if ( cover < 0.002 ) discard;

	float3 bend = slope.x * i.vTangentUWs + slope.y * i.vTangentVWs;
	m.Normal = normalize( m.GeometricNormal - bend * g_vDrips.z );
	m.Roughness = max( 0.08, 1 - saturate( g_vFilm.z ) );
	m.Metalness = saturate( g_vFilm.y );
	m.Albedo = float3( 1, 1, 1 );
	CombinerInput input = ShadingModelStandard::MaterialToCombinerInput( m );
	LightingTerms_t lighting = InitLightingTerms();
	ComputeDirectLighting( lighting, input );
	float2 screen = (i.vPositionSs.xy - g_vViewportOffset) / g_vViewportSize;
	float2 bent = saturate( screen + slope * g_vDrips.w );
	if ( Depth::Get( bent * g_vViewportSize + g_vViewportOffset ) > i.vPositionSs.z ) bent = screen;
	float3 behind = g_tScene.SampleLevel( g_sBilinearClamp, bent * g_vCopy.zw, 0 ).rgb;
	float3 reflected = EnvMap::From( m.WorldPosition, m.ScreenPosition, m.Normal, m.Roughness.xx );
	// The framebuffer copy excludes other translucent surfaces. Preserve
	// the actual window and curtain layers with the source film opacity.
	float3 film = lerp( behind, reflected, m.Metalness ) + min( lighting.vSpecular.rgb, 4 );
	return float4( film, saturate( cover * g_vFilm.x ) );
}
#endif
