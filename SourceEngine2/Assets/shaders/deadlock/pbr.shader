import sbox.surface.v1;

#include "lightmap.slangh"

[VertexLayout( VertexLayout.Common ), Stream( Stream.SecondaryUv ), StreamWhen( Stream.Color, PaintVertexColors ), ShaderFlag( "NeedsLightProbe" ), ShaderFlag( "SupportsLightmapping" )]
public struct Pbr : ISurface
{
	typealias Varyings = WorldVaryings;

	[Srgb, Opacity] Texture2D Color;
	Texture2D NormalRoughness;
	Texture2D Metalness;
	Texture2D SelfIllumMask;
	Texture2D TintMask;
	Texture2D TintMaskRimLightMask;
	[Feature, AlphaTest] bool AlphaTest;
	[Feature, Blend( BlendMode.Alpha )] bool Translucent;
	[Feature, Blend( BlendMode.Additive )] bool AdditiveBlend;
	[Feature, TwoSided] bool RenderBackfaces;
	[Feature] bool UseNprLighting;
	[Feature] bool PaintVertexColors;
	[Feature] bool SelfIllum;
	[Feature] bool Unlit;
	bool MaskColorTint1 = true;
	bool MaskVertexColorTint1 = true;
	bool UseSecondaryUvForSelfIllum1;
	[Color] float3 ColorTint1 = 1;
	[Color] float3 SelfIllumTint1 = 1;
	float SelfIllumScale1 = 1;
	float SelfIllumAlbedoFactor1 = 1;
	float2 AlbedoScrollSpeed1;
	float2 NormalAndRoughnessScrollSpeed1;
	float2 SelfIllumScrollSpeed1;
	float AlphaTestReference = 0.5;

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		values.Paint.rgb = PaintVertexColors && values.HasPaint > 0 ? SrgbGammaToLinear( values.Paint.rgb ) : 1;
	}

	public float4 Shade<L : ISurfaceLighting>( SurfaceInput<Varyings> i, L lighting, inout SurfaceOutput o )
	{
		Evaluate( i, o );
		return ShadeWorld( i, lighting, o );
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float2 uv = i.Uv + frac( AlbedoScrollSpeed1 * i.Time );
		float4 color = i.Sample( Color, uv );
		float3 normalRoughness = i.Sample( NormalRoughness, i.Uv + frac( NormalAndRoughnessScrollSpeed1 * i.Time ) ).rgb;
		float tintMask = UseNprLighting ? i.Sample( TintMaskRimLightMask, uv ).r : i.Sample( TintMask, uv ).r;
		o.Albedo = color.rgb * lerp( 1.0, SrgbGammaToLinear( ColorTint1 ), MaskColorTint1 ? tintMask : 1.0 );
		o.Albedo *= lerp( 1.0, i.VertexTint.rgb * i.Varyings.Paint.rgb, MaskVertexColorTint1 ? tintMask : 1.0 );
		o.Normal = i.NormalFromHemiOctahedron( normalRoughness.rg );
		o.Roughness = normalRoughness.b;
		bool usesOpacity = AlphaTest || Translucent || AdditiveBlend;
		o.Metalness = usesOpacity ? i.Sample( Metalness, uv ).r : color.a;
		o.Opacity = usesOpacity ? color.a * i.VertexTint.a : 1;
		o.AlphaTestReference = AlphaTestReference;
		o.Additive = AdditiveBlend;
		o.Unlit = Unlit;
		if ( SelfIllum )
		{
			float2 emissiveUv = ( UseSecondaryUvForSelfIllum1 ? i.Uv2 : i.Uv ) + frac( SelfIllumScrollSpeed1 * i.Time );
			o.Emission = i.Sample( SelfIllumMask, emissiveUv ).r * SelfIllumScale1 * SrgbGammaToLinear( SelfIllumTint1 ) * lerp( 1.0, color.rgb, SelfIllumAlbedoFactor1 );
		}
	}
}
