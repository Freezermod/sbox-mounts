namespace Source1.Tf2;

[Library]
public static partial class Characters
{
	static readonly (string Class, string Title, int Health, int Speed, string Primary, string Secondary, string Melee, int GiantHealth)[] Classes =
	[
		("scout", "Scout", 125, 400, "scattergun", "pistol_scout", "bat", 1600),
		("soldier", "Soldier", 200, 240, "rocketlauncher", "shotgun_soldier", "shovel", 3800),
		("pyro", "Pyro", 175, 300, "flamethrower", "shotgun_pyro", "fireaxe", 3000),
		("demo", "Demoman", 175, 280, "grenadelauncher", "pipebomblauncher", "bottle", 3300),
		("heavy", "Heavy", 300, 230, "minigun", "shotgun_hwg", "fists", 5000),
		("engineer", "Engineer", 125, 300, "shotgun_primary", "pistol", "wrench", 0),
		("medic", "Medic", 150, 320, "syringegun_medic", "medigun", "bonesaw", 4500),
		("sniper", "Sniper", 125, 300, "sniperrifle", "smg", "club", 0),
		("spy", "Spy", 125, 320, null, "revolver", "knife", 0)
	];

	[Entities.Definitions]
	public static IEnumerable<EntityDefinition> All()
	{
		foreach ( var (id, title, health, speed, primary, secondary, melee, giantHealth) in Classes )
		{
			var slot = primary is null ? Mercenary.AnimationSlot( secondary, "SECONDARY" ) : Mercenary.AnimationSlot( primary, "PRIMARY" );
			var idle = $"stand_{slot}";
			var run = $"run_{slot}";

			void Arm( EntityPrefab p )
			{
				var npc = p.Root.GetComponent<Character>( true );
				npc.Passive = false;
				npc.Friendly = !npc.Blue;
				npc.HatesCombine = false;
				p.Root.AddComponent<Sandbox.Npcs.BaseNpcInventory>().MaxSlots = 3;
				var fighter = p.Root.AddComponent<Mercenary>();
				fighter.Primary = primary;
				fighter.Secondary = secondary;
				fighter.CloseWeapon = melee;
			}

			void ArmGiant( EntityPrefab p )
			{
				Arm( p );
				var fighter = p.Root.GetComponent<Mercenary>( true );
				fighter.Giant = true;
				fighter.Primary = id == "medic" ? null : primary;
				fighter.Secondary = id == "medic" ? "quick_fix" : null;
				fighter.CloseWeapon = null;
			}

			foreach ( var blue in new[] { false, true } )
				yield return Walker( blue ? $"{id}_blu" : id, $"{title} ({(blue ? "BLU" : "RED")})", $"models/player/{id}.mdl", health, speed, blue: blue, idle: idle, move: run, configure: Arm, voice: title );
			var bot = $"models/bots/{id}/bot_{id}.mdl";
			yield return Walker( $"robot_{id}", $"Robot {title}", bot, health, speed, idle: idle, move: run, configure: Arm, blue: true, voice: title, voicePrefix: "MVM_", footstep: "MVM.BotStep" );
			// The stock robot_giant.pop templates restrict giants to a single weapon.
			var giantModel = id != "medic";
			if ( giantHealth > 0 )
				yield return Walker( $"giant_{id}", $"Giant {title}", giantModel ? $"models/bots/{id}_boss/bot_{id}_boss.mdl" : bot,
					giantHealth, id == "scout" ? speed : speed / 2, idle: giantModel ? idle : "stand_SECONDARY", move: giantModel ? run : "run_SECONDARY",
					configure: ArmGiant, blue: true, scale: 1.75f, voice: title, voicePrefix: giantModel ? "M_MVM_" : "MVM_",
					footstep: giantModel ? $"MVM.Giant{title}Step" : "MVM.BotStep" );
		}
		yield return Walker( "sentry_buster", "Sentry Buster", "models/bots/demo/bot_sentry_buster.mdl", 2500, 400, scale: 1.75f, footstep: "MVM.SentryBusterStep", configure: Buster );
		foreach ( var (type, model, height) in new[] { ("A", "bot_worker_a", 68), ("B", "bot_worker2", 62), ("C", "bot_worker3", 87) } )
		{
			foreach ( var blue in new[] { false, true } )
				yield return Walker( $"{model}{(blue ? "_blu" : "")}", $"Worker {type} ({(blue ? "BLU" : "RED")})",
					$"models/bots/bot_worker/{model}.mdl", 100, 80, blue: blue, idle: "idle", move: "idle", height: height, worker: true );
		}
		yield return Walker( "tank_boss", "MvM Tank", "models/bots/boss_bot/boss_tank.mdl", 25000, 75,
			idle: "movement", move: "movement", height: 140, width: 150, configure: TankParts );
		foreach ( var actor in Halloween() ) yield return actor;
		foreach ( var actor in MapCharacters() ) yield return actor;
	}

