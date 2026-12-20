using System;

namespace Source1.Tf2;

public sealed partial class Mount
{
	// The three secondary shotgun scripts ship with a different root key.
	private protected override string WeaponScriptBlock( string path ) => Path.GetFileNameWithoutExtension( path ) is
		"tf_weapon_shotgun_hwg" or "tf_weapon_shotgun_pyro" or "tf_weapon_shotgun_soldier" ? "fWeaponData" : base.WeaponScriptBlock( path );

	// The shared Spy arms tag only the sapper with generic draw and idle activities.
	// Let every item (including the sapper) use its own named sequences instead.
	internal override void ConfigureSequenceEvents( SourceModelSequenceData[] sequences )
	{
		foreach ( var sequence in sequences )
			if ( sequence.Name is "c_sapper_draw" or "c_sapper_idle" ) sequence.Activity = null;
	}

	internal override SourceModelWeaponData CreateWeaponData( VmtParameters script ) => new WeaponData();

	// TF2 shares a .ctx across items. Give each variant its own script identity so
	// shared arms or identical world models never select another item's settings.
	private protected override IEnumerable<(string Path, string Hud, SourceModelWeaponData Data)> WeaponDefinitions( VmtNode root, string path, SkillConfig skill )
	{
		if ( root is null ) yield break;
		var family = Path.GetFileNameWithoutExtension( path )["tf_weapon_".Length..];
		Item.ByScript.TryGetValue( family, out var items );
		if ( items is null || !items.Any( x => x.Name == family ) )
			yield return (path, "weapon", ReadWeaponScript( root, path, skill ));
		if ( items is null ) yield break;

		var script = new VmtParameters( root.Values, path );
		foreach ( var item in items )
		{
			var data = (WeaponData)ReadWeaponScript( root, path, skill );
			data.ClassName = WeaponScriptClass( item.Name );
			data.Configure( family, item, script );
			yield return ($"scripts/{data.ClassName}{Path.GetExtension( path )}", "weapon", data);
		}
	}

	private protected override IEnumerable<EntityDefinition> WeaponDefinitions( IEnumerable<SourceModelWeaponData> scripts ) =>
		scripts.OfType<WeaponData>().Where( data => data.Item is not null ).SelectMany( data => data.Prefabs() );
}

internal sealed class WeaponData : SourceModelWeaponData
{
	internal Item Item { get; private set; }
	Loadout Arms;
	string Family;
	internal string Flash, Tracer, Brass;
	ShellEjection InstantBrass;
	internal override ShellEjection ShotBrass => InstantBrass;
	float Spread, SmackDelay;

