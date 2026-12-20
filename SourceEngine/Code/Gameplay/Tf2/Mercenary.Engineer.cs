namespace Source1.Tf2;

public sealed partial class Mercenary
{
	SentryGun _sentry;
	TimeUntil _buildAt = 3;

	// Between fights the Engineer sets up one sentry on clear, level ground and maintains it with the wrench.
	bool MaintainSentry()
	{
		if ( _sentry.IsValid() )
			return _sentry.State != Building.BuildingState.Upgrading && (_sentry.Level < 3 || _sentry.Health < _sentry.MaxHealth);

		if ( _buildAt > 0 || !Npc.IsOnGround || Npc.Animation.MoveVelocity.Length > 10 ) return false;
		_buildAt = 2;
		var spot = WorldPosition + WorldRotation.Forward * 52;
		var floor = Scene.Trace.Ray( spot + Vector3.Up * 12, spot + Vector3.Down * 12 )
			.IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger" ).Run();
		if ( !floor.Hit || floor.Normal.z < 0.95f || floor.Body?.MotionEnabled == true ) return false;

		var origin = floor.EndPosition + Vector3.Up;
		var center = origin + Vector3.Up * 33;
		if ( Scene.Trace.Box( new Vector3( 42, 42, 66 ), center, center ).WithoutTags( "trigger" ).Run().StartedSolid
			|| Scene.Trace.Ray( Npc.EyePosition, center ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger" ).Run().Hit )
			return false;

		var path = Actor.Blue ? "mount://tf2/entities/items/sentrygun_blu.prefab" : "mount://tf2/entities/items/sentrygun.prefab";
		var prefab = GameObject.GetPrefab( path );
		if ( !prefab.IsValid() ) return false;
		var building = prefab.Clone( origin, Rotation.FromYaw( WorldRotation.Yaw() ) );
		building.NetworkSpawn( true, null );
		_sentry = building.GetComponent<SentryGun>();
		_buildAt = 15;
		return _sentry.IsValid();
	}
}
