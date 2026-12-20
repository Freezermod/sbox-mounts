namespace Source1.Tf2;

/// <summary>TF2 animates class arms and bone-merges the item onto them. Each family has its own sequence prefix.</summary>
internal sealed record Loadout( string Class, string Prefix, int Reserve = 0, string Hold = WeaponHolds.Rifle,
	Payload? Round = null, Tool? ToolType = null, bool Shells = false, string Attack = "fire", string Idle = "idle" )
{
	public static Loadout For( string script, string name ) => script switch
	{
		"bat" or "bat_fish" => Swing( "scout", "b_" ),
		"bat_wood" or "bat_giftwrap" => Swing( "scout", "wb_" ),
		"bottle" or "stickbomb" => Swing( "demo", "b_" ),
		"sword" or "katana" => new( "demo", name == "persian_persuader" ? "melee_allclass_" : "cm_", Hold: WeaponHolds.MeleeTwoHanded, Attack: "swing_a" ),
		"slap" => Swing( "pyro", "slap_" ),
		"fireaxe" or "breakable_sign" => Swing( "pyro", "fa_" ),
		"club" => Swing( "sniper", "m_" ),
		"knife" => new( "spy", name switch { "knife" or "black_rose" => "knife_", "sharp_dresser" => "acr_", _ => "eternal_" }, Hold: WeaponHolds.Knife, Attack: "stab_a" ),
		"fists" => new( "heavy", name switch
		{
			"fists" or "eviction_notice" or "warriors_spirit" => "f_",
			"bread_bite" => "breadglove_",
			_ => "bg_"
		}, Hold: WeaponHolds.Fists, Attack: "swing_left" ),
		"shovel" when name is "shovel" or "equalizer" or "pain_train" or "market_gardener" or "escape_plan" or "disciplinary_action" => Swing( "soldier", "s_" ),
		"shovel" => new( "soldier", "melee_allclass_", Hold: WeaponHolds.Melee, Attack: "swing" ),
		"wrench" => new( "engineer", name == "southern_hospitality" ? "spk_" : "pdq_", Hold: WeaponHolds.Melee, Attack: "swing_a", Idle: "idle_tap" ),
		"robot_arm" => Swing( "engineer", "gun_" ),
		"bonesaw" when name == "solemn_vow" => new( "medic", "melee_allclass_", Hold: WeaponHolds.Melee, Attack: "swing" ),
		"bonesaw" => Swing( "medic", "bs_" ),

		"shotgun_primary" when name == "widowmaker" => new( "engineer", "fj_", 200, WeaponHolds.Shotgun, Attack: "fire_alt" ),
		"shotgun_primary" or "sentry_revenge" => Shotgun( "engineer", "fj_" ),
		"shotgun_soldier" => Shotgun( "soldier" ),
		"shotgun_hwg" => Shotgun( "heavy" ),
		"shotgun_pyro" => Shotgun( "pyro" ),
		"soda_popper" or "scattergun" when name is "force_a_nature" or "soda_popper" => new( "scout", "db_", 32, WeaponHolds.Shotgun ),
		"scattergun" or "pep_brawler_blaster" => Shotgun( "scout", "sg_" ),
		"handgun_scout_primary" => new( "scout", "ss_", 32, WeaponHolds.Pistol ),
		"pistol" => new( "engineer", "pstl_", 200, WeaponHolds.Pistol ),
		"pistol_scout" or "handgun_scout_secondary" => new( "scout", "p_", 36, WeaponHolds.Pistol ),
		"revolver" => new( "spy", "", 24, WeaponHolds.Pistol ),
		"smg" or "charged_smg" => new( "sniper", "smg_", 75, WeaponHolds.Smg ),
		"sniperrifle" or "sniperrifle_decap" or "sniperrifle_classic" => new( "sniper", "", 25 ),
		"minigun" => new( "heavy", "m_", 200 ),
		"flamethrower" => new( "pyro", "ft_", 200 ),
		"medigun" => new( "medic", "", Attack: "fire_on" ),

		"rocketlauncher" or "rocketlauncher_airstrike" => Rocket( Payload.Rocket, name == "original" ? "bet_" : "dh_" ),
		"rocketlauncher_directhit" => Rocket( Payload.DirectHit ),
		"particle_cannon" => Rocket( Payload.EnergyBall ),
		"rocketlauncher_fireball" => new( "pyro", "ft_", 40, Round: Payload.Fireball ),
		"grenadelauncher" or "cannon" => new( "demo", "g_", 16, Round: script == "cannon" ? Payload.Cannonball : Payload.Grenade, Shells: true ),
		"pipebomblauncher" => new( "demo", "sb_", 24, Round: Payload.Sticky, Shells: true ),
		"syringegun_medic" => new( "medic", "sg_", 150, Round: Payload.Syringe ),
		"crossbow" => new( "medic", "sg_", 38, Round: Payload.HealingBolt ),
		"compound_bow" => new( "sniper", "bw_", 12, WeaponHolds.Shotgun, Payload.Arrow ),
		"shotgun_building_rescue" => new( "engineer", "fj_", 16, WeaponHolds.Shotgun, Payload.RepairBolt, Shells: true ),
		"flaregun" or "flaregun_revenge" => new( "pyro", script == "flaregun" ? "fg_" : "mm_", 16, WeaponHolds.Pistol, Payload.Flare ),
		"raygun" => new( "soldier", "bison_", 32, WeaponHolds.Pistol, Payload.EnergyRing, Shells: true ),
		"drg_pomson" => new( "engineer", "pomson_", 32, Round: Payload.EnergyRing, Shells: true ),
		"mechanical_arm" => new( "engineer", "pstl_", 200, WeaponHolds.Pistol, Payload.EnergyRing ),
		"jar" => new( "sniper", name == "jarate" ? "pj_" : "bm_", 1, WeaponHolds.Throwable, Payload.Jarate ),
		"jar_gas" => new( "pyro", "gascan_", 1, WeaponHolds.Throwable, Payload.Gas ),
		"cleaver" => new( "scout", "cleave_", 1, WeaponHolds.Throwable, Payload.Cleaver, Attack: "throw" ),
		"jar_milk" when name == "mad_milk" => new( "scout", "ed_", 1, WeaponHolds.Throwable, Payload.Milk, Attack: "throw" ),
		"jar_milk" => new( "scout", "bm_", 1, WeaponHolds.Throwable, Payload.Milk ),
		"spellbook" => new( "soldier", "spell_", 3, WeaponHolds.Throwable, Payload.Spell, Idle: "draw" ),

		"laser_pointer" => Device( "engineer", "wgl_", Tool.Wrangler ),
		"sapper" when name == "red_tape_recorder" => Device( "spy", "c_sd_sapper_", Tool.Sapper ),
		"sapper" when name == "snack_attack" => new( "spy", "c_breadmonster_sapper_", Hold: WeaponHolds.Item, ToolType: Tool.Sapper, Attack: "drawDeployed", Idle: "drawDeployed" ),
		"sapper" => Device( "spy", "c_sapper_", Tool.Sapper, "drawDeployed" ),
		"lunchbox" => Device( "heavy", "sw_", Tool.Lunch ),
		"lunchbox_drink" => Device( "scout", "ed_", Tool.Drink, "throw" ),
		"buff_item" => Device( "soldier", name == "concheror" ? "wh_" : "bb_", Tool.Banner, "fire_red" ),
		"parachute" => Device( "soldier", "s_", Tool.Parachute ),
		"rocketpack" => Device( "pyro", "rocketpack_", Tool.Thruster, "idle" ),
		"grapplinghook" => Device( "scout", "grapple_", Tool.Grapple, "fire_start" ),
		_ => throw new System.ArgumentOutOfRangeException( nameof( script ), script, "Unknown TF2 weapon family" )
	};

	static Loadout Swing( string arms, string prefix ) => new( arms, prefix, Hold: WeaponHolds.Melee, Attack: "swing_a" );
	static Loadout Shotgun( string arms, string prefix = "" ) => new( arms, prefix, 32, WeaponHolds.Shotgun, Shells: true );
	static Loadout Rocket( Payload round, string prefix = "dh_" ) => new( "soldier", prefix, 20, WeaponHolds.Shoulder, round, Shells: true );
	static Loadout Device( string arms, string prefix, Tool tool, string attack = "draw" ) => new( arms, prefix, Hold: tool is Tool.Grapple or Tool.Wrangler ? WeaponHolds.Pistol : WeaponHolds.Item, ToolType: tool, Attack: attack );

	/// <summary>Third-person grip in the holder bone's local space. Packs use the spine instead of a hand.</summary>
	public Transform? WorldGrip => ToolType switch
	{
		Tool.Parachute => new Transform( new Vector3( -48, 2, 0 ), new Angles( 0, 90, 90 ).ToRotation(), 0.8f ),
		Tool.Thruster => new Transform( new Vector3( -50, -7.5f, 0 ), new Angles( 0, 180, 90 ).ToRotation(), 0.8f ),
		_ when Hold == WeaponHolds.Shoulder => new Transform( new Vector3( -6.5f, 0, -2 ) ),
		_ when Prefix is "p_" or "pstl_" => new Transform( new Vector3( -1, 0, -2.5f ) ),
		_ => null
	};

	public void Configure( ViewModel view, string name )
	{
		view.ReplaceHands = false;
		view.FieldOfView = 54;
		view.Idle = name == "bread_bite" ? "breadglove_idle_a" : Prefix + Idle;
		view.Draw = name switch
		{
			"sapper" or "ap_sap" or "snack_attack" => Prefix + "drawDeployed",
			"bread_bite" => "breadglove_draw_b",
			"fists_of_steel" => "bg_metal_draw",
			_ => Prefix + "draw"
		};
		view.Fire = name switch
		{
			"dragons_fury" => "df_fire",
			"hot_hand" => "slap",
			_ => Prefix + Attack
		};
		view.Reload = Prefix + "reload";
		view.IsIncremental = Shells;
		if ( Shells )
		{
			var action = name switch { "cow_mangler_5000" => "mangler_", "loch_n_load" => "loch_", _ => Prefix };
			var suffix = name == "black_box" ? "_alt" : "";
			view.Reload = action + "reload_start" + suffix;
			view.ReloadInsert = action + "reload_loop" + suffix;
			view.ReloadEnd = action + (Round is Payload.Rocket or Payload.DirectHit or Payload.EnergyBall ? "reload_finish" : "reload_end") + suffix;
		}
		if ( Prefix == "wb_" ) view.SecondaryFire = "wb_fire";
		if ( Prefix == "ft_" ) view.SecondaryFire = "ft_alt_fire";
	}
}
