import sbox.surface.v1;

[Sampler( Filter.Point, Address.Wrap )] SamplerState LiquidSampler;

public struct QuakeWater : ISurface
{
	[Srgb] Texture2D Color;
	[Feature, Blend( BlendMode.Alpha )] bool Translucent;
	float Alpha = 1;

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float2 uv = i.Uv + 0.125 * sin( i.Uv.yx * 8 + i.Time );
		o.Albedo = i.Sample( Color, uv, LiquidSampler ).rgb * 2;
		o.Opacity = Alpha;
		o.Unlit = true;
	}
}
