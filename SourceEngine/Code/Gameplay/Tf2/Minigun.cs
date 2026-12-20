namespace Source1.Tf2;

[Title( "Minigun" )]
[Category( "Team Fortress 2" )]
public sealed class Minigun : Gun, Component.IDamageable.IEvents, PlayerController.IEvents
{
	public enum SpinState { Idle, WindUp, Spinning, Firing, Empty }

	[Sync] SpinState State { get; set; }
	SpinState _presented;
	BaseWeaponModel _model;
	SkinnedModelRenderer _renderer;
	SoundHandle _sound;
	GameObject _flash, _brass, _barrel;
	Rotation _barrelRest;
	readonly AnimationPlayer _worldAnimation = new();
	static readonly (string, bool)[] WorldSequences = [("idle", true), ("spool_up", false), ("fire_loop", true), ("spool_down", false)];
	float _barrelSpeed, _barrelAngle;
	int _tracerCount;
	TimeSince _spinning;
	TimeUntil _ringAt;
	float _ammoDrain;

	[Property] public float WindUpTime { get; set; } = 0.75f;
	[Property] public string Prefix { get; set; } = "";
	[Property] public string SoundSet { get; set; } = "Weapon_Minigun";
	string Variant => (Setup.Data as WeaponData)?.Item?.Name;
	bool SpunUp => State is SpinState.Spinning or SpinState.Firing;
	internal bool Deployed => State != SpinState.Idle;
	internal void ReleaseTrigger() => State = SpinState.Idle;

	internal override bool ShouldPlayIdle => State == SpinState.Idle;
	internal override IEnumerable<(string Name, bool Loop)> AdditionalViewSequences =>
		[(Prefix + "fire", true), (Prefix + "spool_up", false), (Prefix + "spool_idle", true), (Prefix + "spool_down", false)];
	public override void PrimaryAttack() => Spin( true );
	public override bool CanSecondaryAttack() => !IsDeploying && NextSecondaryFire <= 0;
	public override void SecondaryAttack() => Spin( false );
	public override void DryFire() => Spin( true );

	void PlayerController.IEvents.PreInput()
	{
		if ( !IsActive || State == SpinState.Idle ) return;
		Input.AnalogMove = Input.AnalogMove.ClampLength( Variant == "brass_beast" ? 0.18f : 0.46f );
		Input.Clear( "jump" );
	}

	protected override void Think()
	{
		base.Think();
		if ( State != SpinState.Idle && !Input.Down( "attack1" ) && !Input.Down( "attack2" ) && NextPrimaryFire <= 0 )
			State = SpinState.Idle;

		if ( !SpunUp || Variant != "huo_long_heater" ) return;
		_ammoDrain += Time.Delta * 4;
		if ( _ammoDrain < 1 ) return;
		var cost = (int)_ammoDrain;
		_ammoDrain -= cost;
		if ( !TakePrimaryAmmo( cost ) || !HasPrimaryAmmo() ) State = SpinState.Empty;
	}

	void Spin( bool fire )
	{
		if ( IsDeploying ) return;
		if ( State == SpinState.Idle )
		{
			State = SpinState.WindUp;
			SetNextFire( WindUpTime );
			return;
		}
		if ( !SpunUp ) _spinning = 0;
		State = IsHeld && !HasPrimaryAmmo() ? SpinState.Empty : fire ? SpinState.Firing : SpinState.Spinning;
		SetNextFire( PrimaryDelay );
		if ( State == SpinState.Firing && (!IsHeld || TakePrimaryAmmo()) )
			ShootEffects( FireVolley( Ballistics.Pellets ) );
	}

	// The first second at speed improves accuracy and damage, even when holding secondary fire.
	protected override SceneTraceResult[] TraceVolley( int count, Vector2 spread )
	{
		var elapsed = (float)_spinning;
		var damage = Ballistics.Damage * elapsed.Remap( 0.2f, 1, 0.5f, 1 );
		return TraceVolley( count, spread * elapsed.Remap( 0, 1, 1.5f, 1 ), damage, 1 );
	}

