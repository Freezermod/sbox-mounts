// Source's Water: what's behind the surface, read from the frame-buffer copy (or a refraction capture) through its normal
// map, fogged by depth, with a planar reflection, envmap or the scene's reflected over it. It draws in the translucent
// layer and replaces what's behind it rather than blending; Source's expensive water writes its depth.
import sbox.surface.v1;

#include "source_surface.slangh"
#include "sbox/classes/depth.slangh"

[VertexLayout( VertexLayout.Common ), Translucent, DepthWrite, ShaderFlag( "bWantsFBCopyTexture" )]
public struct Water : ISurface
{
	Texture2D Normal;
	Texture2D Normal2;
	[Srgb] Texture2D SourceTint;
	// GMod's water samples its envmap without an sRGB read, cheap water too
	[ParameterKey( "SourceEnvCube" )] TextureCube SourceEnvCubeLinear;
	Texture2D SourceProxyProgram;
	[Engine( EngineResource.FrameBufferCopy )] Texture2D SourceScene;

	[Feature, TwoSided] bool RenderBackfaces;
	[Feature] bool SourceProxies;

	// Each texture's sampling (SourceSample), and the animated normal map's frames by bindless slot
	int NormalSampling;
	int Normal2Sampling;
	int SourceTintSampling;
	int SourceNormalFrames;

	// The planar captures (Map.Water): reflection and refraction views by bindless slot and where they lie in their targets
	[Attribute( "SourceEntityHeat" )] float SourceEntityHeat;
	[Attribute( "SourceWaterReflectionIndex" )] int SourceWaterReflection;
	[Attribute( "SourceWaterRefractionIndex" )] int SourceWaterRefraction;
	[Attribute( "SourceWaterSSR" )] bool SourceWaterSSR;
	[Attribute( "SourceWaterHasReflection" )] bool SourceWaterHasReflection;
	[Attribute( "SourceWaterHasRefraction" )] bool SourceWaterHasRefraction;
	[Attribute( "SourceWaterReflectionViewport" )] float4 SourceWaterReflectionViewport = float4( 0, 0, 1, 1 );
	[Attribute( "SourceWaterRefractionViewport" )] float4 SourceWaterRefractionViewport = float4( 0, 0, 1, 1 );

	float3 SourceNormalTransformU = float3( 1, 0, 0 );
	float3 SourceNormalTransformV = float3( 0, 1, 0 );
	float3 SourceNormalScroll = float3( 0, 0, 1 );
	float4 SourceNormalLayerScroll;
	float3 SourceRefractTint = 1;
	float3 SourceReflectTint = 1;
	float3 SourceCheapReflectTint = 1;
	float2 SourceCheapWaterDistances = float2( 500, 1000 );
	float3 SourceFogColor;
	float SourceRefractAmount = 0.02;
	float SourceReflectAmount = 1;
	float SourceFogStart;
	float SourceFogEnd = 1000;
	float SourceBlur;
	float SourceHasNormal2;
	float SourceHasTint;
	float SourceHasEnvCube;
	float SourceSceneReflection;
	float SourceFresnel = 1;
	float SourceAboveWater = 1;
	float SourceCheapWater;
	float SourceWaterBlend = 1;
	float SourceBlurRefract;
	float SourceWaterMultiTexture;
	bool FogEnabled = true;

	// alpha.hlsl's and frames.hlsl's: a wave with a period (x) waves the alpha; more than one frame (y) animates the normal
	float SourceAlpha = 1;
	float4 SourceAlphaSine;
	float4 SourceTextureAnimation;

	float SourceProxyCount;
	float SourceAlphaProxy = -1;
	float SourceFrameProxy = -1;
	float3 SourceNormalProxyU = -1;
	float3 SourceNormalProxyV = -1;

#define SOURCE_SURFACE_ALPHA 1
#define SOURCE_SURFACE_FRAMES 1
#include "source_surface_methods.slangh"

	static const float WaterRoughness = 0.02;

	float4 NormalTexel( float2 uv, float frame )
	{
		if ( SourceTextureAnimation.y > 1 )
			return SourceSampleFrames( Bindless::GetTexture2DArray( SourceNormalFrames ), float3( uv, frame ), NormalSampling );
		return SourceSample( Normal, uv, NormalSampling );
	}

	float4 EnvCube( float3 direction )
	{
		return SourceEnvCubeLinear.Sample( SourceCubeSampler, direction );
	}

