using System;

namespace Source1.Tf2;

public enum Tool
{
	Sapper, Wrangler, Lunch, Drink, Banner, Parachute, Thruster, Grapple
}

[Title( "Equipment" )]
[Category( "Team Fortress 2" )]
public sealed class Equipment : Gun
{
	[Property] public Tool ActionType { get; set; }
	string Variant => (Setup.Data as WeaponData)?.Item?.Name;

	[Sync] internal bool Firing { get; private set; }
	[Sync] internal bool Rockets { get; private set; }
	[Sync] bool Gliding { get; set; }
	[Sync] bool HookedFlesh { get; set; }
	[Sync] Vector3? Hook { get; set; }
	[Sync( SyncFlags.FromHost )] TimeUntil NextUse { get; set; }
	[Sync( SyncFlags.FromHost )] TimeUntil FullFuel { get; set; }
	bool _gliding;
	bool _latched;
	SoundHandle _reel, _impactLoop;
	LineRenderer _rope;
	SpriteRenderer _dot;
	Plate _plate;

	float Cooldown => ActionType switch
	{
		Tool.Grapple => 0.5f,
		Tool.Parachute => 0.3f,
		Tool.Lunch => Variant is "dalokohs_bar" or "fishcake" or "second_banana" ? 10 : 30,
		Tool.Drink => 22,
		Tool.Banner => 20,
		Tool.Thruster => 1.2f,
		_ => 1
	};

	internal override IEnumerable<(string Name, bool Loop)> AdditionalViewSequences => ActionType switch
	{
		Tool.Wrangler => [("wgl_reload_start", false), ("wgl_reload_loop", true), ("wgl_reload_end", false)],
		Tool.Lunch => [("throw_fire", false)],
		_ => base.AdditionalViewSequences
	};
	internal override bool ShouldPlayIdle => !Firing && base.ShouldPlayIdle;

	internal override string ViewTransition( WeaponClips clips, string current, AnimationPlayer player, bool reloading )
	{
		if ( ActionType != Tool.Wrangler ) return base.ViewTransition( clips, current, player, reloading );
		if ( !Firing ) return current is "wgl_reload_start" or "wgl_reload_loop" ? "wgl_reload_end" : null;
		if ( current == "wgl_reload_start" ) return player.Finished ? "wgl_reload_loop" : null;
		return current == "wgl_reload_loop" ? null : "wgl_reload_start";
	}

	bool Ready => NextUse <= 0 && FullFuel <= 15;
	public override bool CanPrimaryAttack() => Ready && base.CanPrimaryAttack();
	public override bool HasSecondaryAmmo() => ActionType is Tool.Lunch or Tool.Wrangler or Tool.Thruster;
	public override bool CanSecondaryAttack() => HasSecondaryAmmo() && !IsDeploying && NextSecondaryFire <= 0 && Ready;
	public override void SecondaryAttack() => Use( true );
	public override void PrimaryAttack() => Use( false );

	public override void DrawHud( Painter painter, Vector2 crosshair )
	{
		base.DrawHud( painter, crosshair );
		if ( ActionType == Tool.Thruster )
			ChargeMeter.Draw( painter, crosshair, 1 - Math.Max( 0, (float)FullFuel ) / 30, Ready );
		else if ( NextUse > 0 && Cooldown > 1 )
			ChargeMeter.Draw( painter, crosshair, 1 - (float)NextUse / Cooldown, false );
	}

	void Use( bool secondary )
	{
		if ( !HasOwner ) return;
		// The player simulates their own movement. Damage, buildings and buffs belong to the host.
		switch ( ActionType )
		{
			case Tool.Wrangler:
				if ( secondary ) Rockets = true;
				else Firing = true;
				return;
			case Tool.Grapple:
				if ( Hook.HasValue ) return;
				var hook = Trace( 2000 );
				if ( !hook.Hit || hook.HasTag( "source1_sky" ) ) return;
				HookedFlesh = hook.GameObject.IsValid() && LaunchedRound.Character( hook.GameObject ).IsValid();
				Hook = hook.EndPosition;
				break;
			case Tool.Parachute:
				if ( Owner.IsOnGround ) return;
				Gliding = !Gliding;
				break;
			case Tool.Thruster:
				if ( Owner.Body.IsValid() )
					Owner.Body.Velocity = AimRay.Forward.WithZ( 0 ).Normal * (secondary ? -550 : 550) + Vector3.Up * 450;
				break;
		}
		SetNextFire( Cooldown );
		Activate( secondary );
	}

