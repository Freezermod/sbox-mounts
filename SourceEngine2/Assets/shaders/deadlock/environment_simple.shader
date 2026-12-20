import sbox.surface.v1;

#include "lightmap.slangh"

[VertexLayout( VertexLayout.Common ), Stream( Stream.Color ), ShaderFlag( "NeedsLightProbe" ), ShaderFlag( "SupportsLightmapping" )]
public struct EnvironmentSimple : ISurface
{
	typealias Varyings = WorldVaryings;

	[Srgb] Texture2D Color;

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
		float4 color = i.Sample( Color, i.Uv );
		o.Albedo = color.rgb * lerp( 1.0, i.VertexTint.rgb * i.Varyings.Paint.rgb, color.a );
	}
}