	// The vertex normal, as the .shader had it: a two-sided material's back face doesn't turn it
	float3 VertexNormal( SurfaceInput i )
	{
		return i.FrontFace ? i.Normal : -i.Normal;
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float2 uv = SourceUv( i.Uv, SourceNormalTransformU, SourceNormalTransformV, SourceNormalScroll, SourceNormalProxyU, SourceNormalProxyV, i.Time );
		float3 normalTs = normalize( NormalTexel( uv, FrameOf( i.Time ) ).xyz * 2 - 1 );
		o.Albedo = 0;
		o.Normal = normalize( normalTs.x * i.TangentU + normalTs.y * i.TangentV + normalTs.z * VertexNormal( i ) );
		o.Roughness = WaterRoughness;
		o.Unlit = true;
		o.Fog = false;
	}

#if PROGRAM != VFX_PROGRAM_VS
	bool CheapWater( SurfaceInput i )
	{
		if ( i.Skybox ) return true;
		return SourceCheapWater > 0.5 || (!SourceWaterHasReflection && !SourceWaterHasRefraction);
	}

	float CheapWaterFade( float distanceToEye )
	{
		// water.cpp uploads reciprocal range and start/range separately. A zero range (gm_fork authors 0,0) produces NaN
		// in watercheap_ps2x; D3D9's saturate maps that to zero. Keep Fresnel instead of forcing full reflection.
		float range = SourceCheapWaterDistances.y - SourceCheapWaterDistances.x;
		if ( range == 0 ) return 0;
		return saturate( (distanceToEye - SourceCheapWaterDistances.x) / range );
	}

	float CheapWaterFresnel( float3 eye, float3 normal )
	{
		if ( SourceFresnel < 0.5 ) return SourceWaterBlend;
		// The cheap shader uses the unnormalized normal and multiplies x^5. pow() is undefined for negative x when a decoded
		// normal exceeds unit length.
		float value = 1 - max( 0, dot( eye, normal ) );
		float square = value * value;
		return square * square * value;
	}

	float4 WaterNormal( float2 uv, float2 rawUv, float frame, float time )
	{
		float4 normal = NormalTexel( uv, frame );
		if ( SourceWaterMultiTexture > 0.5 )
		{
			float2 rotatedUv = float2( rawUv.x + rawUv.y, rawUv.y - rawUv.x ) * 0.1;
			float2 swappedUv = rawUv.yx * 0.45;
			normal = 0.33 * (normal
				+ NormalTexel( rotatedUv + SourceNormalLayerScroll.xy * time, frame )
				+ NormalTexel( swappedUv + SourceNormalLayerScroll.zw * time, frame ));
		}
		return normal;
	}

	float4 SampleScene( float2 position )
	{
		if ( SourceWaterHasRefraction )
		{
			float2 captureUv = SourceWaterRefractionViewport.xy + saturate( CalculateViewportUv( position ) ) * SourceWaterRefractionViewport.zw;
			return Bindless::GetTexture2D( SourceWaterRefraction ).SampleLevel( SourceTrilinearClamp, captureUv, 0 );
		}
		float2 uv = saturate( CalculateViewportUv( position ) ) * g_vFrameBufferCopyInvSizeAndUvScale.zw;
		return float4( SourceScene.SampleLevel( SourceTrilinearClamp, uv, 0 ).rgb, 1 );
	}

	float SceneDepth( SurfaceInput i, float2 position )
	{
		position = clamp( position, 0, 1 / g_vInvViewportSize - 1 );
		if ( i.Skybox ) return Depth::Linearize( 0, position );
		return Depth::Linearize( Depth::GetNormalized( position ), position );
	}

	float WaterDepth( SurfaceInput i, float2 position, float waterHeight, float capturedAlpha )
	{
		if ( SourceAboveWater < 0.5 ) return 1;
		if ( SourceWaterHasRefraction ) return capturedAlpha;
		if ( i.Skybox ) return 1;
		position = clamp( position, 0, 1 / g_vInvViewportSize - 1 );
		if ( Depth::GetNormalized( position ) <= 0 ) return 1;
		float3 receiver = Depth::GetWorldPosition( position );
		float height = i.Camera.z - receiver.z;
		if ( abs( height ) < 0.0001 ) return 0;
		float fraction = saturate( (waterHeight - receiver.z) / height );
		return saturate( fraction * SceneDepth( i, position ) / max( SourceFogEnd - SourceFogStart, 0.001 ) );
	}

