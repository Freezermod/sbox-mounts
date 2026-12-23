// HEADER: Description = "Unity volumetric spotlight";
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

#define BLEND_MODE_ALREADY_SET
#define DEPTH_STATE_ALREADY_SET
#include "sbox/pixel.slangh"
RenderState( DepthEnable, false );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, ONE );
RenderState( DstBlend, ONE );

float4 g_vBeamOrigin < Attribute( "BeamOrigin" ); >; // xyz, length
float4 g_vBeamAxis < Attribute( "BeamAxis" ); >; // xyz, end radius
float4 g_vBeamColor < Default4( 1, 1, 1, 0 ); >;

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	float3 eye = g_vCameraPositionWs;
	float3 ray = i.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz - eye;
	// Only the exit face of the bounding volume contributes. The opaque
	// depth buffer clips the integration interval at walls and terrain.
	clip( dot( ray, i.vNormalWs ) );
	float distance = length( ray );
	ray /= max( distance, 0.001 );
	float3 origin = g_vBeamOrigin.xyz;
	float range = g_vBeamOrigin.w;
	float radius = g_vBeamAxis.w;
	float3 axis = g_vBeamAxis.xyz;
	float end = min( distance, length( Depth::GetWorldPosition( i.vPositionSs.xy ) - eye ) );
	float start = max( 0, distance - length( float2( range, 2 * radius ) ) );
	clip( end - start );
	float stepSize = (end - start) / 32;
	float energy = 0;
	for ( int k = 0; k < 32; ++k )
	{
		float3 point = eye - origin + ray * (start + (k + 0.5) * stepSize);
		float along = dot( point, axis );
		float t = along / range;
		float width = max( 0.001, t * radius );
		float radial = length( point - axis * along ) / width;
		float density = (1 - smoothstep( 0.35, 1, radial )) * saturate( 1 - t );
		energy += t > 0 ? density * density : 0;
	}
	return float4( g_vBeamColor.rgb * (energy * stepSize * g_vBeamColor.a), 0 );
}
#endif
