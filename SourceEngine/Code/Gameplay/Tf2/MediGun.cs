namespace Source1.Tf2;

public enum MedicBoost { Invulnerability, Crits, Healing, Resistance }

[Title( "Medi Gun" )]
[Category( "Team Fortress 2" )]
public sealed class MediGun : Gun, Component.IDamageable.IEvents
{
	const float BoostDuration = 8;
	float Cost => Boost == MedicBoost.Resistance ? 0.25f : 1;
	float ChargeRate => Boost switch { MedicBoost.Crits => 1.25f, MedicBoost.Healing => 1.1f, MedicBoost.Resistance => 1.67f, _ => 1 };
	public enum Resistance { Bullet, Blast, Fire }
	[Property] public MedicBoost Boost { get; set; }
	[Sync] Resistance Selected { get; set; }
	[Sync( SyncFlags.FromHost )] Resistance Deployed { get; set; }
	[Sync] bool Firing { get; set; }
	[Sync( SyncFlags.FromHost )] public GameObject Patient { get; private set; }
	[Sync( SyncFlags.FromHost )] public float Charge { get; private set; }
	[Sync( SyncFlags.FromHost )] TimeUntil BoostEnds { get; set; }

	float _healTime;
	GameObject _chargedMuzzle, _chargeEffect;
	HealingBeam _beam;
	SoundHandle _loop, _charged, _boost;
	bool _healing, _boosted;
	int _charges;
	TimeUntil _noTarget;

	internal override IEnumerable<(string Name, bool Loop)> AdditionalViewSequences => [("fire_on", false), ("fire_loop", true), ("fire_off", false)];
	internal override bool ShouldPlayIdle => !Firing;

	internal override string ViewTransition( WeaponClips clips, string current, AnimationPlayer player, bool reloading )
	{
		if ( !Firing ) return current is "fire_on" or "fire_loop" ? "fire_off" : null;
		if ( current == "fire_on" ) return player.Finished ? "fire_loop" : null;
		return current == "fire_loop" ? null : "fire_on";
	}

	public override void PrimaryAttack() => Firing = true;
	internal bool Healing => Firing;
	internal void StopHealing() => Firing = false;

	protected override void Think()
	{
		base.Think();
		if ( Boost == MedicBoost.Resistance && Input.Pressed( "reload" ) )
		{
			Selected = (Resistance)(((int)Selected + 1) % 3);
			Play( "WeaponMedigun_Vaccinator.Toggle" );
		}
		if ( Firing && !Input.Down( "attack1" ) )
		{
			Firing = false;
			SetNextPrimaryFire( 0 );
		}
	}

	public override bool CanSecondaryAttack() => !IsDeploying && NextSecondaryFire <= 0 && Charge >= Cost && BoostEnds <= 0;
	public override void SecondaryAttack() => ActivateBoost();

