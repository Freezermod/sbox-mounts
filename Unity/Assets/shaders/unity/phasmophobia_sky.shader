// HEADER: Description = "Unity mount weather sky";
#include "sbox/pass.slangh"
Mode( Forward );

#include "sbox/system.slangh"
#include "sbox/shading.slangh"
#include "sbox/math.slangh"
#include "sbox/sky.slangh"
#include "sbox/classes/fog.slangh"

BoolAttribute( sky, true );
RenderState( CullMode, NONE );
RenderState( DepthWriteEnable, false );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );

struct SkyVertex
{
	float4 position : POSITION < Semantic( PosXyz ); >;
};

struct SkyPixel
{
	float4 position : SV_Position;
	float3 direction : TEXCOORD0;
	float3 world : TEXCOORD1;
};

[shader( "vertex" )] SkyPixel MainVs( SkyVertex input )
{
	SkyPixel output;
	output.direction = ComputeSkyLookupInterpolant( input.position.xyz, false );
	output.world = g_vCameraPositionWs.xyz + input.position.xyz * (g_flNearPlane + g_flFarPlane);
	output.position = Position3WsToPs( output.world );
	return output;
}

CreateInputTextureCube( Stars, Srgb, 8, "", "", "Sky", Default3( 0, 0, 0 ) );
CreateTextureCube( g_tSkyTexture ) < Channel( RGBA, GGXCubeMapBlur( Stars ), Srgb ); OutputFormat( DXT5 ); SrgbRead( true ); >;
CreateInputTexture2D( Sun, Srgb, 8, "None", "_sun", "Sky", Default4( 0, 0, 0, 0 ) );
Texture2D g_tSun < Channel( RGBA, Box( Sun ), Srgb ); OutputFormat( DXT1 ); SrgbRead( true ); >;
CreateInputTexture2D( Moon, Srgb, 8, "None", "_moon", "Sky", Default4( 0, 0, 0, 0 ) );
CreateInputTexture2D( Clouds, Linear, 8, "None", "_clouds", "Sky", Default4( 0, 0, 0, 0 ) );
Texture2D g_tMoon < Channel( RGBA, Box( Moon ), Srgb ); OutputFormat( DXT5 ); SrgbRead( true ); >;
Texture2D g_tClouds < Channel( RGBA, Box( Clouds ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
SamplerState g_sCloud < Filter( MIN_MAG_MIP_LINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState g_sDisc < Filter( MIN_MAG_MIP_LINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;
float4 g_vMoonDirection < Default4( 0.6, 0, 0.8, 0 ); >;
float4 g_vSkyAmbient < Default4( 0.007, 0.008, 0.02, 1 ); >;

// The default vector preserves the original scene sky when no profile is selected.
float4 g_vWeather < Default4( 0, 0, 0, 0 ); >; // enabled, sun, moon, stars
float4 g_vWeatherLight < Default4( 0, 0, 0, 0 ); >; // RGB, milky way
float4 g_vWeatherHorizon < Default4( 0, 0, 0, 0 ); >;
float4 g_vCloudMotion < Default4( 0, 0, 0, 0 ); >; // wind XY, density, altitude
float4 g_vCloudShade < Default4( 0, 0, 0, 0 ); >;
float4 g_vCloudLight < Default4( 0, 0, 0, 0 ); >;

[shader( "pixel" )] float4 MainPs( SkyPixel input ) : SV_Target0
{
	float3 ray = normalize( input.direction );
	float3 moon = normalize( g_vMoonDirection.xyz );
	float elevation = saturate( ray.z );
	float skyFade = smoothstep( -0.025, 0.22, ray.z );
	float facing = saturate( dot( ray, moon ) );
	bool weather = g_vWeather.x > 0.5;
	float3 light = weather ? g_vWeatherLight.rgb : float3( 0.66, 0.79, 1.0 );
	float3 ambient = g_vSkyAmbient.rgb;
	float3 color = lerp( ambient * float3( 2.8, 3.1, 2.3 ), ambient * 0.46, sqrt( elevation ) );
	if ( weather )
		color = lerp( g_vWeatherHorizon.rgb, ambient, sqrt( elevation ) );
	color *= saturate( 1.0 + 0.9 * ray.z );
	// Cloud extinction applies to the background and celestial bodies,
	// not to light scattered by the clouds themselves.
	float transmittance = weather ? exp( -max( 0, g_vCloudMotion.z ) ) : 1;

	// Undo Unity's Y-up to Source's Z-up conversion for the starfield.
	float4 stars = TexCube( g_tSkyTexture, float3( -ray.y, ray.z, ray.x ) );
	float2 gain = weather ? float2( g_vWeather.w, g_vWeatherLight.w ) : float2( 1.05, 1.05 );
	color += (stars.rgb * gain.x + stars.a * light * gain.y) * skyFade;
	float halo = 0.085 * pow( facing, 18.0 ) + 0.24 * pow( facing, 310.0 );
	if ( weather ) halo *= max( g_vWeather.y, g_vWeather.z );
	color += light * halo;

	// Project onto the plane tangent to the moon. Its texture includes a transparent border.
	float3 right = normalize( cross( abs( moon.z ) < 0.999 ? float3( 0, 0, 1 ) : float3( 0, 1, 0 ), moon ) );
	float3 up = cross( moon, right );
	float2 discUv = 0.5 + float2( dot( ray, right ), dot( ray, up ) ) * 9.0;
	float4 disc = g_tMoon.Sample( g_sDisc, discUv );
	float moonGain = weather ? g_vWeather.z : 1.0;
	color = lerp( color, light * (0.15 + disc.rgb * 4.0) * moonGain, disc.a * step( 0.99, facing ) * step( 0.0001, moonGain ) );
	float3 sun = g_tSun.Sample( g_sDisc, discUv ).rgb;
	color += sun * light * g_vWeather.y * 4.0 * step( 0.99, facing );

	// The game packs two noise fields into R/G. Drift them at different speeds
	// on a shallow dome to keep the cloud scale finite near the horizon.
	float height = weather ? 0.12 + g_vCloudMotion.w * 0.05 : 0.32;
	float2 uv = ray.xy / (height + elevation) * height;
	float2 wind = (weather ? g_vCloudMotion.xy : float2( 0.0011, -0.00042 )) * g_flTime;
	float broad = g_tClouds.Sample( g_sCloud, uv + wind ).r;
	float detail = g_tClouds.Sample( g_sCloud, uv * 1.72 + wind * 1.4 ).g;
	float cover = smoothstep( 0.43, 0.69, broad * 0.74 + detail * 0.26 );
	float3 cloud = ambient * (0.38 + 1.8 * detail) + light * halo * (0.36 + detail);
	if ( weather )
	{
		float noise = broad * 0.74 + detail * 0.26;
		cover = smoothstep( 0.0, 0.26, noise + g_vCloudMotion.z - 1.13 );
		cloud = lerp( g_vCloudShade.rgb, g_vCloudLight.rgb, detail );
		// Forward scattering also lights the cloud layer facing the source.
		// Preserve the disc under broken cloud and fade the halo through dense banks.
		cloud += light * halo * (1 - cover * 0.75);
		cover *= 1 - disc.a * step( 0.99, facing ) * saturate( moonGain );
		// A grazing ray travels farther through the lower atmosphere. Attenuate
		// the background and cloud layer together before applying fog.
		float horizon = smoothstep( 0, 0.32, elevation );
		color *= lerp( 1 - saturate( g_vCloudMotion.z ), 1, horizon );
		cloud *= lerp( 1 - saturate( g_vCloudMotion.z ), 1, horizon );
	}
	color = lerp( color * transmittance, cloud, skyFade * cover * 0.94 );
	return float4( Fog::ApplySky( input.world, input.position.xy, color, color ), 1 );
}
