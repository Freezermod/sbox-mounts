namespace Unity.LittleKitty;

/// <summary>
/// What a kind of character is like. Sizes and speeds are for a character with a <see cref="CastMember.Size"/> of 1.
/// Clips that end with an asterisk repeat for as long as they're needed.
/// </summary>
internal sealed record Species( string Name, Vector3 Hull, float Health )
{
	/// <summary>What they walk and run with, from slow to fast, and how fast that moves them when it plays normally.</summary>
	public (string Clip, float Speed)[] Gaits { get; init; } = [];
	public float WalkSpeed { get; init; }
	public float RunSpeed { get; init; }

	/// <summary>Flies instead of walking.</summary>
	public bool Flies { get; init; }

	/// <summary>How far above the ground they always stay, for those who fly and never land.</summary>
	public float Hover { get; init; }

	/// <summary>What they do while they stand around. The first is between everything else.</summary>
	public string[] Idles { get; init; }

	/// <summary>Things to do, each with the clips for it in order.</summary>
	public string[][] Acts { get; init; } = [];

	/// <summary>What they do while something holds them in the air, and how fast it plays.</summary>
	public (string Clip, float Rate) Held { get => field.Clip is null ? Kicking : field; init; }

	/// <summary>What they do while they fall.</summary>
	public (string Clip, float Rate) Falling { get => field.Clip is null ? Held : field; init; }

	/// <summary>How they get back on their feet.</summary>
	public string[] Landing { get; init; } = [];

	/// <summary>Most have nothing for being in the air, so they do what they usually do in a panic.</summary>
	public (string Clip, float Rate) Kicking => (Gaits.Length > 0 ? Gaits[^1].Clip + '*' : Idles[0], 2.5f);

	/// <summary>What they do when a player uses them.</summary>
	public string[] Greeting { get; init; } = [];
	public string Use { get; init; } = "Talk";
	public string Hurt { get; init; }
	public string Scared { get; init; }

	/// <summary>Other species and factions that they run from when they see them.</summary>
	public string[] Fears { get; init; } = [];
	public float Sight { get; init; } = 250;
}

/// <summary>Someone who lives in the city.</summary>
/// <param name="Object">The end of the path of the object that has their model.</param>
/// <param name="Voice">The start of the names of their sounds.</param>
internal sealed record CastMember( string Name, string Title, string Object, Species Species, string Voice, float Size = 1 )
{
	/// <summary>What only they do.</summary>
	public string[][] Acts { get; init; } = [];
}

internal static class Cast
{
	static readonly string[] Sit = ["Cat_Stand_To_Sit", "Cat_Sit_Idle*", "Cat_Sit_To_Stand"];

	/// <summary>Clips that only the cat that's played in the game has. All cats have the same skeleton.</summary>
	public static readonly string[] SharedClips = ["Cat_Being_Carried_01", "Cat_Flail_Fall", "Cat_Fall_Land", "Cat_Fall_RecoverClumsy"];

	static readonly Species Cat = new( "cat", new( 22, 7, 15 ), 50 )
	{
		Gaits = [("Cat_Walk", 20), ("Cat_Trot", 41), ("Cat_Run", 102)],
		WalkSpeed = 34,
		RunSpeed = 150,
		Idles = ["Cat_Idle01*", "Cat_Idle02*", "Cat_Idle03*", "Cat_Idle04*"],
		Acts =
		[
			Sit,
			["Cat_Stand_To_Sit", "Cat_Sit_To_Lie", "Cat_Lie_Idle_1*", "Cat_Lie_To_Sleep", "Cat_Sleep*", "Cat_Sleep_To_Lie", "Cat_Lie_To_Sit", "Cat_Sit_To_Stand"],
			["Cat_Idle_Clean"],
			["Cat_Stretch_01"],
			["Cat_Stretch_02"],
			["Cat_Tail_Chase"]
		],
		Held = ("Cat_Being_Carried_01*", 1.5f),
		Falling = ("Cat_Flail_Fall*", 1),
		Landing = ["Cat_Fall_Land", "Cat_Fall_RecoverClumsy"],
		Greeting = Sit,
		Use = "Pet",
		Hurt = "Cat Scream",
		Scared = "vo_cat_protagonist_effort_hiss",
		Fears = ["dog"]
	};

