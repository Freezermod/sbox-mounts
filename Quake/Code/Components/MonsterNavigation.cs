using Sandbox.Npcs.Layers;

namespace Quake;

[Hide]
public sealed class MonsterNavigation : NavigationLayer
{
	public override void MoveTo( Vector3 target, float stopDistance = 10f, float? speed = null, GameObject faceTarget = null )
	{
		if ( faceTarget.IsValid() )
		{
			// MoveToTask aims for the nearest point on the bounds, but attack range is origin to origin.
			if ( faceTarget.GetBounds().Contains( target ) ) target = faceTarget.WorldPosition;

			// CombatEngageSchedule strafes at walking speed. Quake only walks on patrol.
			if ( speed == WalkSpeed ) speed = RunSpeed;
		}

		base.MoveTo( target, stopDistance, speed, faceTarget );
	}
}
