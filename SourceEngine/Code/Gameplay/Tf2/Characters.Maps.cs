namespace Source1.Tf2;

public static partial class Characters
{
	static IEnumerable<EntityDefinition> MapCharacters()
	{
		static string Packed( string map, string model ) => $"maps/{map}/pak/models/{model}.mdl";
		foreach ( var (id, title, map) in new[] { ("saxton", "Saxton Hale", "vsh_skirmish"), ("santa", "Santa Hale", "vsh_maul"), ("hell", "Hell Hale", "vsh_outburst") } )
			yield return Walker( $"{id}_hale", title, Packed( map, $"vsh/player/{id}_hale" ), 3000, 340,
				configure: p => Monster( p, MonsterAttack.Style.Fists, 80, 65 * 3 ) );

		foreach ( var actor in Classes )
		{
			// Infection equips the zombies with fists, then applies the class attributes from const.nut.
			var damage = 65 * (actor.Class switch { "heavy" => 2.2f, "spy" => 0.8f, _ => 1 });
			var speed = actor.Class switch { "scout" => 700, "heavy" => 207, _ => actor.Speed };
			yield return Walker( $"infected_{actor.Class}", $"Infected {actor.Title}", Packed( "zi_atoll", $"player/{actor.Class}_infected" ),
				actor.Class == "heavy" ? actor.Health + 225 : actor.Health, speed, blue: true,
				configure: p => Monster( p, MonsterAttack.Style.Fists, 64, damage ) );
		}

		yield return Walker( "krampus", "Krampus", Packed( "koth_krampus", "bots/krampus" ), 3000, 250, idle: "krampus_idle", move: "krampus_walk",
			configure: p => Monster( p, MonsterAttack.Style.Krampus, 300, delay: 32 / 66f ) );
		yield return Walker( "seal", "Selbyen Seal", Packed( "pd_selbyen", "props_selbyen/seal" ), 100, 80, idle: "idle", move: "walk", height: 40 );
		yield return Walker( "reindeer_pyro", "SnowVille Reindeer", Packed( "pd_snowville_event", "bots/pyro/deer_pyro" ), 175, 300,
			idle: "Stand_LOSER", move: "Run_LOSER", configure: p => p.Root.GetComponent<Character>( true ).TimedFootsteps = true );
		yield return Walker( "scarecrow", "Farmageddon Scarecrow", Packed( "pd_farmageddon", "bots/farmageddon/scarecrow" ), 50, 300, configure: Skeleton );
		yield return Walker( "skeleton_mafia", "Spineyard Skeleton", Packed( "pl_spineyard", "bots/vineyard_event/skeleton_sniper_mafia" ), 50, 300, configure: Skeleton );
		yield return Walker( "toxic_skeleton", "Toxic Skeleton", Packed( "koth_toxic", "props_toxic/skeleton_sniper_forcegreen" ), 50, 300, configure: Skeleton );
		yield return Walker( "burnt_hatman", "Burnt Horsemann", Packed( "plr_hacksaw_event", "bots/headless_hatman_burnt" ), 3000, 400,
			"models/weapons/c_models/c_bigaxe/c_bigaxe.mdl", idle: "Stand_ITEM1", move: "Run_ITEM1", footstep: "Halloween.HeadlessBossFootfalls", configure: Horsemann );
		yield return Walker( "pumpkin_buster", "Pumpkin Sentry Buster", Packed( "cp_freaky_fair", "bots/demo/bot_sentry_buster_pumpkin" ),
			2500, 400, scale: 1.75f, footstep: "MVM.SentryBusterStep", configure: Buster );
		yield return Walker( "botler", "Botler", Packed( "koth_synthetic_event", "bots/hwn_botler/hwn_botler" ), 50, 300, configure: Skeleton );
		yield return Walker( "botler_boss", "Botler Boss", Packed( "koth_synthetic_event", "bots/hwn_botler/hwn_botler_boss" ), 3500, 300, scale: 2,
			configure: p =>
			{
				Skeleton( p );
				p.Root.GetComponent<Character>( true ).Health = 5000;
			} );
		for ( int i = 1; i <= 4; i++ )
			yield return Walker( $"embargo_worker{i}", $"Embargo Butler {i}", Packed( "pl_embargo", $"bots/bot_worker/robot_butler_worker{(i == 1 ? "" : i.ToString())}" ),
				100, 80, idle: "idle", move: "idle", height: 68 );
	}
}