	static readonly Species Dog = new( "dog", new( 32, 10, 26 ), 80 )
	{
		Gaits = [("Shiba_Walk", 30)],
		WalkSpeed = 36,
		RunSpeed = 130,
		Idles = ["Shiba_Idle_01*", "Shiba_Idle_02*", "Shiba_Idle_03*"],
		Acts = [["Shiba_Yawn_01"], ["Shiba_Happy_Dig", "Shiba_Happy_Dig_Loop*", "Shiba_Happy_Dig_Exit"], ["ShibaMean_Play"]],
		Greeting = ["ShibaMean_Play"],
		Use = "Pet",
		Hurt = "sfx_dog_whine",
		Scared = "sfx_dog_whine"
	};

	static readonly Species Duckling = new( "duckling", new( 7, 6, 9 ), 20 )
	{
		Gaits = [("Duckling_Walk_01", 33), ("Duckling_HopWalk_01", 60)],
		WalkSpeed = 33,
		RunSpeed = 98,
		Idles = ["Duckling_Idle_01*", "Duckling_Idle_02*", "Duckling_Idle_03*", "Duckling_Idle_04*"],
		Acts = [["Duckling_Hop_InPlace*"], ["Duckling_Sleep_Enter", "Duckling_Sleep*", "Duckling_Sleep_Exit"], ["Duckling_Talk*"]],
		Held = ("Duckling_InAir_Flapping_Loop*", 1.5f),
		Landing = ["Duckling_Walk_Tumble_01"],
		Use = "Follow",
		Hurt = "Duckling_Chirp",
		Scared = "Duckling_Chirp",
		Fears = ["dog"]
	};

	static readonly Species Bird = new( "bird", new( 3, 3, 3 ), 5 )
	{
		Flies = true,
		Gaits = [("LB_hopforward", 25), ("LB_flystraight", 220)],
		WalkSpeed = 25,
		RunSpeed = 220,
		Idles = ["LB_watch01*", "LB_watch02*"],
		Acts = [["LB_peck", "LB_peck"], ["LB_preen"], ["LB_ruffle"], ["LB_sing"]],
		Use = null,
		Scared = "sfx_smallBird_startled",
		Hurt = "sfx_smallBird_catch",
		Fears = ["cat", "dog", "person", Sandbox.Npcs.Factions.Player],
		Sight = 110
	};

	static readonly Species Robot = Bird with
	{
		Hull = new( 12, 10, 16 ),
		Health = 30,
		Gaits = [("RobotBird_Fly_Loop", 220)],
		Idles = ["RobotBird_Ground_Idle*"],
		Acts = [],
		Scared = "sfx_roboBird_startled",
		Hurt = "sfx_roboBird_catch"
	};

	static readonly Species Person = new( "person", new( 20, 20, 72 ), 100 )
	{
		Gaits = [("Ped_Walk", 66), ("Ped_Jog", 150)],
		WalkSpeed = 55,
		RunSpeed = 160,
		Idles = ["Ped_Idle*", "female_idle_breath*"],
		Acts =
		[
			["Idle_CheckWatch*"], ["Idle_Think_Start", "Idle_Think_Loop*", "Idle_Think_End"], ["Confused_LookAround*"], ["Human_Idle_HappySway"],
			["Human_Take_Out_Phone", "Human_Idle_Text_On_Phone*", "Human_Put_Away_Phone"], ["Human_Head_Tilt"], ["Human_Gesture_Shrug_Whatever"]
		],
		Held = ("Falling*", 0.7f),
		Falling = ("Falling*", 1.3f),
		Landing = ["LandHigh"],
		Greeting = ["Human_Cute_Little_Wave"],
		Fears = [Sandbox.Npcs.Factions.Enemy, Sandbox.Npcs.Factions.Monster],
		Sight = 400
	};

