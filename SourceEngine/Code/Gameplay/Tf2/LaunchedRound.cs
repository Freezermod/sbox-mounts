using System;
using Sandbox.Npcs;

namespace Source1.Tf2;

/// <summary>TF2 ammunition. Only the host needs flight and impact rules, peers draw the networked model and trail.</summary>
public sealed class LaunchedRound : Projectile
{
	const string World = "models/weapons/w_models/w_";
	const string Common = "models/weapons/c_models/";
	const string Workshop = "models/workshop/weapons/c_models/";
	readonly record struct Flight( float Speed, string Model, string Trail = null, float Gravity = 0, float Lift = 0, float Radius = 0, float Lifetime = 10 );

	// The weapon script supplies damage. Items sharing that script can fire quite different rounds.
	static Flight Profile( Payload round, string item, float charge ) => round switch
	{
		Payload.Rocket when item == "air_strike" => new( 1100, World + "rocket_airstrike/w_rocket_airstrike.mdl", "rockettrail_airstrike", Radius: 131 ),
		Payload.Rocket when item == "rocket_jumper" => new( 1100, World + "rocket.mdl", "rockettrail_RocketJumper", Radius: 146 ),
		Payload.Rocket => new( item == "liberty_launcher" ? 1540 : 1100, World + "rocket.mdl", "rockettrail", Radius: item == "beggars_bazooka" ? 117 : 146 ),
		Payload.DirectHit => new( 1980, World + "rocket.mdl", "rockettrail", Radius: 44 ),
		Payload.EnergyBall => new( 1100, World + "drg_ball.mdl", charge >= 1 ? "drg_cow_rockettrail_charged" : "drg_cow_rockettrail_normal", Radius: 146 ),
		Payload.Fireball => new( 3000, null, "projectile_fireball", Lifetime: 500f / 3000 ),
		Payload.Grenade when item == "iron_bomber" => new( 1200, Workshop + "c_quadball/w_quadball_grenade.mdl", "pipebombtrail_red", 800, 200, 124, 1.4f ),
		Payload.Grenade when item == "loch_n_load" => new( 1500, World + "grenade_grenadelauncher.mdl", "pipebombtrail_red", 800, 200, 110, 2 ),
		Payload.Grenade => new( 1200, World + "grenade_grenadelauncher.mdl", "pipebombtrail_red", 800, 200, 146, 2 ),
		Payload.Cannonball => new( 1440, World + "cannonball.mdl", "pipebombtrail_red", 800, 200, 146, 1 - charge ),
		Payload.Sticky => new( 900 + charge * 1500, item switch
		{
			"quickiebomb_launcher" => Workshop + "c_kingmaker_sticky/w_kingmaker_stickybomb.mdl",
			"scottish_resistance" => World + "stickybomb_d.mdl",
			"stickybomb_jumper" => World + "stickybomb2.mdl",
			_ => World + "stickybomb.mdl"
		}, "stickybombtrail_red", 800, 200, 146, float.PositiveInfinity ),
		Payload.Syringe => new( 1000, World + "syringe_proj.mdl", "nailtrails_medic_red", 240 ),
		Payload.Arrow => new( 1800 + charge * 800, World + "arrow.mdl", Gravity: 400 - charge * 320 ),
		Payload.HealingBolt => new( 2400, Common + "c_leechgun/c_leech_proj.mdl", "healshot_trail_red", 160 ),
		Payload.RepairBolt => new( 2400, World + "repair_claw.mdl", "healshot_trail_red", 160 ),
		Payload.Flare when item == "manmelter" => new( 3000, World + "flaregun_shell.mdl", "drg_manmelter_projectile", 360 ),
		Payload.Flare => new( 2000, World + "flaregun_shell.mdl", "flaregun_trail_red", 240, Radius: 110 ),
		Payload.EnergyRing => new( 1200, World + "drg_ball.mdl", item == "pomson_6000" ? "drg_pomson_projectile" : "drg_bison_projectile" ),
		Payload.Orb => new( 700, null, "dxhr_lightningball_parent_red", Lifetime: 1.2f ),
		Payload.Jarate => new( 1000, item == "self_aware_beauty_mark" ? Common + "c_breadmonster/c_breadmonster.mdl" : Common + "urinejar.mdl", "peejar_trail_red", 800, 200 ),
		Payload.Milk => new( 1000, item == "mutated_milk" ? Common + "c_breadmonster/c_breadmonster_milk.mdl" : Workshop + "c_madmilk/c_madmilk.mdl", "peejar_trail_red", 800, 200 ),
		Payload.Gas => new( 2000, Common + "c_gascan/c_gascan.mdl", "gas_can_red", 800, 200 ),
		Payload.Cleaver => new( 3000, "models/workshop_partner/weapons/c_models/c_sd_cleaver/c_sd_cleaver.mdl", Gravity: 800 ),
		Payload.Baseball => new( 3000, World + "baseball.mdl", "stunballtrail_red", 800 ),
		Payload.Ornament => new( 3000, Common + "c_xms_festive_ornament.mdl", "stunballtrail_red", 800, Radius: 50 ),
		Payload.Spell => new( 1020, null, "spell_fireball_small_red", Radius: 200 ),
		_ => throw new ArgumentOutOfRangeException( nameof( round ) )
	};

