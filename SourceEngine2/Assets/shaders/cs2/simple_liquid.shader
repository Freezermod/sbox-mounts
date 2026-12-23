import sbox.surface.v1;
#include "color_adjustment.slangh"
#include "surface_layers.slangh"
#include "refraction.slangh"

public struct BottleVertex
{
	float2 Uv;
	float3 FromCenter;
	float3 BottleUp;
	float BackRadius;
	float3 LiquidTint;
}

struct LiquidLayer
{
	float Fill;
	float InnerGlow;
	float3 Tint;
	float3 Normal;
	float Roughness;
	float SpecularWeight;
	float3 GlassColor;
	float3 RefractionNormal;
	float Refraction;
}

struct BottleBubbles
{
	float Coverage;
	float2 Bend;
	float3 Color;
}

[VertexLayout( VertexLayout.Standard ), ShaderFlag( "NeedsLightProbe" )]
public struct SimpleLiquid : ISurface
{
	typealias Varyings = BottleVertex;
	[Srgb] Texture2D ColorA;
	Texture2D NormalA;
	[Srgb( false )] Texture2D LiquidMask;
	[Feature] bool NoLiquid;
	[Feature] bool UseTestValues;
	float3 TestGravityDir = float3( 0, 0, -1 );
	float2 TexCoordScale = 1;
	float2 TexCoordCenter = 0.5;
	float2 TexCoordOffset;
	float2 TexCoordScrollSpeed;
	float TexCoordRotation;

	float3 LiquidCenterOffset;
	[Color] float3 ColorTint = 1;
	float ModelTintAmount = 1;
	float LiquidLevelHeight;
	float LiquidLevelHeightDelta = 0.3;
	float3 LiquidLevelDownwardsMinMidMax = float3( -20, 0, 20 );
	float3 LiquidLevelSidewardsMinMidMax = float3( -20, 0, 20 );
	float3 LiquidLevelUpwardsMinMidMax = float3( -20, 0, 20 );
	float LiquidSharpness = 30;
	float LiquidWobbleScale = 0.01;
	float LiquidWobbleSpeed = 1;
	float LiquidWobbleWavelength = 1;
	float TestAgitation = 0.3;
	float BubbleScale = 0.6;
	float BubbleSpaceScale = 0.75;
	float BubblesMinimum = 0.15;
	float BubblesMaximum = 0.65;
	float BubbleDepthFalloff = 1.5;
	float BubbleStrength = 5;
	float BubbleSpeed = 1;
	float BubbleOpacity;
	[Color] float3 BubbleColorInner;
	[Color] float3 BubbleColorOuter = 1;
	float LiquidSurfaceRefraction = 0.8;
	float LiquidBackOffset = 6;
	float LiquidBackFade;
	float LiquidBackCylinderOrSphere;
	float SurfaceTension = 0.5;
	float WaterLineStrength = 0.5;
	float LiquidColorHueShift;
	[Color] float3 LiquidColor = float3( 0.6, 0.4, 0.1 );
	float LiquidBrightness = 1;
	float LiquidInnerGlow = 0.1;
	float LiquidEmissiveStrength;
	float LiquidRoughness = 0.3;
	float LiquidSpecularStrength = 1;
	float LiquidSurfaceSpecularStrength = 1;
	float Reflectance;
	float BrightenEmptyArea = 3;
	float MaskMinimum;
	float MaskMaximum = 1;
	float FresnelGlassThickness = 0.4;
	float GlassRefraction = 1.03;
	float LiquidRefraction = 0.75;
	float CubeRefractTransparency = 0.5;
	float CubeRefractLiquidTransparency = 0.5;
	float CubeRefractBrightness = 1;
	float RefractRoughnessMultiplier = 1;

	public void Vertex( inout WorldVertexInput v, inout Varyings b )
	{
		b.Uv = RotateTextureUv( v.Uv * TexCoordScale - TexCoordCenter, TexCoordRotation )
			+ TexCoordCenter + TexCoordOffset + v.Time * TexCoordScrollSpeed;
		if ( !NoLiquid )
			b.LiquidTint = AdjustHueSaturation( SrgbGammaToLinear( LiquidColor ), LiquidColorHueShift, 1 ) * LiquidBrightness;
		float3 bitangent = cross( v.ObjectNormal, v.ObjectTangent.xyz ) * v.ObjectTangent.w;
		b.BottleUp = v.TangentU * v.ObjectTangent.z + v.TangentV * bitangent.z + v.Normal * v.ObjectNormal.z;
		float3 local = v.ObjectPosition - LiquidCenterOffset;
		float3 center = v.TangentU * dot( LiquidCenterOffset, v.ObjectTangent.xyz )
			+ v.TangentV * dot( LiquidCenterOffset, bitangent ) + v.Normal * dot( LiquidCenterOffset, v.ObjectNormal );
		// The material's fill heights are in model units. Keep world orientation at any prop scale.
		float3 offset = v.Position - v.ObjectOrigin;
		b.FromCenter = offset * (length( v.ObjectPosition ) / max( length( offset ), 1e-6 )) - center;
		b.BackRadius = length( float3( local.xy, local.z * LiquidBackCylinderOrSphere ) );
	}

