using System;
using Sandbox.Npcs;

namespace Source1.Tf2;

public sealed partial class SentryGun
{
	[Sync( SyncFlags.FromHost | SyncFlags.Interpolate )] public Angles Aim { get; private set; }
	float _scanLimit = -50, _turnRate = 30;
	Angles _desired;
	TimeUntil _nextShot, _nextRocket, _nextThink;
	bool _rightMuzzle;
	GameObject _enemy;
	static readonly TagSet BulletTags = new( ["bullet"] );

	protected override void Think()
	{
		AdvanceAim();
		if ( _nextThink > 0 || Renderer?.Model is null ) return;
		_nextThink = 0.05f;
		var controller = Wrangler;
		var directed = controller.IsValid();
		if ( directed ) _shield = 3;
		else if ( Shielded ) return;
		var target = directed ? null : FindTarget();
		var tracking = directed || target.IsValid();
		var point = directed ? controller.AimPoint() : tracking ? AimPoint( target ) : default;
		if ( target.IsValid() && target != _enemy )
		{
			PlaySound( "Building_Sentrygun.Alert" );
			_nextShot = 0.05f;
		}
		_enemy = tracking ? target : null;
		State = tracking ? BuildingState.Attacking : BuildingState.Searching;
		var desired = tracking ? Rotation.LookAt( WorldRotation.Inverse * (point - EyePosition) ).Angles().Normal : new Angles( 0, _scanLimit, 0 );
		desired.pitch = Math.Clamp( desired.pitch, -50, 50 );
		_desired = desired;
		if ( !tracking ) return;
		var error = (desired - Aim).Normal;
		if ( error.pitch * error.pitch + error.yaw * error.yaw > 100 ) return;
		if ( (!directed || controller.Rockets) && Level == 3 && Rockets > 0 && _nextRocket <= 0 && Renderer.GetAttachment( "rocket_l" ) is { } port )
		{
			Projectile.Spawn<SentryRocket>( GameObject, "tf2", port.Position, (point - port.Position).Normal * 1100, 100, 146,
				"models/buildables/sentry3_rockets.mdl", SourceWaterMap.IsUnderwater( Scene, port.Position ) ? "rockettrail_underwater" : "rockettrail" );
			Rockets--;
			_nextRocket = directed ? 2.25f : 3;
			RocketFired();
		}
		if ( _nextShot > 0 || (directed && !controller.Firing) ) return;
		_nextShot = Shells == 0 || Level == 1 ? 0.2f : 0.1f;
		if ( directed ) _nextShot = Level == 1 ? 0.1f : 0.05f;
		if ( Shells == 0 )
		{
			EmptyFire();
			return;
		}
		var attachment = Level == 1 ? "muzzle" : _rightMuzzle ? "muzzle_r" : "muzzle_l";
		if ( Renderer.GetAttachment( attachment ) is not { } muzzle ) return;
		var direction = (point - muzzle.Position).Normal;
		var hit = Scene.Trace.Ray( muzzle.Position, muzzle.Position + direction * (point.Distance( muzzle.Position ) + 100) )
			.IgnoreGameObjectHierarchy( GameObject ).WithCollisionRules( "bullet" ).WithoutTags( "playercontroller" ).UseHitboxes().Run();
		if ( DispositionOf( hit.GameObject ) != Disposition.Friendly )
			BaseCombatWeapon.ShootBullet( hit, 16, DamageForce.FromDamage( 16 ), GameObject, GameObject, BulletTags );
		Shells--;
		_rightMuzzle = !_rightMuzzle;
		ShowShot( attachment, new( hit.EndPosition, hit.Hit, hit.Normal, hit.GameObject, hit.Surface, muzzle.Position ) );
	}

	static Vector3 AimPoint( GameObject obj ) => obj.GetComponent<Building>() is { } sentry ? sentry.EyePosition : Npcs.CapturePoint( obj );