	internal void Configure( string family, Item item, VmtParameters script )
	{
		Family = family;
		Item = item;
		Arms = Loadout.For( family, item.Name );
		PrintName = item.Title;
		// The original scripts predate the right-handed class arm models.
		BuiltRightHanded = true;
		WorldModel = item.Model;
		ViewModel = item.Name switch
		{
			"gunslinger" => item.Model,
			_ => $"models/weapons/c_models/c_{Arms.Class}_arms.mdl"
		};
		// The parachute and spellbook have no matching hand bones.
		if ( ViewModel != WorldModel && item.Name is not ("spellbook" or "base_jumper" or "fists") && ViewModel.StartsWith( "models/weapons/c_models/" ) )
			SeparateHandsModel = WorldModel;

		var damage = family switch
		{
			"sniperrifle" or "sniperrifle_classic" or "sniperrifle_decap" => 50,
			"drg_pomson" => 60,
			"rocketlauncher_fireball" => 25,
			"raygun" => 20,
			"cleaver" => 50,
			"spellbook" => 80,
			"medigun" when item.Name == "quick_fix" => 33.6f,
			_ => ScriptDamage ?? 0
		};
		PlayerDamage = NpcDamage = damage * item.Damage;
		CycleTime = Arms.ToolType switch
		{
			Tool.Wrangler => 0.1f,
			not null => 0.3f,
			_ => Math.Max( 0.04f, script.Float( "TimeFireDelay", 0.8f ) * item.Delay )
		};
		Bullets = Arms.Round is null ? Scale( script.Integer( "BulletsPerShot", 1 ), item.Pellets ) : 1;
		SmackDelay = script.Float( "SmackDelay", 0.2f );
		Spread = MathF.Atan( script.Float( "Spread" ) ).RadianToDegree();
		if ( item.Name == "tomislav" ) Spread *= 0.8f;
		if ( family == "medigun" ) Range = 450;
		if ( Arms.Reserve > 0 )
		{
			PrimaryAmmo ??= "TF_AMMO_PRIMARY";
			if ( family != "minigun" ) PrimaryReserveMax = Arms.Reserve;
			if ( item.Name == "widowmaker" )
			{
				PrimaryAmmo = "TF_AMMO_METAL";
				ClipSize = -1;
			}
			else if ( family is "raygun" or "drg_pomson" or "particle_cannon" ) ClipSize = 4;
			else if ( ClipSize > 0 ) ClipSize = Scale( ClipSize, item.Clip );
			DefaultClip = item.Name == "beggars_bazooka" ? Arms.Reserve : Math.Max( ClipSize, 0 ) + Arms.Reserve;
			if ( Arms.Shells && script.Float( "TimeReload" ) is > 0 and var time ) ShellInsertTime = time;
			if ( family == "raygun" ) ShellInsertTime = 1f / 3;
		}
		else PrimaryAmmo = null;

		Flash = Arms.Round == Payload.Arrow ? null : script.String( "MuzzleFlashParticleEffect" );
		Tracer = script.String( "TracerEffect" );
		switch ( item.Name )
		{
			case "force_a_nature" or "shortstop" or "soda_popper":
				Flash = "muzzle_bignasty";
				Tracer = "bullet_bignasty_tracer01";
				break;
			case "machina":
				Flash = "dxhr_sniper_muzzleflash";
				Tracer = "dxhr_sniper_rail";
				break;
			case "short_circuit": Flash = "dxhr_sniper_fizzle"; break;
			case "cow_mangler_5000": Flash = "drg_cow_muzzleflash_normal"; break;
			case "manmelter": Flash = "drg_manmelter_muzzleflash"; break;
			case "righteous_bison": Flash = "drg_bison_muzzleflash"; break;
			case "pomson_6000": Flash = "drg_pomson_muzzleflash"; break;
		}
		if ( item.Name == "classic" ) Tracer = "tfc_sniper_distortion_trail";
		else if ( !string.IsNullOrEmpty( Tracer ) ) Tracer += "_red";
		if ( family != "minigun" && script.String( "BrassModel" ) is { Length: > 0 } brass )
		{
			Brass = brass;
			if ( script.Boolean( "DoInstantEjectBrass", true ) ) InstantBrass = new( brass, "eject_brass" );
		}

		if ( item.Swing is not null ) Sounds["melee_miss"] = item.Swing;
		if ( item.Hit is not null ) Sounds["melee_hit"] = item.Hit;
		if ( item.Reload is not null ) Sounds["reload"] = item.Reload;
		if ( item.Name == "beggars_bazooka" )
		{
			Sounds["reload_world"] = item.Reload;
			Sounds["reload"] = "Weapon_DumpsterRocket.Reload_FP";
		}
		if ( (item.Fire ?? Sounds.GetValueOrDefault( "melee_miss" )) is { } fire ) Sounds["single_shot"] = fire;
	}

	static int Scale( int count, float factor ) => Math.Max( 1, (int)MathF.Round( count * factor ) );

