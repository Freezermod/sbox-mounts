using System;

namespace Source1.Tf2;

/// <summary>Hunts a RED sentry. Once the fuse starts, destroying the sentry won't stop the detonation.</summary>
[Title( "TF2 Sentry Buster" )]
[Category( "Team Fortress 2" )]
public sealed class SentryBuster : CreatureBehaviour
{
	const string Spin = "sentry_buster_preExplode";
	[Sync( SyncFlags.FromHost )] bool Armed { get; set; }
	TimeUntil _scan, _warn, _fuse;
	SentryGun _sentry;

	protected override void OnConfigure( Model model, ModelSequences sequences ) { }
	public override IEnumerable<(string Name, bool Loop)> AnimationChoices => [(Spin, false)];
	public override string Animation => Armed ? Spin : null;

	internal void OnHit( Component.IDamageable.DamageEvent damage )
	{
		if ( Armed ) damage.Cancelled = true;
		else if ( damage.AcceptedDamage >= Npc.Health )
		{
			damage.AcceptedDamage = Npc.Health - 1;
			Arm();
		}
	}

	void Arm()
	{
		Armed = true;
		_fuse = 2;
		Npc.Movement.Stop();
		PlaySound( "MVM.SentryBusterSpin" );
	}

	public override bool Think( GameObject target )
	{
		if ( Armed )
		{
			if ( _fuse <= 0 ) Detonate();
			return true;
		}
		if ( _scan > 0 ) return true;
		_scan = 0.4f;
		if ( !_sentry.IsValid() || _sentry.Health <= 0 )
			_sentry = Scene.GetAllComponents<SentryGun>().Where( x => !x.Blue && x.Health > 0 )
				.MinBy( x => WorldPosition.DistanceSquared( x.WorldPosition ) );
		if ( !_sentry.IsValid() )
		{
			Npc.Movement.Stop();
			return true;
		}

		if ( _warn <= 0 )
		{
			PlaySound( "MVM.SentryBusterIntro" );
			_warn = 4;
		}
		if ( WorldPosition.Distance( _sentry.WorldPosition ) < 100 && Visible( _sentry.EyePosition ) ) Arm();
		else Npc.Movement.MoveTo( _sentry.WorldPosition, 60, Npc.MoveSpeed, _sentry.GameObject );
		return true;
	}

	bool Visible( Vector3 point ) => !Scene.Trace.Ray( Npc.EyePosition, point ).WithTag( "world" ).Run().Hit;

	void Detonate()
	{
		LaunchedRound.Effect( WorldPosition, "explosionTrail_seeds_mvm", "MVM.SentryBusterExplode" );
		LaunchedRound.Effect( WorldPosition, "fluidSmokeExpl_ring_mvm" );
		var hit = new HashSet<GameObject>();
		foreach ( var obj in Scene.FindInPhysics( new Sphere( WorldPosition, 300 ) ) )
		{
			var actor = LaunchedRound.Character( obj ) ?? obj.GetComponentInParent<Building>()?.GameObject;
			if ( !actor.IsValid() || actor == GameObject || !hit.Add( actor ) || Npcs.HealthOf( actor ) is not { Health: > 0 } health ) continue;
			var point = Npcs.CapturePoint( actor );
			if ( WorldPosition.Distance( point ) > 300 || !Visible( point ) ) continue;
			health.OnDamage( new DamageInfo( 4 * Math.Max( health.Health, health.MaxHealth ), GameObject, GameObject )
				{ Origin = WorldPosition, Position = point, Tags = { DamageTags.Explosion } } );
		}
		GameObject.Destroy();
	}
}
