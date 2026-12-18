import sbox.surface.v1;
#include "sbox/classes/light.slangh"
#include "sbox/classes/ambient_light.slangh"
#include "sbox/classes/depth.slangh"

// Surfaces that move vertices aren't culled behind others, so only the plants that sway use this one.
[ShaderFlag( "NeedsLightProbe" ), Stream( Stream.Color )]
public struct LittleKittyFoliage : ISurface
{
	[Feature, AlphaTest] bool AlphaTest;
	[Feature, TwoSided] bool RenderBackfaces;

	[Srgb, TextureAttribute( "RepresentativeTexture" )] Texture2D Color;
	[Srgb] Texture2D Overlay;
	Texture2D GlossMask;
	Texture2D ReflectionMask;

	float4 TexCoordTransform = float4( 1, 1, 0, 0 );
	float3 MainColor = 1;
	float3 HighlightColor = 0.8;
	float3 ShadowColor = float3( 0, 0.05, 0.15 );
	float ShadowIntensity = 0.75;
	float Saturation = 1;
	float AlphaTestReference = 0.5;
	bool Outline = true;

	float OverlayAmount;
	float OverlayScale = 0.15;
	float OverlayScroll;

	float3 GlossColor = 1;
	float GlossIntensity;
	float Glossiness = 0.5;
	float GlossSoftness = 0.3;

	float Reflection;
	float ReflectionRoughness;

	float3 RimColor;
	float RimUnfill = 1.5;
	float RimSoftness = 1;

	[Attribute( "UnityAmbient" )] float4 Ambient;
	[Attribute( "UnityAmbientUp" )] float3 AmbientUp;

	float ShakeDisplacement = 1;
	float ShakeTime = 0.5;

	#include "littlekitty.slangh"

	public float3 Displace( VertexSurfaceInput v )
	{
		// Red is how far a vertex can sway, and green offsets its timing.
		float phase = dot( v.Position, float3( 1, 1, 1 ) ) / 39.37 * v.MeshColor.g + v.Time * ShakeTime;
		float2 wave = frac( phase * float2( 1.975, 0.793 ) ) * 2 - 1;
		wave = frac( wave * 0.05 + 0.5 ) * 2 - 1;
		wave = smoothstep( 0, 1, abs( wave ) );
		return v.Position + v.Normal * (wave.x + wave.y) * ShakeDisplacement * v.MeshColor.r * 0.4 * 39.37;
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float4 color = i.Sample( Color, TextureUv( i ) );
		o.Albedo = TintColor( i, color.rgb );
		o.Opacity = i.VertexTint.a * (AlphaTest ? color.a : 1);
		o.AlphaTestReference = AlphaTestReference;
	}

	public float4 Shade<L : ISurfaceLighting>( SurfaceInput i, L lighting, inout SurfaceOutput o )
	{
		Evaluate( i, o );
		float3 color = DrawOutline( i, Saturate( LightToon( i, lighting, o ) ) );
		if ( lighting.FogEnabled() ) color = lighting.VolumetricFog( lighting.Fog( color ) );
		return float4( color, o.Opacity );
	}
}
