namespace Source1.Tf2;

public enum Payload
{
	Rocket, DirectHit, EnergyBall, Fireball, Grenade, Cannonball, Sticky, Syringe, Arrow, HealingBolt,
	RepairBolt, Flare, EnergyRing, Jarate, Milk, Gas, Cleaver, Baseball, Ornament, Spell, Orb
}

[Title( "Launcher" )]
[Category( "Team Fortress 2" )]
public class Launcher : Gun
{
	[Property] public Payload Round { get; set; }
	internal string Variant => (Setup.Data as WeaponData)?.Item?.Name;

	TimeSince? _charging;
	[Sync] TimeUntil Recharged { get; set; }
	SoundHandle _windup;
	bool _lowered;
	TimeUntil _nextSpark;
	readonly List<LaunchedRound> _remote = [];

	protected override void OnShootEffects( ShotEffect shot )
	{
		base.OnShootEffects( shot );
		if ( !Application.IsDedicatedServer && Round is Payload.Rocket or Payload.DirectHit
			&& WeaponModel is WeaponWorldModel world && world.Renderer?.GetAttachmentObject( "backblast" ) is { } port )
			MountedEffects.Attach( "rocketbackblast", port, "tf2" );
	}

	protected override bool WantsReload()
	{
		if ( Round == Payload.Arrow ) return Clip1 == 0;
		if ( UsesEnergy && Clip1 == 0 && NextPrimaryFire <= 0 ) return true;
		return base.WantsReload();
	}

	protected override void OnReloadStarted()
	{
		// Nocking the next arrow is part of bw_fire. Reload the clip without replacing that sequence.
		if ( Round == Payload.Arrow )
		{
			ReloadTime = 1;
			return;
		}
		base.OnReloadStarted();
	}

	float ChargeTime => Round switch
	{
		Payload.Sticky => Variant == "quickiebomb_launcher" ? 1.2f : 4,
		Payload.EnergyBall => 2,
		_ => 1
	};

	string ChargeClip => Round switch
	{
		Payload.Arrow => "bw_charge",
		Payload.Sticky => "sb_autofire",
		Payload.Cannonball => "g_auto_fire",
		_ => null
	};

	internal override IEnumerable<(string Name, bool Loop)> AdditionalViewSequences => Round switch
	{
		Payload.Arrow => [(ChargeClip, false), ("bw_idle2", true), ("bw_shake", false), ("bw_idle3", true), ("bw_dryfire", false)],
		Payload.Sticky or Payload.Cannonball => [(ChargeClip, false)],
		Payload.EnergyBall => [("mangler_fire_super", false)],
		Payload.Fireball => [("ft_alt_fire", false)],
		_ => base.AdditionalViewSequences
	};

	internal override string ViewTransition( WeaponClips clips, string current, AnimationPlayer player, bool reloading )
	{
		if ( Round != Payload.Arrow || _charging is not { } elapsed ) return null;
		if ( current == "bw_charge" && player.Finished ) return "bw_idle2";
		if ( current == "bw_idle2" && elapsed >= 5 ) return "bw_shake";
		return current == "bw_shake" && player.Finished ? "bw_idle3" : null;
	}

	internal override bool ShouldPlayIdle => _charging is null && base.ShouldPlayIdle;
	protected override int PrimaryAmmoPerShot => Variant == "short_circuit" ? 5 : 1;
	public override bool HasPrimaryAmmo() => base.HasPrimaryAmmo() && (!IsHeld || PrimaryAmmoPerShot == 1 || Ammo1 >= PrimaryAmmoPerShot);
	public override bool CanPrimaryAttack() => _charging is null && !_lowered && base.CanPrimaryAttack();
	public override bool CanReload() => _charging is null && base.CanReload();

	// These items regenerate independently even when their scripts share a grenade ammo type.
	bool UsesEnergy => Round == Payload.EnergyBall || (Round == Payload.EnergyRing && Variant != "short_circuit") || Variant == "manmelter";
	float RechargeTime => Round switch { Payload.Cleaver => 5.1f, Payload.Gas => 60, Payload.Jarate or Payload.Milk => 20.1f, _ => 0 };

	protected override int GetReserveAmmo( BaseAmmoResource ammoType )
	{
		if ( ammoType == PrimaryAmmoType && UsesEnergy ) return int.MaxValue;
		if ( ammoType == PrimaryAmmoType && RechargeTime > 0 ) return Recharged <= 0 ? 1 : 0;
		return base.GetReserveAmmo( ammoType );
	}