	static IEnumerable<EntityDefinition> Halloween()
	{
		const string skeleton = "models/bots/skeleton_sniper/skeleton_sniper.mdl";
		yield return Walker( "skeleton", "Skeleton", skeleton, 50, 300, configure: Skeleton );
		yield return Walker( "mini_skeleton", "Mini Skeleton", skeleton, 50, 300, scale: 0.5f, configure: Skeleton );
		yield return Walker( "skeleton_king", "Skeleton King", "models/bots/skeleton_sniper_boss/skeleton_sniper_boss.mdl", 1000, 300,
			"models/player/items/demo/crown.mdl", scale: 2, configure: Skeleton );
		yield return Walker( "headless_hatman", "Horseless Headless Horsemann", "models/bots/headless_hatman.mdl", 3000, 400,
			"models/weapons/c_models/c_bigaxe/c_bigaxe.mdl", idle: "Stand_ITEM1", move: "Run_ITEM1", footstep: "Halloween.HeadlessBossFootfalls", configure: Horsemann );
		yield return Walker( "merasmus", "Merasmus", "models/bots/merasmus/merasmus.mdl", 33750, 300,
			configure: p => Monster( p, MonsterAttack.Style.Merasmus, 180, 70 ) );
		yield return Walker( "eyeball_boss", "MONOCULUS!", "models/props_halloween/halloween_demoeye.mdl", 8000, 160,
			idle: "lookaround1", move: "lookaround1", flying: true, configure: p => Monster( p, MonsterAttack.Style.Monoculus, 700 ) );
		yield return Walker( "ghost", "Ghost", "models/props_halloween/ghost_no_hat.mdl", 100, 90, idle: "idle", move: "idle" );
	}

	static void Monster( EntityPrefab p, MonsterAttack.Style attack, float range, float damage = 0, float delay = 0.2f )
	{
		var npc = p.Root.GetComponent<Character>( true );
		npc.Passive = false;
		npc.AttackRange = range;
		npc.AttackDamage = damage;
		npc.AttackDelay = delay;
		npc.AttackInterval = 1;
		p.Root.AddComponent<MonsterAttack>().Attack = attack;
	}

	static void Skeleton( EntityPrefab p )
	{
		var scale = p.Root.LocalScale.x;
		var (range, damage) = scale switch { < 1 => (40, 20), > 1 => (100, 100), _ => (50, 30) };
		Monster( p, MonsterAttack.Style.Skeleton, range, damage, 0 );
	}

	static void Horsemann( EntityPrefab p ) => Monster( p, MonsterAttack.Style.Horsemann, 200, delay: 0.58f );

	static void Buster( EntityPrefab p )
	{
		var npc = p.Root.GetComponent<Character>( true );
		npc.Passive = false;
		npc.HatesCombine = false;
		npc.Blue = true;
		p.Root.AddComponent<SentryBuster>();
	}

	static EntityDefinition Walker( string id, string title, string model, int health, int speed, string weapon = null, bool blue = false, float scale = 1, string idle = "stand_MELEE", string move = "run_MELEE", bool flying = false, string footstep = null, float height = 82, float width = 48, System.Action<EntityPrefab> configure = null, string voice = null, string voicePrefix = "", bool worker = false )
		=> new( "tf2", EntityKind.Npc, id, title, model, idle )
		{
			Build = p =>
			{
				var npc = p.Npc<Character>();
				npc.Blue = blue;
				npc.Footstep = footstep;
				npc.PlayerClass = voice;
				if ( voice is not null && string.IsNullOrEmpty( voicePrefix ) )
				{
					var face = p.Root.GetComponent<ActorFace>( true );
					face.RepeatExpression = true;
					face.PhonemeFile = $"player/{Path.GetFileNameWithoutExtension( model )}/phonemes/phonemes";
				}
				npc.VoicePrefix = voicePrefix;
				npc.Worker = worker;
				npc.Idle = idle;
				npc.Move = move;
				npc.Attack = null;
				npc.Passive = true;
				npc.Health = npc.MaxHealth = health;
				npc.MoveSpeed = speed;
				npc.EyeHeight = height * 0.83f * scale;
				p.Root.LocalScale = Vector3.One * scale;
				if ( blue ) p.Renderer.MaterialGroup = "Skin 1";
				if ( flying ) npc.Locomotion = CreatureNpc.Locomotions.Flying;
				else
				{
					p.Navigation( radius: width * 0.5f, height: height, walk: speed * 0.5f, run: speed, opensDoors: true );
					// The spawn menu places by render bounds. Let the body settle onto its collision hull.
					p.Root.GetComponent<Rigidbody>( true ).MotionEnabled = true;
				}
				p.Box( width, height );
				configure?.Invoke( p );
				if ( weapon is not null ) Attach( p, npc.Renderer, weapon );
			}
		};

	static SkinnedModelRenderer Attach( EntityPrefab p, SkinnedModelRenderer body, string model )
	{
		p.AddModel( new GameObject( body.GameObject, true, System.IO.Path.GetFileNameWithoutExtension( model ) ) );
		p.Model.ModelPath = model;
		p.Renderer.BoneMergeTarget = body;
		// MountedModel enables the attachment once its mesh is ready.
		p.Renderer.Enabled = false;
		return p.Renderer;
	}

	static void TankParts( EntityPrefab p )
	{
		const string folder = "models/bots/boss_bot/";
		var body = p.Renderer;
		foreach ( var side in new[] { "l", "r" } )
		{
			var tread = Attach( p, body, $"{folder}tank_track_{side}.mdl" );
			tread.GameObject.AddComponent<TankTrack>().Renderer = tread;
		}
		Attach( p, body, $"{folder}bomb_mechanism.mdl" );
	}
}
