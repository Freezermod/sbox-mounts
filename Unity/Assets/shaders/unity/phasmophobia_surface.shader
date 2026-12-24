// HEADER: Description = "Unity game mount surface";

#include "sbox/pass.slangh"
Mode( Forward );
Mode( Depth, S_MODE_DEPTH );
Feature( F_ALPHA_TEST, 0..1, "Transparency" );
Feature( F_TRANSLUCENT, 0..1, "Transparency" );
Feature( F_DOUBLE_SIDED, 0..1, "Transparency" );
Feature( F_UNITY_LIGHTMAP, 0..1, "Lighting" );
Feature( F_UNITY_LIT, 0..2, "Lighting" );
Feature( F_UNITY_WIND, 0..1, "Vegetation" );
#define CUSTOM_MATERIAL_INPUTS
StaticCombo( S_RENDER_BACKFACES, F_DOUBLE_SIDED, Sys( ALL ) );
#include "sbox/shared.slangh"

#if PROGRAM == VFX_PROGRAM_VS
StaticCombo( S_UNITY_WIND, F_UNITY_WIND, Sys( ALL ) );
#endif

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
#if S_UNITY_WIND
	float4 vBend : COLOR0 < Semantic( Color ); >;
#endif
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
	float2 vUnityLightmapUv : TEXCOORD16;
	float vShadowClip : TEXCOORD17;
};

#if PROGRAM == VFX_PROGRAM_VS
#include "sbox/vertex.slangh"