	Payload _round;
	string _item;
	Flight _flight;
	bool _bounced, _resting, _charged, _armed;
	GameObject _stickyPulse;
	HashSet<GameObject> _gassed;
	GameObject _pierced;
	TimeUntil _nextPulse;
	Angles _spin;

	protected override float Gravity => _flight.Gravity;
	protected override float Lifetime => _flight.Lifetime;
	protected override float TraceRadius => _round switch
	{
		Payload.Syringe or Payload.Arrow or Payload.HealingBolt or Payload.RepairBolt => 1,
		Payload.Fireball => 22.5f,
		_ => 3
	};
	protected internal override BlastMode Blast => BlastMode.Traced;

	internal static LaunchedRound Fire( Weapon weapon, Ray aim, Payload round, float damage, float charge )
	{
		var item = (weapon as Launcher)?.Variant;
		var spread = item == "beggars_bazooka" ? 3 : round == Payload.Arrow && charge >= 5 ? 6 : 0;
		charge = charge.Clamp( 0, 1 );
		var flight = Profile( round, item, charge );
		if ( round == Payload.Arrow ) damage = 50 + damage * charge;
		if ( item == "quickiebomb_launcher" ) damage *= 1 + 0.35f * charge;
		if ( round == Payload.EnergyBall && charge >= 1 ) damage *= 1.35f;

		var facing = Rotation.LookAt( aim.Forward );
		if ( spread > 0 ) facing *= new Angles( Game.Random.Float( -spread, spread ), Game.Random.Float( -spread, spread ), 0 ).ToRotation();
		var (origin, velocity) = LaunchPath( weapon, aim.Position, facing, round, item, flight );
		var trail = weapon.Holder is Tf2.Character { Blue: true } ? flight.Trail?.Replace( "_red", "_blue" ) : flight.Trail;
		if ( round is Payload.Rocket or Payload.DirectHit && SourceWaterMap.IsUnderwater( weapon.Scene, origin ) )
			trail = "rockettrail_underwater";
		var shot = Spawn<LaunchedRound>( weapon.AttackInstigator, MountContent.OfWeapon( weapon ), origin, velocity,
			damage, flight.Radius, flight.Model, trail, weapon );
		shot._round = round;
		shot._item = item;
		shot._flight = flight;
		shot._charged = charge >= 1;
		shot._spin = round switch
		{
			Payload.Grenade or Payload.Sticky or Payload.Cannonball when item != "loch_n_load" => new Angles( 600, Game.Random.Float( -1200, 1200 ), 0 ),
			Payload.Cleaver => new Angles( 500, 0, 0 ),
			Payload.Milk or Payload.Jarate or Payload.Gas => new Angles( 0, 0, 300 ),
			_ => default
		};
		return shot;
	}