	public override void DrawHud( Painter painter, Vector2 crosshair )
	{
		base.DrawHud( painter, crosshair );
		var fraction = BoostEnds > 0 && Boost != MedicBoost.Resistance ? (float)BoostEnds / BoostDuration : Charge;
		ChargeMeter.Draw( painter, crosshair, fraction, Charge >= Cost || BoostEnds > 0 );
		if ( Boost != MedicBoost.Resistance ) return;
		using var scope = painter.Scope();
		painter.TextStyle = new TextStyle( "Tahoma", 12, Color.White ) { Alignment = TextFlag.Center };
		painter.Text( Selected.ToString(), new Rect( crosshair + new Vector2( -36, 38 ), new Vector2( 72, 14 ) ) );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	void ActivateBoost()
	{
		if ( !IsActive || Charge < Cost || BoostEnds > 0 ) return;
		Charge -= Cost;
		Deployed = Selected;
		BoostEnds = Boost == MedicBoost.Resistance ? 3 : BoostDuration;
	}

	void IDamageable.IEvents.OnDamaging( IDamageable.DamageEvent hit )
	{
		if ( !Networking.IsHost || !IsActive ) return;
		if ( BoostEnds > 0 && Boost == MedicBoost.Crits && Patient.IsValid() && hit.Instigator == Patient ) hit.AcceptedDamage *= 3;
		if ( hit.Victim != Patient && hit.Victim != Attacker ) return;
		if ( Boost == MedicBoost.Invulnerability && BoostEnds > 0 ) hit.Cancelled = true;
		if ( Boost != MedicBoost.Resistance || (!Patient.IsValid() && BoostEnds <= 0) ) return;
		var tags = hit.DamageInfo.Tags;
		var type = tags.Has( DamageTags.Explosion ) ? Resistance.Blast : tags.Has( DamageTags.Burn ) ? Resistance.Fire
			: tags.Has( DamageTags.Bullet ) ? Resistance.Bullet : (Resistance?)null;
		if ( BoostEnds > 0 && type == Deployed ) hit.AcceptedDamage *= 0.25f;
		else if ( type == Selected ) hit.AcceptedDamage *= 0.9f;
	}

	protected override void OnFixedUpdate()
	{
		base.OnFixedUpdate();
		if ( !Networking.IsHost ) return;
		if ( !Firing || !IsActive || !IsHeld )
		{
			Patient = null;
			_healTime = 0;
			return;
		}
		_healTime += Time.Delta;
		if ( _healTime < 0.05f ) return;
		var interval = _healTime;
		_healTime = 0;

		// Keep the beam connected while the Medic looks around, up to the longer break distance.
		var aim = IsProxy && HasOwner ? Owner.EyeTransform.ForwardRay : AimRay;
		if ( !Connected( aim.Position ) )
		{
			var hit = BulletTrace( aim, Ballistics.Range, 4 ).Run();
			Patient = hit.GameObject?.GetComponentInParent<PlayerController>()?.GameObject
				?? hit.GameObject?.GetComponentInParent<Sandbox.Npcs.BaseNpc>()?.GameObject;
			if ( Holder is Character npc && Patient.IsValid() && npc.GetDisposition( Patient ) != Sandbox.Npcs.Disposition.Friendly ) Patient = null;
		}
		if ( Npcs.HealthOf( Patient ) is not { Health: > 0 } health )
		{
			Patient = null;
			return;
		}
		var amount = Ballistics.Damage * interval;
		var overhealed = health.Health >= health.MaxHealth;
		if ( BoostEnds <= 0 || Boost == MedicBoost.Resistance )
		{
			var rate = ChargeRate;
			if ( Boost == MedicBoost.Resistance && overhealed ) rate *= 0.67f;
			if ( health.Health >= health.MaxHealth * 1.425f ) rate *= 0.5f;
			Charge = System.Math.Min( 1, Charge + interval * rate / 40 );
		}
		if ( BoostEnds > 0 && Boost == MedicBoost.Healing )
		{
			amount *= 3;
			if ( Npcs.HealthOf( Attacker ) is { Health: > 0 } medic && medic.Health < medic.MaxHealth )
				medic.Health = System.Math.Min( medic.MaxHealth, medic.Health + amount );
		}
		if ( Boost == MedicBoost.Resistance && overhealed ) amount *= 0.34f;
		var maximum = health.MaxHealth * (Boost == MedicBoost.Healing ? 1.25f : 1.5f);
		if ( health.Health < maximum ) health.Health = System.Math.Min( health.Health + amount, maximum );
		if ( health.Health > health.MaxHealth ) Patient.GetOrAddComponent<Overheal>().Refresh();
	}

	bool Connected( Vector3 origin )
	{
		if ( !Patient.IsValid() ) return false;
		var point = Npcs.CapturePoint( Patient );
		return point.Distance( origin ) <= Ballistics.Range * 1.2f && !Scene.Trace.Ray( origin, point )
			.IgnoreGameObjectHierarchy( Patient ).IgnoreGameObjectHierarchy( AimIgnoreRoot ).WithoutTags( "trigger" ).Run().Hit;
	}

	SoundHandle Play( string name ) => Sounds.Sound( name, "tf2" ) is { } sound ? Sounds.PlayWeaponSound( this, sound ) : null;

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( Application.IsDedicatedServer || !IsActive ) return;
		var muzzle = WeaponModel?.MuzzleGameObject;
		var charges = (int)(Charge / Cost);
		if ( _charges != charges )
		{
			_charged?.Stop();
			if ( charges > _charges )
				_charged = Play( Boost == MedicBoost.Resistance ? $"WeaponMedigun_Vaccinator.Charged_tier_0{charges}" : "WeaponMedigun.Charged" );
			_charges = charges;
		}
		var chargedMuzzle = charges > 0 ? MuzzleEffectAnchor : null;
		if ( _chargedMuzzle != chargedMuzzle )
		{
			StopChargeEffect();
			_chargedMuzzle = chargedMuzzle;
			if ( chargedMuzzle.IsValid() )
			{
				var team = Holder is Character { Blue: true } ? "blue" : "red";
				_chargeEffect = MountedEffects.Attach( $"medicgun_invulnstatus_fullcharge_{team}", chargedMuzzle, "tf2" );
			}
		}
		if ( _boosted != (BoostEnds > 0) )
		{
			_boosted = BoostEnds > 0;
			_boost?.Stop();
			_boost = Play( Boost switch
			{
				MedicBoost.Crits => _boosted ? "TFPlayer.CritBoostOn" : "TFPlayer.CritBoostOff",
				MedicBoost.Healing => _boosted ? "TFPlayer.QuickFixInvulnerableOn" : "TFPlayer.MegaHealOff",
				MedicBoost.Resistance => _boosted ? "WeaponMedigun_Vaccinator.InvulnerableOn" : "WeaponMedigun_Vaccinator.InvulnerableOff",
				_ => _boosted ? "TFPlayer.InvulnerableOn" : "TFPlayer.InvulnerableOff"
			} );
		}
		var healing = Firing && Patient.IsValid();
		if ( !Firing || healing ) _noTarget = 0.25f;
		else if ( !IsProxy && _noTarget <= 0 )
		{
			Play( "WeaponMedigun.NoTarget" );
			_noTarget = 1;
		}
		if ( _healing != healing )
		{
			_healing = healing;
			_loop?.Stop();
			if ( healing )
			{
				PostWeaponEvent( WeaponEvents.Attack );
				_loop = Play( Boost switch
				{
					MedicBoost.Resistance => "WeaponMedigun_Vaccinator.Healing",
					MedicBoost.Healing => "Weapon_Quick_Fix.Healing",
					_ => IsProxy || !HasOwner ? "WeaponMedigun.HealingWorld" : "WeaponMedigun.HealingHealer"
				} );
			}
			else
			{
				Play( IsProxy || !HasOwner ? "WeaponMedigun.HealingDetachWorld" : "WeaponMedigun.HealingDetachHealer" );
				StopBeam();
			}
		}
		if ( !healing ) return;
		if ( WeaponModel is not Source1.ViewModel ) DrawBeam( muzzle );
	}