	internal IEnumerable<EntityDefinition> Prefabs()
	{
		if ( Arms.ToolType is { } tool ) return Set<Equipment>( WeaponBucket.Equipment, w => w.ActionType = tool );
		if ( Item.Name == "beggars_bazooka" ) return Set<BeggarsBazooka>( WeaponBucket.Primary, w =>
		{
			w.Round = Payload.Rocket;
			w.AutoReload = false;
			w.IncrementalReloading = true;
		} );
		if ( Arms.Round is { } round ) return Set<Launcher>( Arms.Hold == WeaponHolds.Throwable ? WeaponBucket.Explosive : WeaponBucket.Primary, w => w.Round = round );
		return Family switch
		{
			"shotgun_primary" when Item.Name == "widowmaker" => Set<Widowmaker>( WeaponBucket.ShotgunOrPrecision ),
			"minigun" => Set<Minigun>( WeaponBucket.Primary, w =>
			{
				w.SecondaryAutomatic = true;
				w.Prefix = Arms.Prefix;
				w.WindUpTime = Item.Name switch { "natascha" => 0.975f, "brass_beast" => 1.125f, "tomislav" => 0.6f, _ => 0.75f };
				w.SoundSet = Item.Name switch
				{
					"natascha" => "Weapon_Minifun", "brass_beast" => "Weapon_Gatling",
					"tomislav" => "Weapon_Tomislav", "huo_long_heater" => "Dragon_Minigun",
					_ => "Weapon_Minigun"
				};
			} ),
			"flamethrower" => Set<FlameThrower>( WeaponBucket.Primary, w =>
			{
				w.ContinuousFireRate = true;
				w.AirblastCost = Item.Name switch { "backburner" => 50, "phlogistinator" => 0, "degreaser" => 25, _ => 20 };
				w.SoundSet = Item.Fire?.Split( '.' )[0];
				if ( Item.Name == "phlogistinator" ) w.FlameParticle = "drg_phlo_stream";
				if ( Item.Name == "rainblower" ) w.FlameParticle = "flamethrower_rainbow";
			} ),
			"medigun" => Set<MediGun>( WeaponBucket.Equipment, w => w.Boost = Item.Name switch
			{
				"kritzkrieg" => MedicBoost.Crits, "quick_fix" => MedicBoost.Healing, "vaccinator" => MedicBoost.Resistance,
				_ => MedicBoost.Invulnerability
			} ),
			"sniperrifle" or "sniperrifle_classic" or "sniperrifle_decap" => Set<SniperRifle>( WeaponBucket.ShotgunOrPrecision, w =>
			{
				w.Secondary = Weapon.SecondaryFires.Zoom;
				w.TracerFrequency = 1;
				w.SecondaryDelay = 0.3f;
			} ),
			_ when Item.Shield is not null => Set<Shield>( WeaponBucket.Melee, w =>
			{
				ConfigureMelee( w );
				w.ShieldModel = Item.Shield;
				w.HoldType = WeaponHolds.Melee;
			} ),
			_ when Arms.Reserve == 0 => Set<Melee>( WeaponBucket.Melee, ConfigureMelee ),
			_ => Set<Gun>( Arms.Hold switch { "shotgun" => WeaponBucket.ShotgunOrPrecision, "pistol" => WeaponBucket.Sidearm, _ => WeaponBucket.Primary } )
		};
	}

	void ConfigureMelee( Melee w )
	{
		w.Damage = PlayerDamage.Value;
		w.Range = Family is "sword" or "katana" ? 72 : 48;
		w.SwingDelay = w.MissSwingDelay = CycleTime.Value;
		w.IsWrench = Family is "wrench" or "robot_arm";
		w.Prefix = Arms.Prefix;
		w.SmackDelay = SmackDelay;
		w.IsKnife = Family == "knife";
		w.Ball = Family switch { "bat_wood" => Payload.Baseball, "bat_giftwrap" => Payload.Ornament, _ => null };
	}

	IEnumerable<EntityDefinition> Set<T>( WeaponBucket bucket, Action<T> configure = null ) where T : Weapon, new() =>
		EntityPrefab.WeaponSet<T>( "tf2", bucket, Item.Name, Item.Title, WorldModel, ViewModel, w =>
		{
			w.DisplayName = Item.Title;
			w.HoldType = Arms.Hold;
			// The stock fist and Gunslinger assets contain an entire pair of first-person arms.
			if ( Item.Name is "fists" or "gunslinger" ) w.WorldModelPrefab = null;
			if ( Arms.ToolType is Tool.Parachute or Tool.Thruster )
			{
				w.HoldType = WeaponHolds.None;
				w.HoldBone = "spine_2";
			}
			w.DeployTime = 0.5f;
			w.UsesAmmo = Arms.Reserve > 0;
			w.UsesClips = ClipSize > 0 && w.UsesAmmo;
			w.PrimaryDelay = CycleTime.Value;
			w.PrimaryAutomatic = Arms.ToolType is null or Tool.Wrangler;
			w.SecondaryDelay = 0.2f;
			if ( w is Gun and not (Minigun or Equipment or MediGun or FlameThrower) ) w.MuzzleFlashParticle = Flash;
			w.UsableByNpcs = w is Gun and not (Launcher or Equipment or FlameThrower or MediGun or Minigun);
			w.Ballistics = w.Ballistics with { Damage = PlayerDamage.Value, Pellets = Bullets.Value, Range = Range ?? 8192, Radius = 0, SpreadBase = Spread, SpreadGrowth = 0 };
			configure?.Invoke( w );
		}, view =>
		{
			Arms.Configure( view, Item.Name );
			view.MuzzleAttachment = Item.Name == "iron_curtain" ? "muzzle_firstperson" : "muzzle";
			view.ShellAttachment = "eject_brass";
			// The standard reload role is for other players. Our arms supply timed first-person sounds.
			view.UseScriptReloadSound = Item.Reload is not null;
			if ( Arms.Round == Payload.Rocket && Item.Reload is not null ) view.ReloadSoundEvent = "Weapon_RPG.Reload";
		}, worldGrip: Arms.WorldGrip );
}