	internal static Vector3 LeadTarget( Launcher weapon, Vector3 point, Vector3 velocity )
	{
		var flight = Profile( weapon.Round, weapon.Variant, 0 );
		var time = weapon.GetMuzzleTransform().Position.Distance( point ) / flight.Speed;
		return point + velocity * time + Vector3.Up * ((0.5f * flight.Gravity * time - flight.Lift) * time);
	}

	// Source offsets the physical launch point from the eye. Clip that short segment against
	// cover before aiming at the crosshair, so a muzzle against a wall can't shoot through it.
	static (Vector3 Origin, Vector3 Velocity) LaunchPath( Weapon weapon, Vector3 eye, Rotation facing, Payload round, string item, Flight flight )
	{
		var forward = facing.Forward;
		var up = facing.Up;
		var right = facing.Right;
		if ( weapon.Holder is Character )
			return (eye, forward * flight.Speed + up * flight.Lift);
		var ducking = weapon.Owner.IsValid() && weapon.Owner.IsDucking;
		var offset = round switch
		{
			Payload.Fireball or Payload.Spell => forward * 3 + right * 7 - up * 9,
			Payload.Orb => forward * 40 + right * 15 - up * 10,
			Payload.Baseball or Payload.Ornament => forward * 32 + Vector3.Down * 15,
			_ when round == Payload.Cleaver || flight.Lift > 0 => forward * 16 + right * 8 - up * 6,
			Payload.Syringe => forward * 16 + right * 6 - up * 8,
			Payload.Arrow or Payload.HealingBolt or Payload.RepairBolt => forward * 23.5f - right * 8 - up * 3,
			Payload.EnergyBall or Payload.EnergyRing => forward * 23.5f - right * 8 + up * (ducking ? 8 : -3),
			_ => forward * 23.5f + right * (item == "original" ? 0 : 12) + up * (ducking ? 8 : -3)
		};
		var trace = weapon.Scene.Trace.WithoutTags( "projectile", "trigger" ).IgnoreGameObjectHierarchy( weapon.AimIgnoreRoot );
		var start = trace.Ray( eye, eye + offset ).Radius( flight.Lift > 0 ? 8 : 3 ).Run();
		var origin = start.StartedSolid ? eye : start.EndPosition;
		if ( round is Payload.Spell or Payload.Orb ) return (origin, forward * flight.Speed);
		if ( round == Payload.Fireball ) return (origin, (eye + forward * 500 - origin).Normal * flight.Speed);
		if ( round is Payload.Baseball or Payload.Ornament or Payload.Cleaver )
			return (origin, (forward * 10 + up).Normal * flight.Speed);
		if ( flight.Lift > 0 )
			return (origin, forward * flight.Speed + up * (flight.Lift + Game.Random.Float( -10, 10 )) + right * Game.Random.Float( -10, 10 ));

		// Converging on a very close target would point the projectile sharply sideways.
		var end = eye + forward * 2000;
		var hit = trace.Ray( eye, end ).UseHitboxes().Run();
		return (origin, ((hit.Fraction > 0.1f ? hit.EndPosition : end) - origin).Normal * flight.Speed);
	}

	protected override Vector3 VisualLaunchOrigin() => Weapon?.WeaponModel?.MuzzleGameObject?.WorldPosition ?? WorldPosition;
	protected override Rotation NextRotation() => _spin == default ? base.NextRotation() : WorldRotation * (_spin * Time.Delta).ToRotation();

	protected override void OnStart()
	{
		base.OnStart();
		if ( Renderer.IsValid() && Attacker?.GetComponent<Tf2.Character>() is { Blue: true } ) Renderer.MaterialGroup = "Skin 1";
		if ( !Application.IsDedicatedServer && string.IsNullOrEmpty( ModelPath ) )
			AttachTrail( Vector3.Zero );
	}

	float ArmTime => _item switch { "scottish_resistance" => 1.6f, "quickiebomb_launcher" => 0.6f, _ => 0.8f };

	internal bool CanDetonate( Ray aim )
	{
		if ( _round != Payload.Sticky ) return true;
		if ( Age < ArmTime ) return false;
		if ( _item != "scottish_resistance" ) return true;
		var offset = WorldPosition - aim.Position;
		return offset.Length < 100 || offset.Normal.Dot( aim.Forward ) > 0.975f;
	}