	SceneTraceResult Trace( float range ) => Scene.Trace.Ray( IsProxy ? Owner.EyeTransform.ForwardRay : AimRay, range )
		.IgnoreGameObjectHierarchy( Owner.GameObject ).WithoutTags( "trigger" ).Run();

	internal Vector3 AimPoint() => Trace( 8192 ).EndPosition;

	[Rpc.Host( NetFlags.OwnerOnly )]
	void Activate( bool secondary )
	{
		if ( !HasOwner || !IsActive || !Ready || (secondary && !HasSecondaryAmmo()) ) return;
		NextUse = Cooldown;
		var origin = Owner.WorldPosition + Vector3.Up * 36;
		switch ( ActionType )
		{
			case Tool.Sapper:
				if ( Trace( 110 ).GameObject?.GetComponentInParent<Building>()?.Sap( Owner, Variant ) != true )
					Play( "Player.UseDeny", origin );
				break;
			case Tool.Drink:
				EquipmentEffects.Apply( Owner, ActionType, Variant );
				break;
			case Tool.Lunch:
				if ( secondary ) TossLunch();
				else EquipmentEffects.Apply( Owner, ActionType, Variant );
				break;
			case Tool.Banner:
				foreach ( var player in Scene.GetAllComponents<PlayerController>() )
					if ( player.WorldPosition.Distance( Owner.WorldPosition ) < 450 )
						EquipmentEffects.Apply( player, ActionType, Variant );
				Play( Variant switch
				{
					"concheror" => "Samurai.Conch",
					"battalions_backup" => "Weapon_BattalionsBackup.HornRed",
					_ => "Weapon_BuffBanner.HornRed"
				}, origin );
				break;
			case Tool.Thruster:
				// Two launches per full tank, with each half recharging in fifteen seconds.
				FullFuel = Math.Max( 0, (float)FullFuel ) + 15;
				foreach ( var player in Scene.GetAllComponents<PlayerController>() )
					if ( player.WorldPosition.Distance( Owner.WorldPosition ) < 150 )
						player.GetComponent<Afterburn>()?.Extinguish();
				Play( "Weapon_RocketPack.BoostersFire", origin, "rocketpack_exhaust_launch" );
				break;
			case Tool.Grapple:
				Play( "WeaponGrapplingHook.Shoot", origin );
				break;
		}
		AttackAnimation( secondary );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void AttackAnimation( bool secondary )
	{
		if ( secondary && ActionType == Tool.Lunch && WeaponModel is ViewModel view ) view.PlaySequence( "throw_fire" );
		else WeaponModel?.OnAttack();
		PostWeaponEvent( WeaponEvents.Attack );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	internal static void Play( string name, Vector3 point, string particle = null )
	{
		if ( Application.IsDedicatedServer ) return;
		if ( Sounds.Sound( name, "tf2" ) is { } sound ) Sound.Play( sound, point );
		if ( particle is not null ) MountedEffects.Spawn( particle, new Transform( point ), "tf2" );
	}

	void TossLunch()
	{
		if ( _plate.IsValid() ) _plate.GameObject.Destroy();
		var model = Variant switch
		{
			"dalokohs_bar" => "models/workshop/weapons/c_models/c_chocolate/plate_chocolate.mdl",
			"fishcake" => "models/workshop/weapons/c_models/c_fishcake/plate_fishcake.mdl",
			"buffalo_steak_sandvich" => "models/workshop/weapons/c_models/c_buffalo_steak/plate_buffalo_steak.mdl",
			"second_banana" => "models/items/banana/plate_banana.mdl",
			"robo_sandvich" => "models/items/plate_robo_sandwich.mdl",
			_ => "models/items/plate.mdl"
		};
		var velocity = (Owner.EyeTransform.Forward + Vector3.Up * 0.18f).Normal * 500;
		_plate = Projectile.Spawn<Plate>( Owner.GameObject, "tf2", Trace( 32 ).EndPosition, velocity,
			0, 0, model, weapon: this, rotation: Rotation.FromYaw( Owner.EyeAngles.yaw ) );
		_plate.Fraction = Variant is "dalokohs_bar" or "fishcake" or "second_banana" ? 0.205f : 0.5f;
	}

	protected override void Think()
	{
		base.Think();
		if ( Firing && !Input.Down( "attack1" ) ) Firing = false;
		if ( Rockets && !Input.Down( "attack2" ) ) Rockets = false;
		if ( !HasOwner || !Owner.Body.IsValid() )
		{
			if ( Hook.HasValue ) Hook = null;
			return;
		}
		var body = Owner.Body;
		if ( Hook is { } hook )
		{
			var pull = hook - AimRay.Position;
			if ( Input.Down( "attack1" ) && pull.Length > 36 ) body.Velocity = pull.Normal * 850;
			else Hook = null;
		}
		if ( !Gliding ) return;
		if ( Owner.IsOnGround ) Gliding = false;
		else if ( body.Velocity.z < -112 ) body.Velocity = body.Velocity.WithZ( -112 );
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( Application.IsDedicatedServer ) return;
		if ( ActionType == Tool.Grapple )
		{
			if ( IsActive && HasOwner && Hook is { } point ) UpdateGrapple( point );
			else StopGrapple( release: true );
			return;
		}
		if ( !IsActive || !HasOwner ) return;
		if ( ActionType == Tool.Wrangler )
		{
			if ( !_dot.IsValid() ) _dot = MountedEffects.AddSprite( GameObject, "effects/sniperdot_red", "tf2" );
			if ( !_dot.IsValid() ) return;
			var hit = Trace( 8192 );
			_dot.WorldPosition = hit.EndPosition + hit.Normal;
			MountedEffects.SetSprite( _dot, hit.Hit ? 0.08f : 0, 255 );
		}
		if ( _gliding != Gliding )
		{
			_gliding = Gliding;
			LocalSound( Gliding ? "Parachute_open" : "Parachute_close" );
		}
	}

	void UpdateGrapple( Vector3 point )
	{
		if ( !_latched )
		{
			_latched = true;
			var impact = HookedFlesh ? "WeaponGrapplingHook.ImpactFlesh" : "WeaponGrapplingHook.ImpactDefault";
			if ( Sounds.Sound( impact, "tf2" ) is { } hit ) Sound.Play( hit, point );
			if ( HookedFlesh && Sounds.Sound( "WeaponGrapplingHook.ImpactFleshLoop", "tf2" ) is { } loop )
				_impactLoop = Sound.Play( loop, point );
			if ( Sounds.Sound( "WeaponGrapplingHook.ReelStart", "tf2" ) is { } reel )
				_reel = Sounds.PlayWeaponSound( this, reel );
		}
		if ( !_rope.IsValid() ) _rope = MountedEffects.AddBeam( GameObject, "cable/cable_red", "tf2" );
		if ( _rope.IsValid() ) MountedEffects.SetBeam( _rope, Projectile.LaunchOrigin( this ), point, 2, 255 );
	}

	void StopGrapple( bool release = false )
	{
		if ( !_latched ) return;
		_latched = false;
		if ( _rope.IsValid() ) _rope.GameObject.Destroy();
		_rope = null;
		// ReelStop is a separate one-shot. It does not stop either of the looping waves.
		_reel?.Stop();
		_impactLoop?.Stop();
		_reel = _impactLoop = null;
		if ( release ) LocalSound( "WeaponGrapplingHook.ReelStop" );
	}

	void LocalSound( string name )
	{
		if ( Sounds.Sound( name, "tf2" ) is { } sound ) GameObject.PlaySound( sound );
	}

	protected override void OnHolstered()
	{
		if ( !IsProxy )
		{
			Firing = Rockets = Gliding = false;
			Hook = null;
		}
		StopGrapple();
		if ( _dot.IsValid() ) _dot.GameObject.Destroy();
		_gliding = false;
		base.OnHolstered();
	}

	protected override void OnDisabled()
	{
		if ( !IsProxy && Hook.HasValue ) Hook = null;
		StopGrapple();
		base.OnDisabled();
	}

	protected override void OnDestroy()
	{
		StopGrapple();
		base.OnDestroy();
	}
}

/// <summary>Thrown lunchboxes are health kits, with a short pickup lockout for the thrower.</summary>
[Hide]
public sealed class Plate : Projectile
{
	internal float Fraction { get; set; }
	protected override float? Physical => 4;
	protected override float Lifetime => 30;
	TimeUntil _nextPickup;

	protected override bool Simulate()
	{
		if ( _nextPickup > 0 ) return true;
		_nextPickup = 0.1f;
		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
		{
			if ( player.GameObject == Attacker && Age < 1 || player.WorldPosition.Distance( WorldPosition ) > 42 ) continue;
			if ( Npcs.HealthOf( player.GameObject ) is not { Health: > 0 } health || health.Health >= health.MaxHealth ) continue;
			health.Health = Math.Min( health.MaxHealth, health.Health + health.MaxHealth * Fraction );
			Equipment.Play( "HealthKit.Touch", WorldPosition, "healthgained_red" );
			GameObject.Destroy();
			return false;
		}
		return true;
	}
}