	protected override int TakeReserveAmmo( BaseAmmoResource ammoType, int amount )
	{
		if ( ammoType == PrimaryAmmoType && UsesEnergy ) return amount;
		if ( ammoType != PrimaryAmmoType || RechargeTime <= 0 ) return base.TakeReserveAmmo( ammoType, amount );
		if ( Recharged > 0 || amount <= 0 ) return 0;
		Recharged = RechargeTime;
		SetNextPrimaryFire( RechargeTime );
		return 1;
	}

	protected override void CreateWorldModel()
	{
		base.CreateWorldModel();
		if ( Variant == "short_circuit" ) ArmWearable.Fit( WorldModel, HolderRenderer );
	}

	public override void PrimaryAttack()
	{
		if ( HasOwner && Round is (Payload.Arrow or Payload.Sticky or Payload.Cannonball) && Input.Down( "attack1" ) )
		{
			BeginCharge();
			return;
		}
		Fire( 0 );
	}

	void BeginCharge()
	{
		_charging = (TimeSince)0;
		if ( Round == Payload.EnergyBall && !Application.IsDedicatedServer )
			MountedEffects.Attach( "drg_cowmangler_muzzleflash_chargeup", MuzzleEffectAnchor, "tf2" );
		if ( ChargeClip is { } clip ) (WeaponModel as ViewModel)?.PlaySequence( clip );
		var cue = Round switch
		{
			Payload.Arrow => "Weapon_CompoundBow.SinglePull",
			Payload.Sticky => "Weapon_StickyBombLauncher.ChargeUp",
			Payload.EnergyBall => "Weapon_CowMangler.Charging",
			_ => "Weapon_LooseCannon.Charge"
		};
		_windup = Play( cue );
	}

	SoundHandle Play( string cue ) => !Application.IsDedicatedServer && Sounds.Sound( cue, "tf2" ) is { } sound
		? Sounds.PlayWeaponSound( this, sound ) : null;

	// The energy weapons occasionally spark at a model attachment while held.
	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( _nextSpark > 0 || !IsActive || WeaponModel is not ViewModel view || !UsesEnergy ) return;
		_nextSpark = Game.Random.Int( 2, 6 );
		if ( Round == Payload.EnergyBall )
		{
			var port = view.MergedRenderer?.GetAttachmentObject( $"crit_frontspark{Game.Random.Int( 1, 4 )}" );
			if ( port.IsValid() ) MountedEffects.Attach( "drg_cow_idle", view.EffectAnchor( port ), "tf2" );
			return;
		}

