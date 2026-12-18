// HEADER: Description = "BeamNG.drive depth-tested road markings and pavement";
#include "sbox/pass.slangh"
Mode( Forward );
#define CUSTOM_MATERIAL_INPUTS
#include "sbox/shared.slangh"

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
	float4 fade : COLOR0 < Semantic( Color ); >;
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
	float4 fade : TEXCOORD12;
};

#if PROGRAM == VFX_PROGRAM_VS
#include "sbox/vertex.slangh"
[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	PixelInput output = ProcessVertex( input );
	output.fade = float4( input.vTexCoord2, input.fade.rg * 510.0 );
	return FinalizeVertex( output );
}
#endif

#if PROGRAM == VFX_PROGRAM_PS
#define DEPTH_STATE_ALREADY_SET
#define BLEND_MODE_ALREADY_SET
#include "sbox/pixel.slangh"

BoolAttribute( translucent, true );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );
// Solid roads and terrain own depth. Paint and wear test against them,
// but a translucent texel must not occlude the other decal layers.
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, SRC_ALPHA );
RenderState( DstBlend, INV_SRC_ALPHA );

// Clamp across the strip so the opposite edge cannot bleed into a marking.
SamplerState g_sRoad < Filter( ANISO ); AddressU( CLAMP ); AddressV( WRAP ); >;
SamplerState g_sDetail < Filter( ANISO ); AddressU( WRAP ); AddressV( WRAP ); >;
Texture2D g_tColor < SrgbRead( true ); Default( 1.0 ); >;
Texture2D g_tRoadOpacity < SrgbRead( false ); Default( 1.0 ); >;
Texture2D g_tRoadNormal < SrgbRead( false ); >;
Texture2D g_tRoadRoughness < SrgbRead( false ); Default( 1.0 ); >;
Texture2D g_tAmbientOcclusion < SrgbRead( false ); Default( 1.0 ); >;
Texture2D g_tBeamDetail < SrgbRead( false ); Default( 0.5 ); >;
Texture2D g_tBeamDetailNormal < SrgbRead( false ); >;
float4 g_vBeamDetail < Default4( 1, 1, 0, 0 ); >;
float3 g_vColorTint < Default3( 1, 1, 1 ); >;
float g_flRoadClip < Default( 0 ); >;
float g_flRoadEdge < Default( 0 ); >;
float4 g_vRoadFactors < Default4( 1, 0, 0.8, 0 ); >;

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float2 uv = input.vTextureCoords.xy;
	float4 base = g_tColor.Sample( g_sRoad, uv );
	float mask = g_tRoadOpacity.Sample( g_sRoad, uv ).r;
	Material m = Material::Init();
	m.Albedo = base.rgb * g_vColorTint;
	m.Opacity = saturate( lerp( base.a, mask, g_vRoadFactors.y ) * g_vRoadFactors.x );
	if ( g_flRoadClip > 0 )
	{
		float edge = clamp( fwidth( m.Opacity ), 1.0 / 255, 0.08 );
		m.Opacity *= smoothstep( g_flRoadClip - edge, min( 1.0, g_flRoadClip + edge ), m.Opacity );
	}
	// Mip filtering can fill the transparent rim of a shoulder mask.
	if ( g_flRoadEdge > 0 )
		m.Opacity *= smoothstep( 0, clamp( fwidth( uv.x ), 0.005, 0.04 ), min( uv.x, 1 - uv.x ) );
	m.Roughness = clamp( g_tRoadRoughness.Sample( g_sRoad, uv ).r * g_vRoadFactors.z, 0.05, 1 );
	m.AmbientOcclusion = g_tAmbientOcclusion.Sample( g_sRoad, uv ).r;
	float2 xy = (g_tRoadNormal.Sample( g_sRoad, uv ).rg * 2 - 1) * g_vRoadFactors.w;
	float2 detailUv = uv * g_vBeamDetail.xy;
	if ( g_vBeamDetail.z > 0 )
	{
		float detail = g_tBeamDetail.Sample( g_sDetail, detailUv ).r;
		m.Albedo *= max( 0.0, 1.0 + (2 * detail - 1) * g_vBeamDetail.z );
	}
	if ( g_vBeamDetail.w > 0 )
		xy += (g_tBeamDetailNormal.Sample( g_sDetail, detailUv ).rg * 2 - 1) * g_vBeamDetail.w;
	m.GeometricNormal = normalize( input.vNormalWs );
	m.WorldTangentU = input.vTangentUWs;
	m.WorldTangentV = input.vTangentVWs;
	m.Normal = normalize( normalize( m.WorldTangentU ) * xy.x + normalize( m.WorldTangentV ) * xy.y +
		m.GeometricNormal * sqrt( saturate( 1 - dot( xy, xy ) ) ) );
	m.TextureCoords = uv;
	// Endpoint ratios are interpolated before clamping, even on very short strips.
	float3 world = input.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz;
	float meters = length( world - g_vCameraPositionWs.xyz ) * 0.0254;
	float distanceFade = 1 - saturate( (meters - input.fade.z) / max( input.fade.w, 0.01 ) );
	m.Opacity *= saturate( min( input.fade.x, input.fade.y ) ) * distanceFade;
	clip( m.Opacity - 0.004 );
	float4 shaded = ShadingModelStandard::Shade( input, m );
	return float4( shaded.rgb, m.Opacity );
}
#endif
