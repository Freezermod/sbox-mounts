// HEADER: Description = "Source 1 unlit two-texture screen overlay (a blit); unlittwotexture.shader draws it in the world";

#include "sbox/pass.slangh"

Mode( Forward );
#include "sbox/common_features.slangh"
Feature( F_TRANSLUCENT, 0..1, "Blending" );
Feature( F_SOURCE_ALPHA_BLEND, 0..1, "Source 1" );
FeatureRule( Requires1( F_ADDITIVE_BLEND, F_TRANSLUCENT ), "Additive requires blending" );
FeatureRule( Requires1( F_SOURCE_ALPHA_BLEND, F_TRANSLUCENT ), "Alpha blending requires translucency" );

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

#if ( PROGRAM == VFX_PROGRAM_VS )
#include "sbox/vertex.slangh"

[shader( "vertex" )] PixelInput MainVs( VertexInput v )
{
	PixelInput i = (PixelInput)0;
	i.vPositionPs = float4( v.vPositionOs.xy, 0, 1 );
	i.vTextureCoords.xy = v.vTexCoord;
	return i;
}
#endif

#if ( PROGRAM == VFX_PROGRAM_PS )
StaticCombo( S_TRANSLUCENT, F_TRANSLUCENT, Sys( ALL ) );
StaticCombo( S_ADDITIVE_BLEND, F_ADDITIVE_BLEND, Sys( ALL ) );
StaticCombo( S_SOURCE_ALPHA_BLEND, F_SOURCE_ALPHA_BLEND, Sys( ALL ) );
DynamicComboRule( Requires1( S_ADDITIVE_BLEND, S_TRANSLUCENT ) );
DynamicComboRule( Requires1( S_SOURCE_ALPHA_BLEND, S_TRANSLUCENT ) );
#define BLEND_MODE_ALREADY_SET
#define DEPTH_STATE_ALREADY_SET
#include "sbox/pixel.slangh"

RenderState( DepthEnable, false );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, S_TRANSLUCENT );
#if S_SOURCE_ALPHA_BLEND
	RenderState( SrcBlend, SRC_ALPHA );
#else
	RenderState( SrcBlend, ONE );
#endif
#if S_ADDITIVE_BLEND
	RenderState( DstBlend, ONE );
#elif S_SOURCE_ALPHA_BLEND
	RenderState( DstBlend, INV_SRC_ALPHA );
#else
	RenderState( DstBlend, ZERO );
#endif
RenderState( SrcBlendAlpha, ONE );
RenderState( DstBlendAlpha, INV_SRC_ALPHA );
RenderState( ColorWriteEnable0, RGB );

SamplerState g_sColor < Attribute( "g_tColorSampler" ); Filter( ANISO ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState g_sTexture2 < Attribute( "g_tTexture2Sampler" ); Filter( ANISO ); AddressU( WRAP ); AddressV( WRAP ); >;
CreateInputTexture2D( SourceColor, Srgb, 8, "None", "_color", "Source 1", Default4( 1, 1, 1, 1 ) );
CreateInputTexture2D( SourceTexture2, Srgb, 8, "None", "_color", "Source 1", Default4( 1, 1, 1, 1 ) );
Texture2D g_tColor < Channel( RGBA, Box( SourceColor ), Srgb ); OutputFormat( DXT5 ); SrgbRead( true ); >;
Texture2D g_tTexture2 < Channel( RGBA, Box( SourceTexture2 ), Srgb ); OutputFormat( DXT5 ); SrgbRead( true ); >;
TextureAttribute( RepresentativeTexture, g_tColor );

float3 g_vSourceColorTint < Default3( 1, 1, 1 ); >;
float g_flSourceAlpha < Default( 1 ); >;
float3 g_vSourceBaseTransformU < Default3( 1, 0, 0 ); >;
float3 g_vSourceBaseTransformV < Default3( 0, 1, 0 ); >;
float3 g_vSourceTexture2TransformU < Default3( 1, 0, 0 ); >;
float3 g_vSourceTexture2TransformV < Default3( 0, 1, 0 ); >;
float3 g_vSourceBaseScroll < Default3( 0, 0, 1 ); >;
float3 g_vSourceTexture2Scroll < Default3( 0, 0, 1 ); >;

// uv.hlsl's transform and scroll, without proxies
float2 Transform( float2 uv, float3 rowU, float3 rowV, float3 scroll )
{
	float2 offset = scroll.xy * g_flTime;
	offset += offset < 0 ? 1 - trunc( offset ) : 0;
	return float2( dot( float3( uv, 1 ), rowU ), dot( float3( uv, 1 ), rowV ) ) + frac( offset ) * scroll.z;
}

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	float2 uv = i.vTextureCoords.xy;
	float4 color = g_tColor.Sample( g_sColor, Transform( uv, g_vSourceBaseTransformU, g_vSourceBaseTransformV, g_vSourceBaseScroll ) )
		* g_tTexture2.Sample( g_sTexture2, Transform( uv, g_vSourceTexture2TransformU, g_vSourceTexture2TransformV, g_vSourceTexture2Scroll ) )
		* float4( g_vSourceColorTint, saturate( g_flSourceAlpha ) );
	#if !S_SOURCE_ALPHA_BLEND
		color.a = 1;
	#endif
	return color;
}
#endif
