namespace Source1.Tf2;

[Title( "Engineer Teleporter" )]
[Category( "Team Fortress 2" )]
public sealed class Teleporter : Building
{
	[Entities.Definitions]
	public static IEnumerable<EntityDefinition> Definitions()
	{
		foreach ( var exit in new[] { false, true } )
		{
			var end = exit ? "Exit" : "Entrance";
			foreach ( var blue in new[] { false, true } )
				yield return Prefab<Teleporter>( $"teleporter_{end.ToLowerInvariant()}", $"Teleporter {end}", "teleporter", "teleporter_light", "ref",
					new Vector3( 48, 48, 12 ), blue, pad => pad.Exit = exit );
		}
	}

	[Property] public bool Exit { get; set; }
	[Sync( SyncFlags.FromHost )] public Teleporter Partner { get; private set; }
	[Sync( SyncFlags.FromHost )] public TimeUntil Recharge { get; private set; }
	public override Vector3 EyePosition => WorldPosition + Vector3.Up * 6;
	protected override string Label => "teleporter";
	protected override string ExplosionSound => "Building_Teleporter.Explode";
	protected override string DamageEffect => "tpdamage";
	protected override string ModelName => State == BuildingState.Constructing ? "teleporter" : "teleporter_light";
	protected override string Idle => State == BuildingState.Constructing ? "idle" : "ref";
	protected override string AssemblyClip => Level == 1 ? "build" : null;
	protected override (string, bool)[] Sequences => [(Idle, true), ("running", true)];

	bool Operational => Health > 0 && !Constructing && !Sapped;
	public bool Ready => Operational && Partner.IsValid() && Partner.Operational && Recharge <= 0;
	TimeUntil _nextThink;
	bool _spinning;
	SoundHandle _spin;
	GameObject _effect;

	protected override void Think()
	{
		if ( Exit || _nextThink > 0 ) return;
		_nextThink = 0.1f;
		if ( !Partner.IsValid() )
		{
			foreach ( var pad in Scene.GetAllComponents<Teleporter>() )
			{
				if ( !pad.Exit || pad.Builder != Builder || pad.Blue != Blue || pad.Partner.IsValid() || !pad.Operational ) continue;
				Partner = pad;
				pad.Partner = this;
				Recharge = pad.Recharge = (float)Recharge > (float)pad.Recharge ? Recharge : pad.Recharge;
				if ( pad.Level > Level || (pad.Level == Level && pad.UpgradeMetal > UpgradeMetal) )
					SetUpgrade( pad.Level, pad.UpgradeMetal );
				else OnUpgradeChanged();
				break;
			}
		}
		if ( !Ready ) return;
		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
		{
			var feet = WorldTransform.PointToLocal( player.WorldPosition );
			if ( feet.z is < 10 or > 16 || feet.WithZ( 0 ).LengthSquared > 24 * 24 ) continue;
			if ( Npcs.HealthOf( player.GameObject ) is { Health: <= 0 } || !TrySend( player ) ) continue;
			Recharge = Partner.Recharge = Level switch { 1 => 10, 2 => 5, _ => 3 };
			break;
		}
	}

	protected override void OnUpgradeChanged()
	{
		if ( Partner.IsValid() ) Partner.SetUpgrade( Level, UpgradeMetal );
	}

	bool TrySend( PlayerController player )
	{
		var destination = Partner.WorldPosition + Vector3.Up * 13;
		var radius = player.BodyRadius;
		var hull = new BBox( new Vector3( -radius, -radius, 0 ), new Vector3( radius, radius, player.BodyHeight ) );
		var check = Scene.Trace.Ray( destination, destination + Vector3.Up ).Size( hull )
			.IgnoreGameObjectHierarchy( player.GameObject ).WithoutTags( "trigger", "projectile" ).Run();
		if ( check.Hit || check.StartedSolid ) return false;

		TeleportTrigger.MoveActor( player.GameObject, destination, Partner.WorldRotation, turn: true, stop: true );
		PlaySound( "Building_Teleporter.Send" );
		Partner.PlaySound( "Building_Teleporter.Receive" );
		Flash( EyePosition, Partner.EyePosition );
		return true;
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	static void Flash( Vector3 from, Vector3 to )
	{
		if ( Application.IsDedicatedServer ) return;
		MountedEffects.Spawn( "teleporter_flash", new Transform( from ), "tf2" );
		MountedEffects.Spawn( "teleporter_flash", new Transform( to ), "tf2" );
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( Application.IsDedicatedServer || _spinning == Ready ) return;
		_spinning = Ready;
		_spin?.Stop();
		if ( _effect.IsValid() ) ITemporaryEffect.DisableLoopingEffects( _effect );
		if ( !_spinning ) return;
		if ( Sounds.Sound( $"Building_Teleporter.SpinLevel{Level}", "tf2" ) is { } spin ) _spin = GameObject.PlaySound( spin );
		if ( Sounds.Sound( "Building_Teleporter.Ready", "tf2" ) is { } ready ) GameObject.PlaySound( ready );
		_effect = MountedEffects.Attach( $"teleporter_{(Blue ? "blue" : "red")}_{(Exit ? "exit" : "entrance")}_level{Level}", GameObject, "tf2" );
	}

	protected override void AnimateActive()
	{
		var ready = Ready;
		var clip = ready ? "running" : "ref";
		if ( _animation.Current != clip )
		{
			_animation.Play( clip );
			Renderer.SetBodyGroup( "teleporter_blur", ready ? 1 : 0 );
			Renderer.SetBodyGroup( "teleporter_direction", ready && !Exit ? 1 : 0 );
		}
		if ( ready && !Exit )
			_animation.SetPoseParameter( "direction", Rotation.LookAt( WorldRotation.Inverse * (Partner.WorldPosition - WorldPosition) ).Yaw() );
	}

	protected override void OnDestroy()
	{
		_spin?.Stop();
		base.OnDestroy();
	}
}