	float WobbleHeight( float2 plane, float tilt, float normalUp, float agitation, float time )
	{
		float strength = agitation * agitation + 0.01;
		float orientation = lerp( 0.5, 1, abs( tilt ) );
		float2 uv = plane * (LiquidWobbleWavelength * orientation * lerp( 0.2, 0.6, strength ));
		float phase = 3 * time * floor( LiquidWobbleSpeed * 200 );

		float4 waves = uv.x * float4( -1.24211, 2.8211, -3.24211, 3.74211 )
			+ uv.y * float4( 1.142074, 2.92074, -3.642074, -3.642074 )
			+ phase * float4( 0.034, 0.044, 0.024, 0.029 );
		float crest = dot( exp( sin( waves ) - 1 ), float4( strength / 8, 1.0 / 3, strength / 9, strength / 9 ) );
		float4 ripples = uv.x * float4( -8.74211, 13.74211, -23.74211, 31.74211 )
			+ uv.y * float4( 13.642074, 14.642074, -13.642074, -20.642074 )
			+ phase * float4( 0.104, -0.104, 0.104, -0.104 );
		crest *= exp( (1 - normalUp) * dot( sin( ripples ), float4( 0.14, 0.13, 0.1, 0.08 ) ) );
		return crest * LiquidWobbleScale * strength * strength * orientation * 15 - strength * 0.25;
	}

	void AddBubble( float2 uv, float radius, float edge, float3 inner, float3 outer, inout BottleBubbles bubbles )
	{
		float2 cell = (frac( uv ) * 2 - 1) / max( radius, 0.001 );
		float radial = length( cell );
		float alpha = saturate( edge * (1 - radial) );
		bubbles.Coverage += alpha;
		bubbles.Bend += cell * (radial * radial * alpha);
		bubbles.Color += lerp( inner, outer, radial * radial * radial ) * alpha;
	}

	BottleBubbles ReadBubbles( float2 plane, float3 packed, float radius, float wobble, float time )
	{
		BottleBubbles bubbles = {};
		if ( radius <= 0 ) return bubbles;
		float2 p = plane * BubbleSpaceScale + (packed.xy - 0.5) * 0.25;
		p.y += 0.4 * wobble * radius;
		float2 drift = float2( sin( p.y ) * 0.25 + sin( p.y * 23.1984 ) * 0.02,
			sin( p.x * 1.294 ) * 0.25 + sin( p.x * 18.1984 ) * 0.04 );
		float edge = 4 * (1 - packed.z);
		float3 inner = SrgbGammaToLinear( BubbleColorInner );
		float3 outer = SrgbGammaToLinear( BubbleColorOuter );
		time *= BubbleSpeed;
		AddBubble( ((p + float2( 0.2 - drift.x, 0.356 + drift.y )) * 0.6 + float2( 0.1, 1 ) * (time * 0.25)) * 1.74, radius, edge, inner, outer, bubbles );
		AddBubble( ((p + float2( -0.2 + drift.x, -0.56 - drift.y )) * 0.55 + float2( -0.1, 1 ) * (time * 0.3)) * 2.74, radius, edge, inner, outer, bubbles );
		AddBubble( ((p + float2( 0.35, 0.6 ) - drift * 0.5) * 0.5 + float2( 0.13, 1 ) * (time * 0.35)) * 4.74, radius, edge, inner, outer, bubbles );
		AddBubble( ((p + float2( -0.42, -0.76 ) + drift * 0.5) * 0.45 + float2( -0.14, 1 ) * (time * 0.4)) * 5.34, radius, edge, inner, outer, bubbles );
		bubbles.Coverage *= radius;
		bubbles.Bend *= radius;
		return bubbles;
	}

