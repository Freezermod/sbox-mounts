using Sandbox;
using System;

namespace UnityMount.Phasmophobia;

// Parallel strips of unrigged Unity cloth. Each strip swings around its
// upper end without putting rigid bodies in the player's path.
public sealed class MountedStrandCurtain : Component
{
	[Property] public GameObject[] Strands { get; set; } = [];
	float[] angles, speeds;
	bool moving;

	protected override void OnUpdate()
	{
		if ( !Scene.Camera.IsValid() || Strands.Length == 0 ) return;
		var eye = WorldTransform.PointToLocal( Scene.Camera.WorldPosition );
		var near = Math.Abs( eye.y ) < 20 && eye.z < 0 && eye.z > -120;
		if ( !moving && !near ) return;
		angles ??= new float[Strands.Length];
		speeds ??= new float[Strands.Length];
		var dt = Math.Min( Time.Delta, 0.04f );
		moving = false;
		for ( var i = 0; i < Strands.Length; i++ )
		{
			var strip = Strands[i];
			if ( !strip.IsValid() ) continue;
			var offset = strip.LocalPosition.x - eye.x;
			var overlap = near ? Math.Max( 0, 16 - Math.Abs( offset ) ) * Math.Clamp( 2 - Math.Abs( eye.y ) / 10, 0, 1 ) : 0;
			var target = MathF.Atan2( overlap, Math.Max( 14, -eye.z ) ) * (offset < 0 ? -1 : 1);
			var stiffness = overlap > 0 ? 300 : 25;
			var damping = overlap > 0 ? 24 : 3;
			speeds[i] += ((target - angles[i]) * stiffness - speeds[i] * damping) * dt;
			angles[i] += speeds[i] * dt;
			if ( target == 0 && Math.Abs( angles[i] ) + Math.Abs( speeds[i] ) < 0.001f )
			{
				angles[i] = speeds[i] = 0;
				if ( strip.LocalRotation != Rotation.Identity ) strip.LocalRotation = Rotation.Identity;
				continue;
			}
			moving = true;
			strip.LocalRotation = Rotation.FromAxis( Vector3.Right, angles[i] * (180 / MathF.PI) );
		}
	}
}