	void IDamageable.IEvents.OnDamaging( IDamageable.DamageEvent hit )
	{
		if ( !Networking.IsHost || !IsActive ) return;
		if ( Variant == "huo_long_heater" && hit.DamageInfo.Weapon == GameObject && hit.DamageInfo.Tags.Has( DamageTags.Bullet )
			&& hit.Victim.GetComponent<Afterburn>() is { Burning: true } )
			hit.AcceptedDamage *= 1.25f;
		if ( SpunUp && hit.Victim == Attacker && Variant is ("natascha" or "brass_beast")
			&& Npcs.HealthOf( Attacker ) is { } health && health.Health < health.MaxHealth * 0.5f )
			hit.AcceptedDamage *= 0.8f;
	}

	void IDamageable.IEvents.OnDamaged( IDamageable.DamageEvent hit )
	{
		if ( !Networking.IsHost || hit.DamageInfo.Weapon != GameObject || hit.AcceptedDamage <= 0 || Variant != "natascha" ) return;
		if ( hit.Victim.GetComponent<PlayerController>() is not { } player ) return;
		var slow = player.GetComponent<NataschaSlow>();
		if ( !slow.IsValid() )
		{
			slow = player.AddComponent<NataschaSlow>();
			player.GameObject.Network.Refresh( slow );
		}
		slow.Apply( player.WorldPosition.Distance( Attacker.WorldPosition ).Remap( 512, 1536, 0.5f, 0.7f ) );
	}

