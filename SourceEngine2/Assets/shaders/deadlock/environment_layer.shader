import sbox.surface.v1;

#include "lightmap.slangh"

[VertexLayout( VertexLayout.Common ), Stream( Stream.Color ), ShaderFlag( "NeedsLightProbe" ), ShaderFlag( "SupportsLightmapping" )]
public struct EnvironmentLayer : ISurface
{
	typealias Varyings = WorldVaryings;

	[Srgb] Texture2D Color1;
	Texture2D Packed1;
	Texture2D NormalRoughness1;
	[Color] float3 ColorTint1 = 1;
	bool MaskColorTint1 = true;
	bool MaskVertexColorTint1 = true;
	[ParameterKey( "g_fLayerSelfIllumScale1" )] float LayerSelfIllumScale1 = 1;
	[Color] float3 LayerSelfIllumTint1 = 1;

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		values.Paint.rgb = EnvironmentPaint( values );
	}

	public float4 Shade<L : ISurfaceLighting>( SurfaceInput<Varyings> i, L lighting, inout SurfaceOutput o )
	{
		Evaluate( i, o );
		return ShadeWorld( i, lighting, o );
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float4 color = i.Sample( Color1, i.Uv );
		float3 normalRoughness = i.Sample( NormalRoughness1, i.Uv ).rgb;
		float2 masks = i.Sample( Packed1, i.Uv ).rg;
		o.Albedo = color.rgb * lerp( 1.0, SrgbGammaToLinear( ColorTint1 ), MaskColorTint1 ? color.a : 1.0 );
		o.Albedo *= lerp( 1.0, i.VertexTint.rgb * i.Varyings.Paint.rgb, MaskVertexColorTint1 ? color.a : 1.0 );
		o.Normal = i.NormalFromHemiOctahedron( normalRoughness.rg );
		o.Roughness = normalRoughness.b;
		o.Metalness = masks.g;
		o.Emission = o.Albedo * masks.r * LayerSelfIllumScale1 * SrgbGammaToLinear( LayerSelfIllumTint1 );
	}
}
