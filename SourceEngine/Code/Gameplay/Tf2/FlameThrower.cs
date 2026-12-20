namespace Source1.Tf2;

[Title( "Flame Thrower" )]
[Category( "Team Fortress 2" )]
public sealed class FlameThrower : Gun, Component.IDamageable.IEvents
{
	[Property] public int AirblastCost { get; set; } = 20;
	[Property] public string FlameParticle { get; set; } = "flamethrower";
	[Property] public string SoundSet { get; set; }
	[Sync] bool Firing { get; set; }
	internal bool Deployed => Firing;
	internal void StopFlames() => Firing = false;
	[Sync( SyncFlags.FromHost )] float Rage { get; set; }
	[Sync( SyncFlags.FromHost )] TimeUntil CritsUntil { get; set; }
	string Variant => (Setup.Data as WeaponData)?.Item?.Name;
	float _ammoUse;

	GameObject _muzzle, _flames;
	SoundHandle _start, _loop, _hit;
	TimeSince _sinceIgnition;
	TimeUntil _hitting;
	bool _playing, _critical;
	string _particle;

	public override void DrawHud( Painter painter, Vector2 crosshair )
	{
		base.DrawHud( painter, crosshair );
		if ( Variant == "phlogistinator" )
			ChargeMeter.Draw( painter, crosshair, CritsUntil > 0 ? (float)CritsUntil / 10 : Rage, CritsUntil > 0 || Rage >= 1 );
	}

	internal override IEnumerable<(string Name, bool Loop)> AdditionalViewSequences => [("ft_fire", true), ("ft_alt_fire", false)];
	internal override bool ShouldPlayIdle => !Firing;

	internal override string ViewTransition( WeaponClips clips, string current, AnimationPlayer player, bool reloading )
	{
		if ( Firing ) return current == "ft_fire" ? null : "ft_fire";
		return current == "ft_fire" ? clips.Idle : null;
	}

	protected override void Think()
	{
		base.Think();
		if ( Firing && NextPrimaryFire <= 0 && (!Input.Down( "attack1" ) || !HasPrimaryAmmo()) ) Firing = false;
	}

	public override void PrimaryAttack()
	{
		// TF2 consumes fuel at 14 units per second independently of flame emission frequency.
		if ( IsHeld )
		{
			if ( !HasPrimaryAmmo() ) return;
			_ammoUse += 14 * PrimaryDelay;
			if ( _ammoUse >= 1 && !TakePrimaryAmmo( (int)_ammoUse ) ) return;
			_ammoUse -= (int)_ammoUse;
		}
		Firing = true;
		TimeSinceShoot = 0;
		var aim = AimRay;
		if ( SourceWaterMap.IsUnderwater( Scene, aim.Position ) ) return;

		// Each puff deals one interval of the script's damage per second and passes through characters.
		var trace = BulletTrace( aim, 350, 12 );
		var hit = trace.Run();
		while ( hit.Hit && hit.GameObject?.GetComponentInParent<IDamageable>() is Component victim )
		{
			var passThrough = Npcs.IsCharacter( victim.GameObject );
			if ( passThrough ) _hitting = 0.2f;
			trace = trace.IgnoreGameObjectHierarchy( victim.GameObject );
			ShootBullet( hit, Ballistics.Damage * PrimaryDelay, 0, [DamageTags.Burn], hitboxTags: false );
			if ( !passThrough ) break;
			hit = trace.Run();
		}
	}

	void IDamageable.IEvents.OnDamaging( IDamageable.DamageEvent hit )
	{
		if ( hit.DamageInfo.Weapon != GameObject || hit.DamageInfo.Tags.Has( "afterburn" ) || !Npcs.IsCharacter( hit.Victim ) ) return;
		var behind = Variant == "backburner" && hit.Victim.WorldRotation.Forward.Dot( (hit.Victim.WorldPosition - Attacker.WorldPosition).Normal ) > 0.8f;
		if ( behind || CritsUntil > 0 ) hit.AcceptedDamage *= 3;
	}

