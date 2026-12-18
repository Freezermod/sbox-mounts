// Source's ParticleSphere: normal-mapped smoke lit by one point light, over the particle's colour.
import sbox.surface.v1;

#include "source_surface.slangh"

[VertexLayout( VertexLayout.Common ), Blend( BlendMode.Alpha ), NoDepthWrite]
public struct ParticleSphere : ISurface
{
	[Srgb( false )] Texture2D Billow;

	[Feature] bool Translucent;
	int BillowSampling;
	float3 SphereLightPosition;
	float3 SphereLightColor = 1;

	float4 Smoke( SurfaceInput i )
	{
		float4 billow = SourceSample( Billow, i.Uv, BillowSampling );
		float3 toLight = SphereLightPosition - i.Position;
		float distanceSq = max( dot( toLight, toLight ), 0.0001 );
		float3 direction = toLight * rsqrt( distanceSq );
		float3 lightTs = float3( dot( direction, i.TangentU ), dot( direction, i.TangentV ), dot( direction, i.Normal ) );
		float strength = max( 0.01, max( SphereLightColor.x, max( SphereLightColor.y, SphereLightColor.z ) ) );
		float3 direct = (0.5 + dot( billow.rgb - 0.5, lightTs )) * SphereLightColor / max( distanceSq, strength );
		return float4( i.VertexTint.rgb + direct, i.VertexTint.a * billow.a );
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float4 smoke = Smoke( i );
		o.Albedo = smoke.rgb;
		o.Opacity = smoke.a;
		o.Unlit = true;
		o.Fog = false;
	}

	public float4 Shade<L : ISurfaceLighting>( SurfaceInput i, L lighting, inout SurfaceOutput o )
	{
		return Smoke( i );
	}
}