	/// <summary>His only clip has him beating his wings.</summary>
	static readonly Species Beetle = new( "beetle", new( 8, 8, 12 ), 10 )
	{
		Flies = true,
		Hover = 30,
		WalkSpeed = 15,
		RunSpeed = 60,
		Idles = ["BI_Idle_Worried_01*"]
	};

	/// <summary>Characters that the game only has standing around get along without walking.</summary>
	static Species Resident( string name, Vector3 hull, float health, params string[] idles ) => new( name, hull, health ) { Idles = idles };

	static CastMember Human( string name, string title, string parent, string voice ) => new( name, title, $"{parent}/Character_Pedestrian", Person, voice );

	static readonly CastMember[] Members =
	[
		new( "kitty", "Kitty", "MC", Cat, "vo_cat_protagonist_talk" ),
		new( "streetwise_cat", "Streetwise Cat", "VetCat/VC_fbxRiG", Cat, "vo_cat_vet_talk", 1.6f ),
		new( "mayor_cat", "Mayor Cat", "MayorCat/PC_fbxRiG", Cat, "vo_cat_mayor_talk", 1.45f ),
		new( "boss_cat", "Boss Cat", "CastleCat", Cat, "Cat Meow", 1.3f ) { Acts = [["Cat_Emote_Muffins_Start", "Cat_Emote_Muffins_Loop*", "Cat_Emote_Muffins_End"]] },
		new( "sunbeam_cat", "Sunbeam Cat", "SunbeamCat", Cat, "vo_cat_sunbeam_talk" ),
		new( "mario", "Mario", "Mario", Cat, "Cat Meow", 1.25f ) { Acts = [["Cat_Emote_Cleaning_Loop*"]] },
		new( "felix", "Felix", "ScaredyCat/SC_fbxRIG_1", Cat, "vo_felix_talk", 1.3f ),
		new( "posca", "Posca", "PoscaCat/SC_fbxRIG", Cat, "vo_posca_talk", 1.1f ),
		new( "taffy", "Taffy", "TaffyReal/PC_fbxRiG", Cat, "vo_taffy_talk_annoyed", 1.45f ),

		new( "big_potato", "Big Potato", "DigDoggo", Dog, "sfx_dog_shiba_bark" ),
		new( "dog_with_bone", "Dog With Bone", "Shiba_Mean", Dog with { Greeting = [], Fears = [], Use = null }, "sfx_dog_shiba_bark" ),

		new( "papa_duck", "Papa Duck", "DuckDad/DuckDad_fbxRIG", Resident( "duck", new( 18, 14, 22 ), 40, "DD_Chill_Idle_01*", "DD_Anxious_Idle_01*" ) with
		{
			Acts = [["DD_Sleeping_Idle_01*"]],
			Greeting = ["DD_Anxious_Idle_01*"],
			Hurt = "Duck 01"
		}, "vo_duckDad_talk" ),
		new( "pickles", "Pickles", "DucklingA", Duckling, "vo_duckling_chirp" ),
		new( "crumble", "Crumble", "DucklingB", Duckling, "vo_duckling_chirp" ),
		new( "sam", "Sam", "DucklingC", Duckling, "vo_duckling_chirp" ),
		new( "tater", "Tater", "DucklingD", Duckling, "vo_duckling_chirp" ),

		new( "crow", "Crow", "Crow", Resident( "crow", new( 22, 12, 20 ), 40, "Crow_Idles*" ) with
		{
			Acts =
			[
				["Crow_Caw_1"], ["Crow_Caw_2"], ["Crow_Caw_3"], ["Crow_Gesture_BigFlap_Start", "Crow_Gesture_BigFlap_Loop*", "Crow_Gesture_BigFlap_end"],
				["Crow_Gesture_WingSpread_Start", "Crow_Gesture_WingSpread_Loop*", "Crow_Gesture_WingSpread_End"]
			],
			Held = ("Crow_Gesture_BigFlap_Loop*", 1.5f),
			Landing = ["Crow_Gesture_BigFlap_end"],
			Greeting = ["Crow_Gesture_Proud_Start", "Crow_Gesture_Proud_Loop*", "Crow_Gesture_Proud_End"],
			Hurt = "vo_crow_croak"
		}, "vo_crow_talk" ),
		new( "tanuki", "Tanuki", "Tanuki", Resident( "tanuki", new( 34, 14, 24 ), 60, "Tanuki_Idle_A*", "Tanuki_Idle_B*", "Tanuki_Idle_C*" ) with
		{
			Acts = [["Tanuki_Sit", "Tanuki_Sit_Idle_A*", "Tanuki_Sit_Idle_B*", "Tanuki_Stand"]],
			Held = ("Tanuki_Pipe_Stuck_Struggle_01*", 1.2f),
			Falling = ("Tanuki_Pipe_Stuck_Scrabble_01*", 1.5f),
			Greeting = ["Tanuki_Talk_01", "Tanuki_Talk_02"]
		}, "vo_tanuki_talk" ),
		new( "beetle", "Beetle", "BI_fbxRIG", Beetle, "vo_beetle_talk" ),
		new( "chameleon", "Chameleon", "Cham_fbxRIG", Resident( "chameleon", new( 18, 8, 9 ), 20, "Cham_Idle_01*", "Cham_Idle_02*" ), "vo_chameleon_talk" ),
		new( "turtle", "Turtle", "Turtle", Resident( "turtle", new( 14, 12, 5 ), 60, "Turtle_Idle*" ) with
		{
			Acts = [["Turtle_Shell_Enter", "Turtle_Shel_Exit"]],
			Held = ("Turtle_Shell_Enter", 2),
			Landing = ["Turtle_Shel_Exit"]
		}, "vo_turtle_talk" ),

		new( "orange_bird", "Orange Bird", "LittleBird_Orange Variant", Bird, "sfx_smallBird_chirp" ),
		new( "blue_bird", "Blue Bird", "LittleBird_Blue Variant", Bird, "sfx_smallBird_chirp" ),
		new( "yellow_bird", "Yellow Bird", "LittleBird_Yellow Variant", Bird, "sfx_smallBird_chirp" ),
		new( "gecku_bird", "Gecku", "RamuneBird", Bird, "sfx_smallBird_chirp" ),
		new( "robot_bird", "Robot Bird", "LittleBird_Robot", Robot, "sfx_roboBird_chirp" ),

		Human( "businessman", "Businessman", "Character_Pedestrian_Default", "vo_humanMale_type01" ),
		Human( "shop_clerk", "Shop Clerk", "Character_Convinience_Variant", "vo_humanFemale_type01" ),
		Human( "gecku_clerk", "Gecku Store Clerk", "GeckuStoreCharacter", "vo_humanFemale_type02" ),
		Human( "fisher", "Fisher", "Character_Fisher Variant", "vo_humanMale_type02" ),
		Human( "gardener", "Gardener", "Character_Gardener Variant", "vo_humanFemale_type01" ),
		Human( "construction_worker", "Construction Worker", "Character_ConstructionWorker Variant", "vo_humanMale_type02" ),
		new( "grocer", "Grocer", "Human_Grocer", Person, "vo_humanFemale_type02" ),
		Human( "painter", "Painter", "Character_Pedestrian_Painter Variant", "vo_humanMale_type01" )
	];

	static readonly Dictionary<string, CastMember> ByObject = Members.ToDictionary( m => m.Object );
	static readonly Dictionary<string, CastMember> ByName = Members.ToDictionary( m => m.Name );

	public static CastMember Of( string path )
	{
		int leaf = path.LastIndexOf( '/' );
		int parent = leaf > 0 ? path.LastIndexOf( '/', leaf - 1 ) : -1;
		return ByObject.GetValueOrDefault( path[(parent + 1)..] ) ?? ByObject.GetValueOrDefault( path[(leaf + 1)..] );
	}

	public static CastMember Find( string name ) => name is null ? null : ByName.GetValueOrDefault( name );
}
