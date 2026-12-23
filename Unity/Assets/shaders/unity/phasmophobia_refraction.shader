import sbox.surface.v1;

[VertexLayout( VertexLayout.Common ), Translucent, Blend( BlendMode.Alpha ),
	ShaderFlag( "translucent" ), ShaderFlag( "bWantsFBCopyTexture" )]
public struct RefractiveGlass : ISurface
{
	[Engine( EngineResource.FrameBufferCopy )] Texture2D Background;
	[Sampler( Filter.Bilinear, Address.Clamp )] SamplerState ScreenSampler;
	[ParameterKey( "Ior" )] float IndexOfRefraction = 1.5;
	float Smoothness = 0.95;

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float3 incident = normalize( i.PositionFromOrigin );
		float3 ray = refract( incident, i.Normal, 1 / IndexOfRefraction );
		// The opaque depth approximates the exit distance for thin glass.
		float travel = min( 8, distance( i.ScenePosition - i.Camera, i.PositionFromOrigin ) );
		float4 clip = mul( i.WorldToProjection, float4( i.PositionFromOrigin + travel * ray, 0 ) );
		float2 uv = saturate( clip.xy / max( clip.w, 0.001 ) * float2( 0.5, -0.5 ) + 0.5 );
		float3 behind = Background.SampleLevel( ScreenSampler, uv * i.FrameBufferUvScale, 0 ).rgb;
		float f0 = (IndexOfRefraction - 1) / (IndexOfRefraction + 1);
		float fresnel = lerp( f0 * f0, 1, pow( 1 - saturate( dot( -incident, i.Normal ) ), 5 ) );
		o.Roughness = max( 0.045, 1 - Smoothness );
		o.Albedo = 0;
		o.Emission = behind * (1 - fresnel);
		o.Opacity = any( behind > 0 ) ? 1 : fresnel;
		o.ScreenReflections = false;
	}
}