	protected override bool Simulate()
	{
		if ( _round == Payload.Sticky )
		{
			if ( !Weapon.IsValid() || !Attacker.IsValid() || (Weapon.Holder?.GameObject ?? Weapon.GameObject.Root) != LaunchIgnoreRoot )
			{
				GameObject.Destroy();
				return false;
			}
			if ( !_armed && Age >= ArmTime )
			{
				_armed = true;
				StickyPulse();
			}
		}
		if ( _gassed is not null && _nextPulse <= 0 )
		{
			_nextPulse = 0.25f;
			JarCoating.Splash( this, _round, _gassed );
		}
		if ( _round == Payload.Fireball && SourceWaterMap.IsUnderwater( Scene, WorldPosition ) )
		{
			GameObject.Destroy();
			return false;
		}
		if ( _round == Payload.Orb && _nextPulse <= 0 )
		{
			_nextPulse = 0.1f;
			PulseOrb();
		}
		return !_resting || Age > Lifetime;
	}

	protected override SceneTraceResult TraceFlight( SceneTrace trace )
	{
		if ( _round == Payload.Orb || (_bounced && _round == Payload.Flare) ) return trace.WithTag( "world" ).Run();
		return _pierced.IsValid() ? trace.IgnoreGameObjectHierarchy( _pierced ).Run() : trace.Run();
	}

	protected override void Expire()
	{
		if ( _round is Payload.Grenade or Payload.Cannonball )
		{
			// Fused explosions do less damage than direct impacts.
			Damage *= 0.6f;
			Detonate();
		}
		else
		{
			if ( _round == Payload.Orb ) Effect( WorldPosition, "dxhr_lightningball_hit_red", "Halloween.spell_lightning_impact" );
			if ( _round == Payload.Fireball ) Effect( WorldPosition, "projectile_fireball_end" );
			base.Expire();
		}
	}

	protected override void Hit( SceneTraceResult tr )
	{
		if ( tr.HasTag( "source1_sky" ) )
		{
			GameObject.Destroy();
			return;
		}

		var actor = Character( tr.GameObject );
		var building = tr.GameObject.GetComponentInParent<Building>();
		switch ( _round )
		{
			case Payload.Sticky when !actor.IsValid() && !building.IsValid():
				SnapToContact( tr, 1 );
				_resting = true;
				return;
			case Payload.Sticky:
			case Payload.Grenade when _bounced || (!actor.IsValid() && !building.IsValid()):
			case Payload.Cannonball:
				Bounce( tr, actor );
				return;
			case Payload.Gas:
				_resting = true;
				_gassed = [];
				_flight = _flight with { Lifetime = (float)Age + 5 };
				Velocity = Vector3.Zero;
				GasCloud();
				return;
			case Payload.Jarate or Payload.Milk:
				Effect( WorldPosition, _round == Payload.Milk ? "peejar_impact_milk" : "peejar_impact", "Jar.Explode" );
				JarCoating.Splash( this, _round, [] );
				break;
			case Payload.RepairBolt when building.IsValid() && building.Repair( Attacker, 60 ):
				break;
			case Payload.HealingBolt:
				Damage *= 0.5f + 0.5f * ((float)Age / 0.6f).Clamp( 0, 1 );
				if ( Friendly( actor ) && Heal( actor, Damage * 2 ) )
					PlayImpact( tr, "Weapon_Arrow.ImpactFleshCrossbowHeal", impactEffect: false );
				else Strike( tr, actor );
				break;
			case Payload.Flare or Payload.Fireball:
				Burn( tr, actor );
				return;
			case Payload.Orb:
				Expire();
				return;
			case Payload.EnergyRing:
				var pomson = _item == "pomson_6000";
				var impact = actor.IsValid() ? "ProjectileImpactFlesh" : "ProjectileImpactWorld";
				Effect( WorldPosition, pomson ? "drg_pomson_impact" : "drg_bison_impact", (pomson ? "Weapon_Pomson." : "Weapon_Bison.") + impact );
				DamageVictim( tr, [DamageTags.Bullet] );
				if ( !pomson && actor.IsValid() )
				{
					_pierced = actor;
					return;
				}
				break;
			case Payload.Ornament:
				Strike( tr, actor );
				Damage *= 0.9f;
				Explode( particle: "xms_ornament_smash_red", rotation: Rotation.Identity, sound: "BallBuster.OrnamentImpact" );
				return;
			case Payload.Arrow when tr.HasTag( "world" ):
				// Keep the arrow embedded in static scenery, pointing along its final approach.
				Strike( tr, actor );
				_resting = true;
				Velocity = Vector3.Zero;
				_flight = _flight with { Lifetime = (float)Age + 10 };
				return;
			default:
				if ( Radius > 0 )
				{
					WorldPosition += tr.Normal;
					Detonate( tr.Normal, actor.IsValid() );
					return;
				}
				Strike( tr, actor );
				break;
		}
		GameObject.Destroy();
	}