#if S_UNITY_WIND
float4 g_vUnityWind < Attribute( "UnityWind" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vUnityVegetation < Default4( 0, 0, 0, 0 ); >;
#endif

float g_flDirectionalBlocker < Attribute( "UnityDirectionalBlocker" ); Default( 0 ); >;
float4 g_vShadowSource0 < Attribute( "UnityShadowSource0" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vShadowSource1 < Attribute( "UnityShadowSource1" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vShadowSource2 < Attribute( "UnityShadowSource2" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vShadowSource3 < Attribute( "UnityShadowSource3" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vShadowSource4 < Attribute( "UnityShadowSource4" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vShadowSource5 < Attribute( "UnityShadowSource5" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vShadowSource6 < Attribute( "UnityShadowSource6" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vShadowSource7 < Attribute( "UnityShadowSource7" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vShadowSource8 < Attribute( "UnityShadowSource8" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vShadowSource9 < Attribute( "UnityShadowSource9" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vShadowSource10 < Attribute( "UnityShadowSource10" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vShadowSource11 < Attribute( "UnityShadowSource11" ); Default4( 0, 0, 0, 0 ); >;

float ShadowNear( float4 source )
{
	// Only the light that owns this projection maps its origin to (0,0,w=0).
	// Other lamps, the sun and the player camera keep their original casters.
	float4 origin = Position3WsToPs( source.xyz );
	return dot( origin.xyw, origin.xyw ) < 0.001 ? source.w : 0;
}

[shader( "vertex" )] PixelInput MainVs( VertexInput v )
{
	PixelInput i = ProcessVertex( v );
	i.vUnityLightmapUv = v.vTexCoord2.xy;
#if S_UNITY_WIND
	// Sample the same gust field in forward, depth and shadow passes.
	float2 direction = g_vUnityWind.xy;
	float2 metres = i.vPositionWs.xy * g_vUnityWind.w;
	float t = g_flTime * (0.6 + g_vUnityWind.z);
	float phase = dot( metres, direction ) - t;
	float gust = 0.52 + 0.32 * sin( phase * 1.7 ) + 0.16 * sin( phase * 3.1 + metres.y );
	float flutter = sin( dot( metres, float2( 8, 11 ) ) - t * 7 ) * g_vUnityVegetation.y;
	float bend = v.vBend.r * g_vUnityVegetation.x * g_vUnityWind.z;
	i.vPositionWs.xy += bend * (direction * gust + float2( -direction.y, direction.x ) * flutter);
	i.vPositionPs = Position3WsToPs( i.vPositionWs );
#endif
	i.vShadowClip = 1;
#if S_MODE_DEPTH
	if ( g_vShadowSource0.w > 0 )
	{
		float nearPlane = max( ShadowNear( g_vShadowSource0 ), ShadowNear( g_vShadowSource1 ) );
		if ( g_vShadowSource2.w > 0 )
			nearPlane = max( nearPlane, max( ShadowNear( g_vShadowSource2 ), ShadowNear( g_vShadowSource3 ) ) );
		if ( g_vShadowSource4.w > 0 )
			nearPlane = max( nearPlane, max( max( ShadowNear( g_vShadowSource4 ), ShadowNear( g_vShadowSource5 ) ),
				max( ShadowNear( g_vShadowSource6 ), ShadowNear( g_vShadowSource7 ) ) ) );
		if ( g_vShadowSource8.w > 0 )
			nearPlane = max( nearPlane, max( max( ShadowNear( g_vShadowSource8 ), ShadowNear( g_vShadowSource9 ) ),
				max( ShadowNear( g_vShadowSource10 ), ShadowNear( g_vShadowSource11 ) ) ) );
		i.vShadowClip = i.vPositionPs.w - nearPlane;
	}
	// Directional shadow views are orthographic. Sky blockers must
	// never occlude perspective spot or point-light shadow faces.
	if ( g_flDirectionalBlocker > 0 && abs( i.vPositionPs.w - 1 ) > 0.0001 )
		i.vShadowClip = -1;
#endif
	return FinalizeVertex( i );
}
#endif

#if PROGRAM == VFX_PROGRAM_PS
StaticCombo( S_ALPHA_TEST, F_ALPHA_TEST, Sys( ALL ) );
StaticCombo( S_TRANSLUCENT, F_TRANSLUCENT, Sys( ALL ) );
StaticCombo( S_UNITY_LIGHTMAP, F_UNITY_LIGHTMAP, Sys( ALL ) );
StaticCombo( S_UNITY_LIT, F_UNITY_LIT, Sys( ALL ) );
#if S_UNITY_LIT
#include "phasmophobia_lighting.slangh"
#endif
#include "phasmophobia_shadows.slangh"
#include "phasmophobia_lightmap.slangh"

BoolAttribute( renderbackfaces, F_DOUBLE_SIDED != 0 );
#if S_TRANSLUCENT
	RenderState( BlendEnable, true );
	RenderState( SrcBlend, SRC_ALPHA );
	RenderState( DstBlend, INV_SRC_ALPHA );
	RenderState( DepthWriteEnable, false );
#endif

SamplerState g_sGrass < Filter( MIN_MAG_MIP_LINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;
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
Texture2D g_tUnityLightmap < Channel( RGBA, Box( Lightmap ), Linear ); OutputFormat( RGBA8888 ); SrgbRead( true ); >;
Texture2D g_tUnityEmission < Channel( RGBA, Box( EmissionMap ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
CreateInputTexture2D( TintMask, Linear, 8, "None", "_tintmask", "Material", Default4( 0, 0, 0, 0 ) );
Texture2D g_tUnityTintMask < Channel( RGBA, Box( TintMask ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
CreateInputTexture2D( PanelOn, Linear, 8, "None", "_panelon", "Material", Default4( 0, 0, 0, 0 ) );
Texture2D g_tUnityPanelOn < Channel( RGBA, Box( PanelOn ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
CreateInputTexture2D( PanelOff, Linear, 8, "None", "_paneloff", "Material", Default4( 0, 0, 0, 0 ) );
Texture2D g_tUnityPanelOff < Channel( RGBA, Box( PanelOff ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
float4 g_vUnitySplits < Default4( 0, 0, 0, 0 ); >;
float4 g_vUnityWaterPan < Default4( 0, 0, 0, 0 ); >;
float g_flUnityFlow < Attribute( "UnityFlow" ); Default( 1 ); >;
Texture2D g_tUnityFlameNoise < SrgbRead( false ); >;
float4 g_vUnityImpact < Attribute( "UnityImpact" ); Default4( 0, 0, 0, 0 ); >;
float4 g_vUnityFlame < Default4( 0, 0, 0, 0 ); >;
float4 g_vUnityFlameMotion < Default4( 0, 0, 0, 0 ); >;
float g_flUnityFlameWorldScale < Default( 0 ); >;
float4 g_vUnityMaskUv < Default4( 1, 1, 0, 0 ); >;
float4 g_vUnityDye < Default4( 0, 0, 0, 0 ); >;
float g_flUnityPanel < Default( 0 ); >;
float g_flUnityPower < Attribute( "UnityPower" ); Default( 1 ); >;
float g_flUnityWorldProject < Default( 0 ); >;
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
float g_flUnityKeepNormals < Default( 0 ); >;
float g_flUnityAoMultiplier < Default( -1 ); >;
static float unityGraphOcclusion = 1;
float g_flUnityReflections < Default( 1 ); >;
float g_flUnitySSR < Default( 0 ); >;
float g_flUnityWorldTile < Default( 0 ); >;
float g_flGrassTransmission < Default( 0 ); >;
float g_flUnityPbrMode < Default( 0 ); >;
float g_flNormalMode < Default( 0 ); >;
float g_flNormalStrength < Default( 1 ); >;
float g_flUnityRoughness < Default( 0.8 ); >;
float g_flUnityMetalness < Default( 0 ); >;
float g_flUnitySpecularScale < Default( 1 ); >;
float g_flUnityMetallicScale < Default( 1 ); >;
Texture2D g_tUnityOcclusion < SrgbRead( false ); >;
float g_flUnityOcclusion < Default( 0 ); >;
float g_flUnityAoGreen < Default( 0 ); >;
float g_flUnityBaseGloss < Default( 0 ); >;
float4 g_vUnitySpecular < Default4( 1, 1, 1, 1 ); >;
float g_flUnityHighlights < Default( 1 ); >;
float g_flAlphaCutoff < Default( 0.5 ); >;

#if S_UNITY_LIT
Texture2D g_tUnityHeight < SrgbRead( false ); >;
float g_flUnityHeight < Default( 0 ); >;

// Convert a physical relief depth into UV displacement using the local
// surface derivatives. This also covers projected and mirrored UV sets.
float2 ReliefUv( float2 uv, float3 position )
{
	float3 x = ddx( position ), y = ddy( position );
	float3 area = cross( x, y );
	float size = length( area );
	float2 dx = ddx( uv ), dy = ddy( uv );
	if ( size < 1e-8 || g_flUnityHeight <= 0.25 * sqrt( size ) ) return uv;
	float3 normal = area / size;
	float3 view = normalize( g_vCameraPositionWs - position );
	float cosine = abs( dot( view, normal ) );
	float2 slope = (dot( view, cross( y, normal ) ) * dx + dot( view, cross( normal, x ) ) * dy) / size;
	float2 offset = slope * g_flUnityHeight / max( 0.2, cosine );
	// Fade subpixel relief and cap the cost of grazing views.
	offset *= smoothstep( 0.25, 1.5, g_flUnityHeight / sqrt( size ) );
	float previous = 0;
	for ( int k = 0; k <= 12; ++k )
	{
		float t = k / 12.0;
		float height = g_tUnityHeight.SampleGrad( g_sWrap, uv - offset * t, dx, dy ).r;
		float delta = 1 - t - height;
		if ( delta <= 0 )
		{
			float fraction = -delta / max( previous - delta, 1e-5 );
			return uv - offset * ((k - fraction) / 12.0);
		}
		previous = delta;
	}
	return uv - offset;
}

Texture3D g_tUnityProbes < SrgbRead( false ); >;
float4 g_vUnityProbeGrid < Default4( 0, 0, 0, 0 ); >;
float g_flUnityProbeScale < Default( 0 ); >;

float g_flUnityProbeLayers < Default( 3 ); >;
float4 g_vUnityProbeOptions < Default4( 1, 1, 0, 0 ); >;

// Unity APV performance leak reduction. Shift the hardware interpolation
// point towards the centroid of valid corners of the current voxel.
float3 ProbeSamplePoint( float3 cell, uint mask )
{
	if ( mask == 255 ) return cell;
	float3 f = frac( cell );
	float4 xy = float4( 1 - f.x, f.x, 1 - f.x, f.x ) * float4( 1 - f.y, 1 - f.y, f.y, f.y );
	float4 lower = xy * (1 - f.z) * float4( (uint4( mask, mask >> 1, mask >> 2, mask >> 3 ) & 1) );
	float4 upper = xy * f.z * float4( (uint4( mask >> 4, mask >> 5, mask >> 6, mask >> 7 ) & 1) );
	float4 both = lower + upper;
	float total = both.x + both.y + both.z + both.w;
	float3 moment = float3( both.y + both.w, both.z + both.w, upper.x + upper.y + upper.z + upper.w );
	return floor( cell ) + moment / max( total, 0.0001 );
}

float3 ProbeIrradiance( float3 position, float3 normal, float3 geometric )
{
	if ( g_flUnityProbeScale <= 0 ) return 0;
	// Unity 6 normal and view bias keep the lookup on the visible side of the wall.
	if ( g_vUnityProbeOptions.y > 0 )
		position += normal * g_vUnityProbeOptions.z + unityView * g_vUnityProbeOptions.w;
	float3 cell = float3( -position.y, position.z, position.x ) * g_vUnityProbeGrid.w - g_vUnityProbeGrid.xyz;
	if ( any( cell < 0 ) || any( cell >= 4 ) ) return 0;
	int3 tile = 0;
	// First look up the cell, then descend up to five 3x3x3 subdivisions.
	[loop] for ( int level = 0; level < 6; ++level )
	{
		uint link = f32tof16( g_tUnityProbes.Load( int4( tile + int3( cell ), 0 ) ).a );
		if ( link <= 1024 ) break;
		uint id = link - 1024;
		tile = 4 * int3( id % 32, (id / 32) % 32, id / 1024 );
		cell = frac( cell ) * 3;
	}
	if ( all( tile == 0 ) ) return 0;
	uint width, height, depth;
	g_tUnityProbes.GetDimensions( width, height, depth );
	// Four equal slabs hold L0 and tree links, L1G/Ry, L1B/Rz, and Rx/masks.
	if ( g_vUnityProbeOptions.y > 0 )
	{
		int3 baseProbe = tile + int3( cell ) + int3( 0, 0, depth * 3 / 4 );
		uint2 masks = uint2( g_tUnityProbes.Load( int4( baseProbe, 0 ) ).yz );
		uint layers = uint( g_flUnityProbeLayers );
		uint mask = ((layers & 1) ? masks.x : 0) | ((layers & 2) ? masks.y : 0);
		if ( mask == 0 ) return 0;
		cell = ProbeSamplePoint( cell, mask );
	}
	// Unlayered ceilings can span an indoor and an outdoor probe row.
	// Sample the row below the surface instead of blending through the roof.
	if ( g_vUnityProbeOptions.y < 0 )
		cell.y = lerp( cell.y, floor( cell.y ), smoothstep( 0.06, 0.45, -geometric.z ) );
	float3 uvw = (float3( tile ) + cell + 0.5) / float3( width, height, depth );
	float3 irradiance = g_tUnityProbes.SampleLevel( g_sClamp, uvw, 0 ).rgb;
	if ( g_vUnityProbeOptions.x > 0 )
	{
		float4 green = g_tUnityProbes.SampleLevel( g_sClamp, uvw + float3( 0, 0, 0.25 ), 0 );
		float4 blue = g_tUnityProbes.SampleLevel( g_sClamp, uvw + float3( 0, 0, 0.5 ), 0 );
		float rx = g_tUnityProbes.SampleLevel( g_sClamp, uvw + float3( 0, 0, 0.75 ), 0 ).r;
		float3 red = float3( rx, green.w, blue.w );
		float3 n = float3( -normal.y, normal.z, normal.x );
		float3 response = float3( dot( red - 0.5, n ), dot( green.rgb - 0.5, n ), dot( blue.rgb - 0.5, n ) );
		irradiance *= max( 0, 1 + 4 * response );
	}
	return irradiance * g_flUnityProbeScale;
}

// Unity 6000.0 ImageBasedLighting and URP GlobalIllumination. Unity's
// prefiltered cubes use a six-step perceptual mip curve, independent of
// texture resolution. Their blend distance lies inside the influence box.
float3 UnityReflections( CombinerInput input, float roughness, float reflectivity )
{
	float3 reflected = reflect( -unityView, unityNormal );
	float mip = 6 * roughness * (1.7 - 0.7 * roughness);
	float remaining = 1;
	float3 radiance = 0;
	ClusterRange probes = Cluster::Query( ClusterItemType_EnvMap, Cluster::Index( input.vPositionSs ) );
	ClusterForEach( probes )
	{
		const uint index = probes.Item;
		float3 position = mul( float4( input.vPositionWs, 1 ), EnvMapWorldToLocal( index ) ).xyz;
		float3 lower = EnvMapBoxMins( index );
		float3 upper = EnvMapBoxMaxs( index );
		float3 edge = min( position - lower, upper - position );
		float distanceInside = min( edge.x, min( edge.y, edge.z ) );
		if ( distanceInside < 0 ) continue;
		float blend = EnvMapFeathering( index );
		float weight = min( remaining, blend > 0 ? saturate( distanceInside / blend ) : 1 );
		float3 direction = mul( float4( reflected, 0 ), EnvMapWorldToLocal( index ) ).xyz;
		// Sphere marks Unity probes with box projection switched off.
		if ( EnvMapProjection( index ) != (uint)EnvMapFlags::ProjectionSphere )
			direction = CubeMapBoxProjection( direction, position, lower, upper );
		radiance += weight * EnvMapColor( index ) * ClusterEnvMapTexture( index ).SampleLevel( g_sTrilinearWrap, direction, mip ).rgb;
		remaining -= weight;
		if ( remaining <= 0 ) break;
	}
	float grazing = saturate( 1 - roughness + reflectivity );
	float fresnel = 1 - saturate( dot( unityView, unityNormal ) );
	fresnel *= fresnel;
	return radiance * lerp( input.vSpecularColor, grazing.xxx, fresnel * fresnel ) / (1 + unityAlphaSquared);
}

float4 ShadeUnityLit( PixelInput i, Material m, float3 specularMap )
{
	m.WorldPositionWithOffset = i.vPositionWithOffsetWs;
	m.WorldPosition = i.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz;
	m.ScreenPosition = i.vPositionSs;
	if ( !i.face && g_flUnityKeepNormals < 0.5 && S_UNITY_LIT != 2 ) m.GeometricNormal = -m.GeometricNormal;
	if ( DepthNormals::WantsDepthNormals() )
		return DepthNormals::Output( m.Normal, m.Roughness, m.Opacity );

	Decals::Apply( m.WorldPosition, m );
#ifdef FORWARD_NORMALS_KEEP
	ForwardNormalsKeep( m.Normal, m.Roughness );
#endif
	CombinerInput input = ShadingModelStandard::MaterialToCombinerInput( m );
	unityNormal = m.Normal;
	unityTransmission = g_flGrassTransmission;
	unityView = normalize( g_vCameraPositionWs - m.WorldPosition );
	// Unity smoothness is perceptual. Square its complement for the GGX width.
	unityAlpha = max( 0.0078125, m.Roughness * m.Roughness );
	unityAlphaSquared = unityAlpha * unityAlpha;
	float3 diffuse = m.Albedo * (0.96 * (1 - m.Metalness));
	float3 f0 = lerp( float3( 0.04, 0.04, 0.04 ), m.Albedo, m.Metalness );
	if ( g_flUnityPbrMode > 2.5 )
	{
		// The specular workflow stores reflectance at normal incidence in RGB.
		f0 = saturate( specularMap * g_flUnitySpecularScale );
		diffuse = m.Albedo * (1 - max( f0.r, max( f0.g, f0.b ) ));
	}
	input.vDiffuseColor = diffuse;
	input.vSpecularColor = f0;
	LightingTerms_t terms = InitLightingTerms();
	ComputeDirectLighting( terms, input );
	CalculateIndirectLighting( terms, input );
	if ( g_flUnityReflections < 0.5 ) terms.vIndirectSpecular = 0;
	else if ( s_bScreenReflectionsDropped )
	{
		float reflectivity = g_flUnityPbrMode > 2.5 ? max( f0.r, max( f0.g, f0.b ) ) : lerp( 0.04, 1.0, m.Metalness );
		terms.vIndirectSpecular = UnityReflections( input, saturate( m.Roughness ), reflectivity );
	}
	terms.vDiffuse = unityDiffuseLight;
	terms.vSpecular = unitySpecularLight * f0 * g_flUnityHighlights;
	terms.vIndirectDiffuse += ProbeIrradiance( m.WorldPosition, m.Normal, m.GeometricNormal );
	// The transparency graph multiplies the indirect contribution by
	// saturate(AO_Map.r * AO_Multiplier), including the default white map.
	float graphAo = saturate( unityGraphOcclusion * g_flUnityAoMultiplier );
	if ( g_flUnityAoMultiplier >= 0 )
	{
		terms.vIndirectDiffuse *= graphAo;
		terms.vIndirectSpecular *= graphAo;
	}
	terms.vIndirectDiffuse *= CalculateDiffuseAmbientOcclusion( input, terms );
	terms.vIndirectSpecular *= CalculateSpecularAmbientOcclusion( input, terms );
	float3 radiance = diffuse * (terms.vDiffuse + terms.vIndirectDiffuse) +
		terms.vSpecular + terms.vIndirectSpecular + m.Emission;
	float4 result = float4( radiance, m.Opacity );
	if ( g_bWireframeMode ) return g_vWireframeColor;
	if ( ToolsVis::WantsToolsVis() ) return ShadingModelStandard::DoToolsVis( result, m, terms );
	if ( g_bFogEnabled ) result.rgb = Fog::Apply( m.WorldPosition, m.ScreenPosition.xy, result.rgb );
	return result;
}
#endif

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
#if S_MODE_DEPTH
	clip( i.vShadowClip );
#endif
#if S_UNITY_LIT == 2
	// Dense grass cards need only the base cutout in depth passes.
	// Keep the same UVs, alpha test and lighting on both faces.
	float4 grass = g_tColor.Sample( g_sGrass, i.vTextureCoords.xy * g_vUnityUv.xy + g_vUnityUv.zw ) * g_vUnityTint;
	clip( grass.a - g_flAlphaCutoff );
	Material blade = Material::Init();
	blade.Albedo = grass.rgb;
	blade.GeometricNormal = blade.Normal = normalize( float3( i.vNormalWs.xy * 0.25, 1 ) );
	blade.Roughness = 1;
	blade.Opacity = 1;
#if S_MODE_DEPTH
	return DepthNormals::Output( blade.Normal, blade.Roughness, blade.Opacity );
#else
	// Matte foliage has no reflection layer. Retain clustered lights,
	// their shadow maps, imported diffuse probes, screen occlusion and fog.
	blade.WorldPositionWithOffset = i.vPositionWithOffsetWs;
	blade.WorldPosition = i.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz;
	blade.ScreenPosition = i.vPositionSs;
	unityNormal = blade.Normal;
	unityView = normalize( g_vCameraPositionWs - blade.WorldPosition );
	unityTransmission = g_flGrassTransmission;
	CombinerInput input = ShadingModelStandard::MaterialToCombinerInput( blade );
	LightingTerms_t terms = InitLightingTerms();
	ComputeDirectLighting( terms, input );
	float3 ambient = lerp( 1.0, AmbientLightColor.rgb, AmbientLightColor.a );
	ambient += ProbeIrradiance( blade.WorldPosition, blade.Normal, blade.Normal );
	float ao = ScreenSpaceAmbientOcclusion::Sample( i.vPositionSs - float4( g_vViewportOffset, 0, 0 ) );
	float3 color = blade.Albedo * 0.96 * (unityDiffuseLight + ambient * ao);
	if ( g_bFogEnabled ) color = Fog::Apply( blade.WorldPosition, blade.ScreenPosition.xy, color );
	return float4( color, 1 );
#endif
#else
	// Keep the box-projected probe contribution on Unity materials. This
	// affects only the current pixel, including the generic shading path.
	s_bScreenReflectionsDropped = g_flUnitySSR < 0.5;
	float2 baseUv = i.vTextureCoords.xy;
	if ( g_flUnityWorldTile > 0 )
	{
		float3 world = i.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz;
		baseUv = float2( -world.y, world.x ) / g_flUnityWorldTile;
	}
	if ( g_flUnityWorldProject != 0 )
	{
		// Project in Unity metres, selecting the plane facing the surface.
		float3 world = i.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz;
		float3 p = float3( -world.y, world.z, world.x ) * g_flUnityWorldProject;
		float3 n = abs( i.vNormalWs.yzx );
		baseUv = n.y >= max( n.x, n.z ) ? p.xz : (n.x > n.z ? p.zy : p.xy);
	}
	float2 uv = baseUv * g_vUnityUv.xy + g_vUnityUv.zw;
	// Use the original footprint across parallax intersections. Taking
	// derivatives after marching produces mip seams at relief edges.
	float2 uvDx = ddx( uv ), uvDy = ddy( uv );
#if S_UNITY_LIT && !S_MODE_DEPTH
	if ( g_flUnityHeight > 0 )
		uv = ReliefUv( uv, i.vPositionWithOffsetWs.xyz + g_vHighPrecisionLightingOffsetWs.xyz );
#endif
#if S_TRANSLUCENT
	// A basin is a thin, alpha-blended film. Use only local illumination
	// and leave the opaque scene (including the drain) in the colour buffer.
	if ( g_vUnityImpact.z > 0 )
	{
		Material film = Material::Init( i.vPositionWithOffsetWs.xyz, i.vPositionSs );
		film.GeometricNormal = normalize( i.vNormalWs );
		float2 delta = (film.WorldPosition.xy - g_vUnityImpact.xy) / g_vUnityImpact.z;
		float r = max( length( delta ), 0.001 );
		float phase = r * 145 - g_flTime * 21;
		float amplitude = exp( -9 * r ) * g_vUnityImpact.w;
		float wave = sin( phase ) * amplitude;
		film.Normal = normalize( float3( delta / r * wave * 0.28, 1 ) );
		film.Roughness = 0.24;
		CombinerInput input = ShadingModelStandard::MaterialToCombinerInput( film );
		LightingTerms_t lit = InitLightingTerms();
		ComputeDirectLighting( lit, input );
		float3 highlight = min( lit.vSpecular.rgb, lit.vDiffuse.rgb * 0.45 );
		float3 water = lit.vDiffuse.rgb * float3( 0.045, 0.065, 0.075 ) + highlight;
		// At grazing angles the waterline and the fronts of the
		// expanding rings catch more light than the flat centre.
		float3 view = normalize( g_vCameraPositionWs - film.WorldPosition );
		float grazing = pow( 1 - saturate( dot( film.Normal, view ) ), 3 );
		float crest = smoothstep( 0.65, 1, cos( phase ) ) * amplitude;
		// The source mesh has ordinary UVs. Its visible edge comes from
		// the intersection with the bowl, not a radial UV gradient.
		return float4( water, 0.20 + 0.16 * grazing + 0.24 * crest );
	}
	if ( g_vUnityFlame.w > 0 )
	{
		float2 flameUv = baseUv;
		if ( g_vUnityFlameMotion.w != 0 )
		{
			float3 world = i.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz;
			float2 noiseUv = g_flUnityFlameWorldScale > 0 ? float2( -world.y, world.z ) * g_flUnityFlameWorldScale : baseUv;
			noiseUv = noiseUv * g_vUnityFlameMotion.w - float2( 0, g_flTime * g_vUnityFlameMotion.z );
			float2 bend = g_tUnityFlameNoise.Sample( g_sWrap, noiseUv ).rg - g_vUnityFlameMotion.xy;
			flameUv += bend * (baseUv.y * baseUv.y);
		}
		float4 sprite = g_tColor.Sample( g_sClamp, flameUv );
		clip( sprite.a - 0.5 );
		return float4( sprite.rgb * g_vUnityFlame.rgb, sprite.a );
	}
#endif
	float4 color = g_tColor.SampleGrad( g_sWrap, uv, uvDx, uvDy ) * g_vUnityTint;
#if S_TRANSLUCENT
	if ( any( g_vUnityWaterPan != 0 ) )
	{
		float2 flowUv = uv + g_flTime * g_vUnityWaterPan.xy;
		// The fountain texture masks gaps in the falling sheets. Do not
		// light its white texels as opaque paint.
		float mask = g_tColor.Sample( g_sClamp, uv ).r;
		float streak = g_tNormal.Sample( g_sWrap, uv * float2( 5, 0.6 ) + g_flTime * g_vUnitySplits.xy ).g;
		float detail = g_tNormal.Sample( g_sWrap, uv * float2( 11, 1.2 ) + float2( 0, g_flTime * g_vUnitySplits.z ) ).g;
		float sheet = smoothstep( g_vUnitySplits.w - 0.15, g_vUnitySplits.w + 0.32, mask * (streak + detail) * 0.5 );
		color = g_vUnityTint;
		color.a *= (0.22 + 0.78 * sheet) * g_flUnityFlow;
		uv = flowUv;
	}
#endif
#if S_ALPHA_TEST
	clip( color.a - g_flAlphaCutoff );
#endif

	Material m = Material::Init();
	if ( g_vUnityDye.w != 0 )
	{
		float mask = g_tUnityTintMask.Sample( g_sWrap, baseUv * g_vUnityMaskUv.xy + g_vUnityMaskUv.zw ).r;
		if ( g_vUnityDye.w < 0 ) mask = 1 - mask;
		float3 dyed = abs( g_vUnityDye.w ) > 1 ? color.rgb * g_vUnityDye.rgb : g_vUnityDye.rgb;
		color.rgb = lerp( color.rgb, dyed, mask );
	}
	m.Albedo = color.rgb;

	m.GeometricNormal = m.Normal = normalize( i.vNormalWs );
	if ( g_flNormalMode > 0 )
	{
		float4 encoded = g_tNormal.SampleGrad( g_sWrap, uv, uvDx, uvDy );
#if S_TRANSLUCENT
		if ( any( g_vUnityWaterPan != 0 ) )
			encoded = (encoded + g_tNormal.Sample( g_sWrap, baseUv + g_flTime * g_vUnityWaterPan.zw )) * 0.5;
#endif
		// Unity's RG-or-AG unpack also accepts red/green maps with opaque alpha.
		float2 xy = float2( g_flNormalMode > 1.5 ? encoded.r * encoded.a : encoded.r, encoded.g ) * 2 - 1;
		float3 tangentNormal = float3( xy, sqrt( saturate( 1 - dot( xy, xy ) ) ) );
		tangentNormal.xy *= g_flNormalStrength;
		m.Normal = normalize( tangentNormal.x * i.vTangentUWs + tangentNormal.y * i.vTangentVWs + tangentNormal.z * m.Normal );
	}
#if S_RENDER_BACKFACES
	// Shade(i,m) handles the geometric normal. The custom normal map
	// path also needs its lighting normal oriented toward the visible side.
	if ( !i.face && g_flUnityKeepNormals < 0.5 && dot( m.Normal, i.vNormalWs ) > 0 ) m.Normal = -m.Normal;
#endif
	m.WorldTangentU = i.vTangentUWs;
	m.WorldTangentV = i.vTangentVWs;
	m.TextureCoords = uv;
	m.Roughness = g_flUnityRoughness;
	m.Metalness = g_flUnityMetalness;
	float3 specularMap = 0;
	if ( g_flUnityPbrMode > 0 && g_flUnityPbrMode < 4.5 )
	{
		float4 packed = g_tUnityPbr.SampleGrad( g_sWrap, uv, uvDx, uvDy );
		if ( g_flUnityPbrMode > 2.5 )
		{
			specularMap = g_flUnityPbrMode > 3.5 ? pow( saturate( packed.rgb ), 2.2 ) : packed.rgb;
			m.Roughness = 1 - packed.a * (1 - g_flUnityRoughness);
		}
		else if ( g_flUnityPbrMode > 1.5 )
			m.Roughness = packed.r;
		else
		{
			m.Metalness = saturate( packed.r * g_flUnityMetallicScale );
			m.Roughness = 1 - packed.a * (1 - g_flUnityRoughness);
		}
	}
	if ( g_flUnityPbrMode > 4.5 ) specularMap = g_vUnitySpecular.rgb;
	if ( g_flUnityBaseGloss > 0 ) m.Roughness = 1 - saturate( color.a * g_flUnityBaseGloss );
	#if !S_UNITY_LIT
	m.Roughness = max( 0.08, m.Roughness );
#endif
	if ( g_flUnityOcclusion > 0 )
	{
		float2 ao = g_tUnityOcclusion.SampleGrad( g_sWrap, uv, uvDx, uvDy ).rg;
		if ( g_flUnityAoMultiplier >= 0 ) unityGraphOcclusion = ao.r;
		else m.AmbientOcclusion = lerp( 1.0, lerp( ao.r, ao.g, g_flUnityAoGreen ), g_flUnityOcclusion );
	}
#if S_TRANSLUCENT
	m.Opacity = color.a;
#endif
#if S_UNITY_LIGHTMAP
	m.Emission += color.rgb * UnityLightmap( g_tUnityLightmap.Sample( g_sClamp, i.vUnityLightmapUv ) );
#endif
	float emission = g_flUnityFixtureEmission < 0 ? g_vUnityEmissionTint.a : g_flUnityFixtureEmission;
	if ( emission > 0 && any( g_vUnityEmissionTint.rgb > 0 ) )
	{
		float2 emissionUv = baseUv * g_vUnityEmissionUv.xy + g_vUnityEmissionUv.zw;
		float3 glow = g_tUnityEmission.Sample( g_sWrap, emissionUv ).rgb;
		if ( g_flUnityPanel > 0 )
		{
			float onMask = g_tUnityPanelOn.Sample( g_sWrap, emissionUv ).r;
			float offMask = g_tUnityPanelOff.Sample( g_sWrap, emissionUv ).r;
			// The lens albedo still catches a flashlight when unpowered.
			// Darken only the unlit emissive pixels, never the panel surround.
			float selected = g_flUnityPower >= 0.5 ? onMask : offMask;
			float inactive = saturate( max( glow.r, max( glow.g, glow.b ) ) * 16 ) * (1 - selected);
			m.Albedo *= 1 - 0.9 * inactive;
			m.Roughness = lerp( m.Roughness, 0.85, inactive );
			glow *= selected;
		}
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
		float3 radiance = glow * g_vUnityEmissionTint.rgb * emission;
		// Compensate for the difference in exposure on switched fixtures.
		// Screens and the already boosted neon sign keep their own gain.
		if ( g_flUnityFixtureEmission == 1 && g_vUnityScreenNoise.x == 0 )
			radiance *= 1.75;
		m.Emission += radiance;
#if S_TRANSLUCENT
		// Preserve luminous filaments behind low-alpha glass without making the pane opaque.
		m.Opacity = max( m.Opacity, saturate( max( radiance.r, max( radiance.g, radiance.b ) ) ) );
#endif
	}
	float fabric = max( g_flUnityShadeTransmission, g_flUnityShadeStrength );
	if ( emission > 0 && fabric > 0 && g_vUnityShadeBulb.w > 0 )
	{
		float3 toBulb = g_vUnityShadeBulb.xyz - (i.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz);
		float distanceSquared = max( dot( toBulb, toBulb ), 1 );
		float backlight = 0.45 + 0.55 * abs( dot( m.GeometricNormal, toBulb * rsqrt( distanceSquared ) ) );
		float falloff = 144 / (144 + distanceSquared);
		// Light transmitted through thin fabric follows a shorter optical path
		// than reflected light. Keep dark dyes visible on the side facing away.
		float3 transmitted = sqrt( saturate( color.rgb ) );
		// Scattering through the weave mixes some warm bulb light into the dye.
		transmitted = lerp( transmitted, float3( 1, 1, 1 ), 0.12 ) * 2.25;
		m.Emission += transmitted * g_vUnityShadeBulbColor.rgb * fabric * backlight * falloff * g_vUnityShadeBulb.w * emission;
	}
#if S_UNITY_LIT
	return ShadeUnityLit( i, m, specularMap );
#else
	return ShadingModelStandard::Shade( i, m );
#endif
#endif
}
#endif