	LiquidLayer Fill( SurfaceInput<Varyings> i, float mask, float grazing, float3 packed, float3 normal )
	{
		// Mounted props supply an ordinary draw tint. Gravity and agitation aren't packed into it.
		float3 up = UseTestValues && any( TestGravityDir ) ? -normalize( TestGravityDir ) : float3( 0, 0, 1 );
		float tilt = dot( normalize( i.Varyings.BottleUp ), up );
		float3 levels = lerp( LiquidLevelDownwardsMinMidMax, LiquidLevelSidewardsMinMidMax, saturate( tilt + 1 ) );
		levels = lerp( levels, LiquidLevelUpwardsMinMidMax, saturate( tilt ) );
		float3 tint = SrgbGammaToLinear( ColorTint ) * lerp( 1, SrgbGammaToLinear( i.VertexTint.rgb ), ModelTintAmount );
		float fill = LiquidLevelHeight * lerp( 1 - LiquidLevelHeightDelta, 1, tint.r );
		float height = lerp( lerp( levels.x, levels.y, saturate( 2 * fill ) ), levels.z, saturate( 2 * fill - 1 ) );
		float viewUp = dot( i.View, up );
		float normalUp = abs( dot( normal, up ) );
		float time = frac( (i.Time + tint.r) / 200 ) * 200;
		float agitation = UseTestValues ? TestAgitation : 0;
		float3 offset = i.Varyings.FromCenter;
		float wobble = WobbleHeight( offset.xy, tilt, normalUp, agitation, time );
		float elevation = dot( offset, up );
		float distance = elevation - height - wobble;
		float radius = 1.5 * BubbleScale * lerp( BubblesMinimum, BubblesMaximum, pow( agitation, 9 ) + tint.g * 0.25 )
			/ (1 + abs( distance * BubbleDepthFalloff ));
		float bubbleTime = time * (0.015 * floor( LiquidWobbleSpeed * 200 ));
		float2 bubblePlane = float2( atan2( offset.y, offset.x ) * length( offset.xy ), -elevation );
		BottleBubbles bubbles = ReadBubbles( bubblePlane, packed, radius, wobble, bubbleTime );
		float sharpness = LiquidSharpness * mask * lerp( 1, 0.2, pow( packed.z, 1.5 ) );
		float face = (1 - grazing) * (1 - grazing);
		// Grazing angles affect the highlight on the glass, never the liquid level.
		float meniscus = (grazing * lerp( 0.25, 1, normalUp ) + 0.8 * pow( grazing, 5 )) * SurfaceTension;
		float waterline = (1 - saturate( abs( distance - meniscus - 0.05 ) * face * sharpness )) * face * WaterLineStrength;
		float front = 1 - saturate( distance * sharpness * 0.25 );
		float depth = 1.5 * LiquidBackOffset * pow( saturate( viewUp ), 2 ) * (1 - grazing) * i.Varyings.BackRadius;
		float back = 1 - saturate( (distance - depth) * sharpness * 0.125 );
		// The meniscus affects the liquid highlight beneath the glass.
		float surface = saturate( (back - front) * 2 );
		float rim = (1 - saturate( abs( distance - meniscus - 0.09 ) * face * sharpness )) * face * WaterLineStrength;
		float roughness = lerp( lerp( packed.z, saturate( LiquidRoughness ), surface ), 0.75, rim * 2 );
		float backFade = 1 - saturate( saturate( distance / max( depth, 1e-5 ) ) * LiquidBackFade * 0.5 );
		back *= backFade;
		float coverage = saturate( waterline + front + back );
		float interfaceMask = saturate( (back - front) * mask );
		float2 bend = bubbles.Bend * (front * BubbleStrength);
		float3 glassNormal = normalize( lerp( normal, i.View, -0.3 ) + i.CameraDirection * bend.y + cross( i.CameraDirection, -i.View ) * bend.x );
		float3 surfaceNormal = normalize( up + float3( wobble * 0.5, 0, 0 ) );
		float weight = saturate( 1 - 0.5 * (saturate( distance ) - saturate( distance - depth )) )
			* coverage * interfaceMask * (0.25 + backFade * (2.0 / 3));
		LiquidLayer layer;
		layer.Fill = coverage;
		float depthBelowSurface = max( -distance, 0 );
		layer.InnerGlow = LiquidInnerGlow * LiquidBrightness * face * (1 - grazing) / (1 + depthBelowSurface);
		layer.Tint = i.Varyings.LiquidTint * (1 - saturate( waterline ))
			* lerp( 1, bubbles.Color * 4, saturate( BubbleOpacity * bubbles.Coverage * front ) );
		layer.Normal = normalize( lerp( glassNormal, surfaceNormal, weight ) );
		layer.Roughness = roughness;
		layer.SpecularWeight = mask * coverage * (1 - waterline) * lerp( LiquidSpecularStrength, LiquidSurfaceSpecularStrength * saturate( 4 * viewUp ), 1 - front );
		layer.RefractionNormal = lerp( normal, layer.Normal, 0.75 * coverage );
		layer.Refraction = lerp( lerp( GlassRefraction, LiquidRefraction, coverage ), LiquidSurfaceRefraction, interfaceMask );
		return layer;
	}