	float3 SurfaceNormal( SurfaceInput i, float2 uv, float frame, out float4 normalSample )
	{
		normalSample = WaterNormal( uv, i.Uv, frame, i.Time );
		float3 normalTs = normalSample.xyz * 2 - 1;
		if ( SourceHasNormal2 > 0.5 )
		{
			float3 second = SourceSample( Normal2, uv + SourceNormalLayerScroll.zw * i.Time, Normal2Sampling ).xyz * 2 - 1;
			normalTs = normalize( float3( normalTs.xy + second.xy, normalTs.z * second.z ) );
		}
		return normalTs;
	}

	float3 CheapWaterColor<L : ISurfaceLighting>( SurfaceInput i, L lighting, float frame )
	{
		float4 sampleValue;
		float3 normalTs = SurfaceNormal( i, i.Uv, frame, sampleValue );
		float3 eye = normalize( i.Camera - i.Position );
		float3 normal = normalTs.x * i.TangentU + normalTs.y * i.TangentV + normalTs.z * VertexNormal( i );
		float fresnel = CheapWaterFresnel( eye, normal );
		float3 direction = 2 * dot( normal, eye ) * normal - dot( normal, normal ) * eye;
		float3 reflection = 0;
		if ( SourceHasEnvCube > 0.5 )
			reflection = EnvCube( direction ).rgb;
		else if ( SourceSceneReflection > 0.5 )
			reflection = lighting.Environment( normalize( normal ), WaterRoughness );
		float3 color = lerp( SourceFogColor, reflection * SourceCheapReflectTint, fresnel );
		if ( FogEnabled && lighting.FogEnabled() && SourceAboveWater > 0.5 ) color = Fog::Apply( i.Position, i.ScreenPosition.xy, color );
		return color;
	}
#endif

