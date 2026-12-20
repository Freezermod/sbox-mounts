using System.Collections.Generic;
using Sandbox;
using Sandbox.Animation;
using Sandbox.Npcs;
using Sandbox.Npcs.Layers;

namespace UnrealEngine2.Postal2.Npcs;

internal sealed class PawnSetup( GameMount host, string title, string pawnClass, PawnCatalog.Defaults data, string graph, string deathGraph, string alternateDeathGraph,
	string[] headSkins, Transform headTransform, bool staticHead, string closeGun, string farGun, string[] startingWeapons, float witnessRange, PawnFluidStream.Settings vomit, PawnFluidStream.Settings urine, string throatSpout, MountedPawn.PunctureEffects puncture,
	(Weapons.PuddleSetup Pool, float Delay, float Duration) bodyUrine )
{
	internal readonly record struct Attachment( string Bone, Transform Transform, float DamageScale );

	void AddStream( SkinnedModelRenderer visual, SkinnedModelRenderer nozzle, PawnFluidStream.Settings settings, bool marking, Vector3 direction )
	{
		var stream = visual.GameObject.AddComponent<PawnFluidStream>();
		stream.Renderer = nozzle;
		stream.GroundMarking = marking;
		stream.LocalDirection = direction;
		stream.Pools = settings.Puddle?.Create( visual.GameObject, host.Ident );
		stream.Prefab = GameObject.GetPrefab( $"mount://{host.Ident}/{settings.Effect}" );
		stream.SplashPrefab = GameObject.GetPrefab( $"mount://{host.Ident}/{settings.Splash}" );
		stream.Acceleration = stream.Prefab.GetComponentInChildren<Base.StripRenderer>( true ).Effect.ForceDirection;
		stream.Samples = settings.Samples;
		stream.Interval = settings.Interval;
		stream.Speed = settings.Speed * Units.InchesPerUnit;
		stream.Lift = (marking ? settings.Lift * 0.25f : settings.Lift) * Units.InchesPerUnit;
		stream.Variance = settings.Variance * Units.InchesPerUnit;
	}

	internal GameObject Create( string[] skins = null, AppearancePart chosenHead = null, string model = null, string placedHead = null, PawnCatalog.Accessory[] accessories = null )
	{
		var path = $"mount://{host.Ident}/{model ?? data.Model}";
		var root = new GameObject( true, title ) { NetworkMode = NetworkMode.Object };
		root.Tags.Add( "npc", "removable" );
		var visual = new GameObject( root, true, "Model" ).AddComponent<SkinnedModelRenderer>();
		visual.Model = Model.Load( path );
		var bounds = visual.Model.Bounds;
		var radius = data.Radius > 0 ? data.Radius : System.MathF.Min( bounds.Size.x, bounds.Size.y ) * 0.5f * data.Scale;
		var height = data.Height > 0 ? data.Height : bounds.Size.z * data.Scale;
		// Map-scripted bosses can omit the pawn cylinder entirely.
		visual.LocalPosition = Vector3.Up * (data.Height > 0 ? height * 0.5f : -bounds.Mins.z * data.Scale);
		visual.LocalScale = Vector3.One * data.Scale;
		visual.UseAnimGraph = true;
		visual.Animation.Graph = Graph.Load( $"mount://{host.Ident}/{graph}" );
		Base.ModelSkins.Apply( visual, host.Ident, skins ?? data.Skins );
		visual.GameObject.AddComponent<Base.AnimationSounds>();
		ModelRenderer face = null;
		if ( (placedHead ?? chosenHead?.Model ?? data.Head) is { } headModel )
		{
			visual.CreateBoneObjects = true;
			var bone = visual.GetBoneObject( data.HeadBone );
			if ( bone is null ) { root.Destroy(); return null; }
			var attached = new GameObject( bone, true, "Head" ) { LocalTransform = headTransform };
			face = staticHead ? attached.AddComponent<ModelRenderer>() : attached.AddComponent<SkinnedModelRenderer>();
			face.Model = Model.Load( $"mount://{host.Ident}/{headModel}" );
			Base.ModelSkins.Apply( face, host.Ident, headSkins );
			if ( chosenHead is not null && data.HeadSkinIndex < face.Model.Materials.Length ) face.Materials.SetOverride( data.HeadSkinIndex, Material.Load( $"mount://{host.Ident}/{chosenHead.Skin}" ) );
		}
		foreach ( var accessory in accessories ?? data.Accessories )
		{
			var mesh = accessory.Mesh ?? accessory.StaticMesh;
			if ( accessory.Inactive || mesh is null ) continue;
			var socket = accessory.Bone is null or "None" ? "MALE01 r hand" : accessory.Bone;
			var owner = accessory.OnHead || socket == "NODE_Parent" ? face : visual;
			if ( owner is null ) continue;
			GameObject bone;
			if ( owner.Model.Attachments.Get( socket ) is not null )
			{
				owner.CreateAttachments = true;
				bone = owner.GetAttachmentObject( socket );
			}
			else if ( owner is SkinnedModelRenderer skeleton )
			{
				skeleton.CreateBoneObjects = true;
				bone = skeleton.GetBoneObject( socket );
			}
			else continue;
			if ( bone is null ) continue;
			var obj = new GameObject( bone, true, "Accessory" );
			if ( accessory.CanDrop )
			{
				obj.NetworkMode = NetworkMode.Object;
				var carried = root.GetOrAddComponent<CarriedAccessories>();
				carried.Items.Add( obj );
				carried.Spin = host.AccessorySpin;
			}
			if ( accessory.Scale != 0 ) obj.LocalScale = Vector3.One * accessory.Scale;
			ModelRenderer item = accessory.Mesh is null ? obj.AddComponent<ModelRenderer>() : obj.AddComponent<SkinnedModelRenderer>();
			item.Model = Model.Load( $"mount://{host.Ident}/{mesh}" );
			if ( mesh == data.Shield )
			{
				var shield = obj.AddComponent<ManualHitbox>();
				shield.Target = root;
					shield.Shape = ManualHitbox.HitboxShape.Box;
				shield.CenterA = item.Model.Bounds.Center;
				shield.CenterB = item.Model.Bounds.Size;
				shield.HitboxTags.Add( "shield" );
			}
			if ( accessory.Skin is not null ) Base.ModelSkins.Apply( item, host.Ident, [accessory.Skin] );
		}
		if ( data.BoltModel is not null && data.Boltons is not null )
		{
			visual.CreateBoneObjects = true;
			var part = Model.Load( $"mount://{host.Ident}/{data.BoltModel}" );
			foreach ( var attachment in data.Boltons )
			{
				if ( visual.GetBoneObject( attachment.Bone ) is not { } bone ) continue;
				var attached = new GameObject( bone, true, "Attachment" ) { LocalTransform = attachment.Transform };
				attached.AddComponent<ModelRenderer>().Model = part;
			}
		}
		var surface = Surface.FindByName( data.Surface );
		if ( height >= radius * 2 )
		{
			var hull = root.AddComponent<CapsuleCollider>();
			hull.Surface = surface;
			hull.Radius = radius;
			hull.Start = Vector3.Up * radius;
			hull.End = Vector3.Up * (height - radius);
		}
		else
		{
			var hull = root.AddComponent<BoxCollider>();
			hull.Surface = surface;
			hull.Center = Vector3.Up * (height * 0.5f);
			hull.Scale = new( radius * 2, radius * 2, height );
		}
		var body = root.AddComponent<Rigidbody>();
		if ( data.Mass > 0 ) body.MassOverride = data.Mass;
		// A charging cow applies its authored damage through CowContact.
		if ( data.PickTargetFreq > 0 && data.ChargeSpeed > 0 ) body.EnableImpactDamage = false;
		// The controller owns facing. Off-centre hits should push the pawn without turning it.
		body.Locking = new() { Pitch = true, Yaw = true, Roll = true };
		var agent = root.AddComponent<NavMeshAgent>();
		agent.Radius = radius;
		agent.Height = height;
		if ( data.Acceleration > 0 ) agent.Acceleration = data.Acceleration;
		var movement = root.AddComponent<NavigationLayer>();
		movement.WalkSpeed = data.Speed * data.WalkingPct;
		movement.RunSpeed = data.Speed;
		bool witness = data.Walk is not null && !data.Immune && (data.BystanderResponse || data.PoliceResponse);
		bool hearsDanger = !data.IgnoresSenses && !data.IgnoresHearing;
		bool animalHearsDanger = hearsDanger && (data.BiteDamage > 0 || data.RunsScaredWhenHit || data.RearsWhenHit);
		if ( farGun is not null || witness || animalHearsDanger || (data.Zombie && !data.IgnoresSenses) ) root.AddComponent<SensesLayer>();
		if ( farGun is not null || data.CanCarryFirearms )
		{
			root.AddComponent<BaseNpcInventory>();
			visual.CreateBoneObjects = true;
		}
		if ( data.Zombie && data.UsesZombieController && data.Walk is not null ) root.GetOrAddComponent<BaseNpcInventory>();
		var npc = root.AddComponent<MountedPawn>();
		if ( !data.Automaton && !data.Bloodless ) npc.BloodEffect = $"mount://{host.Ident}/{PawnBlood.AssetPath}";
		if ( data.CowHeadMesh is not null && data.CowNeckMesh is not null )
			npc.CowHead = new( $"mount://{host.Ident}/{data.CowHeadMesh}", $"mount://{host.Ident}/{data.CowNeckMesh}", $"mount://{host.Ident}/{data.CowHeadBurst}",
				data.HeadBurstSound, data.CowHeadHealth, data.CowMacheteScale, data.CowScytheScale, data.CowShotRange, data.UndeadCow );
		npc.ProtestSpeed = movement.WalkSpeed * data.ProtestingPct;
		npc.BodyImpactInterval = data.BodyImpactInterval;
		npc.PoolsBlood = !data.Animal && npc.BloodEffect is not null;
		npc.BloodOffset = radius * 0.2f;
		npc.TrotSpeed = data.Speed * data.TrottingPct;
		npc.ImpactTypes = data.ImpactTypes;
		npc.SameImpactScale = data.SameImpactScale;
		npc.TakesDervishDamage = data.CanSever ? data.TakesDervishDamage : null;
		npc.CatScareSpeed = data.Feline ? 0 : System.MathF.Max( data.Speed, data.GroundSpeedMax );
		if ( (data.Feline || data.PounceRate > 0) && host.HasSequence( path, "piss" ) && Clip.Load( $"{path}/piss.anim" ) is { } mark )
		{
			npc.MarkTime = mark.Duration;
			AddStream( visual, visual, urine, true, data.Feline ? Vector3.Backward : Vector3.Left );
		}
		if ( data.Feline )
		{
			npc.Cat = root.AddComponent<CatchableCat>();
			npc.Cat.Pickup = GameObject.GetPrefab( $"mount://{host.Ident}/entities/items/cat.prefab" );
			root.Tags.Add( "postal2_cat" );
			if ( data.WeekendCat ) root.Tags.Add( "postal2_awcat" );
			npc.Cat.PickupSound = data.CatPickupSound;
			npc.Cat.FriendlyCalls = data.FriendlyCatCalls;
			npc.Cat.SniffSound = data.Sniff;
			npc.StandDuration = Clip.Load( $"{path}/{data.Idle}.anim" )?.Duration ?? 0;
			npc.Cat.SniffDuration = Clip.Load( $"{path}/sniff.anim" )?.Duration ?? 0;
			npc.Cat.Purr = data.Purr;
			if ( data.DervishDamage > 0 && data.DervishModel is not null )
			{
				root.AddComponent<FlyingLayer>( false );
				(npc.Cat.DervishDust, npc.Cat.DervishMist) = data.DervishEffects.Build( root, host.Ident );
				npc.Cat.Dervish = new( data.WeekendCat, data.DervishChance, data.DervishChaserChance, data.DervishTime, data.DervishSpeed, data.DervishDamage, data.DervishScale,
					data.DervishSeverHit, data.DervishLimit, data.DervishEnd, visual.Model, visual.Animation.Graph, Model.Load( $"mount://{host.Ident}/{data.DervishModel}" ),
					Graph.Load( $"mount://{host.Ident}/animations/projectiles/dervish.ag" ) );
			}
			npc.Cat.CoverTime = Clip.Load( $"{path}/cover.anim" )?.Duration ?? 0;
			npc.Cat.CatnipRestTime = Clip.Load( $"{path}/cheech.anim" )?.Duration ?? 0;
			npc.Cat.Meows = data.Meows;
			npc.Cat.SitDownTime = Clip.Load( $"{path}/sit_in.anim" )?.Duration ?? 0;
			npc.Cat.SitTime = Clip.Load( $"{path}/sit_on.anim" )?.Duration ?? 0;
			npc.Cat.StandUpTime = Clip.Load( $"{path}/sit_out.anim" )?.Duration ?? 0;
			npc.Cat.LieDownTime = Clip.Load( $"{path}/lay_in.anim" )?.Duration ?? 0;
			npc.Cat.RestTime = Clip.Load( $"{path}/lay_on.anim" )?.Duration ?? 0;
			npc.Cat.GetUpTime = Clip.Load( $"{path}/lay_out.anim" )?.Duration ?? 0;
			npc.Cat.Hiss = data.Hiss;
			npc.Cat.ThrownSound = data.ThrownSound;
			npc.Cat.HearsDanger = hearsDanger;
			npc.Cat.HissDuration = Clip.Load( $"{path}/hiss.anim" )?.Duration ?? 0;
			var senses = root.GetOrAddComponent<SensesLayer>();
			senses.SightRange = 1024 * Units.InchesPerUnit;
			senses.FieldOfView = 360;
		}
		if ( farGun is not null )
		{
			npc.StartingWeapons = System.Array.ConvertAll( startingWeapons, gun => $"mount://{host.Ident}/entities/weapons/{gun}.prefab".ToLowerInvariant() );
			npc.FarFirearm = $"mount://{host.Ident}/entities/weapons/{farGun}.prefab".ToLowerInvariant();
			npc.CloseFirearm = $"mount://{host.Ident}/entities/weapons/{closeGun}.prefab".ToLowerInvariant();
			npc.WeaponChangeDistance = data.WeaponChangeDistance * Units.InchesPerUnit;
		}
		if ( data.ReportsDeath && !data.Animal )
		{
			npc.BodyNoticeRadius = host.DeadBodyMarker.Range;
			npc.BodyNoticeInterval = host.DeadBodyMarker.Interval;
		}
		if ( witness && !data.IgnoresSenses )
		{
			float range = data.SafeRange * (2 - data.PainThreshold.Clamp( 0, 1 ));
			npc.WitnessSafeDistance = System.MathF.Max( 150, range ) * Units.InchesPerUnit;
			if ( data.BystanderResponse ) npc.Carnage = data.Carnage;
		}
		npc.Reactivity = data.Reactivity;
		npc.Police = data.PoliceResponse;
		if ( npc.Police )
		{
			npc.Commands = data.PoliceCommands;
			npc.OrderRange = host.PoliceOrderRange;
			npc.GunfireHearingRange = host.GunshotRange;
			const string cuffs = "Inventory/HandCuffsWeapon";
			if ( data.Equipment is not null && System.Array.Exists( data.Equipment, item => string.Equals( item, cuffs, System.StringComparison.OrdinalIgnoreCase ) ) )
				npc.Handcuffs = $"mount://{host.Ident}/entities/weapons/{cuffs}.prefab".ToLowerInvariant();
			npc.Anger = data.Anger;
			npc.Temper = data.Temper;
		}
		if ( data.PersonController && data.Walk is not null && !data.Immune ) root.AddComponent<BystanderContact>();
		if ( data.UsesZombieController && data.Walk is not null ) root.AddComponent<ZombieContact>();
		if ( data.CanPlayPersonStuns )
		{
			float Duration( string name ) => LocomotionGraph.FindClipPath( host, path, name, data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is { } clip ? Clip.Load( clip )?.Duration ?? 0 : 0;
			var fall = Duration( "pl_s_fall_fore_inplace" );
			npc.ForwardFallDuration = (fall > 0 ? fall : Duration( "s_fall_fore_inplace" )) / LocomotionGraph.ForwardFallRate;
			npc.CowerDuration = Duration( "p_cower" );
			if ( !data.Zombie && data.DeathCrawlHeight > 0 && data.DeathCrawlRadius > 0 && data.DeathCrawlingPct > 0
				&& npc.ForwardFallDuration > 0 && LocomotionGraph.FindClipPath( host, path, "p_deathcrawl", data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is not null )
			{
				npc.CrawlHull = root.AddComponent<BoxCollider>();
				npc.CrawlHull.Enabled = false;
				npc.CrawlHull.Surface = surface;
				npc.CrawlHull.Friction = 0;
				npc.CrawlHull.Center = Vector3.Up * (data.DeathCrawlHeight * 0.5f);
				npc.CrawlHull.Scale = new( data.DeathCrawlRadius * 2, data.DeathCrawlRadius * 2, data.DeathCrawlHeight );
				npc.CrawlSpeed = data.Speed * data.DeathCrawlingPct;
				if ( LocomotionGraph.FindClipPath( host, path, "p_beg", data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is { } beg )
					npc.ProneBegDuration = Clip.Load( beg )?.Duration ?? 0;
			}
			if ( data.ShockScale > 0 )
			{
				npc.DazedDuration = Duration( "s_stunned" );
			}
			npc.Flashbang = new MountedPawn.FlashResponse( data.PainThreshold, data.Fitness, Duration( "pl_blindreaction_in" ),
				Duration( "pl_blindreaction_loop" ), Duration( "pl_blindreaction_out" ), data.NoExtendedAnims ? 0 : Duration( "s_pant" ), data.OutOfBreath );
		}
		npc.WitnessRange = hearsDanger && (witness || data.BiteDamage > 0) ? witnessRange : 0;
		npc.AnimalAttackRange = host.AnimalAttackRange;
		npc.HearsAnimalAttacks = animalHearsDanger || (hearsDanger && (data.Feline || witness));
		npc.AttackAnimal = data.AttackAnimal;
		npc.ViolenceTolerance = data.ViolenceTolerance;
		npc.Patience = data.Patience;
		npc.Courage = data.Courage;
		npc.Curiosity = data.Curiosity;
		npc.ClearShotLines = data.ClearShotLines;
		npc.WarnPeople = data.WarnPeople;
		npc.GetDownLines = data.GetDownLines;
		npc.Compassion = data.Compassion.Clamp( 0, 1 );
		if ( witness && !data.IgnoresSenses && !data.IgnoresDesiredPickups && (data.DonutLove > 0 || data.Greed > 0) )
		{
			npc.DonutLove = data.DonutLove;
			npc.Greed = data.Greed;
			npc.RecognizesTaintedFood = data.RecognizesTaintedFood;
			npc.Hmm = data.Hmm;
			npc.AfterEating = data.AfterEating;
			npc.FoundItem = data.FoundItem;
		}
		npc.HuntsSpeaker = data.UsesZombieController && !data.TellsOffPetitioners;
		if ( data.TellsOffPetitioners && hearsDanger ) npc.TellOffLines = data.TellOffLines;
		npc.AnswersQuestions = (data.PersonController && !data.IgnoresTalker && (data.PoliceResponse || hearsDanger)) || npc.TellOffLines is { Length: > 0 };
		if ( witness && npc.AnswersQuestions )
		{
			npc.InsultReplies = data.InsultReplies;
			npc.TalkBeforeFighting = data.TalkBeforeFighting;
		}
		if ( data.CanGuard && LocomotionGraph.FindClipPath( host, path, "s_block", data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is { } blockPath && Clip.Load( blockPath ) is { } block )
		{
			npc.BlockChance = data.BlockMeleeFreq;
			npc.BlockTime = data.BlockMeleeTime;
			npc.BlockClipDuration = block.Duration;
		}
		if ( witness && data.PersonController )
		{
			npc.NoticesCatImpacts = !data.IgnoresSenses;
			if ( !data.NoExtendedAnims )
			{
				var laughs = new List<MountedPawn.ReplyGesture>();
				foreach ( var name in PawnCatalog.LaughGestures )
					if ( LocomotionGraph.FindClipPath( host, path, name, data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is { } clipPath && Clip.Load( clipPath ) is { } clip )
						laughs.Add( new( name, clip.Duration ) );
				npc.LaughGestures = laughs.ToArray();
			}
			npc.ApplauseLines = data.ApplauseLines;
			if ( !data.NoExtendedAnims && LocomotionGraph.FindClipPath( host, path, "s_applause", data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is { } applause && Clip.Load( applause ) is { } applauseClip )
			{
				npc.ApplauseDuration = applauseClip.Duration;
				npc.ClappingSound = data.ClappingSound;
			}
			if ( !data.NoExtendedAnims && LocomotionGraph.FindBodyKick( host, path, data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is { } kick )
			{
				npc.BodyKickDuration = kick.Duration / LocomotionGraph.BodyKickSpeed;
				npc.Conscience = data.Conscience;
				npc.KickDead = data.KickDead;
				npc.AngryAtKicker = data.AngryAtKicker;
			}
		}
		if ( witness && data.BystanderResponse )
		{
			if ( data.CanCall && data.CellRing is not null && data.CellBeep is not null
				&& visual.GetBoneObject( "MALE01 r hand" ) is { } hand
				&& GameObject.GetPrefab( $"mount://{host.Ident}/entities/parts/{data.CellPhoneClass}_world.prefab" ) is { } phone
				&& LocomotionGraph.FindClipPath( host, path, "s_idle_cellout", data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is { } hangup
				&& Clip.Load( hangup ) is { } hangupClip
				&& LocomotionGraph.FindClipPath( host, path, "s_load_sh", data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is { } drawPhone
				&& Clip.Load( drawPhone ) is { } drawClip )
			{
				npc.Phone = phone.Clone( new CloneConfig { Parent = hand, StartEnabled = false } );
				npc.Phone.LocalTransform = Transform.Zero;
				npc.Call = new( data.IdleCellChance, new( data.CellRing, host.ReadSoundDuration( data.CellRing ) ),
					data.CellBeep, drawClip.Duration * 0.5f, hangupClip.Duration, data.CellGreetings, data.CellTalk );
			}
			npc.IdleFartChance = data.IdleFartChance;
			npc.FartSounds = data.FartSounds;
			npc.PleasureResponses = data.PleasureResponses;
			npc.GrossThingRange = host.GrossThingRange;
			npc.NoticesGrossThings = !data.IgnoresSenses;
			npc.IdleSneezeChance = data.IdleSneezeChance;
			npc.Sneezes = data.Sneezes;
			npc.HearsGetDown = hearsDanger;
			npc.Cowardice = 1 - data.PainThreshold.Clamp( 0, 1 );
			npc.Confidence = data.Confidence;
			npc.Greeting = data.Greeting;
			npc.SmallTalk = data.SmallTalk;
			if ( !data.NoExtendedAnims && LocomotionGraph.FindClipPath( host, path, "kiss2", data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is not null )
				npc.HotGreeting = data.HotGreeting;
			npc.Female = data.Female;
			npc.Gay = data.Gay;
			npc.Talkative = data.Talkative;
		}
		if ( data.PersonController )
		{
			npc.CrouchHeight = data.CrouchHeight;
			npc.CrouchRadius = data.CrouchRadius;
			npc.CallCat = data.CallCat;
			npc.HateCat = data.HateCat;
		}
		npc.Rebel = data.Rebel;
		npc.PlayerIsFriend = data.PlayerIsFriend;
		npc.PlayerIsEnemy = data.PlayerIsEnemy;
		if ( data.PlayerIsEnemy && data.BystanderResponse && !data.IgnoresSenses )
		{
			npc.RecognitionRange = host.PlayerVisibilityRange;
			npc.RecognitionLines = data.RecognizesEnemy;
		}
		npc.DogFriend = data.DogFriend;
		npc.RefusesDonations = data.RefusesDonations;
		if ( data.WeaponBone is not null ) npc.WeaponBone = data.WeaponBone;
		npc.SpotSounds = data.SpotSounds;
		npc.SpotSoundChance = data.SpotSoundChance;
		npc.EnemyAbandonRadius = data.EnemyAbandonRadius;
		npc.Formation = data.Formation;
		npc.DeathWeaponDropSpeed = data.PistolDropSpeed;
		npc.DrawWeaponWhenIdle = data.DrawWeaponWhenIdle || data.StartsWithPistol;
		npc.GunCrazy = data.GunCrazy;
		npc.RiotMode = data.RiotMode;
		npc.HolsterFrequency = data.HolsterFrequency;
		npc.SwitchWeaponFrequency = data.SwitchWeaponFrequency;
		npc.Screams = data.Screams;
		if ( witness ) npc.FireScreams = data.FireScreams;
		npc.Surprised = data.Surprised;
		npc.WatchingCrazy = data.WatchingCrazy;
		if ( witness ) npc.FireRemarks = data.FireRemarks;
		npc.Disgusted = data.Disgusted;
		npc.BumpedLines = data.BumpedLines;
		npc.PhotoReaction = data.PhotoReaction;
		npc.RetaliatesWhenSplashed = data.RetaliatesWhenSplashed;
		if ( data.RetaliatesWhenSplashed || witness ) npc.WetReaction = data.WetReaction;
		if ( witness )
		{
			if ( data.VomitSequence is { } sequence && LocomotionGraph.FindClipPath( host, path, sequence, data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is { } clipPath )
			{
				npc.VomitDuration = Clip.Load( clipPath )?.Duration ?? 0;
				npc.VomitSequence = sequence;
				if ( face is SkinnedModelRenderer head && head.Model.Bones.GetBone( "lower_lip" ) is not null )
				{
					AddStream( visual, head, vomit, false, Vector3.Right );
				}
				npc.Stomach = data.Stomach;
				npc.NauseaSounds = data.NauseaSounds;
				npc.VomitSounds = data.VomitSounds;
			}
		}
		npc.DialogueClass = data.Dialog;
		npc.PetitionReplies = data.PetitionReplies;
		npc.Animal = data.Animal;
		if ( data.WeekendCow ) root.Tags.Add( "postal2_awcow" );
		if ( data.RearsWhenHit )
		{
			var gesture = data.NoRearUp ? "idle" : "stand";
			if ( Clip.Load( $"{path}/{gesture}.anim" ) is { } pose )
			{
				npc.Rearing = new( gesture, pose.Duration, data.Trumpet, Clip.Load( $"{path}/idle.anim" )?.Duration ?? 0,
					Clip.Load( $"{path}/buck.anim" )?.Duration ?? 0, Clip.Load( $"{path}/gore.anim" )?.Duration ?? 0, data.WeekendElephant );
				if ( data.ShakesGround ) npc.StampedeShakeInterval = host.StampedeShakeInterval;
				var charge = root.AddComponent<ElephantContact>();
				charge.Mass = data.Mass;
				charge.FrontOnly = data.WeekendElephant;
			}
		}
		if ( (data.RunsScaredWhenHit || data.RearsWhenHit) && data.ChargingSound is not null )
			npc.RunningSound = new( $"{data.ChargingSound}/loop.vsnd", data.ChargingVolume / 255f, data.ChargingRadius * Units.InchesPerUnit );
		if ( data.RunsScaredWhenHit )
		{
			npc.CowCalmDownChance = data.CalmDownChance;
			if ( data.PickTargetFreq > 0 && data.ChargeSpeed > 0 && Clip.Load( $"{path}/precharge.anim" ) is { } windup && Clip.Load( $"{path}/finishcharge.anim" ) is { } finish )
				npc.CowCharge = new( data.PickTargetFreq * data.PickDudeFreq, data.ChargeSpeed, data.ChargeDamage, windup.Duration, finish.Duration, data.PreChargeSound );
			if ( npc.CowCharge is not null && data.HitWallSound is not null && Clip.Load( $"{path}/stun_in.anim" ) is { } collapse && Clip.Load( $"{path}/stun_out.anim" ) is { } rise )
				npc.WallStun = new( data.HitWallSound, collapse.Duration, rise.Duration );
			if ( Clip.Load( $"{path}/backkick.anim" ) is { } kick )
			{
				var contact = root.AddComponent<CowContact>();
				contact.IgnoresMilkBucket = data.IgnoresMilkBucket;
				contact.Duration = kick.Duration;
				contact.RunDamage = data.RunDamage;
				contact.Mass = data.Mass;
			}
			if ( Clip.Load( $"{path}/feed.anim" ) is { Duration: > 0 } feed && Clip.Load( $"{path}/{data.Idle}.anim" ) is { } stand )
				npc.Grazing = new( data.FeedChance, data.StandBeforeFeedChance, feed.Duration, stand.Duration );
		}
		npc.MilkRemaining = data.CowMilk;
		npc.DiesAfterMilked = data.DiesAfterMilked;
		npc.Authority = data.Authority;
		npc.ResistsCharge = data.Persistent || data.AuthorityClass;
		npc.FriendOfAuthority = data.FriendOfAuthority;
		if ( data.CollisionModel is not null && data.CollisionBoltons is not null )
		{
			visual.CreateBoneObjects = true;
			var box = Model.Load( $"mount://{host.Ident}/{data.CollisionModel}" ).Bounds;
			npc.RegionDamage = new();
			foreach ( var region in data.CollisionBoltons )
			{
				if ( visual.GetBoneObject( region.Bone ) is not { } bone ) continue;
				var frame = region.Transform;
				// The collision actors have independent world sizes and offsets in Unreal.
				frame.Position /= data.Scale;
				var obj = new GameObject( bone, true, "Damage region" ) { LocalTransform = frame.WithScale( 1 ) };
				var hitbox = obj.AddComponent<ManualHitbox>();
				hitbox.Target = root;
				hitbox.Shape = ManualHitbox.HitboxShape.Box;
				hitbox.CenterA = box.Center * region.Transform.Scale;
				hitbox.CenterB = box.Size * region.Transform.Scale;
				var tag = region.Bone.ToLowerInvariant().Replace( ' ', '_' );
				hitbox.HitboxTags.Add( tag );
				npc.RegionDamage[tag] = region.DamageScale;
			}
		}
		npc.DisplayName = title;
		if ( (data.BiteDamage > 0 || data.ShakesOffFire || data.SpeciesTag == "postal2_headdog") && Clip.Load( $"{path}/attack.anim" ) is { } bite )
		{
			npc.BiteDuration = bite.Duration / 1.5f;
			npc.BiteSound = data.MeanBark;
			npc.ShakesOffFire = data.ShakesOffFire;
		}
		if ( data.BiteDamage > 0 && npc.BiteDuration > 0 )
		{
			root.AddComponent<DogContact>();
			npc.CatchChance = data.CatchChance;
			npc.SparesDogFriends = data.WeekendDogController;
			npc.FleesAttackingCats = data.WeekendDogController && !data.SuperChamp;
			npc.HateGangTag = data.HateGangTag;
			if ( data.HateGangTag is { Length: > 0 } ) root.GetOrAddComponent<SensesLayer>().FieldOfView = 360;
			npc.LimpsWhenOwnerHits = data.SuperChamp;
			npc.AlwaysLoyal = data.SuperChamp;
			npc.HurtIdleDuration = host.HasSequence( path, "limp" ) ? Clip.Load( $"{path}/limp.anim" )?.Duration ?? 0
				: data.Whimper is null ? 0 : host.ReadSoundDuration( data.Whimper );
		}
		if ( data.MouthBone is not null && data.PounceRate > 0 )
		{
			visual.CreateBoneObjects = true;
			root.Tags.Add( "postal2_dog" );
			if ( Clip.Load( $"{path}/lay_in.anim" ) is { } down && Clip.Load( $"{path}/lay_on.anim" ) is { } lying
				&& Clip.Load( $"{path}/lay_out.anim" ) is { } up ) npc.RestDurations = new( down.Duration, lying.Duration, up.Duration );
			npc.CannotTrain = data.CannotTrain;
			npc.AnimalClass = pawnClass;
			npc.Mouth = visual.GetBoneObject( data.MouthBone );
			if ( data.DroppingModel is not null ) npc.DroppingModel = Model.Load( $"mount://{host.Ident}/{data.DroppingModel}" );
			npc.FoodCrumbs = GameObject.GetPrefab( $"mount://{host.Ident}/effects/FX/FoodCrumbs.prefab" );
			npc.BiteDamage = data.BiteDamage;
			npc.PounceSpeed = data.PounceSpeed;
			npc.PounceSounds = data.BitingSounds;
			npc.Barks = data.Barks;
			npc.SniffSound = data.Sniff;
			npc.Growls = data.Growls;
			float pounceDuration = Clip.Load( $"{path}/pounce.anim" ).Duration;
			npc.JumpDuration = pounceDuration / 2;
			npc.PounceDuration = pounceDuration / data.PounceRate;
			npc.CatchDuration = pounceDuration / 3;
			npc.StandDuration = Clip.Load( $"{path}/{data.Idle}.anim" ).Duration;
			npc.BarkDuration = Clip.Load( $"{path}/bark.anim" ).Duration;
		}
		npc.Whimper = data.Whimper;
		npc.Gang = data.Gang;
		npc.Zombie = data.Zombie;
		npc.SurvivesDismemberment = data.SurvivesDismemberment;
		if ( data.CanSever )
		{
			npc.CanBeBackstabbed = data.MacheteScale == 1;
			if ( !data.SurvivesDismemberment && face is not null )
			{
				npc.Neck = visual.GetBoneObject( "MALE01 neck" );
				npc.ThroatSpout = $"mount://{host.Ident}/{throatSpout}";
			}
			npc.MacheteScale = data.MacheteScale;
			npc.ScytheScale = data.ScytheScale;
			npc.SledgeScale = data.SledgeScale;
			npc.ZombieSmashScale = data.ZombieSmashScale;
		}
		if ( data.CanSever && !data.NoDismemberment && data.SeverBones is { Length: >= 8 } )
		{
			string Effect( string path ) => path is null ? null : $"mount://{host.Ident}/{path}";
			var stumpEffect = new StumpBlood.Effect( Effect( data.StumpBlood ), npc.BloodEffect, data.StumpDuration );
			npc.Limbs = new( data.SeverBones, null, null, default, null );
			var skin = (skins ?? data.Skins) is { Length: > 0 } bodySkins ? bodySkins[0] : null;
			bool Wears( string suffix ) => System.IO.Path.GetFileNameWithoutExtension( model ?? data.Model ).Contains( suffix, System.StringComparison.OrdinalIgnoreCase )
				|| System.IO.Path.GetFileNameWithoutExtension( skin )?.Contains( suffix, System.StringComparison.OrdinalIgnoreCase ) == true;
			bool big = Wears( "_Big" );
			var limb = big ? data.BigLimb ?? data.Limb : data.Limb;
			var stump = big ? data.BigStump ?? data.Stump : data.Stump;
			if ( limb?.PartMeshes is not null && stump?.PartMeshes is not null )
			{
				string Asset( string[] meshes, int index ) => meshes is not null && index < meshes.Length && meshes[index] is { } mesh ? $"mount://{host.Ident}/{mesh}" : null;
				var legs = Wears( "_Pants" ) ? limb.SleeveMeshes : limb.PartMeshes;
				var ends = Wears( "_Skirt" ) ? stump.SkirtMeshes : data.Female ? stump.FemaleMeshes : stump.PartMeshes;
				string[] pieces = [Asset( limb.PartMeshes, limb.LeftArm ), Asset( limb.PartMeshes, limb.RightArm ), Asset( legs, limb.LeftLeg ), Asset( legs, limb.RightLeg )];
				string[] stumps = [Asset( stump.PartMeshes, stump.LeftArm ), Asset( stump.PartMeshes, stump.RightArm ), Asset( ends, stump.LeftLeg ), Asset( ends, stump.RightLeg )];
				npc.Limbs = new( data.SeverBones, pieces, stumps, new( limb.Mass, limb.Radius, limb.Height, data.LimbMomentum * Units.InchesPerUnit, limb.SpinRate ), data.LimbCutSound ) { BloodEffect = npc.BloodEffect, StumpBlood = stumpEffect };
				if ( limb.Splits )
				{
					int[] indices = [limb.LeftArm, limb.RightArm, limb.LeftLeg, limb.RightLeg];
					var halves = new string[8];
					for ( int i = 0; i < indices.Length; i++ )
					{
						var meshes = i < 2 ? limb.PartMeshes : legs;
						halves[i * 2] = Asset( meshes, indices[i] + 1 );
						halves[i * 2 + 1] = Asset( meshes, indices[i] + 2 );
					}
					npc.Limbs = npc.Limbs with { Halves = halves };
				}
				npc.Limbs = npc.Limbs with { Damage = new( limb.PartHealth, limb.BlastScale, limb.SplitMomentum ) };
				var waist = data.Fat ? (data.Female ? stump.FatFemaleMeshes : stump.FatMeshes) : (data.Female ? stump.FemaleMeshes : stump.PartMeshes);
				npc.Waist = new( Asset( waist, stump.Torso ), Asset( waist, stump.Pelvis ), data.StumpOffset, data.WaistCutSound, data.TorsoMomentum * Units.InchesPerUnit ) { StumpBlood = stumpEffect, Curl = Effect( data.GutsCurl ), Snake = Effect( data.GutsSnake ) };
				if ( data.Guts is { } guts && (data.Female ? guts.FemaleGuts : guts.StaticModel) is { } gutsModel )
					npc.Waist = npc.Waist with { Guts = new( Effect( gutsModel ), guts.RelativeRotation ?? Rotation.Identity, guts.PartScale, guts.ScaleSpeed, guts.SlideSpeed ) };
			}
		}
		if ( data.CanSever && !data.NoDismemberment && data.CanLoseHead && face is not null && data.HeadMass > 0 && data.HeadRadius > 0 )
		{
			npc.SeverableHead = face;
			npc.Puncture = new( $"mount://{host.Ident}/{puncture.Mist}", $"mount://{host.Ident}/{puncture.Spout}", puncture.ImpactRatio );
			npc.Neck = visual.GetBoneObject( "MALE01 neck" );
			npc.HeadRadius = data.HeadRadius;
			npc.HeadMass = data.HeadMass;
			npc.HeadBurst = new( data.HeadBurst is null ? null : $"mount://{host.Ident}/{data.HeadBurst}", data.HeadBurstSound );
			npc.NeckCutSound = data.NeckCutSound;
			npc.HeadNoticeRadius = host.DeadHeadMarker.Range;
			npc.HeadNoticeInterval = host.DeadHeadMarker.Interval;
			npc.HeadDissolve = data.HeadDissolve with { Effect = data.HeadDissolve.Effect is { } effectPath ? $"mount://{host.Ident}/{effectPath}" : null };
			npc.HeadLaunchSpeed = data.HeadMomentum * Units.InchesPerUnit / data.HeadMass;
		}
		npc.SwipeRange = data.SwipeRange * Units.InchesPerUnit;
		npc.ZombieMoans = data.ZombieMoans;
		if ( data.Zombie )
		{
			npc.WalkMoanChance = data.MoanFreq;
			npc.WalkCheckInterval = data.PathCheckTimePoint;
			npc.Hmm = data.Hmm;
			npc.Pursuit = new( data.ChargeFreq, data.WalkAttackTimeHalf, data.ChargeAttackTimeHalf, data.PathCheckTimeActor );
			npc.AttackYells = data.ZombieYells;
			npc.SpitSounds = data.SpitSounds;
			if ( data.SpitClass is { } projectile )
			{
				npc.Spit = new( GameObject.GetPrefab( $"mount://{host.Ident}/entities/projectiles/{projectile}.prefab" ), visual.GetBoneObject( data.HeadBone ),
					data.SpitRange * Units.InchesPerUnit, data.SpitChance, new Vector2( data.SpitMinSpeed, data.SpitMaxSpeed ) * Units.InchesPerUnit,
					data.SpitDamage, data.LeadSpit );
			}
			npc.SwipeDamage = data.SwipeDamage;
			npc.SmashDamage = data.SmashDamage;
			npc.SmashChance = data.SmashChance;
			npc.Strikes = [];
			foreach ( var name in PawnCatalog.ZombieAttacks )
				if ( LocomotionGraph.FindClipPath( host, path, name, data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is { } anim && Clip.Load( anim ) is { } clip )
					npc.Strikes[name] = clip.Duration / LocomotionGraph.SwipeSpeed( name, data.FastSwipe );
		}
		if ( data.SpeciesTag is not null ) root.Tags.Add( data.SpeciesTag );
		npc.SeeViewCone = data.SeeViewCone;
		if ( data.Zombie || data.BystanderResponse ) npc.ReportLooksRadius = data.ReportLooksRadius * Units.InchesPerUnit;
		if ( data.BystanderResponse )
		{
			if ( !data.NoExtendedAnims && LocomotionGraph.FindClipPath( host, path, "c_base_beg", data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is not null )
			{
				npc.BegChance = data.Beg;
				npc.PleaGroup = data.PleaGroup;
				npc.Pleas = data.Pleas;
				npc.FrightenedApologies = data.FrightenedApologies;
				npc.TrashTalk = data.TrashTalk;
			}
			npc.FleesAttachedCat = data.BystanderPawn;
			npc.Report = data.Report;
			if ( data.ScaredOfPantsDown && !data.IgnoresSenses ) npc.PantsDownRemarks = data.PantsDownRemarks;
			npc.FleeBelowHealth = data.Health * (1 - data.PainThreshold);
			npc.SafeDistance = System.MathF.Max( 150, data.SafeRange * (2 - data.PainThreshold.Clamp( 0, 1 )) ) * Units.InchesPerUnit;
			npc.FriendlyDamageRemaining = data.PlayerIsFriend ? data.FriendDamageThreshold : 0;
		}
		npc.Stationary = data.Walk is null;
		if ( alternateDeathGraph is not null ) npc.AlternateDeathGraph = $"mount://{host.Ident}/{alternateDeathGraph}";
		if ( deathGraph is not null ) npc.DeathGraph = $"mount://{host.Ident}/{deathGraph}";
		npc.Health = data.Health;
		npc.HurtSounds = data.HurtSounds;
		npc.Crying = data.Crying;
		npc.CowerSounds = data.CowerSounds;
		npc.Complains = data.Complains;
		npc.DeathSounds = data.DeathSounds;
		npc.HitStrength = data.HitStrength;
		npc.RandomHitPoses = data.HitPoses?.Length ?? 0;
		npc.IdleChance = data.IdleChance;
		npc.IdleSounds = data.IdleSounds;
		npc.IdleInterval = data.IdleInterval;
		if ( npc.Grazing is null && data.IdleChance > 0 && data.IdleSounds is { Length: > 0 } && Clip.Load( $"{path}/{data.Idle}.anim" ) is { } idle )
			npc.IdleInterval = new Vector2( idle.Duration, idle.Duration );
		if ( data.WalkSteps is { Length: > 0 } && data.RunSteps is { Length: > 0 } )
		{
			var steps = visual.GameObject.AddComponent<RaptorFootsteps>();
			steps.Walk = data.WalkSteps;
			steps.Run = data.RunSteps;
			steps.Roar = data.RoarSounds;
		}
		if ( data.Controller == "PLPawns/RaptorController" && !data.IgnoresSenses && Clip.Load( $"{path}/raptor_roar.anim" ) is { } roar )
		{
			npc.RaptorJump = new( data.JumpSpeed, data.JumpSounds, data.LandingSounds,
				data.JumpLandingEffect is { } effect ? GameObject.GetPrefab( $"mount://{host.Ident}/{effect}" ) : null );
			npc.RaptorRoarTime = roar.Duration / MountedPawn.RaptorGestureSpeed;
			if ( Clip.Load( $"{path}/raptor_pounce.anim" ) is { } pounce )
			{
				var hit = Base.AnimationNotify.TimeOf( pounce, "Notify_RaptorPounce" );
				npc.RaptorPounce = new( data.RaptorPounceDamage, hit / MountedPawn.RaptorPounceSpeed, pounce.Duration / MountedPawn.RaptorPounceSpeed );
				npc.PounceSounds = data.BitingSounds;
			}
			if ( Clip.Load( $"{path}/raptor_bite.anim" ) is { } biteClip )
			{
				var hit = Base.AnimationNotify.TimeOf( biteClip, "Notify_RaptorBite" );
				npc.RaptorBite = new( data.RaptorBiteDamage, hit / MountedPawn.RaptorGestureSpeed, biteClip.Duration / MountedPawn.RaptorGestureSpeed );
				npc.RaptorBiteSounds = data.RaptorBiteSounds;
			}
			var senses = root.GetOrAddComponent<SensesLayer>();
			senses.SightRange = 512 * Units.InchesPerUnit;
			senses.FieldOfView = 360;
		}
		npc.BurnDamageScale = data.BurnDamageScale;
		npc.FireScale = data.CowBoss ? 0 : data.FireScale;
		npc.RunsFromFire = data.RunsFromFire || (!data.Animal && npc.FireScale == 1);
		if ( data.CanPatFire && LocomotionGraph.FindClipPath( host, path, "s_flames", data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is { } pat )
			npc.PatFireDuration = Clip.Load( pat )?.Duration ?? 0;
		if ( data.CanIgnite )
			npc.BodyFirePrefab = GameObject.GetPrefab( $"mount://{host.Ident}/{BodyFirePrefab.AssetPath}" );
		npc.AnthraxScale = data.CowBoss ? 0 : data.AnthraxScale;
		npc.PainInterval = data.PainInterval;
		npc.UsesZombieController = data.UsesZombieController;
		npc.ShockThreshold = data.ShockScale;
		if ( data.ShockScale > 0 && (data.CanPlayPersonStuns || data.Feline || data.BiteDamage > 0 || npc.Rearing is not null || npc.CowCalmDownChance >= 0) )
		{
			npc.ShockSteamPrefab = GameObject.GetPrefab( $"mount://{host.Ident}/{Weapons.SteamPrefab.ShockPath}" );
			if ( data.CanPlayPersonStuns || data.Feline || data.BiteDamage > 0 )
			{
				visual.CreateBoneObjects = true;
				npc.ShockSocket = visual.GetBoneObject( data.CanPlayPersonStuns ? "MALE01 pelvis" : "Bip01 Pelvis" );
			}
		}
		if ( data.CanPlayPersonStuns && data.ShockScale > 0 && LocomotionGraph.FindShockClipPath( host, path, data.CoreAnimation, data.ExtraAnimation, data.LinkedAnimations ) is { } shockClip )
		{
			npc.ShockCycle = (Clip.Load( shockClip )?.Duration ?? 0) / LocomotionGraph.PersonShockRate;
			npc.KeepsBaton = data.KeepsBaton;
			npc.BodyPuddle = bodyUrine.Pool.Create( root, host.Ident );
			npc.BodyFlowDelay = bodyUrine.Delay;
			npc.BodyFlowDuration = bodyUrine.Duration;
			npc.ShockLines = data.ShockLines;
		}
		npc.Armour = data.Armor;
		npc.MaxArmour = data.ArmorMax;
		npc.MaxHealth = data.Health;
		npc.RegionalBulletDamage = data.RegionalBulletDamage;
		npc.BulletDamageMultiplier = data.BulletDamageMultiplier;
		npc.RifleHeadHeight = (1 + data.HeadRatio) * height * 0.5f;
		npc.RifleHeadScale = data.RifleHeadScale;
		npc.ShotgunHeadScale = data.ShotgunHeadScale;
		npc.PistolHeadScale = data.PistolHeadScale;
		npc.ShotgunHead = face;
		npc.HeadHitOffset = data.HeadHitOffset;
		npc.ForbidRagdoll = data.ForbidRagdoll;
		npc.Immune = data.Immune;
		npc.DamageScale = data.DamageScale;
		npc.TakesHitsWithoutDamage = data.TakesHitsWithoutDamage;
		npc.EyeHeight = height * 0.8f;
		npc.Renderer = visual;
		return root;
	}
}