	GameObject FindTarget()
	{
		GameObject best = null;
		var distance = 1100f * 1100f;
		void Consider( GameObject candidate )
		{
			if ( !candidate.IsValid() || candidate == GameObject || DispositionOf( candidate ) != Disposition.Hostile ) return;
			var point = AimPoint( candidate );
			var range = EyePosition.DistanceSquared( point );
			if ( range >= distance ) return;
			var sight = Scene.Trace.Ray( EyePosition, point ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger" ).Run();
			if ( sight.Hit && sight.GameObject != candidate && !sight.GameObject.IsDescendant( candidate ) ) return;
			best = candidate;
			distance = range * (candidate == _enemy ? 0.75f : 1);
		}
		if ( BaseNpc.IsLiveTarget( _enemy ) ) Consider( _enemy );
		foreach ( var npc in Scene.GetSystem<NpcSystem>().Npcs ) if ( npc.Health > 0 ) Consider( npc.GameObject );
		if ( Blue )
			foreach ( var player in Scene.GetAllComponents<PlayerController>() )
				if ( BaseNpc.IsLiveTarget( player.GameObject ) ) Consider( player.GameObject );
		foreach ( var building in Scene.GetAllComponents<Building>() ) if ( building.Health > 0 ) Consider( building.GameObject );
		return best;
	}

	protected override void AnimateActive()
	{
		_animation.SetPoseParameter( "aim_yaw", -Aim.yaw );
		_animation.SetPoseParameter( "aim_pitch", -Aim.pitch );
	}

	// Sensing runs at the sentry's think rate. Move the pose continuously between those decisions.
	void AdvanceAim()
	{
		var tracking = State == BuildingState.Attacking;
		var desired = tracking ? _desired : new Angles( 0, _scanLimit, 0 );
		var error = (desired - Aim).Normal;
		var rate = tracking ? 180 : Math.Abs( error.yaw ) > 30 ? 60 : 30;
		_turnRate = _turnRate.Approach( rate, (tracking ? 360 : 120) * Time.Delta );
		var pitchStep = 30 * Time.Delta;
		var yawStep = _turnRate * Time.Delta;
		Aim = (Aim + new Angles( Math.Clamp( error.pitch, -pitchStep, pitchStep ), Math.Clamp( error.yaw, -yawStep, yawStep ), 0 )).Normal;
		if ( !tracking && Math.Abs( error.yaw ) <= yawStep )
		{
			_scanLimit = -_scanLimit;
			PlaySound( LevelSound( "Idle" ) );
		}
	}

	string LevelSound( string role ) => $"Building_Sentrygun.{role}{(Level == 1 ? "" : Level.ToString())}";

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void RocketFired()
	{
		if ( Application.IsDedicatedServer ) return;
		_animation.PlayOverlay( "rockets", "fire_rocket", restart: true );
		if ( Sounds.Sound( "Building_Sentrygun.FireRocket", "tf2" ) is { } sound ) Sound.Play( sound, WorldPosition );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void EmptyFire()
	{
		if ( Application.IsDedicatedServer ) return;
		_animation.PlayGesture( "fire_empty" );
		if ( Sounds.Sound( "Building_Sentrygun.Empty", "tf2" ) is { } sound ) Sound.Play( sound, WorldPosition );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void ShowShot( string attachment, BaseCombatWeapon.ShotEffect shot )
	{
		if ( Application.IsDedicatedServer ) return;
		var origin = shot.Origin.Value;
		BaseCombatWeapon.ImpactEffect( shot, (shot.HitPosition - origin).Normal );
		_animation.PlayGesture( "fire" );
		if ( Sounds.Sound( LevelSound( "Fire" ), "tf2" ) is { } sound ) Sound.Play( sound, origin );
		if ( Renderer.GetAttachmentObject( attachment ) is { } anchor )
			MountedEffects.Attach( Level == 1 ? "muzzle_sentry" : "muzzle_sentry2", anchor, "tf2" );
		MountedEffects.Spawn( Blue ? "bullet_tracer01_blue" : "bullet_tracer01_red", new Transform( origin ), "tf2", shot.HitPosition );
	}
}

public sealed class SentryRocket : Projectile
{
	protected override float TraceRadius => 0;
	protected internal override BlastMode Blast => BlastMode.Traced;

	protected override void AttachTrail( Vector3 tail )
	{
		base.AttachTrail( tail );
		// MONOCULUS has a critical effect at the projectile's center in addition to its tail.
		if ( Attacker?.GetComponent<MonsterAttack>()?.Attack == MonsterAttack.Style.Monoculus )
			MountedEffects.Attach( "eyeboss_projectile", Visual, MountName );
	}

	protected override float BlastDamageAt( GameObject target, Vector3 origin, Vector3 center, out Vector3 position )
	{
		position = center;
		if ( Attacker?.GetComponent<SentryGun>() is { } sentry && sentry.DispositionOf( target ) == Disposition.Friendly ) return 0;
		return base.BlastDamageAt( target, origin, center, out position );
	}

	protected override void Hit( SceneTraceResult hit )
	{
		if ( hit.HasTag( "source1_sky" ) ) GameObject.Destroy();
		else Explode( particle: "ExplosionCore_Wall", rotation: Rotation.LookAt( hit.Normal ) );
	}
}