	protected override void OnViewModelPlaced( ViewModel model )
	{
		if ( _healing && Patient.IsValid() && WeaponModel == model ) DrawBeam( WeaponModel?.MuzzleGameObject );
	}

	void DrawBeam( GameObject muzzle )
	{
		if ( !muzzle.IsValid() ) { StopBeam(); return; }
		_beam ??= new HealingBeam( GameObject, Holder is Character { Blue: true } );
		_beam.Update( muzzle.WorldPosition, muzzle.WorldRotation, Patient, _boosted );
	}

	void StopChargeEffect()
	{
		if ( _chargeEffect.IsValid() ) ITemporaryEffect.DisableLoopingEffects( _chargeEffect );
		_chargeEffect = _chargedMuzzle = null;
	}

	void StopBeam()
	{
		_beam?.Stop();
		_beam = null;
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
		if ( Networking.IsHost )
		{
			Patient = null;
			BoostEnds = 0;
		}
		_healing = _boosted = false;
		_charges = 0;
		_loop?.Stop();
		_charged?.Stop();
		_boost?.Stop();
		StopChargeEffect();
		StopBeam();
	}
}

/// <summary>Excess health drains after the last beam disconnects, even if the Medic switches weapons.</summary>
[Hide]
public sealed class Overheal : Component
{
	TimeUntil _decay;
	internal void Refresh() => _decay = 0.1f;

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _decay > 0 ) return;
		if ( Npcs.HealthOf( GameObject ) is not { } health || health.Health <= health.MaxHealth )
		{
			Destroy();
			return;
		}
		health.Health = System.Math.Max( health.MaxHealth, health.Health - health.MaxHealth * Time.Delta / 30 );
	}
}

static class ChargeMeter
{
	internal static void Draw( Painter painter, Vector2 crosshair, float fraction, bool ready )
	{
		if ( fraction <= 0 ) return;
		using var scope = painter.Scope();
		var start = crosshair + new Vector2( -32, 32 );
		painter.Stroke = Stroke.Solid( Color.Black.WithAlpha( 0.6f ), 5 );
		painter.Line( start, start + Vector2.Right * 64 );
		painter.Stroke = Stroke.Solid( ready ? Color.Yellow : Color.White, 3 );
		painter.Line( start, start + Vector2.Right * (64 * fraction) );
	}
}
