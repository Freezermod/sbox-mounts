import sbox.surface.v1;

// Use the engine's instanced surface passes for cutout cards. Keep the
// BeamNG coverage channel separate so both textures can stay compressed.
[ShaderFlagIf( "alphatest", "AlphaTest" ), ShaderFlagOf( "renderbackfaces", "RenderBackfaces" )]
public struct BeamFoliage : ISurface
{
	[Feature, AlphaTest] bool AlphaTest;
	[Feature, TwoSided] bool RenderBackfaces;
	[Opacity] Texture2D Color;
	Texture2D BeamMask;
	Texture2D BeamNormal;
	Texture2D BeamRoughness;
	Texture2D AmbientOcclusion;
	float3 ColorTint = float3( 1, 1, 1 );
	float4 BeamFactors = float4( 0, 1, 0, 0 );
	float SeparateMask = 0;
	float BeamOpacity = 1;
	float GroundCover = 0;
	float AlphaTestReference = 0.5;
	float AntiAliasedEdgeStrength = 0.55;
	bool FogEnabled = true;

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		o.AlphaTestReference = AlphaTestReference;
		o.AntiAliasedEdgeStrength = AntiAliasedEdgeStrength;
		float4 color = i.Sample( Color, i.Uv );
		o.Opacity = saturate( lerp( color.a, i.Sample( BeamMask, i.Uv ).r, SeparateMask ) * BeamOpacity );
		o.Albedo = color.rgb * ColorTint;
		o.Roughness = clamp( i.Sample( BeamRoughness, i.Uv ).r * BeamFactors.y, 0.05, 1 );
		o.AmbientOcclusion = i.Sample( AmbientOcclusion, i.Uv ).r;
		float2 xy = ( i.Sample( BeamNormal, i.Uv ).rg * 2 - 1 ) * BeamFactors.x;
		o.Normal = i.NormalFromMap( float3( xy, sqrt( saturate( 1 - dot( xy, xy ) ) ) ) * 0.5 + 0.5 );
		// Crossed grass cards face arbitrary directions. Soften grazing
		// highlights and give both sides a consistent upward light response.
		if ( GroundCover > 0 )
		{
			// Low cutoffs on fine grass also admit the pale padding around
			// the blades. Relax the floor as the blades become subpixel.
			float nearWeight = 1 - smoothstep( 4, 22, i.ViewDistance * 0.0254 );
			o.AlphaTestReference = max( AlphaTestReference, 0.11 + 0.12 * nearWeight );
			o.AntiAliasedEdgeStrength = 0.95;
			o.Specular = false;
			o.Roughness = 1;
			o.Normal = normalize( lerp( o.Normal, float3( 0, 0, 1 ), 0.65 ) );
			o.Albedo = max( 0, lerp( dot( o.Albedo, float3( 0.21, 0.72, 0.07 ) ).xxx, o.Albedo, 1.18 ) );
			o.Albedo *= 0.30 / (1 + 0.75 * max( color.r, max( color.g, color.b ) ) );
		}
	}
}