	void Bounce( SceneTraceResult tr, GameObject actor )
	{
		if ( _item == "loch_n_load" )
		{
			Effect( WorldPosition, "impact_metal", "Weapon_Grenade_Pipebomb.Bounce" );
			GameObject.Destroy();
			return;
		}
		if ( _round == Payload.Cannonball && !_bounced && actor.IsValid() )
		{
			Npcs.Knockback( actor, Velocity.Normal * 450 + Vector3.Up * 160 );
			PlayImpact( tr, "Weapon_LooseCannon.BallImpact", impactEffect: false );
			BaseCombatWeapon.ShootBullet( tr, 50, 0, Attacker, GameObject, [DamageTags.Bullet], hitboxTags: false );
		}
		else if ( Velocity.Length > 100 ) PlayImpact( tr, "Weapon_Grenade_Pipebomb.Bounce", impactEffect: false );
		_bounced = true;
		Reflect( tr, _item == "iron_bomber" ? 0.1f : 0.45f );
		if ( tr.Normal.z > 0.7f && Velocity.Length < 60 && _round != Payload.Sticky ) _resting = true;
	}

	void Burn( SceneTraceResult tr, GameObject actor )
	{
		var fireball = _round == Payload.Fireball;
		if ( actor.IsValid() )
		{
			var burning = actor.GetComponent<Afterburn>()?.Burning == true;
			var bonus = !burning || _item == "manmelter" ? 1 : _item is "detonator" or "scorch_shot" ? 1.35f : 3;
			BaseCombatWeapon.ShootBullet( tr, Damage * bonus, 0, Attacker, Weapon.IsValid() ? Weapon.GameObject : GameObject, [DamageTags.Burn], hitboxTags: false );
			Afterburn.Ignite( actor, Weapon, fireball ? 2 : 7.5f );
			if ( _item == "scorch_shot" )
			{
				Npcs.Knockback( actor, Velocity.Normal.WithZ( 1 ) * (burning ? 400 : 100) );
				Velocity = (Velocity * 0.07f).WithZ( 100 );
				_bounced = true;
				return;
			}
			if ( fireball )
			{
				if ( _pierced is null && Weapon is Launcher launcher && launcher.IsValid() ) launcher.RestorePressure();
				Effect( WorldPosition, "projectile_fireball_end", burning ? "Weapon_DragonsFury.BonusDamage" : "Weapon_DragonsFury.Impact" );
				_pierced = actor;
				return;
			}
		}
		else if ( _item == "scorch_shot" )
		{
			Detonate( tr.Normal );
			return;
		}
		else DamageVictim( tr, [DamageTags.Burn] );

		var particle = _item switch { "manmelter" => "drg_manmelter_impact", "dragons_fury" => "projectile_fireball_end", _ => "flaregun_destroyed" };
		Effect( WorldPosition, particle, actor.IsValid() ? "TFPlayer.FlareImpact" : null );
		GameObject.Destroy();
	}

