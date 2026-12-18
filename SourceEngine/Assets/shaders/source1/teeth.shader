// Source's Teeth: darkened towards the back of the mouth by how far each vertex faces away from the mouth's forward.
import sbox.surface.v1;

#include "source_surface.slangh"

public struct TeethVaryings
{
	// The mouth's forward in the mesh's object space, and its bone (negative: none); the darkening the vertex stage works out
	public float4 MouthForward : TEXCOORD4;
	public float Darkening;
}

[VertexLayout( VertexLayout.Common )]
public struct Teeth : ISurface
{
	typealias Varyings = TeethVaryings;

	[Srgb] Texture2D SourceTeeth;
	[Srgb( false )] Texture2D SourceTeethNormal;

	[Feature] bool SourceTeethBump;
	[Feature, TwoSided] bool RenderBackfaces;

	int SourceTeethSampling;
	int SourceTeethNormalSampling;
	float SourceIllumFactor = 1;
	float3 SourceTeethForward = float3( 1, 0, 0 );
	float SourcePhongExponent = 100;

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		float3 forward = SourceTeethForward;
		if ( values.MouthForward.w >= 0 )
		{
			// The .shader took it through the mouth bone's transform; the vertex's skinning carries it here, through the
			// mesh's tangent frame in object space and in world space
			float3 normal = v.ObjectNormal;
			float4 tangent = v.ObjectTangent;
			float3 bitangent = cross( normal, tangent.xyz ) * tangent.w;
			float3 local = values.MouthForward.xyz;
			forward = v.TangentU * dot( local, tangent.xyz ) + v.TangentV * dot( local, bitangent ) + v.Normal * dot( local, normal );
		}
		values.Darkening = SourceIllumFactor * saturate( dot( normalize( v.Normal ), forward ) );
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float4 base = SourceSample( SourceTeeth, i.Uv, SourceTeethSampling );
		float darkening = max( i.Varyings.Darkening, 0 );
		// Direct diffuse light doesn't take the occlusion, so the albedo darkens too
		o.Albedo = base.rgb * darkening;
		o.AmbientOcclusion = saturate( darkening );
		o.Roughness = 1;
		if ( SourceTeethBump )
		{
			float4 normal = SourceSample( SourceTeethNormal, i.Uv, SourceTeethNormalSampling );
			float3 tangentNormal = normalize( normal.xyz * 2 - 1 );
			o.Normal = normalize( tangentNormal.x * i.TangentU + tangentNormal.y * i.TangentV + tangentNormal.z * i.Normal );
			float exponent = SourcePhongExponent == 0 ? lerp( 1.0, 150.0, normal.a ) : SourcePhongExponent;
			// The standard model has perceptual roughness and a fixed dielectric F0: the Phong mask as gloss
			float roughness = pow( 2.0 / (max( exponent, 0 ) + 2.0), 0.25 );
			o.Roughness = lerp( 1.0, roughness, base.a );
		}
	}
}