		var spark = Variant switch { "manmelter" => "drg_manmelter_idle", "pomson_6000" => "drg_pomson_idle", _ => "drg_bison_idle" };
		MountedEffects.Attach( spark, view.MuzzleEffectAnchor, "tf2" );
	}

	protected override void Think()
	{
		base.Think();
		if ( Round == Payload.Fireball && _windup is not null && NextPrimaryFire <= 0 )
		{
			StopCharging();
			Play( "Weapon_DragonsFury.PressureBuildStop" );
		}
		if ( !Input.Down( "attack1" ) ) _lowered = false;
		if ( _charging is not { } elapsed ) return;

		// The bow can be held past full draw. The Cow Mangler commits to its full charge.
		var charge = elapsed / ChargeTime;
		var held = Round == Payload.EnergyBall || Input.Down( "attack1" );
		if ( held && (Round == Payload.Arrow || charge < 1) ) return;
		StopCharging();
		SetNextPrimaryFire( PrimaryDelay );
		Fire( charge );
	}

	void Fire( float charge )
	{
		var charged = Round == Payload.EnergyBall && charge >= 1;
		if ( IsHeld && !TakePrimaryAmmo( charged ? ClipMaxSize : PrimaryAmmoPerShot ) ) return;
		if ( Round == Payload.Fireball ) BuildPressure( PrimaryDelay );
		Launch( AimRay, charge );
		if ( charged ) ChargedEffects();
		else ShootEffects( new ShotEffect() );
		TimeSinceShoot = 0;
		KickView();
	}

	void BuildPressure( float delay )
	{
		SetNextFire( delay );
		_windup?.Stop();
		_windup = Play( "Weapon_DragonsFury.PressureBuild" );
	}

	// A direct Dragon's Fury hit refills the pressure meter twice as fast.
	[Rpc.Owner( NetFlags.HostOnly )]
	internal void RestorePressure()
	{
		if ( NextPrimaryFire > 0 && NextPrimaryFire <= PrimaryDelay )
			SetNextFire( (float)NextPrimaryFire * 0.5f );
	}

	[Rpc.Broadcast( NetFlags.OwnerOnly )]
	void ChargedEffects()
	{
		PostWeaponEvent( WeaponEvents.Attack );
		if ( Application.IsDedicatedServer ) return;
		if ( WeaponModel is ViewModel view ) view.PlaySequence( "mangler_fire_super" );
		MountedEffects.Attach( "drg_cow_muzzleflash_charged", MuzzleEffectAnchor, "tf2" );
		if ( Sounds.Sound( "Weapon_CowMangler.SingleCharged", "tf2" ) is { } sound ) Sounds.PlayWeaponSound( this, sound );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	void Launch( Ray ray, float charge )
	{
		if ( !float.IsFinite( charge ) ) return;
		if ( Variant == "short_circuit" )
		{
			var hit = BulletTrace( ray, 256, 0 ).Run();
			if ( hit.Hit ) ShootBullet( hit, Ballistics.Damage, 0, ["shock"], hitboxTags: false );
			Zap( hit.EndPosition, Npcs.IsCharacter( hit.GameObject ) );
			return;
		}

		var round = LaunchedRound.Fire( this, ray, Round, Ballistics.Damage, charge );
		if ( Round != Payload.Sticky && Variant != "detonator" ) return;
		_remote.RemoveAll( bomb => !bomb.IsValid() );
		var limit = Variant switch { "scottish_resistance" => 14, "stickybomb_jumper" => 2, _ => 8 };
		if ( _remote.Count >= limit )
		{
			_remote[0].Detonate();
			_remote.RemoveAt( 0 );
		}
		_remote.Add( round );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void Zap( Vector3 end, bool hit )
	{
		if ( Application.IsDedicatedServer ) return;
		if ( WeaponModel?.MuzzleGameObject is { } muzzle ) MountedEffects.Spawn( "dxhr_arm_muzzleflash2", muzzle.WorldTransform, "tf2", end );
		if ( hit ) MountedEffects.Spawn( "dxhr_arm_impact", new Transform( end ), "tf2" );
	}

	internal static void LaunchBall( Weapon bat, Ray ray, Payload ball ) =>
		LaunchedRound.Fire( bat, ray, ball, 15, 0 );

	bool HasAlternate => Round is Payload.Sticky or Payload.EnergyBall or Payload.Fireball || Variant is "detonator" or "short_circuit"
		|| (Round == Payload.Arrow && _charging.HasValue);

	protected override bool WantsSecondaryAttack() => HasAlternate && base.WantsSecondaryAttack();
	public override bool HasSecondaryAmmo() => Round switch
	{
		Payload.EnergyBall => ClipMaxSize > 0 && Clip1 == ClipMaxSize,
		Payload.Fireball => !IsHeld || Ammo1 >= 5,
		_ when Variant == "short_circuit" => !IsHeld || Ammo1 >= 65,
		_ => HasAlternate
	};
	public override bool CanSecondaryAttack() => HasSecondaryAmmo() && !IsDeploying && NextSecondaryFire <= 0
		&& (Round != Payload.EnergyBall || CanPrimaryAttack());

	public override void SecondaryAttack()
	{
		if ( Round == Payload.Arrow )
		{
			StopCharging();
			_lowered = true;
			SetNextPrimaryFire( 1 );
			(WeaponModel as ViewModel)?.PlaySequence( "bw_dryfire" );
			return;
		}
		if ( Round == Payload.EnergyBall )
		{
			BeginCharge();
			return;
		}
		if ( Round == Payload.Fireball || Variant == "short_circuit" )
		{
			if ( IsHeld && !TakePrimaryAmmo( Round == Payload.Fireball ? 5 : 65 ) ) return;
			if ( Round == Payload.Fireball ) BuildPressure( 1.6f );
			else SetNextFire( 0.5f );
		}
		Alternate( AimRay );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	void Alternate( Ray aim )
	{
		if ( Round == Payload.Fireball ) FlameThrower.Airblast( this, aim );
		else if ( Variant == "short_circuit" )
		{
			var orb = LaunchedRound.Fire( this, aim, Payload.Orb, 15, 0 );
			LaunchedRound.Effect( orb.WorldPosition, "dxhr_sniper_fizzle", "Weapon_BarretsArm.Shot" );
		}
		else
		{
			foreach ( var bomb in _remote )
				if ( bomb.IsValid() && bomb.CanDetonate( aim ) ) bomb.Detonate();
			_remote.RemoveAll( bomb => !bomb.IsValid() );
		}
	}

	void StopCharging()
	{
		_windup?.Stop();
		_windup = null;
		_charging = null;
		_lowered = false;
	}

	protected override void OnHolstered()
	{
		StopCharging();
		base.OnHolstered();
	}

	protected override void OnDisabled()
	{
		StopCharging();
		base.OnDisabled();
	}
}
