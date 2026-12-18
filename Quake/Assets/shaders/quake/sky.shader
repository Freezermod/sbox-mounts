import sbox.surface.v1;

[Sampler( Filter.Point, Address.Wrap )] SamplerState SkySampler;

public struct QuakeSky : ISurface
{
	[Srgb] Texture2D SolidLayer;
	[Srgb] Texture2D AlphaLayer;

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		// EmitSkyPolys projects both 128-unit layers onto a flattened dome.
		float3 direction = normalize( -i.View * float3( 1, 1, 3 ) );
		float2 uv = direction.xy * (6.0 * 63.0 / 128.0);
		float2 scroll = frac( i.Time * float2( 8, 16 ) / 128.0 );
		float3 solid = i.Sample( SolidLayer, uv + scroll.x, SkySampler ).rgb;
		float4 clouds = i.Sample( AlphaLayer, uv + scroll.y, SkySampler );
		o.Albedo = lerp( solid, clouds.rgb, clouds.a ) * 2;
		o.Unlit = true;
	}
}