	void IDamageable.IEvents.OnDamaged( IDamageable.DamageEvent hit )
	{
		if ( !Networking.IsHost || hit.DamageInfo.Weapon != GameObject || hit.AcceptedDamage <= 0 || !Npcs.IsCharacter( hit.Victim ) ) return;
		if ( Variant == "phlogistinator" && CritsUntil <= 0 )
			Rage = System.Math.Min( 1, Rage + hit.AcceptedDamage / 300 );
		if ( !hit.DamageInfo.Tags.Has( "afterburn" ) )
			Afterburn.Ignite( hit.Victim, this, 4, Variant == "degreaser" ? 1 : 4 );
	}

	public override bool CanSecondaryAttack() => !IsDeploying && NextSecondaryFire <= 0
		&& (Variant == "phlogistinator" ? Rage >= 1 : AirblastCost > 0 && (!IsHeld || Ammo1 >= AirblastCost));

	public override void SecondaryAttack()
	{
		if ( Variant == "phlogistinator" )
		{
			ActivateRage();
			return;
		}
		if ( AirblastCost <= 0 || IsHeld && !TakePrimaryAmmo( AirblastCost ) ) return;
		Firing = false;
		SetNextPrimaryFire( 1 );
		SetNextSecondaryFire( 0.75f );
		Blast( AimRay );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	void ActivateRage()
	{
		if ( !IsActive || Rage < 1 ) return;
		Rage = 0;
		CritsUntil = 10;
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	void Blast( Ray aim ) => Airblast( this, aim );

	internal static void Airblast( Weapon weapon, Ray aim )
	{
		if ( !weapon.IsActive || !weapon.HasOwner ) return;
		if ( weapon.IsProxy ) aim = weapon.Owner.EyeTransform.ForwardRay;
		var scene = weapon.Scene;
		var attacker = weapon.AttackInstigator;

		bool InBlast( GameObject target, Vector3 point )
		{
			var offset = point - aim.Position;
			if ( offset.Length > 185 || offset.Normal.Dot( aim.Forward ) < 0.819f ) return false;
			return !scene.Trace.Ray( aim.Position, point ).IgnoreGameObjectHierarchy( attacker )
				.IgnoreGameObjectHierarchy( target ).WithoutTags( "trigger", "projectile" ).Run().Hit;
		}

		var seen = new HashSet<GameObject>();
		foreach ( var obj in scene.FindInPhysics( new Sphere( aim.Position, 185 ) ) )
		{
			var body = obj.GetComponentInParent<Rigidbody>();
			var target = obj.GetComponentInParent<PlayerController>()?.GameObject
				?? obj.GetComponentInParent<Sandbox.Npcs.BaseNpc>()?.GameObject ?? body?.GameObject;
			if ( !target.IsValid() || target == attacker || !seen.Add( target ) || target.GetComponent<Projectile>().IsValid() ) continue;
			if ( !InBlast( target, Npcs.CapturePoint( target ) ) ) continue;
			if ( Npcs.IsCharacter( target ) ) Npcs.Knockback( target, aim.Forward * 600 + Vector3.Up * 100 );
			else if ( body is { MotionEnabled: true } ) body.Velocity += aim.Forward * 600;
		}

		// Swept rockets have no physics body, so they won't be in the overlap above.
		var deflected = false;
		foreach ( var projectile in scene.GetAllComponents<Projectile>() )
		{
			if ( projectile.Attacker == attacker || !InBlast( projectile.GameObject, projectile.WorldPosition ) ) continue;
			var body = projectile.GetComponent<Rigidbody>();
			var speed = (body.IsValid() ? body.Velocity : projectile.Velocity).Length;
			if ( speed < 1 ) continue;
			deflected = true;
			projectile.Attacker = attacker;
			projectile.LaunchIgnoreRoot = attacker;
			projectile.Velocity = aim.Forward * speed;
			if ( body.IsValid() ) body.Velocity = projectile.Velocity;
		}
		BlastEffects( weapon, deflected );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	static void BlastEffects( Weapon weapon, bool deflected )
	{
		if ( Application.IsDedicatedServer || !weapon.IsValid() ) return;
		(weapon.WeaponModel as ViewModel)?.PlaySequence( "ft_alt_fire" );
		var cue = deflected ? "Weapon_FlameThrower.AirBurstAttackDeflect" : "Weapon_FlameThrower.AirBurstAttack";
		if ( Sounds.Sound( cue, "tf2" ) is { } sound ) Sounds.PlayWeaponSound( weapon, sound );
		MountedEffects.Attach( "pyro_blast", weapon.WeaponModel?.MuzzleGameObject, "tf2" );
	}

	SoundHandle Play( string role, string variant = null )
	{
		var sound = variant is not null && SoundSet is not null ? Sounds.Sound( $"{SoundSet}.{variant}", "tf2" ) : null;
		sound ??= Sounds.WeaponSound( this, role );
		return sound is null ? null : Sounds.PlayWeaponSound( this, sound );
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( Application.IsDedicatedServer || !IsActive ) return;
		var critical = CritsUntil > 0;
		UpdateAudio( critical );
		// The pilot stays on the nozzle. The flame stream travels into the world.
		var muzzle = Firing ? WeaponModel?.MuzzleGameObject : MuzzleEffectAnchor;
		var effect = FlameEffect( critical );
		if ( _muzzle == muzzle && _particle == effect ) return;
		if ( _flames.IsValid() ) ITemporaryEffect.DisableLoopingEffects( _flames );
		_flames = muzzle.IsValid() ? MountedEffects.Attach( effect, muzzle, "tf2" ) : null;
		_muzzle = muzzle;
		_particle = effect;
	}

	string FlameEffect( bool critical )
	{
		if ( !Firing ) return Variant switch
		{
			"rainblower" => "flamethrower_pilot_rainbow",
			"phlogistinator" => "drg_phlo_idle",
			_ => "flamethrower_pilot"
		};

		var pyro = Holder as Character;
		var eye = pyro?.EyePosition ?? Owner?.EyeTransform.Position;
		if ( eye.HasValue && SourceWaterMap.IsUnderwater( Scene, eye.Value ) ) return "flamethrower_underwater";
		if ( critical ) return "drg_phlo_stream_crit";
		return FlameParticle == "flamethrower" && pyro is { Blue: true } ? "flamethrower_blue" : FlameParticle;
	}

	void UpdateAudio( bool critical )
	{
		if ( Firing && _hitting > 0 )
		{
			if ( _hit is null && Sounds.Sound( Variant == "rainblower" ? "Weapon_Rainblower.FireHit" : "Weapon_FlameThrower.FireHit", "tf2" ) is { } sound )
				_hit = Sounds.PlayWeaponSound( this, sound );
		}
		else if ( _hit is not null )
		{
			_hit.Stop();
			_hit = null;
		}

		if ( _playing == Firing && _critical == critical && _loop is not null )
		{
			if ( _start is not null )
			{
				// The start and sustain tracks overlap for the first 3.5 seconds.
				var fade = ((float)_sinceIgnition / 3.5f).Clamp( 0, 1 );
				_loop.Volume = fade;
				_start.Volume = 1 - fade;
				if ( fade >= 1 ) _start = null;
			}
			return;
		}
		_critical = critical;
		_start?.Stop();
		_start = null;
		_loop?.Stop();
		if ( _playing && !Firing ) Play( "special3", Variant == "degreaser" ? "FireEnd" : "WindDown" );
		if ( Firing )
		{
			if ( !_playing )
			{
				PostWeaponEvent( WeaponEvents.Attack );
				_start = Play( "single_shot" );
				_sinceIgnition = 0;
			}
			_loop = critical ? Play( "burst", "FireLoopCrit" ) : Play( "special1", "FireLoop" );
			if ( _start is not null && _loop is not null ) _loop.Volume = 0;
		}
		else _loop = Play( "special2", "PilotLoop" );
		_playing = Firing;
	}

	protected override void OnHolstered()
	{
		// Dropping the active weapon keeps it enabled in the world.
		if ( GameObject.Enabled ) StopFiring();
		base.OnHolstered();
	}

	protected override void OnDisabled()
	{
		StopFiring();
		base.OnDisabled();
	}

	void StopFiring()
	{
		if ( !IsProxy ) Firing = false;
		if ( _flames.IsValid() ) ITemporaryEffect.DisableLoopingEffects( _flames );
		_flames = _muzzle = null;
		_particle = null;
		_playing = _critical = false;
		_start?.Stop();
		_loop?.Stop();
		_hit?.Stop();
		_hit = _start = _loop = null;
	}
}