	public float4 Shade<L : ISurfaceLighting>( SurfaceInput i, L lighting, inout SurfaceOutput o )
	{
#if PROGRAM != VFX_PROGRAM_VS
		float time = i.Time;
		float frame = FrameOf( time );
		bool fogEnabled = FogEnabled && lighting.FogEnabled();
		float2 uv = SourceUv( i.Uv, SourceNormalTransformU, SourceNormalTransformV, SourceNormalScroll, SourceNormalProxyU, SourceNormalProxyV, time );
		float4 normalSample;
		float3 normalTs = SurfaceNormal( i, uv, frame, normalSample );
		float3 vertexNormal = VertexNormal( i );
		float3 normalWs = normalize( normalTs.x * normalize( i.TangentU ) + normalTs.y * normalize( i.TangentV ) + normalTs.z * vertexNormal );
		o.Albedo = 0;
		o.Normal = normalWs;
		o.Roughness = WaterRoughness;
		o.Unlit = true;
		o.Fog = false;
		if ( CheapWater( i ) )
			return float4( CheapWaterColor( i, lighting, frame ), 1 );

		float2 pixel = i.ScreenPosition.xy;
		float alpha = AlphaOf( time );
		float capturedAlpha = SourceWaterHasRefraction ? SampleScene( pixel ).a : 1;
		float unwarpedWaterDepth = WaterDepth( i, pixel, i.Position.z, capturedAlpha );
		float2 offset = normalTs.xy * normalSample.a * SourceRefractAmount * alpha;
		if ( SourceBlurRefract < 0.5 )
			offset *= unwarpedWaterDepth;
		alpha *= saturate( SourceWaterBlend );
		float2 distortedPosition = pixel + offset / g_vInvViewportSize;
		float surfaceDepth = Depth::Linearize( Depth::Normalize( i.ScreenPosition.z ), pixel );
		if ( !SourceWaterHasRefraction )
		{
			if ( SceneDepth( i, distortedPosition ) < surfaceDepth )
				distortedPosition = pixel;
		}

		float4 receiver = SampleScene( distortedPosition );
		float3 scene = receiver.rgb;
		float3 tint = 1;
		float waterDepth = WaterDepth( i, distortedPosition, i.Position.z, receiver.a );
		if ( SourceBlurRefract > 0.5 )
		{
			scene = 0;
			waterDepth = 0;
			for ( int x = -2; x <= 2; x++ )
				for ( int y = -2; y <= 2; y++ )
				{
					float2 samplePosition = distortedPosition + float2( x, y ) * 0.005 / g_vInvViewportSize;
					float4 sampleColor = SampleScene( samplePosition );
					scene += sampleColor.rgb;
					waterDepth += WaterDepth( i, samplePosition, i.Position.z, sampleColor.a );
				}
			tint = SourceRefractTint;
			scene /= 25;
			waterDepth /= 25;
		}
		if ( SourceBlur > 0 )
		{
			float blur = min( SourceBlur, 8 );
			scene = (scene * 2
				+ SampleScene( distortedPosition + float2( blur, 0 ) ).rgb
				+ SampleScene( distortedPosition - float2( blur, 0 ) ).rgb
				+ SampleScene( distortedPosition + float2( 0, blur ) ).rgb
				+ SampleScene( distortedPosition - float2( 0, blur ) ).rgb ) / 6;
		}
		if ( SourceHasTint > 0.5 )
			tint *= SourceSample( SourceTint, uv, SourceTintSampling ).rgb;
		float3 color = scene * tint;
		float fog = SourceAboveWater > 0.5 ? saturate( waterDepth - 0.05 )
			: saturate( (surfaceDepth - SourceFogStart) / max( SourceFogEnd - SourceFogStart, 0.001 ) );
		color = lerp( color, SourceFogColor, fog );

		bool planarReflection = SourceWaterHasReflection;
		if ( planarReflection || SourceHasEnvCube > 0.5 || SourceSceneReflection > 0.5 )
		{
			float3 view = normalize( i.Camera - i.Position );
			// watercheap_vs20 deliberately ignores BUMPTRANSFORM. Its overlay samples a separate normal from the expensive
			// refraction pass.
			float3 cheapNormalWs = normalWs;
			if ( !planarReflection )
			{
				float3 cheapNormalTs = WaterNormal( i.Uv, i.Uv, frame, time ).xyz * 2 - 1;
				cheapNormalWs = cheapNormalTs.x * i.TangentU + cheapNormalTs.y * i.TangentV + cheapNormalTs.z * vertexNormal;
			}
			float3 viewTs = float3( dot( view, i.TangentU ), dot( view, i.TangentV ), dot( view, vertexNormal ) );
			float fresnel = pow( 1 - saturate( dot( viewTs, normalTs ) ), 5 );
			fresnel *= saturate( (waterDepth - 0.05) * 20 );
			float3 reflection;
			if ( planarReflection )
			{
				float2 reflectedOffset = normalTs.xy * normalSample.a * SourceReflectAmount;
				if ( SourceBlurRefract < 0.5 )
					reflectedOffset *= unwarpedWaterDepth;
				float2 reflectionUv = saturate( CalculateViewportUv( pixel ) + reflectedOffset );
				reflectionUv = SourceWaterReflectionViewport.xy + reflectionUv * SourceWaterReflectionViewport.zw;
				reflection = Bindless::GetTexture2D( SourceWaterReflection ).SampleLevel( SourceTrilinearClamp, reflectionUv, 0 ).rgb;
			}
			else if ( SourceHasEnvCube > 0.5 )
			{
				float3 direction = 2 * dot( cheapNormalWs, view ) * cheapNormalWs - dot( cheapNormalWs, cheapNormalWs ) * view;
				reflection = EnvCube( direction ).rgb;
			}
			else
				reflection = lighting.Environment( normalize( cheapNormalWs ), WaterRoughness );

			if ( !planarReflection )
			{
				// GMod overlays DrawCheapWater on refract-only water. Its distance alpha is additive with Fresnel, then
				// faded at the shoreline.
				float transition = CheapWaterFade( length( i.Camera - i.Position ) );
				float cheapFresnel = CheapWaterFresnel( view, cheapNormalWs );
				fresnel = saturate( cheapFresnel + transition ) * saturate( (unwarpedWaterDepth - 0.05) * 20 );
				reflection *= SourceCheapReflectTint;
				if ( SourceWaterSSR && SourceWaterHasRefraction )
				{
					float4 screen = lighting.ScreenReflection( WaterRoughness );
					reflection = lerp( reflection, screen.rgb * SourceReflectTint, saturate( screen.a ) );
				}
			}
			else
				reflection *= SourceReflectTint;
			color = lerp( color, reflection, saturate( fresnel ) );
		}

		// The underside already applies eye-to-surface water fog above. GMod's water shader doesn't apply the camera's
		// height fog a second time.
		if ( fogEnabled && SourceAboveWater > 0.5 )
			color = Fog::Apply( i.Position, pixel, color );

		float2 screenUv = saturate( CalculateViewportUv( pixel ) ) * g_vFrameBufferCopyInvSizeAndUvScale.zw;
		float3 background = SourceScene.SampleLevel( SourceTrilinearClamp, screenUv, 0 ).rgb;
		return float4( lerp( background, color, alpha ), 1 );
#else
		return 0;
#endif
	}
}
