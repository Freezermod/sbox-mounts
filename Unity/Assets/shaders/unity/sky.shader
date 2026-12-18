// HEADER: Description = "Unity cubemap sky";

#include "sbox/pass.slangh"
Mode( Forward );

#include "sbox/system.slangh"
#include "sbox/shading.slangh"
#include "sbox/math.slangh"
#include "sbox/sky.slangh"

struct VertexInput
{
	float4 vPositionOs : POSITION < Semantic( PosXyz ); >;
};

struct PixelInput
{
	float3 vDirection : TEXCOORD0;
	float4 vPositionPs : SV_Position;
};

[shader( "vertex" )] PixelInput MainVs( const VertexInput i )
{
	PixelInput o;
	o.vDirection = ComputeSkyLookupInterpolant( i.vPositionOs.xyz, false );
	o.vPositionPs = Position3WsToPs( g_vCameraPositionWs + i.vPositionOs.xyz * (g_flNearPlane + g_flFarPlane) );
	return o;
}

BoolAttribute( sky, true );
CreateInputTextureCube( SkyTexture, Srgb, 8, "", "", "Texture", Default3( 1, 1, 1 ) );
CreateTextureCube( g_tSkyTexture ) < Channel( RGB, Box( SkyTexture ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
float3 g_vTint < Attribute( "SkyTint" ); Default3( 1, 1, 1 ); >;
float3 g_vExposure < Default3( 1, 1, 1 ); >;

RenderState( CullMode, NONE );
RenderState( DepthWriteEnable, false );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	// Unity's cubemaps have X to the right, Y up and Z forward.
	float3 direction = normalize( i.vDirection );
	direction = float3( -direction.y, direction.z, direction.x );
	return float4( TexCubeLevel( g_tSkyTexture, direction, 0 ).rgb * g_vExposure * g_vTint, 1 );
}
