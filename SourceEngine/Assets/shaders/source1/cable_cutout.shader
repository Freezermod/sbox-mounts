// Source's alpha-tested cables, drawn by a LineRenderer: its vertices are already in world space.
import sbox.surface.v1;

#include "sbox/system.slangh"
#include "sbox/view.slangh"
#include "sbox/classes/bindless.slangh"

public struct CableVertex
{
	float3 Position : POSITION;
	float3 Normal : NORMAL;
	float4 Color : COLOR0;
	float2 Uv : TEXCOORD0;
}

[Features( FeatureSet.None ), AlphaTest, TwoSided]
public struct CableCutout : ISurface
{
	typealias VertexInput = CableVertex;
	typealias Varyings = NoVaryings;

	[Srgb, Opacity] Texture2D Color;
	float AlphaReference = 0.7;
	// The LineRenderer's sampler, by bindless slot
	[Attribute( "SamplerIndex" )] int SamplerIndex;

	public SurfaceVertex BuildVertex( VertexInput v, VertexStageInput s, out Varyings values )
	{
		values = {};
		SurfaceVertex o = {};
		o.Position = v.Position;
		o.Normal = v.Normal;
		o.Uv = v.Uv;
		o.VertexTint = v.Color;
		return o;
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float4 texel = i.Sample( Color, i.Uv, Bindless::GetSampler( SamplerIndex ) );
		o.Albedo = texel.rgb * SrgbGammaToLinear( i.VertexTint.rgb );
		o.Opacity = texel.a * i.VertexTint.a;
		o.AlphaTestReference = AlphaReference;
		o.Roughness = 1;
	}
}
