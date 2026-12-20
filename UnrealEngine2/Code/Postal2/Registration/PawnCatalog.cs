using Sandbox;
using Sandbox.Mounting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnrealEngine2.Formats;

namespace UnrealEngine2.Postal2.Npcs;

internal sealed partial class PawnCatalog
{
	internal static readonly string[] ZombieAttacks = ["z_swipeleft", "z_swiperight", "z_smash", "z_smash_alt", "z_spit"];

	static MountedPawn.FormationSettings FormationFor( Defaults manager, Defaults controller )
	{
		if ( manager.FormationRadius <= 0 || manager.FormationOffsets is <= 0 or > 256 || manager.FormationRadials is <= 0 or > 256 ) return null;
		var offsets = new List<Vector3>();
		var spacing = 2 * manager.FormationRadius;
		for ( int row = 0; offsets.Count < manager.FormationOffsets && row <= 3 * manager.FormationOffsets; row++ )
		{
			float radius = manager.MinFormationRadius + row * manager.FormationRadius;
			for ( int i = 0; i < manager.FormationRadials; i++ )
			{
				var offset = Rotation.FromYaw( 360f * i / manager.FormationRadials ).Forward * radius;
				if ( !offsets.Exists( other => other.DistanceSquared( offset ) < spacing * spacing ) ) offsets.Add( offset );
			}
		}
		return new( offsets.ToArray(), manager.FormationRadius, manager.FormationDirOffset, manager.FormationDropHeight,
			manager.FormationUpdateInterval, controller.MoveReachedRadius, controller.MoveWalkRadius );
	}

	sealed record Entry( string Owner, string File, UnrealPackage Package, UnrealPackage.Export Export, string Parent );
	internal sealed record Defaults
	{
		public string Model, HeadClass, Head, HeadSkin, CoreAnimation, HeadBone = "MALE01 head";
		public Vector3 HeadOffset, HeadScale = Vector3.One;
		public string Idle = "stand", Walk = "walk", Turn, Falling, Run = "run", Death = "Die", AlternateDeath;
		public float DeathRate = 1;
		public bool IntegratedHead, StartsWithPistol;
		public string PistolPickup, WeaponBone;
		public float ArmedRunRate, PistolDropSpeed, EnemyAbandonRadius, SpotSoundChance;
		public float MoveReachedRadius, MoveWalkRadius, FormationRadius, MinFormationRadius, FormationDirOffset, FormationDropHeight, FormationUpdateInterval;
		public int FormationOffsets, FormationRadials;
		public MountedPawn.FormationSettings Formation;
		public string[] SpotSounds;
		public bool CanCarryFirearms => BystanderResponse && Walk is not null && Idle == "s_base1";
		public byte DrawType, CharacterType, RequestedGender, OnlyGender;
		public PopulationBalance Balance;
		public MeshVariant[] Variants;
		public bool ExtendedBoltons, NoChamelBoltons;
		public char Race = 'W';
		public bool ForbidRagdoll;
		public string KarmaRig;
		public string StaticModel, BoltModel;
		public Vector3 PrePivot;
		public Rotation? RelativeRotation;
		public PawnSetup.Attachment[] Boltons, CollisionBoltons;
		public string CollisionClass, CollisionModel;
		public Accessory[] Accessories = [];
		public float DamageScale = 1, SameImpactScale = 1;
		public string ImpactDamage;
		public string[] ImpactTypes;
		public bool Immune, Complains, Female, Gay, Cop, CowBoss;
		public int HeadSkinIndex;
		public float CowMilk;
		public bool DiesAfterMilked;
		public string PreChargeSound, HitWallSound;
		public float PickTargetFreq, PickDudeFreq, ChargeSpeed, ChargeDamage;
		public bool RegionalBulletDamage;
		public float BulletDamageMultiplier = 1;
		public float RunDamage, Armor, ArmorMax, HeadRatio, RifleHeadScale, ShotgunHeadScale, PistolHeadScale, HeadHitOffset;
		public string Shield;
		public float HeadDrawScale = 1, AnthraxScale = 1;
		public bool UsesZombieController;
		public Vector2 PainInterval;
		public float IdleChance;
		public string[] HitPoses;
		public float HitStrength = 1;
		public string Surface = "flesh", Controller;
		public string JumpLandingEffect;
		public string[] JumpSounds, LandingSounds, RoarSounds, WalkSteps, RunSteps, DeathSounds, IdleSounds, CowerSounds;
		public Vector2 IdleInterval;
		public float FireScale = 1, BurnDamageScale = 1, ShockScale = 1;
		public string Dialog, Gang, HateGangTag, MeanBark, Whimper, MouthBone, DroppingModel;
		public int BiteDamage, RaptorPounceDamage, RaptorBiteDamage;
		public string[] RaptorBiteSounds;
		public float PounceRate, CatchChance;
		public bool NoExtendedAnims, CannotTrain, IgnoresSenses, IgnoresHearing, Feline;
		public float JumpSpeed, GroundSpeedMax, PounceSpeed;
		public string Hiss, Sniff, Purr, ThrownSound, CatPickupSound;
		public string[] Meows;
		public float Stomach, Beg;
		public string PleaGroup;
		public MountedPawn.VoiceLine[] Pleas, Crying, FrightenedApologies, TrashTalk;
		public bool Feminine, Ghetto, Fat;
		public int AnimGroup;
		public float FemWalkPct, GhettoWalkPct, GhettoFemWalkPct;
		public bool IgnoresIgnition, RunsFromFire, ShakesOffFire, TakesHitsWithoutDamage, SuperChamp;
		public bool CanIgnite => !Immune && !CowBoss && !IgnoresIgnition && FireScale > 0;
		public DervishEffects DervishEffects;
		public CatchableCat.SeverHit DervishSeverHit;
		public float SpinRate;
		public bool WeekendCat, BystanderPawn, Zombie;
		public string SpeciesTag;
		public float MoanFreq, PathCheckTimePoint, ChargeFreq, WalkAttackTimeHalf, ChargeAttackTimeHalf, PathCheckTimeActor;
		public float SwipeRange, SwipeDamage = 15, SmashDamage = 30, SmashChance = 0.333f;
		public bool FastSwipe, LeadSpit;
		public float SpitRange, SpitChance, SpitMinSpeed, SpitMaxSpeed;
		public float? SpitDamage;
		public string SpitClass;
		public string[] SpitSounds;
		public string[] ZombieMoans, ZombieYells;
		public float DervishChance, DervishChaserChance, DervishTime, DervishSpeed, DervishDamage, DervishScale, DervishLimit, TakesDervishDamage = 1;
		public string DervishModel, DervishEnd;
		public bool CanPlayPersonStuns => PersonController && !Animal && Walk is not null && !Immune;
		public bool CanGuard => PersonController && !Animal && Walk is not null && BlockMeleeFreq > 0 && BlockMeleeTime > 0;
		public bool CanPatFire => CanIgnite && PersonController && !Animal && Walk is not null && FireScale < 1;
		public string VomitSequence => (BystanderResponse || PoliceResponse) && !Immune ? (Feminine ? "sf_vomitt2" : "s_vomit") : null;
		public string[] NauseaSounds, VomitSounds;
		public int NotifyTime;
		public bool ReportsDeath;
		public float CrouchHeight, CrouchRadius;
		public float DeathCrawlHeight, DeathCrawlRadius, DeathCrawlingPct;
		public float SafeRange, PainThreshold, Fitness, FriendDamageThreshold;
		public float SeeViewCone, ReportLooksRadius, SwitchWeaponFrequency, HolsterFrequency;
		public bool DrawWeaponWhenIdle;
		public bool PlayerHater, RiotMode, FriendlyCatCalls;
		public MountedPawn.VoiceLine[] RecognizesEnemy;
		public bool CatchesProjectiles;
		public bool IgnoresDesiredPickups, IgnoresTalker, RecognizesTaintedFood, TellsOffPetitioners, RefusesDonations, PlayerIsEnemy, PlayerIsFriend, BystanderResponse, GunCrazy, PersonController, DogFriend, WeekendDogController;
		public MountedPawn.GreetingDialogue Greeting, SmallTalk;
		public MountedPawn.HotGreetingDialogue HotGreeting;
		public MountedPawn.InsultDialogue InsultReplies;
		public bool CellUser, ScaredOfPantsDown;
		public MountedPawn.VoiceLine[] PantsDownRemarks, ClearShotLines, GetDownLines, ApplauseLines;
		public string ClappingSound, CellPhoneClass, CellRing, CellBeep;
		public float IdleCellChance;
		public MountedPawn.VoiceLine[] CellGreetings, CellTalk;
		public bool CanCall => BystanderResponse && CellUser && !Fat && !NoExtendedAnims && IdleCellChance > 0 && CellPhoneClass is not null;
		public string[] FartSounds;
		public float IdleFartChance, IdleSneezeChance, Talkative, Confidence, TalkBeforeFighting;
		public byte ViolenceTolerance;
		public float WarnPeople, Compassion, BlockMeleeFreq, BlockMeleeTime, DonutLove, Greed, Conscience, Courage, Rebel, Curiosity, Patience, Anger, Temper, Reactivity;
		public MountedPawn.VoiceLine[] Carnage, Sneezes, PleasureResponses;
		public MountedPawn.VoiceLine[] Hmm, AfterEating, FoundItem, Disgusted, BumpedLines;
		public MountedPawn.VoiceLine[] OutOfBreath, ShockLines;
		public string[] KickDead, AngryAtKicker;
		public string[] Screams, FireScreams, CallCat, HateCat, AttackAnimal;
		public MountedPawn.VoiceLine[] Surprised, WatchingCrazy, FireRemarks, PhotoReaction, WetReaction, TellOffLines;
		public MountedPawn.PoliceCommands PoliceCommands;
		public MountedPawn.ReportLines Report;
		public MountedPawn.PetitionDialogue PetitionReplies;
		public string[] Equipment;
		public int CloseWeaponIndex, FarWeaponIndex;
		public float WeaponChangeDistance;
		public bool RetaliatesWhenSplashed, Trained, Authority, FriendOfAuthority, Animal, PoliceResponse, KeepsBaton;
		public string ExtraAnimation, SinglePlayerAnimation, ParadiseLostAnimation, FatParadiseLostAnimation, MiniParadiseLostAnimation;
		public string[] LinkedAnimations;
		public bool WeekendCow, IgnoresMilkBucket, RunsScaredWhenHit, RearsWhenHit, NoRearUp, WeekendElephant, Persistent, AuthorityClass;
		public ZombieHead.DissolveSettings HeadDissolve;
		public float Mass, HeadMomentum, HeadMass, HeadRadius, MacheteScale, ScytheScale, SledgeScale, ZombieSmashScale;
		public string HeadBurst, HeadBurstSound;
		public string NeckCutSound, LimbCutSound, LimbClass, BigLimbClass, StumpClass, BigStumpClass;
		public Defaults Limb, BigLimb, Stump, BigStump, Guts;
		public string GutsClass, FemaleGuts;
		public Vector3 PartScale = Vector3.One;
		public float ScaleSpeed, SlideSpeed, PartHealth, BlastScale, SplitMomentum;
		public bool Splits;
		public bool BodyPart;
		public string[] PartMeshes, SleeveMeshes, FemaleMeshes, SkirtMeshes;
		public byte LeftArm, RightArm, LeftLeg, RightLeg, Torso, Pelvis;
		public string[] FatMeshes, FatFemaleMeshes;
		public Vector3 StumpOffset;
		public float StumpDuration;
		public string WaistCutSound, StumpBlood, GutsCurl, GutsSnake;
		public float TorsoMomentum;
		public float LimbMomentum;
		public string[] SeverBones;
		public bool Automaton, Bloodless;
		public float BodyImpactInterval;
		public float CowHeadHealth, CowScytheScale, CowMacheteScale, CowShotRange;
		public string CowHeadMesh, CowNeckClass, CowNeckMesh, CowHeadBurst;
		public bool UndeadCow;
		public bool CanLoseHead, SurvivesDismemberment, CanSever, NoDismemberment;
		public string Trumpet, ChargingSound;
		public bool ShakesGround;
		public float ChargingVolume, ChargingRadius, ShakeInterval;
		public float CalmDownChance, FeedChance, StandBeforeFeedChance;
		public string[] HurtSounds = [], Barks = [], Growls = [], BitingSounds = [];
		public string[] Skins, BodyChoices, HeadChoices, BodyPackages, HeadPackages;
		public float Acceleration, Speed, WalkingPct, ProtestingPct, TrottingPct, Health, Radius, Height, Scale = 1, WalkRate = 1, TrotRate, RunRate = 2.5f, ScaredRunRate;
	}

