// Particle strips: world-space line vertices (SceneLineObject's), drawn unlit and unfogged as the texture times the
// vertex colour, blended by the emitter's draw style.
import sbox.surface.v1;

public struct StripVertex
{
	float3 Position : POSITION;
	float4 Color : COLOR0;
	float2 Uv : TEXCOORD0;
}

[Features( FeatureSet.None ), TwoSided, NoDepthWrite]
public struct UnrealStrip : ISurface
{
	typealias VertexInput = StripVertex;
	typealias Varyings = NoVaryings;

	// FinalBlend's FrameBufferBlending, as finalblend.shader draws it
	[Feature, Range( 0, 7 ), BlendMap( BlendMode.Opaque, BlendMode.Mod2x, BlendMode.Alpha, BlendMode.Premultiplied, BlendMode.Premultiplied, BlendMode.Multiply, BlendMode.Premultiplied, BlendMode.Premultiplied )] int Blending;
	[Srgb] Texture2D Color;

	public SurfaceVertex BuildVertex( VertexInput v, VertexStageInput s, out Varyings values )
	{
		SurfaceVertex o = {};
		o.Position = v.Position;
		o.Uv = v.Uv;
		o.VertexTint = v.Color;
		values = {};
		return o;
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float4 color = i.Sample( Color, i.Uv ) * i.VertexTint;
		o.Albedo = color.rgb;
		o.Opacity = color.a;
		o.Unlit = true;
		o.Fog = false;
	}

	public float4 Composite( float4 shaded, SurfaceOutput o, SurfaceInput<Varyings> i )
	{
		if ( Blending == 4 ) return float4( shaded.rgb, 0 );
		if ( Blending == 5 ) return float4( 1 - shaded.rgb, shaded.a );
		if ( Blending == 6 ) return float4( shaded.rgb, saturate( max( shaded.r, max( shaded.g, shaded.b ) ) ) );
		if ( Blending == 7 ) return 0;
		return shaded;
	}
}