	void Strike( SceneTraceResult tr, GameObject actor )
	{
		var flesh = actor.IsValid();
		var sound = _round switch
		{
			Payload.Cleaver => flesh ? "Cleaver.ImpactFlesh" : "Cleaver.ImpactWorld",
			Payload.Baseball => flesh ? "BallBuster.HitFlesh" : "BallBuster.Ball_HitWorld",
			Payload.Syringe or Payload.Ornament => null,
			_ when flesh => "Weapon_Arrow.ImpactFlesh",
			_ when tr.Surface?.ResourceName?.Contains( "wood", StringComparison.OrdinalIgnoreCase ) == true => "Weapon_Arrow.ImpactWood",
			_ when tr.Surface?.ResourceName?.Contains( "metal", StringComparison.OrdinalIgnoreCase ) == true => "Weapon_Arrow.ImpactMetal",
			_ => "Weapon_Arrow.ImpactConcrete"
		};
		PlayImpact( tr, sound, surfaceSound: _round == Payload.Syringe );
		if ( !DamageVictim( tr, [DamageTags.Bullet], hitboxTags: _round == Payload.Arrow ) || !actor.IsValid() ) return;
		if ( _item == "blutsauger" ) Heal( Attacker, 3 );
		if ( _round is Payload.Cleaver or Payload.Ornament ) actor.GetOrAddComponent<Bleeding>().StartBleeding( Attacker, Weapon );
	}

	static bool Heal( GameObject actor, float amount )
	{
		if ( Npcs.HealthOf( actor ) is not { Health: > 0 } health ) return false;
		health.Health = Math.Min( health.MaxHealth, health.Health + amount );
		return true;
	}

	internal static GameObject Character( GameObject target ) =>
		target.GetComponentInParent<BaseNpc>()?.GameObject ?? target.GetComponentInParent<PlayerController>()?.GameObject;

	internal bool Friendly( GameObject actor ) => actor.IsValid() && (actor == Attacker ||
		actor.GetComponent<BaseNpc>()?.GetDisposition( Attacker ) == Disposition.Friendly || Npcs.IsPlayer( actor ) && Npcs.IsPlayer( Attacker ));

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void StickyPulse()
	{
		if ( Application.IsDedicatedServer ) return;
		var pulse = TrailParticle == "stickybombtrail_blue" ? "stickybomb_pulse_blue" : "stickybomb_pulse_red";
		_stickyPulse = MountedEffects.Attach( pulse, GameObject, MountName );
	}