	internal record struct Accessory( string Bone, string Mesh, string StaticMesh, string Skin, float Scale, bool OnHead, bool Inactive, bool CanDrop );

	internal static Accessory[] ReadAccessory( Stream stream, ExportReader reader, PropertyTag tag, Accessory[] source, Func<string> model, Func<string> material )
	{
		var parts = new Accessory[System.Math.Max( source.Length, tag.ArrayIndex + 1 )];
		Array.Copy( source, parts, source.Length );
		var part = parts[tag.ArrayIndex];
		while ( reader.ReadTag( tag, out var field ) )
		{
			part = field.Name switch
			{
				"Bone" => part with { Bone = reader.ReadObjectName() },
				"Mesh" => part with { Mesh = model() },
				"StaticMesh" => part with { StaticMesh = model() },
				"Skin" => part with { Skin = material() },
				"DrawScale" => part with { Scale = reader.ReadSingle() },
				"bAttachToHead" => part with { OnHead = field.BoolValue },
				"bCanDrop" => part with { CanDrop = field.BoolValue },
				"bInActive" => part with { Inactive = field.BoolValue },
				_ => part
			};
			stream.Position = field.End;
		}
		parts[tag.ArrayIndex] = part;
		return parts;
	}

	internal static readonly string[] LaughGestures = ["s_laugh", "pl_laugh2", "pl_laugh3"];
	readonly Dictionary<string, Entry> entries = new( StringComparer.OrdinalIgnoreCase );

	internal void Index( string owner, string file, UnrealPackage package )
	{
		foreach ( var export in package.Exports )
		{
			if ( export.Class != 0 || export.Super == 0 ) continue;
			var name = package.Names[export.Object.Name];
			entries.Add( $"{owner}/{name}", new( owner, file, package, export, package.ObjectPath( export.Super, owner ) ) );
		}
	}