	float3 MaterialLayers( SurfaceInput<Varyings> i, inout SurfaceOutput o, out LiquidLayer layer )
	{
		float4 color = i.Sample( ColorA, i.Varyings.Uv );
		float3 packed = i.Sample( NormalA, i.Varyings.Uv ).rgb;
		float mask = saturate( (i.Sample( LiquidMask, i.Varyings.Uv ).r - MaskMinimum) / (MaskMaximum + 0.001) );
		o.Normal = i.NormalFromHemiOctahedron( packed.rg );
		float grazing = 1 - saturate( dot( i.View, o.Normal ) );
		float edge = saturate( 2 * (grazing - FresnelGlassThickness) );
		o.Roughness = packed.b;
		layer = {};
		layer.RefractionNormal = o.Normal;
		layer.Refraction = GlassRefraction;
		if ( !NoLiquid ) layer = Fill( i, mask, grazing, packed, o.Normal );
		layer.SpecularWeight *= 1 - edge;
		layer.GlassColor = color.rgb;
		float fill = layer.Fill * mask;
		o.Albedo = color.rgb * lerp( 1, 0.2, edge * mask ) * lerp( 1, layer.Tint, fill );
		o.Albedo += layer.Tint * (fill * layer.InnerGlow);
		o.Emission += layer.Tint * (fill * LiquidEmissiveStrength);
		o.Albedo *= 1 + BrightenEmptyArea * (mask - fill);
		o.Metalness = color.a;
		return float3( mask, layer.Fill, packed.b );
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		LiquidLayer layer;
		MaterialLayers( i, o, layer );
	}

	public float4 Shade<L : ISurfaceLighting>( SurfaceInput<Varyings> i, L lighting, inout SurfaceOutput o )
	{
		LiquidLayer layer;
		float3 layers = MaterialLayers( i, o, layer );
		o = lighting.ApplyDecals( o );
		SurfaceLight lit = lighting.LightMaterial( o );
		float3 probeNormal = RefractionProbeNormal( i.View, NoLiquid ? o.Normal : layer.RefractionNormal, layer.Refraction );
		float3 environment = lighting.Environment( probeNormal, saturate( layers.z * RefractRoughnessMultiplier ) );
		float transparency = lerp( CubeRefractTransparency, CubeRefractLiquidTransparency, layers.y );
		float transmission = saturate( layers.x * transparency );
		float grazing = 1 - saturate( dot( i.View, o.Normal ) );
		float3 tint = lerp( o.Albedo * lerp( 1.25, 0.75, grazing ), 1, saturate( transparency - 1 ) );
		float3 refracted = environment * tint * CubeRefractBrightness;
		lit.DiffuseColor = lerp( lit.DiffuseColor, refracted, transmission );
		o.Emission += refracted * transmission;
		float3 color = lit.Color( o );
		if ( transmission > 0 && any( i.SunColor ) )
		{
			float3 ray = refract( -i.View, layer.RefractionNormal, lerp( layer.Refraction, 1, 0.5 ) );
			float alignment = saturate( dot( ray, -i.SunDirection ) * rsqrt( max( dot( ray, ray ), 1e-12 ) ) );
			float roughness = o.Roughness + 0.2;
			float highlight = pow( alignment, 40 / roughness );
			highlight += 4 * pow( highlight, 400 / roughness );
			color += o.Albedo * i.SunColor * i.SunColor * (8 * layers.x * layers.x * transparency * CubeRefractBrightness * highlight);
		}
		if ( !NoLiquid && layer.SpecularWeight != 0 )
		{
			LightLayer liquid = {};
			liquid.Normal = liquid.DiffuseNormal = layer.Normal;
			liquid.Roughness = layer.Roughness;
			liquid.SpecularColor = lerp( Reflectance, o.Albedo, o.Metalness );
			LayerLight highlight = lighting.Light( liquid );
			color += (highlight.Specular + highlight.IndirectSpecular * highlight.SpecularOcclusion)
				* lerp( layer.GlassColor, color, 0.5 ) * layer.SpecularWeight;
		}
		if ( lighting.FogEnabled() ) color = lighting.VolumetricFog( lighting.Fog( color ) );
		return float4( color, 1 );
	}
}