	protected override void OnDestroy()
	{
		MountedEffects.StopEmission( _stickyPulse );
		base.OnDestroy();
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void GasCloud()
	{
		if ( Application.IsDedicatedServer ) return;
		if ( Visual.IsValid() ) Visual.Enabled = false;
		MountedEffects.Spawn( "gas_can_impact_red", new Transform( WorldPosition ), MountName );
		MountedEffects.Attach( "gas_loop_red", GameObject, MountName );
		if ( Sounds.Sound( "Weapon_GasCan.Explode", MountName ) is { } sound ) Sound.Play( sound, WorldPosition );
	}

	void PulseOrb()
	{
		// Swept projectiles have no physics body, so a physics overlap alone would miss them.
		foreach ( var other in Scene.GetAllComponents<Projectile>() )
		{
			if ( !other.IsValid() || other == this || other.Attacker == Attacker || other.WorldPosition.DistanceSquared( WorldPosition ) > 100 * 100 ) continue;
			if ( Scene.Trace.Ray( WorldPosition, other.WorldPosition ).WithTag( "world" ).Run().Hit ) continue;
			Effect( other.WorldPosition, "dxhr_lightningball_hit_red" );
			other.GameObject.Destroy();
		}
		var hit = new HashSet<GameObject>();
		foreach ( var obj in Scene.FindInPhysics( new Sphere( WorldPosition, 100 ) ) )
		{
			var actor = Character( obj );
			if ( !actor.IsValid() || Friendly( actor ) || hit.Contains( actor ) || Npcs.HealthOf( actor ) is not { Health: > 0 } health ) continue;
			var center = Npcs.CapturePoint( actor );
			if ( Scene.Trace.Ray( WorldPosition, center ).WithTag( "world" ).Run().Hit ) continue;
			health.OnDamage( new DamageInfo( Damage, Attacker, GameObject ) { Origin = WorldPosition, Position = center, Tags = { "shock" } } );
			Effect( center, "dxhr_lightningball_hit_red", "Weapon_BarretsArm.Zap" );
			hit.Add( actor );
			if ( hit.Count == 2 ) break;
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	internal static void Effect( Vector3 position, string particle, string sound = null )
	{
		if ( Application.IsDedicatedServer ) return;
		MountedEffects.Spawn( particle, new Transform( position ), "tf2" );
		if ( Sounds.Sound( sound, "tf2" ) is { } impact ) Sound.Play( impact, position );
	}

	protected override float BlastDamageAt( GameObject target, Vector3 origin, Vector3 center, out Vector3 position )
	{
		position = center;
		if ( Attacker.IsValid() && target != Attacker && Attacker.GetComponent<Tf2.Character>() is { } npc
			&& npc.GetDisposition( target ) == Disposition.Friendly ) return 0;
		var amount = base.BlastDamageAt( target, origin, center, out position );
		if ( amount > 0 && target != Attacker && Npcs.IsCharacter( target ) )
		{
			if ( _round is Payload.Flare or Payload.Spell || (_round == Payload.EnergyBall && _charged) ) Afterburn.Ignite( target, Weapon, 7.5f );
			if ( _item == "black_box" ) _healing += amount;
		}
		return amount;
	}

	float _healing;

	internal void Detonate( Vector3 normal = default, bool hitPlayer = false )
	{
		if ( Damage == 0 && Attacker.IsValid() )
		{
			var offset = Npcs.CapturePoint( Attacker ) - WorldPosition;
			if ( offset.Length < Radius && !Scene.Trace.Ray( WorldPosition, WorldPosition + offset ).WithTag( "world" ).Run().Hit )
				Npcs.Knockback( Attacker, offset.Normal * (1000 * (1 - offset.Length / Radius)) );
		}
		if ( _round == Payload.Sticky && !_resting ) Radius *= 0.85f + 0.15f * (((float)Age - ArmTime) / 2).Clamp( 0, 1 );
		var effect = normal == default || hitPlayer ? "ExplosionCore_MidAir" : "ExplosionCore_Wall";
		var sound = _item switch
		{
			"air_strike" => "Weapon_Airstrike.Explosion",
			"black_box" => "Weapon_RPG_BlackBox.Explode",
			"original" => "Weapon_QuakeRPG.Explode",
			"quickiebomb_launcher" => "Weapon_AirBurster.Explode",
			_ => "BaseExplosionEffect.Sound"
		};
		(effect, sound) = _round switch
		{
			Payload.EnergyBall when _charged => ("drg_cow_explosioncore_charged", "Weapon_CowMangler.ExplodeCharged"),
			Payload.EnergyBall => ("drg_cow_explosioncore_normal", "Weapon_CowMangler.Explode"),
			Payload.Spell => ("bombinomicon_burningdebris", "Halloween.spell_fireball_impact"),
			Payload.Flare => ("ExplosionCore_MidAir_Flare", "Weapon_Detonator.DetonateWorld"),
			Payload.DirectHit => (effect, "Weapon_RPG_DirectHit.Explode"),
			Payload.Cannonball => (effect, "Weapon_LooseCannon.Explode"),
			Payload.Sticky when Damage == 0 => (effect + "_Jumper", "Weapon_Sticky_Jumper.Explode"),
			Payload.Grenade or Payload.Sticky when _item != "quickiebomb_launcher" => (effect, "Weapon_Grenade_Pipebomb.Explode"),
			_ when Damage == 0 => (effect + "_Jumper", "Weapon_Rocket_Jumper.Explode"),
			_ => (effect, sound)
		};
		Explode( particle: effect, rotation: normal == default ? Rotation.Identity : Rotation.LookAt( normal ), sound: sound );
		if ( _healing > 0 ) Heal( Attacker, Math.Min( _healing / 4.5f, 20 ) );
	}
}
