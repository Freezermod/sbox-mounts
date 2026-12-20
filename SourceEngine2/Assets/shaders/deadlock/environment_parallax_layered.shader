import sbox.surface.v1;

#include "lightmap.slangh"

[VertexLayout( VertexLayout.Common ), Stream( Stream.SecondaryUv ), Stream( Stream.Color ), ShaderFlag( "NeedsLightProbe" ), ShaderFlag( "SupportsLightmapping" )]
public struct EnvironmentParallaxLayered : ISurface
{
	typealias Varyings = WorldVaryings;

	[Srgb, ParameterKey( "Color" )] Texture2D FrontColor;
	[Srgb] Texture2D Color2;
	[Srgb] Texture2D Color3;
	[ParameterKey( "Mask" )] Texture2D FrontMask;
	Texture2D Mask2;
	[ParameterKey( "NormalRoughness" )] Texture2D FrontNormalRoughness;
	Texture2D NormalRoughness2;
	Texture2D ReflectionOcclusionMask;
	float3 AlbedoContrastSaturationBrightness1 = 1;
	float3 AlbedoContrastSaturationBrightness2 = 1;
	float3 AlbedoContrastSaturationBrightness3 = 1;
	float VertexColorStrength1 = 1;
	float VertexColorStrength2 = 1;
	float VertexColorStrength3 = 1;
	float Layer2ShadingBlendStrength = 1;
	bool Layer2UseSecondaryUV;
	bool Layer3UseSecondaryUV;
	bool ReflectionOcclusionUseSecondaryUV;
	float Layer2Offset;
	float Layer3Offset;
	float ReflectionOcclusionOffset;
	float ParallaxViewAngleLimit2 = 0.5;
	float ParallaxViewAngleLimit3 = 0.5;
	float ReflectionOcclusionViewAngleLimit = 0.5;
	[Color] float3 EmissiveTint2 = 1;
	[Color] float3 EmissiveTint3 = 1;
	float EmissiveLevel2;
	float EmissiveLevel3;

	float3 LayerColor( float3 color, float3 adjustment, float3 tint, float strength )
	{
		float3 adjusted = ( color - 0.5 ) * adjustment.x + 0.5;
		float luma = dot( adjusted, float3( 0.2125, 0.7154, 0.0721 ) );
		return lerp( luma, adjusted, adjustment.y ) * adjustment.z * lerp( 1.0, tint, strength );
	}

	// The second UV set can rotate independently of the mesh tangents.
	float2 SecondaryView( SurfaceInput<Varyings> i )
	{
		float2 dx = ddx( i.Uv2 ), dy = ddy( i.Uv2 );
		float handedness = sign( dx.x * dy.y - dx.y * dy.x );
		float3 dpdx = ddx( i.PositionFromOrigin ), dpdy = ddy( i.PositionFromOrigin );
		float3 u = ( dpdx * dy.y - dpdy * dx.y ) * handedness;
		u -= i.Normal * dot( i.Normal, u );
		u *= rsqrt( max( dot( u, u ), 1e-12 ) );
		float3 v = cross( i.Normal, u ) * handedness * sign( dot( cross( dpdx, dpdy ), i.Normal ) );
		return float2( dot( i.View, u ), dot( i.View, v ) );
	}

	float2 LayerUv( SurfaceInput<Varyings> i, float2 primary, float2 secondary, bool useSecondary, float offset, float limit )
	{
		float2 view = clamp( useSecondary ? secondary : primary, -limit, limit );
		return ( useSecondary ? i.Uv2 : i.Uv ) - view * ( offset / ( 1024 * max( dot( i.View, i.Normal ), 0.001 ) ) );
	}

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
		float2 primary = float2( dot( i.View, i.TangentU ), dot( i.View, i.TangentV ) );
		float2 secondary = SecondaryView( i );
		float2 uv2 = LayerUv( i, primary, secondary, Layer2UseSecondaryUV, Layer2Offset, ParallaxViewAngleLimit2 );
		float2 uv3 = LayerUv( i, primary, secondary, Layer3UseSecondaryUV, Layer3Offset, ParallaxViewAngleLimit3 );
		float2 occlusionUv = LayerUv( i, primary, secondary, ReflectionOcclusionUseSecondaryUV, ReflectionOcclusionOffset, ReflectionOcclusionViewAngleLimit );

		float front = i.Sample( FrontMask, i.Uv ).r;
		float middle = i.Sample( Mask2, uv2 ).r;
		float4 layer2 = i.Sample( Color2, uv2 );
		float4 layer3 = i.Sample( Color3, uv3 );
		float3 tint = i.VertexTint.rgb * i.Varyings.Paint.rgb;
		float3 frontColor = LayerColor( i.Sample( FrontColor, i.Uv ).rgb, AlbedoContrastSaturationBrightness1, tint, VertexColorStrength1 );
		float3 middleColor = LayerColor( layer2.rgb, AlbedoContrastSaturationBrightness2, tint, VertexColorStrength2 );
		float3 backColor = LayerColor( layer3.rgb, AlbedoContrastSaturationBrightness3, tint, VertexColorStrength3 );
		o.Albedo = lerp( lerp( backColor, middleColor, middle ), frontColor, front );
		float3 emission2 = SrgbGammaToLinear( EmissiveTint2 ) * layer2.a * EmissiveLevel2;
		float3 emission3 = SrgbGammaToLinear( EmissiveTint3 ) * layer3.a * EmissiveLevel3;
		o.Emission = o.Albedo * ( 1 - front ) * lerp( emission3, emission2, middle );

		float3 glass = i.Sample( FrontNormalRoughness, i.Uv ).rgb;
		float3 interior = i.Sample( NormalRoughness2, uv2 ).rgb;
		float visible = step( i.Sample( ReflectionOcclusionMask, occlusionUv ).r, 0.5 );
		glass.b = lerp( 1.0, glass.b, lerp( visible, 1.0, Layer2ShadingBlendStrength ) );
		interior.b = lerp( 1.0, interior.b, visible );
		float3 packed = lerp( glass, interior, ( 1 - front ) * Layer2ShadingBlendStrength );
		o.Normal = i.NormalFromHemiOctahedron( packed.rg );
		o.Roughness = packed.b;
	}
}
