// HEADER: Description = "Phasmophobia diffuse bounce and desktop colour grading";
import sbox.post.v1;

public struct PhasmophobiaGrade : IPostProcess
{
	// Exposure multiplier, contrast slope, diffuse bounce strength, sharpening.
	float4 PhasmGrade = float4( 1, 1, 0, 0 );
	float PhasmRadius = 120;

	public float4 Shade( PostInput i )
	{
		float2 uv = CalculateViewportUv( i.Position.xy );
		float4 source = i.Scene( uv );
		float3 colour = max( source.rgb, 0 );
		float3 position = i.WorldPosition( uv );
		float3 normal = cross( ddx( position ), ddy( position ) );
		normal *= rsqrt( max( dot( normal, normal ), 1e-12 ) );
		if ( dot( normal, g_vCameraPositionWs - position ) < 0 ) normal = -normal;

		// Gather visible diffuse radiance over a spiral on the receiver's
		// hemisphere. Reject the sky, foreground weapons and distant rooms.
		float depth = i.Depth( uv );
		if ( PhasmGrade.z > 0 && depth > 1 && depth < 30 * PhasmRadius )
		{
			float extent = min( 0.42, PhasmRadius * 0.5 / depth );
			float2 scale = extent * float2( g_vViewportSize.y / g_vViewportSize.x, 1 );
			// Stable per-pixel stratification breaks up repeated silhouettes.
			float noise = frac( 52.9829189 * frac( dot( floor( i.Position.xy ), float2( 0.06711056, 0.00583715 ) ) ) );
			float angle = 6.2831853 * noise;
			float2 direction = float2( cos( angle ), sin( angle ) );
			float3 bounce = 0;
			[unroll] for ( int tap = 0; tap < 12; ++tap )
			{
				float2 offset = scale * direction * ((tap + 0.5) / 12);
				direction = float2( -0.73737 * direction.x - 0.67549 * direction.y,
					0.67549 * direction.x - 0.73737 * direction.y );
				float2 sampleUv = uv + offset;
				if ( any( sampleUv <= 0 ) || any( sampleUv >= 1 ) ) continue;
				float3 ray = i.WorldPosition( sampleUv ) - position;
				float distanceSq = max( dot( ray, ray ), 0.01 );
				float cosine = saturate( dot( ray, normal ) * rsqrt( distanceSq ) );
				// Reject samples across large depth steps and intervening geometry.
				float visibility = saturate( 1 - abs( i.Depth( sampleUv ) - depth ) / PhasmRadius );
				float midDepth = i.Depth( uv + 0.5 * offset );
				visibility *= saturate( 1 - max( 0, min( depth, i.Depth( sampleUv ) ) - midDepth ) * 4 / PhasmRadius );
				float weight = cosine * visibility * saturate( 1 - distanceSq / (PhasmRadius * PhasmRadius) );
				// Filter the source patch and limit the influence of tiny emitters.
				float3 patch = max( g_tPostSceneColor.SampleLevel( g_sTrilinearClamp, sampleUv, 1 + tap * 0.33 ).rgb, 0 );
				bounce += weight * patch / (1 + max( patch.r, max( patch.g, patch.b ) ));
			}
			// Limit the contribution where the receiving surface is dark.
			colour += min( bounce * (PhasmGrade.z / 12), colour * PhasmGrade.z );
		}

		if ( PhasmGrade.w > 0 )
		{
			float2 dx = float2( g_vInvViewportSize.x, 0 );
			float2 dy = float2( 0, g_vInvViewportSize.y );
			float3 mean = 0.25 * (i.SceneColor( uv + dx ) + i.SceneColor( uv - dx ) +
				i.SceneColor( uv + dy ) + i.SceneColor( uv - dy ));
			colour += PhasmGrade.w * clamp( source.rgb - mean, -0.25 * colour, 0.25 * colour );
		}

		// Log contrast around middle grey, before tonemapping. A shared
		// luminance gain preserves chromaticity and maps black to black.
		colour *= PhasmGrade.x;
		float luminance = dot( colour, float3( 0.2126, 0.7152, 0.0722 ) );
		colour *= pow( max( luminance, 0.0001 ) / 0.18, PhasmGrade.y - 1 );
		return float4( colour, source.a );
	}
}
