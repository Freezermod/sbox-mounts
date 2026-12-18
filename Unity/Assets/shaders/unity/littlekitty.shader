import sbox.surface.v1;
#include "sbox/classes/light.slangh"
#include "sbox/classes/ambient_light.slangh"
#include "sbox/classes/depth.slangh"

[ShaderFlag( "NeedsLightProbe" )]
public struct LittleKitty : ISurface
{
	[Feature, AlphaTest] bool AlphaTest;
	[Feature, Blend( BlendMode.Premultiplied )] bool Translucent;
	[Feature, TwoSided] bool RenderBackfaces;

	[Srgb, TextureAttribute( "RepresentativeTexture" )] Texture2D Color;
	[Srgb] Texture2D Overlay;
	Texture2D Normal;
	[Srgb] Texture2D Emission;
	Texture2D GlossMask;
	Texture2D ReflectionMask;

	float4 TexCoordTransform = float4( 1, 1, 0, 0 );
	float3 MainColor = 1;
	float3 HighlightColor = 0.8;
	float3 ShadowColor = float3( 0, 0.05, 0.15 );
	float ShadowIntensity = 0.75;
	float Saturation = 1;
	float Opacity = 1;
	bool FadeHighlights; // glass keeps its highlights and reflections where it's clear, water doesn't
	float AlphaTestReference = 0.5;
	bool Triplanar;
	float TriplanarScale = 1;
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

	float3 EmissionColor;
	float NormalStrength;

	// The sky and ground light of the game's own maps. Other scenes don't set it and use their own ambient light.
	[Attribute( "UnityAmbient" )] float4 Ambient;
	[Attribute( "UnityAmbientUp" )] float3 AmbientUp;

	bool Eyes;
	float4 Sclera = float4( 0, 0, 0.5, 0 ); // position, radius, squeeze
	float4 Iris = float4( 0, 0, 0.5, 0 ); // position, radius, squeeze
	float ScleraAngle;
	float IrisAngle;
	float PupilRadius = 0.4;
	float4 Eyelids = float4( 0, 1, -1, 1 ); // bias and opening of the outer, then the inner lid
	float3 BackgroundColor = 1;
	float3 ScleraColor = 1;
	float3 IrisColor = 1;
	float3 PupilColor;
	float3 EyelidColor;
	float4 InnerEyelidColor;

	#include "littlekitty.slangh"

	static float2 Direction( float angle )
	{
		float2 direction;
		sincos( angle, direction.y, direction.x );
		return direction;
	}

	// The centre of a circle that covers this point if it's in the ellipse that squeezing the circle along an axis makes.
	static float2 Squeeze( float2 uv, float2 center, float radius, float2 axis, float amount )
	{
		float2 edge = center + sign( dot( center - uv, axis ) ) * radius * axis;
		return center + dot( edge - uv, axis ) * amount * axis;
	}

	float3 EyeColor( float2 uv )
	{
		float2 center = Sclera.xy + 0.5;
		float radius = Sclera.z;
		float2 across = Direction( ScleraAngle + 1.570796 );
		if ( distance( uv, Squeeze( uv, center, radius, across, Sclera.w ) ) > radius ) return BackgroundColor;

		float3 color = ScleraColor;
		float2 iris = center + radius * Iris.xy;
		float irisRadius = radius * Iris.z;
		if ( distance( uv, iris ) <= irisRadius ) color = IrisColor;

		float pupilRadius = irisRadius * PupilRadius;
		if ( distance( uv, Squeeze( uv, iris, pupilRadius, Direction( IrisAngle ), Iris.w ) ) <= pupilRadius ) color = PupilColor;

		// The inner lid leaves a lens shaped gap, where two large circles overlap.
		float2 along = Direction( ScleraAngle );
		float2 gap = center - radius * Eyelids.z * along;
		float width = (abs( Eyelids.z ) + 1) * radius;
		float height = width * Eyelids.w;
		float2 top = gap + height * along;
		float2 bottom = gap - height * along;
		float chord = distance( top, gap - width * float2( along.y, -along.x ) );
		float lens = chord * chord / max( 2 * height, 0.0001 );
		bool open = height != 0 && distance( uv, top - lens * along ) <= lens && distance( uv, bottom + lens * along ) <= lens;
		if ( !open ) color = lerp( color, InnerEyelidColor.rgb, InnerEyelidColor.a );

		float2 lid = center + radius * Eyelids.x * Eyelids.y * across;
		if ( distance( uv, Squeeze( uv, lid, radius, across, Sclera.w - Eyelids.y + 1 ) ) > radius ) color = EyelidColor;
		return color;
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float4 color = Triplanar ? SampleWorld( i, Color, TriplanarScale ) : i.Sample( Color, TextureUv( i ) );
		o.Albedo = TintColor( i, color.rgb );
		o.Opacity = i.VertexTint.a;
		if ( AlphaTest || Translucent ) o.Opacity *= color.a;
		if ( Translucent ) o.Opacity *= Opacity;
		o.AlphaTestReference = AlphaTestReference;
		if ( NormalStrength != 0 )
		{
			float4 packed = i.Sample( Normal, TextureUv( i ) );
			o.Normal = i.ToWorld( ComputeNormalFromRGTexture( float2( packed.r * packed.a, packed.g ) ) * float3( NormalStrength, NormalStrength, 1 ) );
		}
	}

	public float4 Shade<L : ISurfaceLighting>( SurfaceInput i, L lighting, inout SurfaceOutput o )
	{
		Evaluate( i, o );
		if ( Translucent && !FadeHighlights ) o.Albedo *= o.Opacity;
		float3 color = LightToon( i, lighting, o );
		color = Saturate( color + i.Sample( Emission, TextureUv( i ) ).rgb * EmissionColor );
		if ( Eyes ) color = clamp( color * EyeColor( i.Uv ), 0, 0.75 );
		color = DrawOutline( i, color );
		if ( Translucent && FadeHighlights ) color *= o.Opacity;

		if ( lighting.FogEnabled() )
		{
			float3 fogged = lighting.VolumetricFog( lighting.Fog( color ) );
			color = Translucent ? lerp( color, fogged, o.Opacity ) : fogged;
		}
		return float4( color, o.Opacity );
	}
}
