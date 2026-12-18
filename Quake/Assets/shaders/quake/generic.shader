import sbox.surface.v1;

[Sampler( Filter.Point, Address.Wrap )] SamplerState BrushSampler;

public struct BrushVaryings
{
	public float4 Styles : COLOR0;
}

[Stream( Stream.Color ), Stream( Stream.SecondaryUv )]
public struct QuakeBrush : ISurface
{
	typealias Varyings = BrushVaryings;

	[Srgb, Opacity] Texture2D Color;
	Texture2D Fullbright;
	Texture2D LightmapR;
	Texture2D LightmapG;
	Texture2D LightmapB;
	Texture2D LightstyleTex;
	float Frames = 1;
	[Feature, AlphaTest] bool AlphaTest;

	[Attribute( "QuakeLightOverrides" )] uint LightOverrides;
	[Attribute( "QuakeLightLevelMask" )] uint LightLevelMask;
	[Attribute( "QuakeLightLevels" )] Texture2D LightLevels;

	float StyleWeight( uint style, float time )
	{
		if ( style == 255 ) return 0;
		if ( style >= 32 && style < 64 )
		{
			uint bit = 1u << (style - 32);
			if ( (LightLevelMask & bit) != 0 )
				return round( LightLevels.Load( int3( style - 32, 0, 0 ) ).r * 255 ) / 12;
			// Only style 63 starts switched off.
			return ((LightOverrides ^ 0x80000000u) & bit) != 0 ? 0 : 1;
		}

		if ( style == 0 || style >= 12 ) return 1;

		// Each channel holds a 10 Hz pattern. Column 63 stores its length.
		uint row = style / 4;
		uint channel = style % 4;
		uint count = uint( round( LightstyleTex.Load( int3( 63, row, 0 ) )[channel] * 255 ) );
		uint frame = uint( time * 10 ) % max( count, 1u );
		float value = round( LightstyleTex.Load( int3( frame, row, 0 ) )[channel] * 255 );
		return (value - 97) / 12;
	}

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		uint4 styles = uint4( round( values.Styles * 255 ) );
		[unroll] for ( int n = 0; n < 4; n++ )
			values.Styles[n] = StyleWeight( styles[n], v.Time );
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		// Animated textures are stacked vertically. Keep gradients within one frame.
		float2 uv = i.Uv;
		float2 scale = float2( 1, 1 / Frames );
		if ( Frames > 1 )
			uv.y = (frac( uv.y ) + fmod( floor( i.Time * 5 ), Frames )) / Frames;

		float4 texel = i.SampleGrad( Color, uv, i.UvDdx * scale, i.UvDdy * scale, BrushSampler );
		float mask = i.SampleGrad( Fullbright, uv, i.UvDdx * scale, i.UvDdy * scale, BrushSampler ).r;
		o.Albedo = texel.rgb * (1 - mask);
		o.Emission = texel.rgb * mask * 2;
		o.Opacity = texel.a;
		o.OpacityUvScale = scale;
	}

	public float4 Shade<L : ISurfaceLighting>( SurfaceInput<Varyings> i, L lighting, inout SurfaceOutput o )
	{
		Evaluate( i, o );
		o = lighting.ApplyDecals( o );
		SurfaceLight light = lighting.LightMaterial( o );
		float4 styles = i.Varyings.Styles;
		light.IndirectDiffuse = 2 * float3(
			dot( i.SampleLevel( LightmapR, i.Uv2, 0 ), styles ),
			dot( i.SampleLevel( LightmapG, i.Uv2, 0 ), styles ),
			dot( i.SampleLevel( LightmapB, i.Uv2, 0 ), styles ) );

		float3 color = light.Color( o );
		if ( lighting.FogEnabled() ) color = lighting.VolumetricFog( lighting.Fog( color ) );
		return float4( color, o.Opacity );
	}
}
