namespace Source1.Tf2;

/// <summary>Item variants share a weapon script. Only model, sound and balance overrides belong here.</summary>
internal sealed record Item( string Name, string Title, string Model, float Damage = 1, float Delay = 1, float Clip = 1,
	float Pellets = 1, string Fire = null, string Reload = null, string Swing = null, string Hit = null )
{
	public string Shield { get; init; }
	static readonly Item Eyelander = new( "eyelander", "Eyelander", "models/weapons/c_models/c_claymore/c_claymore.mdl", Swing: "Weapon_Sword.Swing", Hit: "Weapon_Sword.HitFlesh" );

	internal static readonly IReadOnlyDictionary<string, Item[]> ByScript = new Dictionary<string, Item[]>
	{
		["bat"] =
		[
			new( "bat", "Bat", "models/weapons/c_models/c_bat.mdl" ),
			new( "candy_cane", "Candy Cane", "models/workshop/weapons/c_models/c_candy_cane/c_candy_cane.mdl" ),
			new( "boston_basher", "Boston Basher", "models/workshop/weapons/c_models/c_boston_basher/c_boston_basher.mdl", Hit: "BostonBasher.Impact" ),
			new( "sun_on_a_stick", "Sun-on-a-Stick", "models/workshop/weapons/c_models/c_rift_fire_mace/c_rift_fire_mace.mdl", Damage: 0.75f ),
			new( "fan_owar", "Fan O'War", "models/workshop_partner/weapons/c_models/c_shogun_warfan/c_shogun_warfan.mdl", Damage: 0.25f ),
			new( "atomizer", "Atomizer", "models/workshop/weapons/c_models/c_bonk_bat/c_bonk_bat.mdl" ),
			new( "three_rune_blade", "Three-Rune Blade", "models/workshop/weapons/c_models/c_scout_sword/c_scout_sword.mdl", Swing: "Weapon_Sword.Swing", Hit: "Weapon_Sword.HitFlesh" ),
		],
		["bat_fish"] =
		[
			new( "holy_mackerel", "Holy Mackerel", "models/workshop/weapons/c_models/c_holymackerel/c_holymackerel.mdl", Hit: "Weapon_HolyMackerel.HitFlesh" ),
			new( "unarmed_combat", "Unarmed Combat", "models/workshop/weapons/c_models/c_unarmed_combat/c_unarmed_combat.mdl", Hit: "Weapon_HolyMackerel.HitFlesh" ),
		],
		["bat_giftwrap"] =
		[
			new( "wrap_assassin", "Wrap Assassin", "models/workshop/weapons/c_models/c_xms_giftwrap/c_xms_giftwrap.mdl", Damage: 0.35f, Hit: "BallBuster.HitFlesh" ),
		],
		["bat_wood"] =
		[
			new( "sandman", "Sandman", "models/weapons/c_models/c_wooden_bat/c_wooden_bat.mdl" ),
		],
		["bonesaw"] =
		[
			new( "bonesaw", "Bonesaw", "models/weapons/c_models/c_bonesaw/c_bonesaw.mdl" ),
			new( "ubersaw", "Übersaw", "models/weapons/c_models/c_ubersaw/c_ubersaw.mdl", Delay: 1.2f, Hit: "Weapon_UberSaw.HitFlesh" ),
			new( "vita_saw", "Vita-Saw", "models/workshop/weapons/c_models/c_uberneedle/c_uberneedle.mdl", Hit: "Weapon_UberSaw.HitFlesh" ),
			new( "amputator", "Amputator", "models/workshop/weapons/c_models/c_amputator/c_amputator.mdl", Damage: 0.8f ),
			new( "solemn_vow", "Solemn Vow", "models/weapons/c_models/c_hippocrates_bust/c_hippocrates_bust.mdl", Delay: 1.1f, Hit: "Weapon_Machete.HitFlesh" ),
		],
		["bottle"] =
		[
			new( "bottle", "Bottle", "models/weapons/c_models/c_bottle/c_bottle.mdl" ),
			new( "scottish_handshake", "Scottish Handshake", "models/workshop/weapons/c_models/c_scotland_shard/c_scotland_shard.mdl" ),
		],
		["breakable_sign"] =
		[
			new( "neon_annihilator", "Neon Annihilator", "models/workshop_partner/weapons/c_models/c_sd_neonsign/c_sd_neonsign.mdl", Hit: "Neon_Sign.ImpactFlesh" ),
		],
		["buff_item"] =
		[
			new( "buff_banner", "Buff Banner", "models/weapons/c_models/c_bugle/c_bugle.mdl" ),
			new( "battalions_backup", "Battalion's Backup", "models/workshop/weapons/c_models/c_battalion_bugle/c_battalion_bugle.mdl" ),
			new( "concheror", "Concheror", "models/workshop_partner/weapons/c_models/c_shogun_warhorn/c_shogun_warhorn.mdl" ),
		],
		["cannon"] =
		[
			new( "loose_cannon", "Loose Cannon", "models/workshop/weapons/c_models/c_demo_cannon/c_demo_cannon.mdl" ),
		],
		["charged_smg"] =
		[
			new( "cleaners_carbine", "Cleaner's Carbine", "models/workshop/weapons/c_models/c_pro_smg/c_pro_smg.mdl", Delay: 1.25f, Clip: 0.8f, Fire: "Weapon_UrbanProfessional.Single" ),
		],
		["cleaver"] =
		[
			new( "flying_guillotine", "Flying Guillotine", "models/workshop_partner/weapons/c_models/c_sd_cleaver/c_sd_cleaver.mdl", Fire: "Cleaver.Single" ),
		],
		["club"] =
		[
			new( "club", "Kukri", "models/weapons/c_models/c_machete/c_machete.mdl" ),
			new( "tribalmans_shiv", "Tribalman's Shiv", "models/workshop/weapons/c_models/c_wood_machete/c_wood_machete.mdl", Damage: 0.5f ),
			new( "bushwacka", "Bushwacka", "models/workshop/weapons/c_models/c_croc_knife/c_croc_knife.mdl" ),
			new( "shahanshah", "Shahanshah", "models/workshop/weapons/c_models/c_scimitar/c_scimitar.mdl" ),
		],
		["compound_bow"] =
		[
			new( "huntsman", "Huntsman", "models/weapons/c_models/c_bow/c_bow.mdl" ),
			new( "fortified_compound", "Fortified Compound", "models/workshop_partner/weapons/c_models/c_bow_thief/c_bow_thief.mdl" ),
		],
		["crossbow"] =
		[
			new( "crusaders_crossbow", "Crusader's Crossbow", "models/workshop/weapons/c_models/c_crusaders_crossbow/c_crusaders_crossbow.mdl", Fire: "Weapon_CrusadersCrossbow.Single" ),
		],
		["drg_pomson"] =
		[
			new( "pomson_6000", "Pomson 6000", "models/workshop/weapons/c_models/c_drg_pomson/c_drg_pomson.mdl", Fire: "Weapon_Pomson.Single", Reload: "Weapon_Pomson.Reload" ),
		],
		["fireaxe"] =
		[
			new( "fireaxe", "Fire Axe", "models/weapons/c_models/c_fireaxe_pyro/c_fireaxe_pyro.mdl" ),
			new( "axtinguisher", "Axtinguisher", "models/weapons/c_models/c_axtinguisher/c_axtinguisher_pyro.mdl" ),
			new( "homewrecker", "Homewrecker", "models/workshop/weapons/c_models/c_sledgehammer/c_sledgehammer.mdl", Hit: "Weapon_Machete.HitFlesh" ),
			new( "powerjack", "Powerjack", "models/workshop/weapons/c_models/c_powerjack/c_powerjack.mdl", Hit: "Weapon_Machete.HitFlesh" ),
			new( "back_scratcher", "Back Scratcher", "models/workshop/weapons/c_models/c_back_scratcher/c_back_scratcher.mdl", Damage: 1.25f ),
			new( "sharpened_volcano_fragment", "Sharpened Volcano Fragment", "models/workshop/weapons/c_models/c_rift_fire_axe/c_rift_fire_axe.mdl", Damage: 0.8f ),
			new( "postal_pummeler", "Postal Pummeler", "models/workshop/weapons/c_models/c_mailbox/c_mailbox.mdl" ),
			new( "maul", "Maul", "models/workshop/weapons/c_models/c_rfa_hammer/c_rfa_hammer.mdl", Hit: "Weapon_Machete.HitFlesh" ),
			new( "third_degree", "Third Degree", "models/workshop/weapons/c_models/c_drg_thirddegree/c_drg_thirddegree.mdl", Hit: "Weapon_3rd_degree.HitFlesh" ),
			new( "lollichop", "Lollichop", "models/weapons/c_models/c_lollichop/c_lollichop.mdl" ),
		],
		["fists"] =
		[
			new( "fists", "Fists", "models/weapons/v_models/v_fist_heavy.mdl" ),
			new( "killing_gloves_of_boxing", "Killing Gloves of Boxing", "models/weapons/c_models/c_boxing_gloves/c_boxing_gloves.mdl", Delay: 1.2f, Swing: "Weapon_BoxingGloves.Miss", Hit: "Weapon_BoxingGloves.HitFlesh" ),
			new( "gloves_of_running_urgently", "Gloves of Running Urgently", "models/weapons/c_models/c_boxing_gloves/c_boxing_gloves.mdl", Swing: "Weapon_BoxingGloves.Miss", Hit: "Weapon_BoxingGloves.HitFlesh" ),
			new( "warriors_spirit", "Warrior's Spirit", "models/workshop/weapons/c_models/c_bear_claw/c_bear_claw.mdl", Damage: 1.3f, Swing: "Weapon_BoxingGloves.Miss", Hit: "Weapon_BoxingGloves.HitFlesh" ),
			new( "fists_of_steel", "Fists of Steel", "models/workshop/weapons/c_models/c_fists_of_steel/c_fists_of_steel.mdl", Swing: "Weapon_MetalGloves.Miss", Hit: "Weapon_MetalGloves.HitFlesh" ),
			new( "eviction_notice", "Eviction Notice", "models/workshop/weapons/c_models/c_eviction_notice/c_eviction_notice.mdl", Damage: 0.4f, Delay: 0.6f, Swing: "EvictionNotice.Swing", Hit: "EvictionNotice.Impact" ),
			new( "apoco_fists", "Apoco-Fists", "models/workshop/weapons/c_models/c_sr3_punch/c_sr3_punch.mdl", Swing: "Weapon_BoxingGloves.Miss", Hit: "Weapon_BoxingGloves.HitFlesh" ),
			new( "holiday_punch", "Holiday Punch", "models/workshop/weapons/c_models/c_xms_gloves/c_xms_gloves.mdl", Hit: "Weapon_mittens.HitFlesh" ),
			new( "bread_bite", "Bread Bite", "models/weapons/c_models/c_breadmonster_gloves/c_breadmonster_gloves.mdl", Swing: "Weapon_BoxingGloves.Miss", Hit: "Weapon_BoxingGloves.HitFlesh" ),
		],
		["flamethrower"] =
		[
			new( "flamethrower", "Flame Thrower", "models/weapons/c_models/c_flamethrower/c_flamethrower.mdl" ),
			new( "backburner", "Backburner", "models/weapons/c_models/c_flamethrower/c_backburner.mdl", Fire: "Weapon_BackBurner.FireStart" ),
			new( "degreaser", "Degreaser", "models/workshop/weapons/c_models/c_degreaser/c_degreaser.mdl", Fire: "Weapon_Degreaser.FireStart" ),
			new( "phlogistinator", "Phlogistinator", "models/workshop/weapons/c_models/c_drg_phlogistinator/c_drg_phlogistinator.mdl", Fire: "Weapon_phlogistinator.FireStart" ),
			new( "rainblower", "Rainblower", "models/weapons/c_models/c_rainblower/c_rainblower.mdl", Fire: "Weapon_Rainblower.Fire" ),
		],
		["flaregun"] =
		[
			new( "flare_gun", "Flare Gun", "models/weapons/c_models/c_flaregun_pyro/c_flaregun_pyro.mdl" ),
			new( "detonator", "Detonator", "models/workshop/weapons/c_models/c_detonator/c_detonator.mdl", Damage: 0.75f, Fire: "Weapon_Detonator.Fire" ),
			new( "scorch_shot", "Scorch Shot", "models/workshop/weapons/c_models/c_scorch_shot/c_scorch_shot.mdl", Damage: 0.65f, Fire: "Weapon_ScorchShot.Single" ),
		],
		["flaregun_revenge"] =
		[
			new( "manmelter", "Manmelter", "models/workshop/weapons/c_models/c_drg_manmelter/c_drg_manmelter.mdl" ),
		],
		["grapplinghook"] =
		[
			new( "grapplinghook", "Grappling Hook", "models/weapons/c_models/c_grappling_hook/c_grappling_hook.mdl" ),
		],
		["grenadelauncher"] =
		[
			new( "grenadelauncher", "Grenade Launcher", "models/weapons/c_models/c_grenadelauncher/c_grenadelauncher.mdl" ),
			new( "loch_n_load", "Loch-n-Load", "models/workshop/weapons/c_models/c_lochnload/c_lochnload.mdl", Clip: 0.75f, Fire: "Weapon_LochnLoad.Single" ),
			new( "iron_bomber", "Iron Bomber", "models/workshop/weapons/c_models/c_quadball/c_quadball.mdl", Fire: "Weapon_TackyGrenadier.Single" ),
		],
		["handgun_scout_primary"] =
		[
			new( "shortstop", "Shortstop", "models/workshop/weapons/c_models/c_shortstop/c_shortstop.mdl", Fire: "Weapon_Short_Stop.Single", Reload: "Weapon_Short_Stop.Reload" ),
		],
		["handgun_scout_secondary"] =
		[
			new( "winger", "Winger", "models/workshop/weapons/c_models/c_winger_pistol/c_winger_pistol.mdl", Damage: 1.15f, Clip: 0.4f, Fire: "Weapon_Winger.Single" ),
			new( "pretty_boys_pocket_pistol", "Pretty Boy's Pocket Pistol", "models/workshop/weapons/c_models/c_pep_pistol/c_pep_pistol.mdl", Delay: 0.85f, Clip: 0.75f, Fire: "Weapon_PickPocket_Pistol.Single" ),
		],
		["jar"] =
		[
			new( "jarate", "Jarate", "models/weapons/c_models/urinejar.mdl", Fire: "Weapon_Jarate.Single" ),
			new( "self_aware_beauty_mark", "Self-Aware Beauty Mark", "models/weapons/c_models/c_breadmonster/c_breadmonster.mdl", Fire: "Weapon_Jarate.Single" ),
		],
		["jar_gas"] =
		[
			new( "gas_passer", "Gas Passer", "models/weapons/c_models/c_gascan/c_gascan.mdl", Fire: "Weapon_GasCan.Throw" ),
		],
		["jar_milk"] =
		[
			new( "mad_milk", "Mad Milk", "models/workshop/weapons/c_models/c_madmilk/c_madmilk.mdl", Fire: "Weapon_Jarate.Single" ),
			new( "mutated_milk", "Mutated Milk", "models/weapons/c_models/c_breadmonster/c_breadmonster_milk.mdl", Fire: "Weapon_Jarate.Single" ),
		],
		["katana"] =
		[
			new( "half_zatoichi", "Half-Zatoichi", "models/workshop_partner/weapons/c_models/c_shogun_katana/c_shogun_katana.mdl" ),
		],
		["knife"] =
		[
			new( "knife", "Knife", "models/weapons/c_models/c_knife/c_knife.mdl" ),
			new( "your_eternal_reward", "Your Eternal Reward", "models/workshop/weapons/c_models/c_eternal_reward/c_eternal_reward.mdl" ),
			new( "connivers_kunai", "Conniver's Kunai", "models/workshop_partner/weapons/c_models/c_shogun_kunai/c_shogun_kunai.mdl" ),
			new( "big_earner", "Big Earner", "models/workshop/weapons/c_models/c_switchblade/c_switchblade.mdl" ),
			new( "wanga_prick", "Wanga Prick", "models/workshop/weapons/c_models/c_voodoo_pin/c_voodoo_pin.mdl" ),
			new( "sharp_dresser", "Sharp Dresser", "models/workshop/weapons/c_models/c_acr_hookblade/c_acr_hookblade.mdl", Hit: "Weapon_Assassin_Knife.HitFlesh" ),
			new( "spy_cicle", "Spy-cicle", "models/workshop/weapons/c_models/c_xms_cold_shoulder/c_xms_cold_shoulder.mdl" ),
			new( "black_rose", "Black Rose", "models/workshop/weapons/c_models/c_ava_roseknife/c_ava_roseknife.mdl" ),
		],
		["laser_pointer"] =
		[
			new( "wrangler", "Wrangler", "models/weapons/c_models/c_wrangler.mdl", Fire: "Weapon_Ambassador.Single" ),
		],
		["lunchbox"] =
		[
			new( "sandvich", "Sandvich", "models/weapons/c_models/c_sandwich/c_sandwich.mdl" ),
			new( "dalokohs_bar", "Dalokohs Bar", "models/workshop/weapons/c_models/c_chocolate/c_chocolate.mdl" ),
			new( "buffalo_steak_sandvich", "Buffalo Steak Sandvich", "models/workshop/weapons/c_models/c_buffalo_steak/c_buffalo_steak.mdl" ),
			new( "fishcake", "Fishcake", "models/workshop/weapons/c_models/c_fishcake/c_fishcake.mdl" ),
			new( "robo_sandvich", "Robo-Sandvich", "models/weapons/c_models/c_sandwich/c_robo_sandwich.mdl" ),
			new( "second_banana", "Second Banana", "models/weapons/c_models/c_banana/c_banana.mdl" ),
		],
		["lunchbox_drink"] =
		[
			new( "bonk_atomic_punch", "Bonk! Atomic Punch", "models/weapons/c_models/c_energy_drink/c_energy_drink.mdl" ),
			new( "crit_a_cola", "Crit-a-Cola", "models/weapons/c_models/c_energy_drink/c_energy_drink.mdl" ),
		],
		["mechanical_arm"] =
		[
			new( "short_circuit", "Short Circuit", "models/workshop_partner/weapons/c_models/c_dex_arm/c_dex_arm.mdl", Fire: "Weapon_BarretsArm.Zap" ),
		],
		["medigun"] =
		[
			new( "medigun", "Medi Gun", "models/weapons/c_models/c_medigun/c_medigun.mdl" ),
			new( "kritzkrieg", "Kritzkrieg", "models/weapons/c_models/c_medigun/c_medigun.mdl" ),
			new( "quick_fix", "Quick-Fix", "models/weapons/c_models/c_proto_medigun/c_proto_medigun.mdl" ),
			new( "vaccinator", "Vaccinator", "models/workshop/weapons/c_models/c_medigun_defense/c_medigun_defense.mdl" ),
		],
		["minigun"] =
		[
			new( "minigun", "Minigun", "models/weapons/c_models/c_minigun/c_minigun.mdl" ),
			new( "natascha", "Natascha", "models/weapons/c_models/c_minigun/c_minigun_natascha.mdl", Damage: 0.75f, Reload: "Weapon_Minifun.Reload" ),
			new( "iron_curtain", "Iron Curtain", "models/workshop/weapons/c_models/c_iron_curtain/c_iron_curtain.mdl" ),
			new( "brass_beast", "Brass Beast", "models/workshop/weapons/c_models/c_gatling_gun/c_gatling_gun.mdl", Damage: 1.2f, Reload: "Weapon_Gatling.Reload" ),
			new( "tomislav", "Tomislav", "models/workshop/weapons/c_models/c_tomislav/c_tomislav.mdl", Delay: 1.2f, Reload: "Weapon_Gatling.Reload" ),
			new( "huo_long_heater", "Huo-Long Heater", "models/workshop_partner/weapons/c_models/c_canton/c_canton.mdl", Damage: 0.9f ),
		],
		["parachute"] =
		[
			new( "base_jumper", "B.A.S.E. Jumper", "models/workshop/weapons/c_models/c_paratooper_pack/c_paratrooper_pack.mdl" ),
		],
		["particle_cannon"] =
		[
			new( "cow_mangler_5000", "Cow Mangler 5000", "models/workshop/weapons/c_models/c_drg_cowmangler/c_drg_cowmangler.mdl", Fire: "Weapon_CowMangler.Single", Reload: "Weapon_CowMangler.Reload" ),
		],
		["pep_brawler_blaster"] =
		[
			new( "baby_faces_blaster", "Baby Face's Blaster", "models/workshop/weapons/c_models/c_pep_scattergun/c_pep_scattergun.mdl", Clip: 0.66f, Fire: "Weapon_Brawler_Blaster.Single" ),
		],
		["pipebomblauncher"] =
		[
			new( "pipebomblauncher", "Stickybomb Launcher", "models/weapons/c_models/c_stickybomb_launcher/c_stickybomb_launcher.mdl" ),
			new( "scottish_resistance", "Scottish Resistance", "models/weapons/c_models/c_scottish_resistance/c_scottish_resistance.mdl", Delay: 0.75f ),
			new( "stickybomb_jumper", "Stickybomb Jumper", "models/weapons/c_models/c_sticky_jumper/c_sticky_jumper.mdl", Damage: 0f, Fire: "Weapon_Sticky_Jumper.Single" ),
			new( "quickiebomb_launcher", "Quickiebomb Launcher", "models/workshop/weapons/c_models/c_kingmaker_sticky/c_kingmaker_sticky.mdl", Damage: 0.85f, Clip: 0.5f, Fire: "Weapon_AirBurster.Single" ),
		],
		["pistol"] =
		[
			new( "pistol", "Pistol (Engineer)", "models/weapons/c_models/c_pistol/c_pistol.mdl" ),
			new( "lugermorph", "Lugermorph", "models/workshop/weapons/c_models/c_ttg_max_gun/c_ttg_max_gun.mdl" ),
		],
		["pistol_scout"] =
		[
			new( "pistol_scout", "Pistol (Scout)", "models/weapons/c_models/c_pistol/c_pistol.mdl" ),
		],
		["raygun"] =
		[
			new( "righteous_bison", "Righteous Bison", "models/workshop/weapons/c_models/c_drg_righteousbison/c_drg_righteousbison.mdl", Fire: "Weapon_Bison.Single", Reload: "Weapon_Bison.Reload" ),
		],
		["revolver"] =
		[
			new( "revolver", "Revolver", "models/weapons/c_models/c_revolver/c_revolver.mdl" ),
			new( "ambassador", "Ambassador", "models/weapons/c_models/c_ambassador/c_ambassador.mdl", Damage: 0.85f, Delay: 1.2f, Fire: "Weapon_Ambassador.Single" ),
			new( "big_kill", "Big Kill", "models/workshop/weapons/c_models/c_ttg_sam_gun/c_ttg_sam_gun.mdl" ),
			new( "letranger", "L'Etranger", "models/workshop/weapons/c_models/c_letranger/c_letranger.mdl", Damage: 0.8f, Fire: "Weapon_Letranger.Single" ),
			new( "enforcer", "Enforcer", "models/workshop/weapons/c_models/c_snub_nose/c_snub_nose.mdl", Delay: 1.2f, Fire: "Weapon_Enforcer.Single" ),
			new( "diamondback", "Diamondback", "models/workshop_partner/weapons/c_models/c_dex_revolver/c_dex_revolver.mdl", Damage: 0.85f, Fire: "Weapon_Diamond_Back.Single" ),
		],
		["robot_arm"] =
		[
			new( "gunslinger", "Gunslinger", "models/weapons/c_models/c_engineer_gunslinger.mdl" ),
		],
		["rocketlauncher"] =
		[
			new( "rocketlauncher", "Rocket Launcher", "models/weapons/c_models/c_rocketlauncher/c_rocketlauncher.mdl" ),
			new( "black_box", "Black Box", "models/workshop/weapons/c_models/c_blackbox/c_blackbox.mdl", Clip: 0.75f, Fire: "Weapon_RPG_BlackBox.Single" ),
			new( "rocket_jumper", "Rocket Jumper", "models/weapons/c_models/c_rocketjumper/c_rocketjumper.mdl", Damage: 0f, Fire: "Weapon_Rocket_Jumper.Single" ),
			new( "liberty_launcher", "Liberty Launcher", "models/workshop/weapons/c_models/c_liberty_launcher/c_liberty_launcher.mdl", Damage: 0.75f, Clip: 1.25f, Fire: "Weapon_Liberty_Launcher.Single" ),
			new( "original", "Original", "models/workshop_partner/weapons/c_models/c_bet_rocketlauncher/c_bet_rocketlauncher.mdl", Fire: "Weapon_QuakeRPG.Single", Reload: "Weapon_QuakeRPG.Reload" ),
			new( "beggars_bazooka", "Beggar's Bazooka", "models/workshop/weapons/c_models/c_dumpster_device/c_dumpster_device.mdl", Delay: 0.3f, Clip: 0.75f, Fire: "Weapon_Does_Dumpster.Single", Reload: "Weapon_DumpsterRocket.Reload" ),
		],
		["rocketlauncher_airstrike"] =
		[
			new( "air_strike", "Air Strike", "models/workshop/weapons/c_models/c_atom_launcher/c_atom_launcher.mdl", Damage: 0.85f ),
		],
		["rocketlauncher_directhit"] =
		[
			new( "direct_hit", "Direct Hit", "models/weapons/c_models/c_directhit/c_directhit.mdl", Damage: 1.25f ),
		],
		["rocketlauncher_fireball"] =
		[
			new( "dragons_fury", "Dragon's Fury", "models/weapons/c_models/c_flameball/c_flameball.mdl", Fire: "Weapon_DragonsFury.Single" ),
		],
		["rocketpack"] =
		[
			new( "thermal_thruster", "Thermal Thruster", "models/weapons/c_models/c_rocketpack/c_rocketpack.mdl" ),
		],
		["sapper"] =
		[
			new( "sapper", "Sapper", "models/weapons/c_models/c_sapper/c_sapper.mdl" ),
			new( "red_tape_recorder", "Red-Tape Recorder", "models/workshop_partner/weapons/c_models/c_sd_sapper/c_sd_sapper.mdl" ),
			new( "ap_sap", "Ap-Sap", "models/weapons/c_models/c_p2rec/c_p2rec.mdl" ),
			new( "snack_attack", "Snack Attack", "models/weapons/c_models/c_breadmonster_sapper/c_breadmonster_sapper.mdl" ),
		],
		["scattergun"] =
		[
			new( "scattergun", "Scattergun", "models/weapons/c_models/c_scattergun.mdl" ),
			new( "force_a_nature", "Force-A-Nature", "models/weapons/c_models/c_double_barrel.mdl", Damage: 0.9f, Delay: 0.5f, Clip: 0.34f, Pellets: 1.2f, Fire: "Weapon_Scatter_Gun_Double.Single" ),
			new( "back_scatter", "Back Scatter", "models/workshop/weapons/c_models/c_scatterdrum/c_scatterdrum.mdl", Clip: 0.66f, Fire: "Weapon_Back_Scatter.Single" ),
		],
		["sentry_revenge"] =
		[
			new( "frontier_justice", "Frontier Justice", "models/weapons/c_models/c_frontierjustice/c_frontierjustice.mdl", Clip: 0.5f, Fire: "Weapon_FrontierJustice.Single" ),
		],
		["shotgun_building_rescue"] =
		[
			new( "rescue_ranger", "Rescue Ranger", "models/workshop/weapons/c_models/c_tele_shotgun/c_tele_shotgun.mdl", Clip: 0.66f, Fire: "Weapon_RescueRanger.Single" ),
		],
		["shotgun_hwg"] =
		[
			new( "shotgun_hwg", "Shotgun (Heavy)", "models/weapons/c_models/c_shotgun/c_shotgun.mdl" ),
			new( "family_business", "Family Business", "models/workshop/weapons/c_models/c_russian_riot/c_russian_riot.mdl", Damage: 0.85f, Delay: 0.85f, Clip: 1.33f, Fire: "Weapon_FamilyBusiness.Single" ),
		],
		["shotgun_primary"] =
		[
			new( "shotgun_primary", "Shotgun (Engineer)", "models/weapons/c_models/c_shotgun/c_shotgun.mdl" ),
			new( "widowmaker", "Widowmaker", "models/workshop_partner/weapons/c_models/c_dex_shotgun/c_dex_shotgun.mdl", Fire: "Weapon_WidowMaker.Single" ),
			new( "panic_attack", "Panic Attack", "models/workshop/weapons/c_models/c_trenchgun/c_trenchgun.mdl", Damage: 0.8f, Pellets: 1.5f, Fire: "Weapon_BackShot_Shotty.Single" ),
		],
		["shotgun_pyro"] =
		[
			new( "shotgun_pyro", "Shotgun (Pyro)", "models/weapons/c_models/c_shotgun/c_shotgun.mdl" ),
		],
		["shotgun_soldier"] =
		[
			new( "shotgun_soldier", "Shotgun (Soldier)", "models/weapons/c_models/c_shotgun/c_shotgun.mdl" ),
			new( "reserve_shooter", "Reserve Shooter", "models/workshop/weapons/c_models/c_reserve_shooter/c_reserve_shooter.mdl", Clip: 0.66f, Fire: "Weapon_Reserve_Shooter.Single" ),
		],
		["shovel"] =
		[
			new( "shovel", "Shovel", "models/weapons/c_models/c_shovel/c_shovel.mdl" ),
			new( "equalizer", "Equalizer", "models/weapons/c_models/c_pickaxe/c_pickaxe_s2.mdl", Swing: "Weapon_PickAxe.Swing", Hit: "Weapon_PickAxe.HitFlesh" ),
			new( "pain_train", "Pain Train", "models/workshop/weapons/c_models/c_paintrain/c_paintrain.mdl", Swing: "Weapon_PickAxe.Swing", Hit: "Weapon_PickAxe.HitFlesh" ),
			new( "frying_pan", "Frying Pan", "models/weapons/c_models/c_frying_pan/c_frying_pan.mdl", Swing: "Weapon_Machete.Miss", Hit: "FryingPan.HitFlesh" ),
			new( "market_gardener", "Market Gardener", "models/workshop/weapons/c_models/c_market_gardener/c_market_gardener.mdl", Delay: 1.2f ),
			new( "saxxy", "Saxxy", "models/weapons/c_models/c_saxxy/c_saxxy.mdl", Swing: "Weapon_Machete.Miss", Hit: "Weapon_Machete.HitFlesh" ),
			new( "disciplinary_action", "Disciplinary Action", "models/workshop/weapons/c_models/c_riding_crop/c_riding_crop.mdl", Damage: 0.75f, Swing: "DisciplineDevice.Swing", Hit: "DisciplineDevice.Impact" ),
			new( "conscientious_objector", "Conscientious Objector", "models/workshop/weapons/c_models/c_picket/c_picket.mdl", Swing: "Weapon_Machete.Miss", Hit: "Weapon_Machete.HitFlesh" ),
			new( "escape_plan", "Escape Plan", "models/weapons/c_models/c_pickaxe/c_pickaxe.mdl", Swing: "Weapon_PickAxe.Swing", Hit: "Weapon_PickAxe.HitFlesh" ),
			new( "freedom_staff", "Freedom Staff", "models/workshop_partner/weapons/c_models/c_tw_eagle/c_tw_eagle.mdl", Swing: "Weapon_Machete.Miss", Hit: "Weapon_Machete.HitFlesh" ),
			new( "bat_outta_hell", "Bat Outta Hell", "models/workshop/weapons/c_models/c_skullbat/c_skullbat.mdl", Swing: "Weapon_Machete.Miss", Hit: "Weapon_Machete.HitFlesh" ),
			new( "memory_maker", "Memory Maker", "models/weapons/c_models/c_8mm_camera/c_8mm_camera.mdl", Swing: "Weapon_Machete.Miss", Hit: "Weapon_Machete.HitFlesh" ),
			new( "ham_shank", "Ham Shank", "models/workshop/weapons/c_models/c_ham/c_ham.mdl", Swing: "Weapon_Machete.Miss", Hit: "Weapon_HolyMackerel.HitFlesh" ),
			new( "golden_frying_pan", "Golden Frying Pan", "models/weapons/c_models/c_frying_pan/c_frying_pan.mdl", Swing: "Weapon_Machete.Miss", Hit: "FryingPan.HitFlesh" ),
			new( "necro_smasher", "Necro Smasher", "models/weapons/c_models/c_carnival_mallet/c_carnival_mallet.mdl", Swing: "Weapon_Machete.Miss", Hit: "Weapon_Machete.HitFlesh" ),
			new( "crossing_guard", "Crossing Guard", "models/workshop/weapons/c_models/c_crossing_guard/c_crossing_guard.mdl", Swing: "Weapon_Machete.Miss", Hit: "Weapon_Machete.HitFlesh" ),
		],
		["slap"] =
		[
			new( "hot_hand", "Hot Hand", "models/weapons/c_models/c_slapping_glove/c_slapping_glove.mdl", Swing: "Weapon_Slap.Swing" ),
		],
		["smg"] =
		[
			new( "smg", "SMG", "models/weapons/c_models/c_smg/c_smg.mdl" ),
		],
		["sniperrifle"] =
		[
			new( "sniperrifle", "Sniper Rifle", "models/weapons/c_models/c_sniperrifle/c_sniperrifle.mdl" ),
			new( "sydney_sleeper", "Sydney Sleeper", "models/workshop/weapons/c_models/c_sydney_sleeper/c_sydney_sleeper.mdl", Fire: "Weapon_SydneySleeper.Single" ),
			new( "machina", "Machina", "models/workshop_partner/weapons/c_models/c_dex_sniperrifle/c_dex_sniperrifle.mdl", Fire: "Weapon_SniperRailgun_Large.Single", Reload: "Weapon_SniperRailgun.WorldReload" ),
			new( "hitmans_heatmaker", "Hitman's Heatmaker", "models/workshop/weapons/c_models/c_pro_rifle/c_pro_rifle.mdl", Fire: "Weapon_ProSniperRifle.Single" ),
			new( "awper_hand", "AWPer Hand", "models/weapons/c_models/c_csgo_awp/c_csgo_awp.mdl", Fire: "Weapon_AWP.Single" ),
		],
		["sniperrifle_classic"] =
		[
			new( "classic", "Classic", "models/weapons/c_models/c_tfc_sniperrifle/c_tfc_sniperrifle.mdl", Fire: "Weapon_ClassicSniperRifle.Single" ),
		],
		["sniperrifle_decap"] =
		[
			new( "bazaar_bargain", "Bazaar Bargain", "models/workshop/weapons/c_models/c_bazaar_sniper/c_bazaar_sniper.mdl", Fire: "Weapon_Bazaar_Bargain.Single" ),
		],
		["soda_popper"] =
		[
			new( "soda_popper", "Soda Popper", "models/workshop/weapons/c_models/c_soda_popper/c_soda_popper.mdl", Delay: 0.5f, Clip: 0.34f, Fire: "Weapon_Soda_Popper.Single" ),
		],
		["spellbook"] =
		[
			new( "spellbook", "Spellbook", "models/props_halloween/hwn_spellbook_incomplete.mdl", Fire: "Halloween.spell_fireball_cast" ),
		],
		["stickbomb"] =
		[
			new( "ullapool_caber", "Ullapool Caber", "models/workshop/weapons/c_models/c_caber/c_caber.mdl", Delay: 1.2f ),
		],
		["sword"] =
		[
			Eyelander,
			Eyelander with { Name = "chargin_targe", Title = "Chargin' Targe", Shield = "models/weapons/c_models/c_targe/c_targe.mdl" },
			Eyelander with { Name = "splendid_screen", Title = "Splendid Screen", Shield = "models/workshop/weapons/c_models/c_persian_shield/c_persian_shield.mdl" },
			Eyelander with { Name = "tide_turner", Title = "Tide Turner", Shield = "models/workshop/weapons/c_models/c_wheel_shield/c_wheel_shield.mdl" },
			new( "scotsmans_skullcutter", "Scotsman's Skullcutter", "models/workshop/weapons/c_models/c_battleaxe/c_battleaxe.mdl", Damage: 1.2f, Swing: "Weapon_Sword.Swing", Hit: "Weapon_Sword.HitFlesh" ),
			new( "horseless_headless_horsemans_headtaker", "Horseless Headless Horseman's Headtaker", "models/weapons/c_models/c_headtaker/c_headtaker.mdl", Swing: "Weapon_Sword.Swing", Hit: "Halloween.HeadlessBossAxeHitFlesh" ),
			new( "claidheamh_mor", "Claidheamh Mòr", "models/workshop/weapons/c_models/c_claidheamohmor/c_claidheamohmor.mdl", Swing: "Weapon_Sword.Swing", Hit: "Weapon_Sword.HitFlesh" ),
			new( "persian_persuader", "Persian Persuader", "models/workshop/weapons/c_models/c_demo_sultan_sword/c_demo_sultan_sword.mdl", Swing: "Weapon_Sword.Swing", Hit: "Weapon_Sword.HitFlesh" ),
			new( "nessies_nine_iron", "Nessie's Nine Iron", "models/workshop/weapons/c_models/c_golfclub/c_golfclub.mdl", Swing: "Weapon_Sword.Swing", Hit: "Weapon_Sword.HitFlesh" ),
		],
		["syringegun_medic"] =
		[
			new( "syringegun_medic", "Syringe Gun", "models/weapons/c_models/c_syringegun/c_syringegun.mdl" ),
			new( "blutsauger", "Blutsauger", "models/weapons/c_models/c_leechgun/c_leechgun.mdl" ),
			new( "overdose", "Overdose", "models/weapons/c_models/c_proto_syringegun/c_proto_syringegun.mdl", Damage: 0.85f, Fire: "Weapon_Overdose.Single" ),
		],
		["wrench"] =
		[
			new( "wrench", "Wrench", "models/weapons/c_models/c_wrench/c_wrench.mdl" ),
			new( "southern_hospitality", "Southern Hospitality", "models/workshop/weapons/c_models/c_spikewrench/c_spikewrench.mdl" ),
			new( "golden_wrench", "Golden Wrench", "models/weapons/c_models/c_wrench/c_wrench.mdl" ),
			new( "jag", "Jag", "models/workshop/weapons/c_models/c_jag/c_jag.mdl", Damage: 0.75f, Delay: 0.85f ),
			new( "eureka_effect", "Eureka Effect", "models/workshop/weapons/c_models/c_drg_wrenchmotron/c_drg_wrenchmotron.mdl" ),
		],
	};
}