	internal Dictionary<string, MapPawn> Register( MountContext context, BaseFileSystem files, GameMount mount, Weapons.WeaponCatalog weapons )
	{
		var prefabs = new Dictionary<string, MapPawn>( StringComparer.OrdinalIgnoreCase );
		var voices = new Dictionary<string, VoiceGroup[]>( StringComparer.OrdinalIgnoreCase );
		var rigs = new Dictionary<string, Base.KarmaRig>( StringComparer.OrdinalIgnoreCase );
		foreach ( var directory in new[] { "KarmaData", "Paradise Lost/KarmaData" } )
		{
			foreach ( var file in files.FindFile( directory, "*.ka" ).OrderBy( name => name, StringComparer.OrdinalIgnoreCase ) )
			{
				using var stream = files.OpenRead( $"{directory}/{file}" );
				// Retail looks up the first loaded asset with this name. Several files share a rig name.
				foreach ( var rig in Base.KarmaRig.Read( stream, Units.GameplayMassPerKarmaMass ) ) rigs.TryAdd( rig.Name, rig );
			}
		}
		var appearances = mount.Appearances = new Chameleon( mount );
		var resolved = new Dictionary<string, Defaults>( StringComparer.OrdinalIgnoreCase );
		if ( entries.ContainsKey( "BasePeople/Dude" ) )
		{
			var player = Resolve( "BasePeople/Dude" );
			mount.PlayerVisibilityRange = player.ReportLooksRadius * Units.InchesPerUnit;
			mount.PlayerViewCone = player.SeeViewCone;
		}
		mount.GunshotRange = Resolve( "Postal2Game/GunfireMarker" ).Radius;
		if ( entries.ContainsKey( "Postal2Game/DeadCatHitGuyMarker" ) ) mount.CatImpactNoticeRange = Resolve( "Postal2Game/DeadCatHitGuyMarker" ).Radius;
		if ( entries.ContainsKey( "Postal2Game/GrossThingMarker" ) ) mount.GrossThingRange = Resolve( "Postal2Game/GrossThingMarker" ).Radius;
		if ( entries.ContainsKey( "MoreGame/AuthorityOrderMarker" ) ) mount.PoliceOrderRange = Resolve( "MoreGame/AuthorityOrderMarker" ).Radius;
		if ( entries.ContainsKey( "MoreGame/AnimalAttackMarker" ) ) mount.AnimalAttackRange = Resolve( "MoreGame/AnimalAttackMarker" ).Radius;
		if ( entries.ContainsKey( "AWPawns/AWElephantShake" ) ) mount.StampedeShakeInterval = Resolve( "AWPawns/AWElephantShake" ).ShakeInterval;
		var headMarker = Resolve( "Postal2Game/DeadHeadMarker" );
		mount.DeadHeadMarker = (headMarker.Radius, headMarker.NotifyTime);
		var bodyMarker = Resolve( "Postal2Game/DeadBodyMarker" );
		mount.DeadBodyMarker = (bodyMarker.Radius, bodyMarker.NotifyTime);
		mount.AccessorySpin = Resolve( "Postal2Game/BoltonPart" ).SpinRate;
		if ( entries.ContainsKey( "GameTypes/ChameleonPlus" ) && Resolve( "GameTypes/ChameleonPlus" ) is { ExtendedBoltons: true, Variants: { } variants } )
			mount.BodyVariants = variants;
		mount.CrowdBalance = Resolve( "Postal2Game/Chameleon" ).Balance;
		mount.TunerBalance = Resolve( "FPSGame/ChameleonTuner" ).Balance;
		var graphs = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var witnessRange = Resolve( "Postal2Game/PawnShotMarker" ).Radius;
		foreach ( var (key, person, appearanceSet, selection, first) in Variants() )
		{
			var data = selection;
			if ( data.Animal && data.ImpactDamage is { } impact )
			{
				var types = new List<string>();
				while ( entries.TryGetValue( impact, out var type ) && impact != "Engine/DamageType" )
				{
					types.Add( impact );
					impact = type.Parent;
				}
				data = data with { ImpactTypes = types.ToArray() };
			}
			string[] headSkins = null;
			bool staticHead = false;
			var headRotation = Rotation.From( 0, 90, 90 );
			if ( person && data.HeadClass is not null && entries.ContainsKey( data.HeadClass ) && Resolve( data.HeadClass ) is { DrawType: 8, StaticModel: not null } rigid )
			{
				staticHead = true;
				headRotation = rigid.RelativeRotation ?? headRotation;
				data = data with { Head = rigid.StaticModel, HeadOffset = data.HeadOffset - headRotation * (rigid.PrePivot * data.HeadScale) };
			}
			if ( person && !staticHead && !data.IntegratedHead && (data.Head is null || data.HeadSkin is null) )
			{
				if ( data.HeadClass is not null && entries.ContainsKey( data.HeadClass ) && Resolve( data.HeadClass ) is { Model: not null, Skins.Length: > 0 } head )
				{
					data = data with { Head = head.Model };
					headSkins = head.Skins;
				}
				else continue;
			}
			var name = key[(key.LastIndexOf( '/' ) + 1)..];
			if ( data.Model is null || (data.Walk is not null && (data.Speed <= 0 || data.WalkingPct <= 0 || data.Radius <= 0 || data.Height <= 0)) ) continue;
			var rigName = data.KarmaRig ?? (person ? data.CharacterType switch
			{
				1 => "Avg_Big_Skel", 2 => "Avg_Fat_Skel", 3 => "Avg_Fem_Skel", 4 => "Avg_Mini_Skel", _ => "Avg_Dude_Skel"
			} : null);
			var rig = rigName is not null && !data.ForbidRagdoll ? rigs.GetValueOrDefault( rigName ) : null;
			void ConfigureBody( string model )
			{
				if ( rig is not null ) mount.SetRagdoll( model, rig );
				if ( data.CanSever && data.SeverBones is { Length: > 0 } )
				{
					mount.LimbBones.TryAdd( $"mount://{mount.Ident}/{model}", data.SeverBones );
					mount.SetBodySplit( model, "MALE01 spine1" );
				}
			}
			if ( data.CowHeadHealth > 0 && data.CowNeckClass is not null && data.HeadClass is not null )
				data = data with { CowHeadMesh = Resolve( data.HeadClass ).StaticModel, CowNeckMesh = Resolve( data.CowNeckClass ).StaticModel,
					CowHeadBurst = weapons.RegisterParticleEffect( context, data.CowHeadBurst ) };
			ConfigureBody( data.Model );
			if ( appearanceSet is not null && !data.NoChamelBoltons )
				foreach ( var variant in mount.BodyVariants )
					if ( variant.Original.Equals( data.Model, StringComparison.OrdinalIgnoreCase ) )
						foreach ( var model in variant.Alternatives ) ConfigureBody( model );
			if ( data.CanSever && !data.NoDismemberment )
			{
				Defaults Part( string type ) => type is not null && entries.ContainsKey( type ) ? Resolve( type ) : null;
				data = data with { StumpDuration = weapons.StumpDuration( data.StumpBlood ), StumpBlood = weapons.RegisterParticleEffect( context, data.StumpBlood ), GutsCurl = weapons.RegisterParticleEffect( context, data.GutsCurl ),
					GutsSnake = weapons.RegisterParticleEffect( context, data.GutsSnake ), Guts = Part( data.GutsClass ), Limb = Part( data.LimbClass ), BigLimb = Part( data.BigLimbClass ), Stump = Part( data.StumpClass ), BigStump = Part( data.BigStumpClass ) };
			}
			var title = name.EndsWith( "Pawn" ) ? name[..^4] : name;
			var id = person ? key : name;
			var graphId = first || appearanceSet?.Bodies[0].Model == data.Model ? id : $"{id}/{System.IO.Path.ChangeExtension( data.Model, null )}";
			var graph = $"animations/npcs/{graphId}.ag";
			var newGraph = graphs.Add( graph );
			var farGun = person ? weapons.PreferredWeapon( data.Equipment, data.WeaponChangeDistance > 0 ? data.FarWeaponIndex : -1 ) : null;
			string[] startingWeapons = farGun is null ? [] : [.. weapons.StartingWeapons( data.Equipment )];
			if ( data.StartsWithPistol )
			{
				farGun = weapons.FirearmFromPickup( data.PistolPickup );
				startingWeapons = farGun is null ? [] : [farGun];
			}
			var closeGun = farGun is not null && data.WeaponChangeDistance > 0 ? weapons.PreferredWeapon( data.Equipment, data.CloseWeaponIndex ) : farGun;
			string alternateWalk = null;
			if ( person && data.Idle == "s_base1" && data.Walk == "s_walk1" )
			{
				var (primary, alternate, fraction) = (data.NoExtendedAnims, data.Feminine, data.Ghetto) switch
				{
					(true, _, _) => ("holding_walk", null, 0f),
					(_, true, true) => ("sf_walk1", "sf_walk3", data.GhettoFemWalkPct),
					(_, true, false) => ("sf_walk2", "pl_s_catwalk", data.FemWalkPct),
					(_, false, true) => ("s_walk3", null, data.GhettoWalkPct),
					_ => ("s_walk1", "s_walk4", 0f)
				};
				data = data with { Walk = primary, WalkingPct = fraction > 0 ? fraction : data.WalkingPct };
				if ( data.AnimGroup != -1 ) alternateWalk = alternate;
			}
			var walk = data.Speed * data.WalkingPct;
			string death = null, alternateDeath = null;
			if ( data.Death is not null )
			{
				death = $"animations/npcs/{graphId}_death.ag";
				if ( newGraph ) context.Add( ResourceType.AnimationGraph, death, new DeathGraph( data.Model, data.Death, data.CoreAnimation, data.DeathRate ) );
				if ( data.AlternateDeath is { } alternate )
				{
					alternateDeath = $"animations/npcs/{graphId}_death_alt.ag";
					if ( newGraph ) context.Add( ResourceType.AnimationGraph, alternateDeath, new DeathGraph( data.Model, alternate, data.CoreAnimation, data.DeathRate ) );
				}
			}
			if ( data.HeadClass is not null && entries.ContainsKey( data.HeadClass ) )
			{
				var head = Resolve( data.HeadClass );
				data = data with { HeadHitOffset = 5 * Units.InchesPerUnit - head.Height * 0.5f };
				if ( data.CanSever && data.CanLoseHead && !data.NoDismemberment ) data = data with { HeadMass = head.Mass > 0 ? head.Mass : Resolve( "Engine/Actor" ).Mass, HeadRadius = head.Radius, HeadBurst = weapons.RegisterParticleEffect( context, head.HeadBurst ), HeadBurstSound = head.HeadBurstSound };
				if ( data.Zombie ) data = data with { HeadDissolve = head.HeadDissolve with { Effect = weapons.RegisterSpriteEffect( context, head.HeadDissolve.Effect ) } };
				if ( data.HeadSkin is not null )
				{
					headSkins = new string[Math.Max( head.HeadSkinIndex + 1, head.Skins?.Length ?? 0 )];
					head.Skins?.CopyTo( headSkins, 0 );
					headSkins[head.HeadSkinIndex] = data.HeadSkin;
					data = data with { HeadSkinIndex = head.HeadSkinIndex };
				}
			}
			if ( (person || data.CowBoss) && (!data.Immune || data.Complains) )
			{
				var skin = System.IO.Path.GetFileName( data.HeadSkin ?? "" );
				var coded = skin.Length > 5 && skin[3..5] == "__";
				var female = coded ? char.ToUpperInvariant( skin[0] ) == 'F' : data.Female;
				var voice = female ? "DialogFemale" : "DialogMale";
				var skinGroup = coded ? char.ToUpperInvariant( skin[1] ) : default;
				var variant = skinGroup switch { 'B' => "Black", 'M' => "Mex", _ => "" };
				var dialog = data.Cop ? (female ? "BasePeople/DialogFemaleCop" : "BasePeople/DialogMaleCop")
					: data.Dialog ?? $"BasePeople/{voice}{variant}";
				var lines = Voice( dialog, files, mount, voices );
				int plea = skinGroup is 'B' or 'M' or 'A' or 'H' ? 44 : 42;
				data = data with { Dialog = dialog, CellGreetings = lines[56].Lines, CellTalk = lines[57].Lines, PantsDownRemarks = lines[58].Lines, ClearShotLines = lines[59].Lines, GetDownLines = lines[60].Lines, ApplauseLines = lines[61].Lines, PleasureResponses = lines[55].Lines, Sneezes = lines[54].Lines, HurtSounds = lines[0].Paths, Screams = lines[1].Paths, FireScreams = lines[23].Paths, Surprised = lines[2].Lines, WatchingCrazy = lines[41].Lines, FireRemarks = lines[69].Lines, PleaGroup = VoiceGroups[plea], Pleas = lines[plea].Lines, Crying = lines[43].Lines, FrightenedApologies = lines[45].Lines, TrashTalk = lines[46].Lines, Report = new( lines[47].Lines, lines[48].Lines, lines[49].Lines, lines[51].Lines ), PhotoReaction = lines[3].Lines,
					PetitionReplies = new( Agreement: lines[4].Lines, Apology: lines[5].Lines, Refusal: lines[6].Lines, Bothered: lines[7].Lines ), WetReaction = lines[8].Lines, NauseaSounds = lines[9].Paths, VomitSounds = lines[10].Paths,
					InsultReplies = new( lines[20].Lines, lines[21].Lines, lines[22].Paths ), AttackAnimal = lines[19].Paths, CallCat = lines[15].Paths, HateCat = lines[16].Paths, TellOffLines = lines[14].Lines, Greeting = new( Questions: lines[11].Lines, Replies: lines[12].Lines, FollowUps: lines[13].Lines ),
					Female = female, HotGreeting = new( lines[35].Lines, lines[36].Lines, lines[37].Lines ), SmallTalk = new( Questions: lines[17].Lines, Replies: lines[14].Lines, FollowUps: lines[18].Lines ),
					RecognizesEnemy = lines[data.PlayerHater ? 34 : 33].Lines, Hmm = lines[31].Lines, AfterEating = lines[32].Lines, FoundItem = lines[70].Lines, BumpedLines = lines[71].Lines, Disgusted = lines[28].Lines, KickDead = lines[30].Paths, AngryAtKicker = lines[62].Paths, OutOfBreath = lines[63].Lines, ShockLines = lines[64].Lines, CowerSounds = lines[65].Paths, SpitSounds = data.Zombie ? lines[68].Paths : null, ZombieYells = data.Zombie ? lines[67].Paths : null, ZombieMoans = data.Zombie ? lines[66].Paths : null, Carnage = lines[29].Lines, PoliceCommands = new( Freeze: lines[24].Lines, DropWeapon: lines[25].Lines, Disobeyed: lines[26].Lines, PouringGas: lines[27].Lines, UnderArrest: lines[38].Lines, HoldStill: lines[39].Lines, Miranda: lines[40].Lines, Investigate: lines[50].Lines, Thanks: lines[52].Lines, PullUpPants: lines[53].Lines ) };
			}
			if ( data.Controller is not null && entries.ContainsKey( data.Controller ) )
			{
				var controller = Resolve( data.Controller );
				if ( controller.EnemyAbandonRadius > 0 && entries.ContainsKey( "PLPawns/LabMonkeyFormationManager" ) )
				{
					var manager = Resolve( "PLPawns/LabMonkeyFormationManager" );
					data = data with { Formation = FormationFor( manager, controller ) };
				}
				if ( data.Controller == "PLPawns/RaptorController" ) data = data with { RaptorPounceDamage = controller.BiteDamage, RaptorBiteDamage = controller.RaptorBiteDamage };
				if ( data.PounceRate > 0 )
					data = data with { BiteDamage = data.Immune ? 0 : controller.BiteDamage, MouthBone = controller.MouthBone, DroppingModel = controller.DroppingModel, CatchChance = controller.CatchesProjectiles ? data.CatchChance : 0 };
				data = data with { SpotSounds = controller.SpotSounds, SpotSoundChance = controller.SpotSoundChance, EnemyAbandonRadius = controller.EnemyAbandonRadius, RunDamage = controller.RunDamage, ChargeDamage = controller.ChargeDamage, SmashChance = controller.SmashChance, IgnoresMilkBucket = controller.IgnoresMilkBucket, WeekendElephant = controller.WeekendElephant, RearsWhenHit = controller.RearsWhenHit, RunsScaredWhenHit = controller.RunsScaredWhenHit, ClappingSound = controller.ClappingSound, FartSounds = controller.FartSounds, RetaliatesWhenSplashed = controller.RetaliatesWhenSplashed, IgnoresDesiredPickups = controller.IgnoresDesiredPickups, IgnoresTalker = controller.IgnoresTalker, RecognizesTaintedFood = controller.RecognizesTaintedFood, IgnoresIgnition = controller.IgnoresIgnition, WeekendDogController = controller.WeekendDogController, TellsOffPetitioners = controller.TellsOffPetitioners, RefusesDonations = controller.RefusesDonations, PersonController = controller.PersonController, BystanderResponse = controller.BystanderResponse, PoliceResponse = controller.PoliceResponse, KeepsBaton = controller.KeepsBaton, CollisionBoltons = controller.CollisionBoltons ?? data.CollisionBoltons, CollisionClass = controller.CollisionClass ?? data.CollisionClass,
					GunCrazy = data.GunCrazy || controller.GunCrazy, DrawWeaponWhenIdle = controller.DrawWeaponWhenIdle, HolsterFrequency = controller.BystanderResponse && !controller.DrawWeaponWhenIdle ? controller.HolsterFrequency : 0, SwitchWeaponFrequency = controller.SwitchWeaponFrequency, RunsFromFire = controller.RunsFromFire, ShakesOffFire = controller.ShakesOffFire, SuperChamp = controller.SuperChamp, HurtSounds = controller.HurtSounds.Length > 0 ? controller.HurtSounds : data.HurtSounds, IdleSounds = controller.IdleSounds ?? data.IdleSounds,
					DervishEffects = weapons.CatEffects, DervishSeverHit = controller.DervishDamage > 0 ? weapons.DervishSeverHit( key, data.Controller ) : default, DervishDamage = controller.DervishDamage, DervishLimit = controller.DervishLimit, FriendlyCatCalls = controller.FriendlyCatCalls, CatPickupSound = controller.CatPickupSound, IdleInterval = controller.IdleInterval == default ? data.IdleInterval : controller.IdleInterval,
					UsesZombieController = controller.UsesZombieController, PainInterval = controller.PainInterval == default ? data.PainInterval : controller.PainInterval, DeathSounds = controller.DeathSounds ?? data.DeathSounds };
			}
			if ( data.CollisionClass is not null && entries.ContainsKey( data.CollisionClass ) )
				data = data with { CollisionModel = Resolve( data.CollisionClass ).StaticModel };
			if ( data.SinglePlayerAnimation is { } singlePlayer ) data = data with { LinkedAnimations = [.. data.LinkedAnimations ?? [], singlePlayer] };
			var paradiseLost = data.CharacterType == 4 ? data.MiniParadiseLostAnimation : data.Fat ? data.FatParadiseLostAnimation : data.ParadiseLostAnimation;
			if ( paradiseLost is not null ) data = data with { LinkedAnimations = [.. data.LinkedAnimations ?? [], paradiseLost] };
			string[] gestures = data.TellsOffPetitioners ? ["s_angry", "s_midfinger"] : data.Feline ? ["hiss", "sniff", "cover"] : data.VomitSequence is { } vomit ? [vomit] : [];
			if ( data.BystanderResponse && !data.NoExtendedAnims && !data.TellsOffPetitioners )
				gestures = [.. gestures, "s_angry", "s_midfinger"];
			if ( data.PersonController && !data.NoExtendedAnims ) gestures = [.. gestures, "s_applause", "s_pant", "body_kick", .. LaughGestures];
			if ( data.Controller == "PLPawns/RaptorController" ) gestures = [.. gestures, "raptor_roar", "raptor_pounce", "raptor_jump", "raptor_bite"];
			if ( data.Zombie ) gestures = [.. gestures, .. ZombieAttacks];
			if ( data.PickTargetFreq > 0 && data.ChargeSpeed > 0 ) gestures = [.. gestures, "precharge", "finishcharge"];
			if ( data.RunsScaredWhenHit ) gestures = [.. gestures, "backkick"];
			if ( data.RearsWhenHit ) gestures = data.NoRearUp ? [.. gestures, "idle", "buck", "gore"] : [.. gestures, "idle", "stand", "buck", "gore"];
			if ( data.BiteDamage > 0 ) gestures = [.. gestures, "limp"];
			if ( data.BystanderResponse && !data.NoExtendedAnims ) gestures = [.. gestures, "c_beg1", "c_beg2"];
			if ( data.BystanderResponse && !data.NoExtendedAnims && data.IdleSneezeChance > 0 ) gestures = [.. gestures, "pl_s_sneeze", "pl_walk_sneeze"];
			if ( data.CanPlayPersonStuns && data.ShockScale > 0 ) gestures = [.. gestures, "s_stunned"];
			if ( data.CanGuard ) gestures = [.. gestures, "s_block"];
			if ( data.CanPatFire ) gestures = [.. gestures, "s_flames"];
			bool humanEscape = data.PersonController && data.Idle == "s_base1" && !data.Animal;
			var run = humanEscape && data.Run == "s_run1a" ? (data.Feminine ? "sf_run2" : "s_run2") : data.Run;
			string[] scaredRuns = humanEscape ? (data.Feminine ? ["sf_run1", "sf_run1a", "sf_run2"] : ["s_run1t1", "s_run1t2"])
				: data.ScaredRunRate > 0 ? ["run_scared"] : null;
			if ( newGraph ) context.Add( ResourceType.AnimationGraph, graph, new LocomotionGraph( data.Model, walk, data.Speed * data.TrottingPct, data.TrotRate, data.Speed,
				data.Idle, data.Walk, alternateWalk, data.Turn, run, data.Falling, data.WalkRate, data.RunRate, humanEscape ? data.RunRate : data.ScaredRunRate, scaredRuns, data.CoreAnimation, person && data.Idle == "s_base1" && !data.Immune, data.HitPoses, data.MouthBone is not null || data.ShakesOffFire ? data.PounceRate : 0, (person && farGun is not null) || data.CanCarryFirearms, data.ArmedRunRate, data.Trained, data.Fat ? "fat_fist" : data.CharacterType == 4 ? "mini_fist" : "fist", data.ExtraAnimation, data.LinkedAnimations, gestures, data.CanCall, data.Feline, data.BystanderResponse && !data.NoExtendedAnims, data.CanPlayPersonStuns, data.RunsScaredWhenHit, data.FastSwipe, data.UsesZombieController ) );
			if ( data.JumpLandingEffect is not null ) data = data with { JumpLandingEffect = weapons.RegisterSpriteEffect( context, data.JumpLandingEffect ) };
			var setup = new PawnSetup( mount, title, key.Replace( '/', '.' ), data, graph, death, alternateDeath, headSkins ?? [data.HeadSkin],
				new Transform( data.HeadOffset, headRotation, data.HeadScale * data.HeadDrawScale ), staticHead, closeGun, farGun, startingWeapons, witnessRange, weapons.VomitStream, weapons.UrineStream, weapons.ThroatSpout, weapons.Puncture, weapons.BodyUrine );
			if ( appearanceSet is not null )
			{
				var head = new AppearancePart( data.HeadSkin, data.Head );
				appearanceSet.Profiles[(data.Model.ToLowerInvariant(), head.Gender, head.Race)] = setup;
			}
			if ( first )
			{
				var prefab = new PawnPrefab( title, data.Model, data.Idle, setup );
				prefab.Tags.Add( "npc" );
				var path = $"entities/npcs/{id}.prefab";
				context.Add( ResourceType.PrefabFile, path, prefab );
				prefabs[key] = new( $"mount://{mount.Ident}/{path}", setup, data.Scale, data.Model, data.Head, appearanceSet, Resolve( key ) );
			}
		}

		return prefabs;

		IEnumerable<(string Key, bool Person, AppearanceSet Set, Defaults Data, bool First)> Variants()
		{
			foreach ( var key in entries.Keys )
			{
				var family = Family( key );
				if ( family is null ) continue;
				var person = family == "BasePeople/PersonPawn";
				var data = Resolve( key );
				// PersonPawn.PossessedBy scales both ground speed and the animation reference speed.
				if ( person ) data = data with { Speed = data.Speed * (data.Authority ? 0.92f : 0.9f) };
				var rigidHead = data.HeadClass is not null && entries.ContainsKey( data.HeadClass ) && Resolve( data.HeadClass ).DrawType == 8;
				var set = person && !rigidHead && (data.Head is null || data.HeadSkin is null) ? appearances.Choices( data ) : null;
				if ( set is null )
				{
					yield return (key, person, null, data, true);
					continue;
				}

				// Skins sharing a mesh and dialogue group use the same pawn configuration.
				var profiles = new HashSet<(string, char, char)>();
				foreach ( var body in set.Bodies )
				foreach ( var head in set.Heads )
				{
					if ( !set.FixedHead && !body.MatchesHead( head ) ) continue;
					if ( !profiles.Add( (body.Model, head.Gender, head.Race) ) ) continue;
					yield return (key, person, set, data with { Model = body.Model, Skins = [body.Skin], Head = head.Model,
						HeadSkin = head.Skin, CharacterType = body.CharacterType( data.CharacterType ), Fat = body.Size == 'F' || data.Fat }, profiles.Count == 1);
				}
			}
		}

		string Family( string key )
		{
			while ( entries.TryGetValue( key, out var entry ) )
			{
				if ( key is "BasePeople/Dude" or "AWPStuff/CatRocketPawn" or "People/CatGrenadePawn"
					or "AWPStuff/AWPDoghousePawn" or "PLPawns/MutantDoghousePawn" ) break;
				if ( entry.Parent is "BasePeople/PersonPawn" or "Postal2Game/AnimalPawn" ) return entry.Parent;
				key = entry.Parent;
			}
			return null;
		}

		Defaults Resolve( string key )
		{
			if ( resolved.TryGetValue( key, out var result ) ) return result;
			var (owner, file, package, export, parent) = entries[key];
			var data = parent == "Engine/Actor" ? new Defaults { Mass = Resolve( parent ).Mass }
				: entries.ContainsKey( parent ) ? Resolve( parent ) with { } : new Defaults();
			switch ( key )
			{
				case "Postal2Game/PersonController": data.PersonController = true; break;
				case "AWPawns/AWElephantController": data.WeekendElephant = true; break;
				case "BasePeople/AuthorityFigure": data.AuthorityClass = true; break;
				case "AIPack/ElephantController": data.RearsWhenHit = true; break;
				case "PLPawns/PLCowController": data.IgnoresMilkBucket = true; break;
				case "AWPawns/AWCowController": data.RunsScaredWhenHit = true; break;
				case "AWPawns/AWCowHeadGaryController": data.IgnoresIgnition = true; break;
				case "Postal2Holidays/HotBitch": data.FireScale = 0; break;
				case "AWPStuff/SuperChamp": data.TakesHitsWithoutDamage = true; break;
				case "AIPack/CatController": case "AIPack/DogController": data.RunsFromFire = true; break;
				case "AWPStuff/SuperChampController": data.ShakesOffFire = true; data.SuperChamp = true; break;
				case "Postal2Game/P2Pawn": data.RegionalBulletDamage = true; break;
				case "PLPawns/PLBossPawn": case "PLPawns/BanditLeader": data.RegionalBulletDamage = false; break;
				case "Postal2Game/AnimalPawn": data.Animal = true; break;
				case "AWPawns/AWZombieController": data.UsesZombieController = true; break;
				case "PLPawns/PLZombieController": data.TellsOffPetitioners = true; break;
				case "PLPawns/FarciiController": data.RefusesDonations = true; break;
				case "People/AWCatController": data.FriendlyCatCalls = true; break;
				case "People/AWDogController": data.WeekendDogController = true; data.CatchesProjectiles = true; break;
				case "AIPack/RWSController": case "AWPawns/AWRWSController": data.RecognizesTaintedFood = true; break;
				case "AIPack/CashierController": data.IgnoresDesiredPickups = true; break;
				case "AIPack/RobberController": data.IgnoresDesiredPickups = data.IgnoresTalker = data.DrawWeaponWhenIdle = data.GunCrazy = true; break;
				case "AIPack/BystanderController": data.BystanderResponse = true; break;
				case "AIPack/PoliceController": data.PoliceResponse = data.KeepsBaton = true; break;
				case "PLPawns/SurvivalistController": data.RetaliatesWhenSplashed = true; break;
				case "AIPack/MilitaryController": case "AWPawns/AWMilitaryController": data.PoliceResponse = false; break;
				case "PLPawns/MutantChamp": data.Falling = null; data.HitPoses = []; data.TrotRate = data.ScaredRunRate = data.PounceRate = 0; break;
				case "Postal2Holidays/EasterBunny": data.RegionalBulletDamage = false; data.HitPoses = []; break;
				case "PLPawns/SlimBitch":
					data.HitPoses = []; break; // These pawns override the inherited hit animation with an empty handler.
				case "AWPawns/AWHeadDogPawn": data.SpeciesTag = "postal2_headdog"; data.Immune = true; break;
				case "PLPawns/PLZombie": data.FastSwipe = true; break;
				case "Postal2Holidays/SkeletonBase": data.Bloodless = true; data.FastSwipe = true; data.SurvivesDismemberment = false; break;
				case "BasePeople/Limb": case "BasePeople/Stump": data.BodyPart = true; break;
				case "BasePeople/AWPerson": data.CanSever = true; break;
				case "BasePeople/AWZombie":
					data.Zombie = true; data.SurvivesDismemberment = true; data.Idle = "z_idle_stand"; data.Walk = "z_walk1"; data.Run = "z_charge"; break;
				case "BasePeople/Bystanders": data.BystanderPawn = true; break;
				case "BasePeople/Police": data.Cop = true; break;
				case "PLPawns/LawmenBase": data.Cop = false; data.Dialog = "PLPawns/DialogMaleLawmen"; break;
				case "People/DogPawn": data.Falling = "run"; data.KarmaRig = "P2Dog"; data.HitPoses = ["stand"]; data.TrotRate = 4; data.ScaredRunRate = 2.5f; data.PounceRate = 2; break;
				case "People/AWCatPawn": data.WeekendCat = true; data.Sniff = null; break; // PlayInvestigate only plays the animation.
				case "People/CatPawn": data.Falling = "fall"; data.Feline = true; data.KarmaRig = "P2Cat"; data.Death = "death"; data.TrotRate = 4; break;
				case "PLPawns/MutantDogPawn": data.WalkRate = 0.7f; data.TrotRate = 1.4f; data.RunRate = 1.5f; data.ScaredRunRate = 1.75f; data.PounceRate = 1.5f; break;
				case "PLPawns/LabMonkey": data.Run = "run_noweapon"; data.Death = "death1"; data.AlternateDeath = "death2"; break;
				case "Postal2Game/P2MoCapPawn":
					data.Death = "s_fall_fore_inplace";
					data.Idle = "s_base1"; data.Walk = "s_walk1"; data.Run = "s_run1a"; data.RunRate = 1;
					break;
				case "PLPawns/ThatFuckingBookcase": data.Surface = "wood"; break;
				case "People/Krotchy": case "PLPawns/PLKrotchy": data.HeadDrawScale = 0.1f; break;
				case "Postal2Holidays/GaryGhost":
					data.HeadDrawScale = 0.1f; data.Immune = true;
					data.Run = "s_run2"; data.Death = null; data.ForbidRagdoll = true; // The ghost disappears without leaving a body.
					break;
				case "PLPawns/ObeseBitch":
					data.KarmaRig = "BitchDress"; data.Idle = "fatbitch_idle"; data.Walk = "fatbitch_walk"; data.Run = "fatbitch_run";
					data.HeadBone = "Bip001 Head"; data.Death = "Dead";
					break;
				case "PLPawns/MonsterBitch":
					data.FireScale = 0; data.AnthraxScale = 0;
					data.IntegratedHead = true;
					data.Idle = "Idle"; data.Walk = null; data.Run = null; data.Death = "death";
					break;
				case "PLPawns/PartnerPawn": data.Complains = true; data.Immune = true; break;
				case "PLPawns/VendACurePawn":
				case "PLPawns/PartnerPawn_Pisstrap":
					data.IntegratedHead = true;
					data.Surface = "metal";
					data.Idle = "Idle1"; data.Walk = "Run"; data.Run = "Run"; data.Death = "Deactivate_Fall";
					break;
				case "PLPawns/BigMcWillis":
					data.KarmaRig = "McwillisRagdoll";
					data.Immune = true;
					data.Idle = "Idle1"; data.Turn = data.Walk = "Walk"; data.Run = "Walk"; data.Death = null;
					break;
				case "PLPawns/PLMikeJ":
					data.Turn = "cb_walk";
					data.Immune = true;
					data.IntegratedHead = true;
					goto case "AWPawns/AWCowBossPawn";
				case "AWPawns/AWCowBossPawn":
					if ( key == "AWPawns/AWCowBossPawn" ) data.SpeciesTag = "postal2_cowboss";
					data.HitPoses = ["cb_idle", "cb_takehit1", "cb_takehit2"]; data.HitStrength = 0.2f; data.CowBoss = true; data.Death = "cb_die"; data.Idle = "cb_idle"; data.Walk = "cb_walk"; data.Run = "cb_charge"; data.RunRate = 1;
					break;
				case "PLPawns/RaptorPawn":
					data.Death = "raptor_die"; data.Idle = "raptor_idle1"; data.Walk = "raptor_walk"; data.Run = "raptor_run"; data.RunRate = 1;
					break;
				case "People/CowPawn": case "People/ElephantPawn":
					data.BurnDamageScale = 0.5f;
					if ( key == "People/CowPawn" ) data.ImpactDamage = "BaseFX/SmashDamage";
					else data.SameImpactScale = 0;
					data.HitPoses = ["gore"]; data.HitStrength = 0.2f;
					data.Idle = "idle"; data.Run = "charge"; data.RunRate = 1;
					data.WalkRate = key == "People/CowPawn" ? 2.25f : 1;
					break;
				case "AWPawns/AWCowPawn":
					data.BurnDamageScale = 0.5f;
					data.WeekendCow = true;
					data.HitPoses = ["stand"]; data.HitStrength = 0.2f; data.IdleChance = 0.4f;
					data.Idle = "stand"; data.Run = "run"; data.WalkRate = 1;
					break;
			}
			float? monkeyWalk = null, monkeyRun = null, unarmedRate = null;
			using var stream = files.OpenRead( file );
			using var reader = new ExportReader( stream, package, export );
			reader.SeekClassDefaults();
			while ( reader.ReadTag( out var tag ) )
			{
				switch ( tag.Name )
				{
					case "BaseEquipment" when tag.Type == 9:
						data.Equipment = reader.ReadArray( tag, () =>
						{
							string weapon = null;
							while ( reader.ReadTag( tag, out var field ) )
							{
								if ( field.Name.Equals( "WeaponClass", StringComparison.OrdinalIgnoreCase ) ) weapon = ReadObject();
								stream.Position = field.End;
							}
							return weapon;
						} );
						break;
					case "CloseWeaponIndex": data.CloseWeaponIndex = reader.ReadByte(); break;
					case "FarWeaponIndex": data.FarWeaponIndex = reader.ReadByte(); break;
					case "WeapChangeDist": data.WeaponChangeDistance = reader.ReadSingle(); break;
					case "NotifyTime": data.NotifyTime = reader.ReadInt32(); break;
					case "bReportDeath": data.ReportsDeath = tag.BoolValue; break;
					case "bScaredOfPantsDown": data.ScaredOfPantsDown = tag.BoolValue; break;
					case "bIgnoresSenses": data.IgnoresSenses = tag.BoolValue; break;
					case "bIgnoresHearing": data.IgnoresHearing = tag.BoolValue; break;
					case "bNoExtendedAnims": data.NoExtendedAnims = tag.BoolValue; break;
					case "bCannotTrain": data.CannotTrain = tag.BoolValue; break;
					case "bIsTrained": data.Trained = tag.BoolValue; break;
					case "Beg": data.Beg = reader.ReadSingle(); break;
					case "Stomach": data.Stomach = reader.ReadSingle(); break;
					case "AnimGroupUsed": data.AnimGroup = reader.ReadInt32(); break;
					case "FemWalkPct": data.FemWalkPct = reader.ReadSingle(); break;
					case "GhettoWalkPct": data.GhettoWalkPct = reader.ReadSingle(); break;
					case "GhettoFemWalkPct": data.GhettoFemWalkPct = reader.ReadSingle(); break;
					case "bIsGhetto": data.Ghetto = tag.BoolValue; break;
					case "bIsFeminine": data.Feminine = tag.BoolValue; break;
					case "SafeRangeMin": data.SafeRange = reader.ReadSingle(); break;
					case "BackToHandsFreq": data.HolsterFrequency = reader.ReadSingle(); break;
					case "SwitchWeaponFreq": data.SwitchWeaponFrequency = reader.ReadSingle(); break;
					case "bGunCrazy": data.GunCrazy = tag.BoolValue; break;
					case "Rebel": data.Rebel = reader.ReadSingle(); break;
					case "TalkBeforeFighting": data.TalkBeforeFighting = reader.ReadSingle(); break;
					case "FartSounds" when tag.Type == 9: data.FartSounds = reader.ReadArray( 1, ReadSound ); break;
					case "bCellUser": data.CellUser = tag.BoolValue; break;
					case "IdleCellPct": data.IdleCellChance = reader.ReadSingle(); break;
					case "CellPhoneClass": data.CellPhoneClass = ReadObject(); break;
					case "ClappingSound": data.ClappingSound = ReadSound(); break;
					case "CellRing": data.CellRing = ReadSound(); break;
					case "CellBeep": data.CellBeep = ReadSound(); break;
					case "IdleFartPct": data.IdleFartChance = reader.ReadSingle(); break;
					case "IdleSneezePct": data.IdleSneezeChance = reader.ReadSingle(); break;
					case "Talkative": data.Talkative = reader.ReadSingle(); break;
					case "Curiosity": data.Curiosity = reader.ReadSingle(); break;
					case "WarnPeople": data.WarnPeople = reader.ReadSingle(); break;
					case "Compassion": data.Compassion = reader.ReadSingle(); break;
					case "Confidence": data.Confidence = reader.ReadSingle(); break;
					case "ViolenceRankTolerance": data.ViolenceTolerance = reader.ReadByte(); break;
					case "Anger": data.Anger = reader.ReadSingle(); break;
					case "Reactivity": data.Reactivity = reader.ReadSingle(); break;
					case "Temper": data.Temper = reader.ReadSingle(); break;
					case "Patience": data.Patience = reader.ReadSingle(); break;
					case "Greed": data.Greed = reader.ReadSingle(); break;
					case "DonutLove": data.DonutLove = reader.ReadSingle(); break;
					case "BlockMeleeFreq": data.BlockMeleeFreq = reader.ReadSingle(); break;
					case "BlockMeleeTime": data.BlockMeleeTime = reader.ReadSingle(); break;
					case "Conscience": data.Conscience = reader.ReadSingle(); break;
					case "Cajones": data.Courage = reader.ReadSingle(); break;
					case "Fitness": data.Fitness = reader.ReadSingle(); break;
					case "PainThreshold": data.PainThreshold = reader.ReadSingle(); break;
					case "Gang" when tag.Type == 13: data.Gang = reader.ReadText( tag.End - stream.Position ); break;
					case "HateGangTag" when tag.Type == 13: data.HateGangTag = reader.ReadText( tag.End - stream.Position ); break;
					case "bDogFriend": data.DogFriend = tag.BoolValue; break;
					case "SeeViewCone": data.SeeViewCone = reader.ReadSingle(); break;
					case "ReportLooksRadius": data.ReportLooksRadius = reader.ReadSingle(); break;
					case "bRiotMode": data.RiotMode = tag.BoolValue; break;
					case "bPlayerHater": data.PlayerHater = tag.BoolValue; break;
					case "bPlayerIsEnemy": data.PlayerIsEnemy = tag.BoolValue; break;
					case "bPlayerIsFriend": data.PlayerIsFriend = tag.BoolValue; break;
					case "FriendDamageThreshold": data.FriendDamageThreshold = reader.ReadSingle(); break;
					case "turdmesh": data.DroppingModel = ReadModel(); break;
					case "MouthBone": data.MouthBone = reader.ReadObjectName(); break;
					case "CatchProjFreq": data.CatchChance = reader.ReadSingle(); break;
					case "BiteDamage" when tag.Type == 2: data.RaptorBiteDamage = reader.ReadInt32(); break;
					case "BiteSounds" when tag.Type == 9: data.RaptorBiteSounds = reader.ReadArray( 1, ReadSound ); break;
					case "PounceDamage" when tag.Type == 2: data.BiteDamage = reader.ReadInt32(); break;
					case "WhimperSound": data.Whimper = ReadSound(); break;
					case "MeanBark": data.MeanBark = ReadSound(); break;
					case "bIsFat": data.Fat = tag.BoolValue; break;
					case "PLAnims": data.ParadiseLostAnimation = ReadObject(); break;
					case "PLAnims_Fat": data.FatParadiseLostAnimation = ReadObject(); break;
					case "PLAnims_Mini": data.MiniParadiseLostAnimation = ReadObject(); break;
					case "CharacterType": data.CharacterType = reader.ReadByte(); break;
					case "bForbidRagdoll": data.ForbidRagdoll = tag.BoolValue; break;
					case "Mesh": data.Model = ReadModel(); break;
					case "ExtraAnims": data.LinkedAnimations = reader.ReadArray( 1, ReadObject ); break;
					case "AW_SPMeshAnim": data.SinglePlayerAnimation = ReadObject(); break;
					case "ExtraCoopAnims": data.ExtraAnimation = ReadObject(); break;
					case "bAuthorityFigure": data.Authority = tag.BoolValue; break;
					case "bFriendWithAuthority": data.FriendOfAuthority = tag.BoolValue; break;
					case "CoreMeshAnim": data.CoreAnimation = ReadObject(); break;
					case "bUseExtendedBoltons": data.ExtendedBoltons = tag.BoolValue; break;
					case "bNoChamelBoltons": data.NoChamelBoltons = tag.BoolValue; break;
					case "VariantMesh" when key == "GameTypes/ChameleonPlus":
						data.Variants = reader.ReadArray( 1, () =>
						{
							string model = null;
							string[] alternatives = [];
							float chance = 0;
							while ( reader.ReadTag( out var field ) )
							{
								switch ( field.Name )
								{
									case "OldMesh": model = ReadModel(); break;
									case "NewMesh": alternatives = reader.ReadArray( 1, ReadModel ); break;
									case "SwapRate": chance = reader.ReadSingle(); break;
								}
								stream.Position = field.End;
							}
							return new MeshVariant( model, alternatives, chance );
						} );
						// Tagged structs end with a None name. The serialized array size can exclude its final bytes.
						continue;
					case "DesiredBalance" when key == "Postal2Game/Chameleon": case "Balance" when key == "FPSGame/ChameleonTuner": data.Balance.Read( reader, tag ); break;
					case "ChameleonGender": data.RequestedGender = reader.ReadByte(); break;
					case "ChameleonOnlyHasGender": data.OnlyGender = reader.ReadByte(); break;
					case "ChameleonSkins": data.BodyChoices = reader.ReadArray( 1, reader.ReadObjectName ); break;
					case "ChamelHeadSkins": data.HeadChoices = reader.ReadArray( 1, reader.ReadObjectName ); break;
					case "ChameleonMeshPkgs": data.BodyPackages = reader.ReadArray( 1, reader.ReadObjectName ); break;
					case "ChamelHeadMeshPkgs": data.HeadPackages = reader.ReadArray( 1, reader.ReadObjectName ); break;
					case "ShieldStaticMesh": data.Shield = ReadModel(); break;
					case "Armor": data.Armor = reader.ReadSingle(); break;
					case "ArmorMax": data.ArmorMax = reader.ReadSingle(); break;
					case "HEAD_RATIO_OF_FULL_HEIGHT": data.HeadRatio = reader.ReadSingle(); break;
					case "DamageMult": data.BulletDamageMultiplier = reader.ReadSingle(); break;
					case "TakesPistolHeadShot": data.PistolHeadScale = reader.ReadSingle(); break;
					case "TakesShotgunHeadShot": data.ShotgunHeadScale = reader.ReadSingle(); break;
					case "TakesRifleHeadShot": data.RifleHeadScale = reader.ReadSingle(); break;
					case "HeadSkinIndex": data.HeadSkinIndex = reader.ReadInt32(); break;
					case "MyDamage" when tag.Type == 5: data.ImpactDamage = ReadObject(); break;
					case "TakesCowDamage": data.SameImpactScale = reader.ReadSingle(); break;
					case "TakesAnthraxDamage": data.AnthraxScale = reader.ReadSingle(); break;
					case "SwipeDamage": data.SwipeDamage = reader.ReadSingle(); break;
					case "SmashDamage": data.SmashDamage = reader.ReadSingle(); break;
					case "SmashChance": data.SmashChance = reader.ReadSingle(); break;
					case "MoanFreq": data.MoanFreq = reader.ReadSingle(); break;
					case "PathCheckTimePoint": data.PathCheckTimePoint = reader.ReadSingle(); break;
					case "ChargeFreq": data.ChargeFreq = reader.ReadSingle(); break;
					case "WalkAttackTimeHalf": data.WalkAttackTimeHalf = reader.ReadSingle(); break;
					case "ChargeAttackTimeHalf": data.ChargeAttackTimeHalf = reader.ReadSingle(); break;
					case "PathCheckTimeActor": data.PathCheckTimeActor = reader.ReadSingle(); break;
					case "ZWalkPct": data.WalkingPct = reader.ReadSingle(); break;
					case "AttackRange" when data.Zombie:
						var reach = reader.ReadRange( tag );
						data.SwipeRange = reach.x;
						data.SpitRange = reach.y;
						break;
					case "vomitclass" when data.Zombie: data.SpitClass = ReadObject(); break;
					case "VomitFreq": data.SpitChance = reader.ReadSingle(); break;
					case "SpitSpeedMin": data.SpitMinSpeed = reader.ReadSingle(); break;
					case "SpitSpeedMax": data.SpitMaxSpeed = reader.ReadSingle(); break;
					case "VomitDamage": data.SpitDamage = reader.ReadSingle(); break;
					case "bVomitLeadsTarget": data.LeadSpit = tag.BoolValue; break;
					case "PainSoundInterval": data.PainInterval = reader.ReadRange( tag ); break;
					case "IdleDialogInterval" or "IdleDialogIntervals": data.IdleInterval = reader.ReadRange( tag ); break;
					case "Purr" when key == "People/CatPawn": data.Purr = ReadSound(); break;
					case "Thrown" when data.Feline && tag.Type == 5: data.ThrownSound = ReadSound(); break;
					case "Meow1" or "Meow2" or "Meow3" when key == "People/CatPawn":
						data.Meows ??= new string[3];
						data.Meows[tag.Name[^1] - '1'] = ReadSound();
						break;
					case "PantSound" when key == "People/DogPawn": data.IdleSounds = [ReadSound()]; break;
					case "CowNormalMoo" when tag.Type == 9: data.IdleSounds = reader.ReadArray( 1, ReadSound ); break;
					case "IdleSounds" when key == "Postal2Holidays/GaryGhostController":
						data.IdleSounds = reader.ReadArray( 1, () => mount.AssetUri( package, "sounds", reader.ReadText( tag.End - stream.Position ).Replace( '.', '/' ), "vsnd" ) ); break;
					case "IdleSounds" when tag.Type == 9: data.IdleSounds = reader.ReadArray( 1, ReadSound ); break;
					case "DeathSounds" when tag.Type == 9: data.DeathSounds = reader.ReadArray( 1, ReadSound ); break;
					case "PounceSounds" when tag.Type == 9: data.BitingSounds = reader.ReadArray( 1, ReadSound ); break;
					case "JumpSounds" when tag.Type == 9: data.JumpSounds = reader.ReadArray( 1, ReadSound ); break;
					case "JumpLandingFX": data.JumpLandingEffect = ReadObject(); break;
					case "JumpLanding" when tag.Type == 9: data.LandingSounds = reader.ReadArray( 1, ReadSound ); break;
					case "RoarSounds" when tag.Type == 9: data.RoarSounds = reader.ReadArray( 1, ReadSound ); break;
					case "WalkSteps" when tag.Type == 9: data.WalkSteps = reader.ReadArray( 1, ReadSound ); break;
					case "RunSteps" when tag.Type == 9: data.RunSteps = reader.ReadArray( 1, ReadSound ); break;
					case "ControllerClass": data.Controller = ReadObject(); break;
					case "DialogClass": data.Dialog = ReadObject(); break;
					case "bIsGay": data.Gay = tag.BoolValue; break;
					case "bIsBlack" when tag.BoolValue: data.Race = 'B'; break;
					case "bIsMexican" when tag.BoolValue: data.Race = 'M'; break;
					case "bIsAsian" when tag.BoolValue: data.Race = 'A'; break;
					case "bIsHindu" when tag.BoolValue: data.Race = 'H'; break;
					case "bIsFanatic" when tag.BoolValue: data.Race = 'F'; break;
					case "bIsFemale": data.Female = tag.BoolValue; break;
					case "CowMilkMax": data.CowMilk = reader.ReadSingle(); break;
					case "bDiesAfterMilked": data.DiesAfterMilked = tag.BoolValue; break;
					case "TimeTillDissolve": data.HeadDissolve.Delay = reader.ReadSingle(); break;
					case "DissolveTime": data.HeadDissolve.Duration = reader.ReadSingle(); break;
					case "DissolveRate": data.HeadDissolve.Rate = reader.ReadSingle(); break;
					case "MinDissolveSize": data.HeadDissolve.MinScale = reader.ReadSingle(); break;
					case "dissolveclass": data.HeadDissolve.Effect = ReadObject(); break;
					case "DissolveSound": data.HeadDissolve.Sound = ReadSound(); break;
					case "BladeCleaveNeckSound": data.NeckCutSound = ReadSound(); break;
					case "StumpAdjust": data.StumpOffset = ReadPosition(); break;
					case "CutInHalfSound": data.WaistCutSound = ReadSound(); break;
					case "TopMomMag": data.TorsoMomentum = reader.ReadSingle(); break;
					case "TorsoI" when data.BodyPart: data.Torso = reader.ReadByte(); break;
					case "PelvisI" when data.BodyPart: data.Pelvis = reader.ReadByte(); break;
					case "FatMeshes" when data.BodyPart: data.FatMeshes = reader.ReadArray( 1, ReadModel ); break;
					case "FatFemaleMeshes" when data.BodyPart: data.FatFemaleMeshes = reader.ReadArray( 1, ReadModel ); break;
					case "HeadMomMag": data.HeadMomentum = reader.ReadSingle(); break;
					case "LimbClass": data.LimbClass = ReadObject(); break;
					case "LimbBigClass": data.BigLimbClass = ReadObject(); break;
					case "GutsClass": data.GutsClass = ReadObject(); break;
					case "FemMesh": data.FemaleGuts = ReadModel(); break;
					case "DrawScale3D": data.PartScale = reader.ReadVector(); break;
					case "ScaleSpeed": data.ScaleSpeed = reader.ReadSingle(); break;
					case "PosSpeed": data.SlideSpeed = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "bCanCutInHalf": data.Splits = tag.BoolValue; break;
					case "SplitMag": data.SplitMomentum = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "TakesExploded": data.BlastScale = reader.ReadSingle(); break;
					case "Health" when tag.Type == 4: data.PartHealth = reader.ReadSingle(); break;
					case "Health" when tag.Type == 2: data.PartHealth = reader.ReadInt32(); break;
					case "StumpBloodClass": data.StumpBlood = ReadObject(); break;
					case "GutsEmitterClass1": data.GutsCurl = ReadObject(); break;
					case "GutsEmitterClass2": data.GutsSnake = ReadObject(); break;
					case "StumpClass": data.StumpClass = ReadObject(); break;
					case "StumpBigClass": data.BigStumpClass = ReadObject(); break;
					case "CutLimbSound": data.LimbCutSound = ReadSound(); break;
					case "LimbMomMag": data.LimbMomentum = reader.ReadSingle(); break;
					case "Meshes" when data.BodyPart && tag.Type == 9: data.PartMeshes = reader.ReadArray( 1, ReadModel ); break;
					case "SleeveMeshes" when data.BodyPart: data.SleeveMeshes = reader.ReadArray( 1, ReadModel ); break;
					case "FemaleMeshes" when data.BodyPart: data.FemaleMeshes = reader.ReadArray( 1, ReadModel ); break;
					case "SkirtMeshes" when data.BodyPart: data.SkirtMeshes = reader.ReadArray( 1, ReadModel ); break;
					case "LeftArmI" when data.BodyPart: data.LeftArm = reader.ReadByte(); break;
					case "RightArmI" when data.BodyPart: data.RightArm = reader.ReadByte(); break;
					case "LeftLegI" when data.BodyPart: data.LeftLeg = reader.ReadByte(); break;
					case "RightLegI" when data.BodyPart: data.RightLeg = reader.ReadByte(); break;
					case "SeverBone": data.SeverBones = reader.ReadArray( 1, reader.ReadObjectName ); break;
					case "TakesSledgeDamage": data.SledgeScale = reader.ReadSingle(); break;
					case "TakesZombieSmashDamage": data.ZombieSmashScale = reader.ReadSingle(); break;
					case "HeadExplosionEffect": data.HeadBurst = ReadObject(); break;
					case "ExplodeHeadSound": data.HeadBurstSound = ReadSound(); break;
					case "TakesScytheDamage": data.ScytheScale = reader.ReadSingle(); break;
					case "TakesMacheteDamage": data.MacheteScale = reader.ReadSingle(); break;
					case "HeadHealth": data.CowHeadHealth = reader.ReadSingle(); break;
					case "HeadTakesScytheDamage": data.CowScytheScale = reader.ReadSingle(); break;
					case "HeadTakesMacheteDamage": data.CowMacheteScale = reader.ReadSingle(); break;
					case "HeadExplodeMaxDist2": data.CowShotRange = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "NeckStumpClass": data.CowNeckClass = ReadObject(); break;
					case "HeadExplodeClass": data.CowHeadBurst = ReadObject(); break;
					case "bZombie": data.UndeadCow = tag.BoolValue; break;
					case "TimeBetweenPainSounds": data.BodyImpactInterval = reader.ReadSingle(); break;
					case "bIsAutomaton": data.Automaton = tag.BoolValue; break;
					case "bNoDismemberment": data.NoDismemberment = tag.BoolValue; break;
					case "bHeadCanComeOff": data.CanLoseHead = tag.BoolValue; break;
					case "TakesFireDamage": data.BurnDamageScale = reader.ReadSingle(); break;
					case "TakesOnFireDamage": data.FireScale = reader.ReadSingle(); break;
					case "TakesShockerDamage": data.ShockScale = reader.ReadSingle(); break;
					case "Barks" or "GrowlSounds" or "BitingSounds" or "HurtSounds" when tag.Type == 5:
						var previous = tag.Name switch { "Barks" => data.Barks, "GrowlSounds" => data.Growls, "BitingSounds" => data.BitingSounds, _ => data.HurtSounds };
						var sounds = new string[System.Math.Max( previous.Length, tag.ArrayIndex + 1 )];
						Array.Copy( previous, sounds, previous.Length );
						sounds[tag.ArrayIndex] = ReadSound();
						if ( tag.Name == "Barks" ) data.Barks = sounds;
						else if ( tag.Name == "GrowlSounds" ) data.Growls = sounds;
						else if ( tag.Name == "BitingSounds" ) data.BitingSounds = sounds;
						else data.HurtSounds = sounds;
						break;
					case "PainSounds" or "CowHurtMoo" when tag.Type == 9: data.HurtSounds = reader.ReadArray( 1, ReadSound ); break;
					case "Mass": data.Mass = reader.ReadSingle(); break;
					case "bPersistent": data.Persistent = tag.BoolValue; break;
					case "bScreenShake": data.ShakesGround = tag.BoolValue; break;
					case "ShakeWait" when key == "AWPawns/AWElephantShake": data.ShakeInterval = reader.ReadSingle(); break;
					case "ChargingSound" when tag.Type == 5: data.ChargingSound = ReadSound(); break;
					case "ChargingVolume" when tag.Type == 4: data.ChargingVolume = reader.ReadSingle(); break;
					case "ChargingRadius" when tag.Type == 4: data.ChargingRadius = reader.ReadSingle(); break;
					case "bElephantNoRearUp": data.NoRearUp = tag.BoolValue; break;
					case "trumpet" or "Trumpet" when tag.Type == 5: data.Trumpet = ReadSound(); break;
					case "Scared" when key == "People/CatPawn": data.HurtSounds = [ReadSound()]; break;

					case "PickupSound" when key == "AIPack/CatController": data.CatPickupSound = ReadSound(); break;
					case "Sniff" or "sniff" when key is "People/CatPawn" or "People/DogPawn": data.Sniff = ReadSound(); break;
					case "hiss" or "Hiss" when key == "People/CatPawn": data.Hiss = ReadSound(); break;
					case "DrawType": data.DrawType = reader.ReadByte(); break;
					case "StaticMesh": data.StaticModel = ReadModel(); break;
					case "RelativeRotation": data.RelativeRotation = ReadRotation(); break;
					case "PrePivot": data.PrePivot = ReadPosition(); break;
					case "TakeDamageModifier": data.DamageScale = reader.ReadSingle(); break;
					case "SpinStartRate": data.SpinRate = reader.ReadSingle() * (System.MathF.Tau / 65536); break;
					case "Boltons":
						data.Accessories = ReadAccessory( stream, reader, tag, data.Accessories, ReadModel, ReadMaterial );
						break;
					case "BookcaseStaticMesh": data.BoltModel = ReadModel(); break;
					case "CollisionBoltonClass": data.CollisionClass = ReadObject(); break;
					case "CollisionBoltons": case "BookcaseBoltons":
					var boltons = reader.ReadArray( 1, () =>
					{
						var transform = new Transform( Vector3.Zero );
						string bone = null;
						float damage = 1;
						while ( reader.ReadTag( tag, out var field ) )
						{
							switch ( field.Name )
							{
								case "DamageMult": damage = reader.ReadSingle(); break;
								case "Scale3D": transform.Scale = reader.ReadVector(); break;
								case "RelLoc": transform.Position = ReadPosition(); break;
								case "RelRot": transform.Rotation = ReadRotation(); break;
								case "BoneName": bone = reader.ReadObjectName(); break;
							}
							stream.Position = field.End;
						}
						return new PawnSetup.Attachment( bone, transform, damage );
					} );
					if ( tag.Name == "CollisionBoltons" ) data.CollisionBoltons = boltons;
					else data.Boltons = boltons;
					break;
					case "HeadClass": data.HeadClass = ReadObject(); break;
					case "HeadMesh": data.Head = ReadModel(); break;
					case "HeadSkin": data.HeadSkin = ReadMaterial(); break;
					case "HeadScale": data.HeadScale = reader.ReadVector(); break;
					case "ADJUST_RELATIVE_HEAD_X": data.HeadOffset.x = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "ADJUST_RELATIVE_HEAD_Y": data.HeadOffset.y = -reader.ReadSingle() * Units.InchesPerUnit; break;
					case "ADJUST_RELATIVE_HEAD_Z": data.HeadOffset.z = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "Skins": data.Skins = reader.ReadArray( 1, ReadMaterial ); break;
					case "DrawScale": data.Scale = reader.ReadSingle(); break;
					case "AccelRate": data.Acceleration = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "JumpZ": data.JumpSpeed = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "GroundSpeed": data.Speed = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "PounceSpeed": data.PounceSpeed = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "GroundSpeedMax": data.GroundSpeedMax = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "SpotSoundChance" when key == "PLPawns/LabMonkeyController": data.SpotSoundChance = reader.ReadSingle(); break;
					case "SpotSounds" when key == "PLPawns/LabMonkeyController": data.SpotSounds = reader.ReadArray( 1, ReadSound ); break;
					case "EnemyAbandonRadius" when key == "PLPawns/LabMonkeyController": data.EnemyAbandonRadius = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "MoveReachedRadius": data.MoveReachedRadius = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "MoveWalkRadius": data.MoveWalkRadius = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "PreCalFormationOffsets": data.FormationOffsets = reader.ReadInt32(); break;
					case "PreCalRadials": data.FormationRadials = reader.ReadInt32(); break;
					case "MinFormationRadius": data.MinFormationRadius = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "FormationRadius": data.FormationRadius = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "FormationDirOffset": data.FormationDirOffset = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "FormationDropHeight": data.FormationDropHeight = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "FormationUpdateInterval": data.FormationUpdateInterval = reader.ReadSingle(); break;
					case "PistolDropVelocity" when key == "PLPawns/LabMonkey": data.PistolDropSpeed = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "PistolPickupClass" when key == "PLPawns/LabMonkey": data.PistolPickup = ReadObject(); break;
					case "PistolBone" when key == "PLPawns/LabMonkey": data.WeaponBone = reader.ReadObjectName(); break;
					case "bMonkeyAlreadyHasPistol": data.StartsWithPistol = tag.BoolValue; break;
					case "WalkSpeed" when key == "PLPawns/LabMonkey": monkeyWalk = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "RunSpeed" when key == "PLPawns/LabMonkey": monkeyRun = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "DeathAnimRate" when key == "PLPawns/LabMonkey": data.DeathRate = reader.ReadSingle(); break;
					case "RunNoWeaponAnimRate" when key == "PLPawns/LabMonkey": unarmedRate = reader.ReadSingle(); break;
					case "WalkAnimRate": data.WalkRate = reader.ReadSingle(); break;
					case "RunAnimRate": data.RunRate = reader.ReadSingle(); break;
					case "DervishChaserFreq": data.DervishChaserChance = reader.ReadSingle(); break;
					case "DervishAfterHurtFreq": data.DervishChance = reader.ReadSingle(); break;
					case "DervishTimeMax": data.DervishTime = reader.ReadSingle(); break;
					case "DervishGroundSpeed": data.DervishSpeed = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "DervishTakeDamage": data.DervishScale = reader.ReadSingle(); break;
					case "DervishDamageAmt": data.DervishDamage = reader.ReadSingle(); break;
					case "TotalAttachTime": data.DervishLimit = reader.ReadSingle(); break;
					case "TakesDervishDamage": data.TakesDervishDamage = reader.ReadSingle(); break;
					case "DervishMesh": data.DervishModel = ReadModel(); break;
					case "DervishEndSound": data.DervishEnd = ReadSound(); break;
					case "TrottingPct": data.TrottingPct = reader.ReadSingle(); break;
					case "ProtestingPct": data.ProtestingPct = reader.ReadSingle(); break;
					case "WalkingPct": data.WalkingPct = reader.ReadSingle(); break;
					case "FeedFreq": data.FeedChance = reader.ReadSingle(); break;
					case "StandThenFeedFreq": data.StandBeforeFeedChance = reader.ReadSingle(); break;
					case "HitWallSound" when key == "PLPawns/PLCowPawn": data.HitWallSound = ReadSound(); break;
					case "PreChargeSound": data.PreChargeSound = ReadSound(); break;
					case "PickTargetFreq": data.PickTargetFreq = reader.ReadSingle(); break;
					case "PickDudeFreq": data.PickDudeFreq = reader.ReadSingle(); break;
					case "ChargeGroundSpeed": data.ChargeSpeed = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "ChargeDamage" when tag.Type == 4: data.ChargeDamage = reader.ReadSingle(); break;
					case "RunDamage": data.RunDamage = reader.ReadSingle(); break;
					case "CalmDownFreq": data.CalmDownChance = reader.ReadSingle(); break;
					case "HealthMax": data.Health = reader.ReadSingle(); break;
					case "CrouchRadius": data.CrouchRadius = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "CrouchHeight": data.CrouchHeight = reader.ReadSingle() * 2 * Units.InchesPerUnit; break;
					case "DeathCrawlHeight": data.DeathCrawlHeight = reader.ReadSingle() * 2 * Units.InchesPerUnit; break;
					case "DeathCrawlRadius": data.DeathCrawlRadius = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "DeathCrawlingPct": data.DeathCrawlingPct = reader.ReadSingle(); break;
					case "CollisionRadius": data.Radius = reader.ReadSingle() * Units.InchesPerUnit; break;
					case "CollisionHeight": data.Height = reader.ReadSingle() * 2 * Units.InchesPerUnit; break;
				}
				stream.Position = tag.End;
			}
			if ( monkeyRun is > 0 && monkeyWalk is > 0 )
			{
				data.Speed = monkeyRun.Value;
				data.WalkingPct = monkeyWalk.Value / data.Speed;
			}
			if ( unarmedRate.HasValue )
			{
				data.ArmedRunRate = data.RunRate;
				data.RunRate = unarmedRate.Value;
			}
			return resolved[key] = data;

			Vector3 ReadPosition()
			{
				var v = reader.ReadVector() * Units.InchesPerUnit;
				return new( v.x, -v.y, v.z );
			}
			Rotation ReadRotation()
			{
				const float degrees = 360f / 65536;
				return Rotation.From( -reader.ReadInt32() * degrees, -reader.ReadInt32() * degrees, reader.ReadInt32() * degrees );
			}
			string ReadObject()
			{
				int id = reader.ReadIndex();
				return id == 0 ? null : package.ObjectPath( id, owner );
			}
			string ReadSound() => ReadObject() is { } sound ? mount.AssetUri( package, "sounds", sound, "vsnd" ) : null;
			string ReadModel()
			{
				int id = reader.ReadIndex();
				return id == 0 ? null : $"models/{package.ObjectPath( id, owner )}.vmdl";
			}
			string ReadMaterial()
			{
				int id = reader.ReadIndex();
				return id == 0 ? null : Base.GameMount.MaterialPath( package.ClassName( id ), package.ObjectPath( id, owner ) ) + ".vmat";
			}
		}
	}
}