	protected override void OnFixedUpdate()
	{
		base.OnFixedUpdate();
		if ( !Networking.IsHost || Variant != "huo_long_heater" ) return;
		if ( !SpunUp || !IsActive || !HasOwner ) { _ringAt = 0.5f; return; }
		if ( _ringAt > 0 ) return;
		_ringAt = 0.5f;
		var origin = Owner.WorldPosition;
		RingOfFire( origin );
		var seen = new HashSet<GameObject>();
		foreach ( var obj in Scene.FindInPhysics( new Sphere( origin, 135 ) ) )
		{
			var target = obj.GetComponentInParent<PlayerController>()?.GameObject
				?? obj.GetComponentInParent<Sandbox.Npcs.BaseNpc>()?.GameObject;
			if ( !target.IsValid() || target == Attacker || !seen.Add( target ) || target.WorldPosition.z > origin.z + 32 ) continue;
			if ( Npcs.HealthOf( target ) is not { Health: > 0 } health ) continue;
			var end = Npcs.CapturePoint( target );
			if ( Scene.Trace.Ray( origin + Vector3.Up * 32, end ).IgnoreGameObjectHierarchy( Attacker )
				.IgnoreGameObjectHierarchy( target ).WithoutTags( "trigger" ).Run().Hit ) continue;
			var damage = new DamageInfo( 12, Attacker, GameObject ) { Origin = origin, Position = end };
			damage.Tags.Add( DamageTags.Burn );
			health.OnDamage( damage );
			Afterburn.Ignite( target, this, 4 );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void RingOfFire( Vector3 origin )
	{
		if ( Application.IsDedicatedServer ) return;
		var particle = WeaponModel is Source1.ViewModel ? "heavy_ring_of_fire_fp" : "heavy_ring_of_fire";
		MountedEffects.Spawn( particle, new Transform( origin ), "tf2" );
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( Application.IsDedicatedServer ) return;
		var model = WeaponModel;
		if ( !model.IsValid() || !model.Renderer.IsValid() || !model.Renderer.Model.IsValid() ) return;
		var renderer = (model as ViewModel)?.MergedRenderer ?? model.Renderer;
		if ( !renderer.IsValid() || !renderer.Model.IsValid() ) return;
		// Tomislav and the Heater have muzzle and brass attachments but no rotating barrel.
		var barrel = renderer.Model.Bones.GetBone( "barrel" );
		var world = barrel is not null && model is not Source1.ViewModel && _worldAnimation.Ensure( renderer, WorldSequences, "idle" );
		if ( world )
		{
			if ( State == SpinState.Idle && _worldAnimation.Current == "spool_down" && _worldAnimation.Finished )
				_worldAnimation.Play( "idle" );
			_worldAnimation.Tick();
		}
		var wasSpinning = _barrelSpeed > 0;
		_barrelSpeed = _barrelSpeed.Approach( State == SpinState.Idle ? 0 : 20, 6 * Time.Delta );
		if ( wasSpinning && _barrelSpeed == 0 ) _sound?.Stop();
		_barrelAngle = (_barrelAngle + _barrelSpeed.RadianToDegree() * Time.Delta) % 360;
		if ( barrel is not null && (_renderer != renderer || !_barrel.IsValid()) )
		{
			ReleaseBarrel();
			renderer.CreateBoneObjects = true;
			_barrel = renderer.GetBoneObject( barrel.Name );
			if ( _barrel.IsValid() )
			{
				// A newly merged bone can still have the previous frame's lens scale baked into its pose.
				var rest = barrel.Parent?.LocalTransform.ToLocal( barrel.LocalTransform ) ?? barrel.LocalTransform;
				_barrel.LocalTransform = rest;
				_barrelRest = rest.Rotation;
				_barrel.Flags |= GameObjectFlags.ProceduralBone;
			}
		}
		if ( _barrel.IsValid() ) _barrel.LocalRotation = _barrelRest * Rotation.FromYaw( _barrelAngle );
		if ( _presented == State && _model == model && _renderer == renderer ) return;
		var changed = _presented != State;
		_presented = State;
		_model = model;
		_renderer = renderer;
		if ( changed )
		{
			_sound?.Stop();
			var role = State switch
			{
				SpinState.WindUp => "WindUp", SpinState.Spinning => "Spin", SpinState.Firing => "Fire",
				SpinState.Empty => "ClipEmpty", _ => "WindDown"
			};
			var sound = Sounds.Sound( $"{SoundSet}.{role}", "tf2" );
			if ( State == SpinState.Empty ) sound ??= Sounds.WeaponSound( this, "empty" );
			if ( sound is not null ) _sound = Sounds.PlayWeaponSound( this, sound );
		}

		StopEmission();
		if ( State == SpinState.Firing )
		{
			_flash = MountedEffects.Attach( "muzzle_minigun_constant", MuzzleEffectAnchor, "tf2" );
			var eject = renderer.GetAttachmentObject( "eject_brass" );
			if ( eject.IsValid() )
			{
				if ( model is ViewModel firstPerson ) eject = firstPerson.EffectAnchor( eject );
				_brass = MountedEffects.Attach( "eject_minigunbrass", eject, "tf2" );
			}
		}
		if ( model is ViewModel view && (State != SpinState.Idle || changed) )
			view.PlaySequence( Prefix + (State switch { SpinState.Idle => "spool_down", SpinState.WindUp => "spool_up",
				SpinState.Firing => "fire", _ => "spool_idle" }) );
		else if ( world ) _worldAnimation.Play( State switch { SpinState.Idle => changed ? "spool_down" : "idle",
			SpinState.WindUp => "spool_up", _ => "fire_loop" }, blend: true );
	}

	void ReleaseBarrel()
	{
		if ( _barrel.IsValid() )
		{
			_barrel.LocalRotation = _barrelRest;
			_barrel.Flags &= ~GameObjectFlags.ProceduralBone;
		}
		_barrel = null;
	}

	void StopEmission()
	{
		if ( _flash.IsValid() ) ITemporaryEffect.DisableLoopingEffects( _flash );
		if ( _brass.IsValid() ) ITemporaryEffect.DisableLoopingEffects( _brass );
		_flash = _brass = null;
	}

	protected override void OnShootEffects( ShotEffect shot )
	{
		if ( !Application.IsDedicatedServer )
		{
			OnShootImpact( shot );
			if ( (_tracerCount++ & 1) == 0 ) DrawTracer( shot.Origin ?? WorldPosition, shot.HitPosition );
		}
		if ( !shot.NoEvents ) PostWeaponEvent( WeaponEvents.Attack );
	}

	protected override void OnHolstered()
	{
		if ( GameObject.Enabled ) StopSpinning();
		base.OnHolstered();
	}

	protected override void OnDisabled()
	{
		StopSpinning();
		base.OnDisabled();
	}

	void StopSpinning()
	{
		if ( !IsProxy ) State = SpinState.Idle;
		_presented = SpinState.Idle;
		ReleaseBarrel();
		_model = null;
		_renderer = null;
		_barrelSpeed = _barrelAngle = 0;
		_worldAnimation.Dispose();
		_sound?.Stop();
		StopEmission();
	}
}

[Hide]
public sealed class NataschaSlow : Component, PlayerController.IEvents
{
	[Sync( SyncFlags.FromHost )] TimeUntil Until { get; set; }
	[Sync( SyncFlags.FromHost )] float Speed { get; set; }

	internal void Apply( float speed )
	{
		Until = 0.5f;
		Speed = speed;
	}

	void PlayerController.IEvents.PreInput()
	{
		if ( Until > 0 ) Input.AnalogMove = Input.AnalogMove.ClampLength( Speed );
	}
}
