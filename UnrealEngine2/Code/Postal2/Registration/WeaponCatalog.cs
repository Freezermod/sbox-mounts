using Sandbox;
using Sandbox.Mounting;
using System;
using System.Collections.Generic;
using System.Linq;
using UnrealEngine2.Formats;

namespace UnrealEngine2.Postal2.Weapons;

internal sealed partial class WeaponCatalog
{
	internal DervishEffects CatEffects { get; private set; }
	internal Npcs.PawnFluidStream.Settings UrineStream { get; private set; }
	internal (PuddleSetup Pool, float Delay, float Duration) BodyUrine { get; private set; }
	internal Npcs.MountedPawn.PunctureEffects Puncture { get; private set; }
	internal string ThroatSpout { get; private set; }
	internal Npcs.PawnFluidStream.Settings VomitStream { get; private set; }

	// Both and Double are the two firing styles that can catch a melee swing.
	bool CanBlockMelee( string key ) => Inherited( key, e => e.FiringStyle ) is 4 or 5;

	Weapon.SightThreat WeaponThreat( string key ) => new( Inherited( key, e => e.ViolenceRank ) ?? 0,
		(Inherited( key, e => e.RecognitionDist ) ?? 0) * Units.InchesPerUnit, Inherited( key, e => e.Gross ) ?? false, Inherited( key, e => e.MeleeWeapon ) ?? false,
		Inherited( key, e => e.TraceDistance ) * Units.InchesPerUnit );

	float ExplosionHearingRange( string effect )
	{
		var marker = Inherited( effect, e => e.ExplosionMarker );
		return string.IsNullOrEmpty( marker ) ? 0 : (Inherited( marker, e => e.ProjectileRadius ) ?? 0) * Units.InchesPerUnit;
	}

	Vector2 ProjectileAlertSize( Entry projectile )
	{
		if ( projectile.ProjectileAlert is not { } key ) return default;
		return new Vector2( Inherited( key, e => e.ProjectileRadius ) ?? 0, Inherited( key, e => e.ProjectileHeight ) ?? 0 ) * Units.InchesPerUnit;
	}

	sealed record Source( string Name, string Path, UnrealPackage Package );

	sealed class Entry( string parent, Source source, int index )
	{
		public readonly string Parent = parent;
		public readonly Source Source = source;
		public UnrealPackage.Export Export => Source.Package.Exports[index];
		public bool DefaultsLoaded;
		public bool? NoHudReticle, NoHudReticleReload;
		public bool? Edible, RunToDesire, AllowMovement, BumpStartsFight;
		public int? NotifyTime;
		public float? AmountToAdd;
		public string DesireMarker, FetchAnimalClass, NipLid, NipDish;
		public float YawSpinRate;
		public string NoHitMarker, ExplosionMarker, ProjectileAlert;
		public float? BlastNotifyDelay;
		public float? AskRadius, AiRating, ZombieSearchChance, ZombieSearchRadius;
		public byte? ViolenceRank, FiringStyle;
		public bool? Gross, MeleeWeapon;
		public float? RecognitionDist;
		public Vector2? PhotoEndDelay;
		public string WritingSound;
		public string SingleCoin, MultipleCoins;
		public Vector2 Donation;
		public Color ChargeColor;
		public float GrabReach, PropHoldDistance, PropThrowVelocity, PropThrowDuration;
		public float RagdollDistance, RagdollSpring, RagdollVelocity, RagdollDuration;
		public float? FreezeFrame, ShrinkScale, ShrinkDuration;
		public string[] Skins, BloodSkins, ChainSkins, HandBloodSkins;
		public int? BloodSlot, WorldBloodSlot, HandBloodSlot;
		public string[] CatSkins;
		public string CatSilencerClass, CatRocketClass, CatGrenadeClass, ThrownSound;
		public float? GroundSpeed, AccelRate, Bob, BobDamping, ShakeRotTime, ShakeOffsetTime;
		public Vector3? ShakeRotMag, ShakeRotRate, ShakeOffsetMag, ShakeOffsetRate;
		public int? MaxBounces;
		public string[] BloodSprites;
		public float SplatSizeStart, SplatSizeRange;
		public float? HackLegChance, SeverDamage;
		public string DervishSeverClass;
		public string DervishMesh, DustClass, BloodMistClass, DervishMoveSound, DervishAttackSound, DervishEndSound;
		public float? DervishTimeMax, DervishAccel, DervishGroundSpeed, DervishEndRadius, DervishDamage, DervishAttachTime, DervishSoundRadius;
		public string Mesh, Ammo, Icon, Texture, BoxColor, ContactSkin, ModeSwitchSound, MilkMaterial;
		public string[] FireLines, HitLines, MilkingSounds;
		public byte? Group;
		public byte? FireMode;
		public string[] IdleAnims, SelectAnims;
		public string[] SwitchAnims, FireAnims, ReloadAnims;
		public float? SwitchSpeed, ReloadSpeed, SemiAccuracy, BurstAccuracy, BurstSpeed, RefireWait, AutoAccuracy;
		public string FirePrep, FireLoop, FireEnd;
		public string EmptyState;
		public float? PrepSpeed, LoopSpeed, EndSpeed;
		public float? StreamPrep, StreamEnd, FuelRate, RechargeRate, HitInterval;
		public float? SpinUp, SpinDown;
		public string WeedMesh, WeedEmitter, WeedSound;
		public string IdleSound, StartSound, LoopSound, EndSound;
		public string[] BodySounds;
		public float? Spin, FallAcceleration, FlightInterval, FlightSoundInterval;
		public string FlightSound, WakeClass;
		public int? FlightIntervals;
		public int? BounceLimit;
		public float? BounceInterval, RecoveryDamping, JumpSpeed;
		public string DamageType, PrimaryDamageType, AlternateDamageType, BodyDamageType;
		public int? ProjectileHealth;
		public string FluidTrail, TrailStarter, TrailFire;
		public float? FireRadius, FireHeight, ParticleSpacing;
		public float? VelocityMagnitude;
		public float? ImpactSpeed;
		public float? PuffTimeMax, PuffTimeDivisor, PuffMinLifeRatio;
		public string SparkClass, SmokeClass, DirtClass, SplatMaker, SplatClass, ProjectedMaterial;
		public string[] Ricochets, WallSounds;
		public float? SparkChance, DirtChance, WallSoundChance, RicochetChance, Lifetime;
		public int? ProjectorDepth;
		public float? FlowDelay, FluidRadius, PuddleRate, PuddleDelay, MaxPuddleRadius;
		public string PuddleClass, RippleClass;
		public bool? AllowPuddleRipples, FlammableFluid;
		public int? ArcSamples;
		public Rotation? PourRotation;
		public float? FireHealth, FluidQuantity;
		public string SplashClass, SteamSound;
		public float? PlayTime, FinishTime;
		public float? DripInterval, PourSpeed, PourLift, PourVariance;
		public float? ProjectileHeight, Mass, Rebound, FlameGrowth;
		public float? BlastOffSpeed, Thrust, DefaultFuel, FallTime;
		public float? ThrowMod, InitialFuel, SafeBounceSpeed, BallHeight, UseRadius, GrowTime, CheckTime, PuddleTime;
		public string BreakEffect, PillarEffect, FireballEffect, PuddleEffect;
		public float? CloudRadius, GasDamage, GasRadius;
		public bool? Armed;
		public float? MinChargeTime, MinTossTime, UpRatio;
		public float? ProjectileDamageRadius, Fuse, BlastDelay, BlastRadius, BlastDamage, BlastForce;
		public string BlastAirSound, BlastGroundSound, BounceSound, FuseSound, BurnSkin;
		public float? MinimumSelfDamageSpeed;
		public string FlashFill, FlashOverlay, FlashRing;
		public UnrealLight Light;
		public float? BounceSpin, SpinDamping, MinimumBounceSpeed, MinimumRepeatSoundSpeed, FadeTime, WaitAfterFadeTime;
		public int? SeekerFuelMultiplier;
		public string SeekerSound, TraditionalSound, ModernSound;
		public float? SeekRadius, SeekTurn, SeekThrust, SeekGravity;
		public float? ProjectileMaxSpeed, SeekInterval, ReturnAcceleration, ReturnRatio, MaxReturnRatio;
		public float? SwingPrepSpeed, ThrowPrepSpeed, ThrowIdleSpeed, PrepVariation, HolsterSpeed;
		public float? BladeWaitSpeed, BladeWaitVariation, BladeCatchSpeed;
		public string FireSound, AltFireSound, SelectSound, HolsterSound, CatchSound;
		public string FlashClass, BloodFlashClass, Muzzle;
		public string Projectile, AlternateProjectile, ExplosionClass;
		public Vector3? SeekAdjust;
		public float? SeekStart, SeekRandomChance, SeekRandomMagnitude;
		public string SplashingSound;
		public float? ImpactRatio, SpewTime;
		public float? TraceAccuracy, TraceDistance, ProjectileSpeed, LifeSpan, ProjectileDamage, MultiplayerDamage, ProjectileRadius, MomentumTransfer, TossZ;
		public Vector3? Acceleration, Velocity, FireOffset;
		public string WallHit, BodyHit, HitEffect;
		public string WorldFlash;
		public float? AttachmentDelay, AttachmentSpeed;
		public Vector3? WorldMuzzleOffset, WorldCatOffset;
		public Vector3? CatOffset;
		public Rotation? CatRotation;
		public float? CatScale;
		public bool? AttachCat, CanDrop, CanDropMultiplayer;
		public int? CatShots;
		public string CatBone, CatFireSound;
		public string CatIdle, CatFire, CatSkin, CatAttachSound;
		public Rotation? WorldMuzzleRotation, ViewMuzzleRotation;
		public Vector2? FlashSize, FlashScale, FlashLife;
		public Vector3? MuzzleOffset;
		public byte? ReloadCount;
		public Vector3? ViewOffset, WorldOffset, Scale3D;
		public Rotation? WorldRotation;
		public float? Scale;
		public byte? DrawType;
		public float? IdleSpeed, DrawSpeed, AltIdleSpeed;
		public float? PrimarySpeedMP, AlternateSpeedMP;
		public float? PrimarySpeed, SpeedVariation, AlternateSpeed, PlayerReach, NpcReach, AlertRadius, AlertRadiusAlt;
		public string ImpactSound, BodySound, StabSound, BackstabSound, SignHitBody;
		public Dictionary<string, Base.WeaponViewPrefab.NotifyCue> NotifySounds;
		public float? FirePitchStart, FirePitchRand;
		public int? MaxAmmo;
		public int? MaxAmmoMP;
		public Vector2? DeadNpcAmmo;
		public int? AmmoAmount, MultiplayerAmmoAmount;
		public int? AmmoGiveCount, MultiplayerAmmoGiveCount, PickupAmmoCount;
		public bool? ReloadablePickup;
		public float? Damage, AltDamage, StabDamage, Momentum, DisplayFov;
		public float? ExecutionDamageMultiplier;
		public float? RightSpeedVariation, PlayerPunchScale;
		public float? ChargeIntroSpeed, ChargeSpeed, ReleaseFrame, ChargedDamage;
		public float? ChargeModifier, ChargeDistanceRatio, MinAimCharge, MaxAimCharge, AimError;
		public Vector3? AltFireOffset;
		public int? Jab, Uppercut, Downward;
		public string[] PunchSounds;
		public string Title, Inventory, Model, Attachment, Pickup, FiringMode;
		public string DrinkSound;
		public bool? DisableDualWielding, ThreeStageFire;
		public string LeftWeaponClass;
		public string ViewAttachment, ViewAttachmentBone;
	}

	readonly Dictionary<string, Entry> classes = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<string, UnrealParticleEmitter> emitterDefaults = new( StringComparer.OrdinalIgnoreCase );
	static readonly HashSet<string> DefaultsRoots = new( StringComparer.OrdinalIgnoreCase )
		{ "Engine/KActor", "Postal2Game/TimedMarker", "Postal2Game/P2Weapon", "Engine/WeaponPickup", "Postal2Game/P2AmmoPickup", "Postal2Game/OwnedPickup", "Postal2Game/OwnedInv", "Engine/WeaponAttachment", "Engine/Ammunition", "Postal2Game/MuzzleFlashAttachment", "FX/SparkHit", "FX/SmokeHitPuff" };
	readonly Dictionary<string, (string Id, FirearmData Data)> firearms = new( StringComparer.OrdinalIgnoreCase );

	readonly Dictionary<string, string> npcWeapons = new( StringComparer.OrdinalIgnoreCase );

	internal string FirearmFromPickup( string pickup ) => pickup is not null && Inherited( pickup, e => e.Inventory ) is { } weapon
		&& npcWeapons.TryGetValue( weapon, out var path ) ? path : null;

	internal IEnumerable<string> StartingWeapons( string[] equipment ) =>
		(equipment ?? []).Where( w => w is not null && npcWeapons.ContainsKey( w ) ).Select( w => npcWeapons[w] ).Distinct();

	internal string PreferredWeapon( string[] equipment, int preferred )
	{
		if ( equipment is null ) return null;
		if ( preferred >= 0 && preferred < equipment.Length && equipment[preferred] is { } choice && npcWeapons.TryGetValue( choice, out var path ) )
			return path;
		var best = equipment.Where( w => w is not null && npcWeapons.ContainsKey( w ) ).MaxBy( w => Inherited( w, e => e.AiRating ) ?? 0 );
		return best is null ? null : npcWeapons[best];
	}

	public void AddFirearm( string weapon, string id, FirearmData data ) => firearms.Add( weapon, (id, data) );

	public void Index( string name, string path, UnrealPackage package, System.IO.Stream stream )
	{
		var source = new Source( name, path, package );
		for ( int i = 0; i < package.Exports.Length; i++ )
		{
			var export = package.Exports[i];
			if ( export.Class == 0 && export.Super != 0 )
				classes.Add( $"{name}/{package.ObjectPath( export.Object )}", new( package.ObjectPath( export.Super, name ), source, i ) );
		}
		if ( !name.Equals( "Engine", StringComparison.OrdinalIgnoreCase ) ) return;
		foreach ( string key in new[] { "Engine/ParticleEmitter", "Engine/SpriteEmitter", "Engine/BeamEmitter", "Engine/MeshEmitter" } )
		{
			var entry = classes[key];
			emitterDefaults.TryGetValue( entry.Parent, out var parent );
			using var reader = new ExportReader( stream, package, entry.Export );
			reader.SeekClassDefaults();
			emitterDefaults.Add( key, UnrealParticleEmitter.Read( reader, package, name, parent ) );
		}
	}

	internal Npcs.CatchableCat.SeverHit DervishSeverHit( string pawn, string controller ) => new(
		Inherited( pawn, e => e.HackLegChance ) ?? 0, Inherited( controller, e => e.SeverDamage ) ?? 0, MeleeDamageTag( Inherited( controller, e => e.DervishSeverClass ) ) );

	string MeleeDamageTag( string type )
	{
		if ( type is null ) return null;
		if ( type == "BaseFX/BaliDamage" || DerivesFrom( type, "BaseFX/BaliDamage" ) ) return "bali";
		if ( type == "BaseFX/SledgeDamage" || DerivesFrom( type, "BaseFX/SledgeDamage" ) ) return "sledge";
		if ( type == "BaseFX/MacheteDamage" || DerivesFrom( type, "BaseFX/MacheteDamage" ) ) return "machete";
		if ( type == "BaseFX/ScytheDamage" || DerivesFrom( type, "BaseFX/ScytheDamage" ) ) return "scythe";
		return null;
	}

	bool DerivesFrom( string key, string ancestor )
	{
		while ( classes.TryGetValue( key, out var entry ) )
		{
			if ( entry.Parent.Equals( ancestor, StringComparison.OrdinalIgnoreCase ) ) return true;
			key = entry.Parent;
		}
		return false;
	}

	T Inherited<T>( string key, Func<Entry, T> select )
	{
		while ( key is not null && classes.TryGetValue( key, out var entry ) )
		{
			if ( select( entry ) is { } value ) return value;
			key = entry.Parent;
		}
		return default;
	}

	Vector3 ViewOffset( string key )
	{
		// Retail lowers the first-person censor bar out of view in single player.
		var offset = key == "Inventory/UrethraWeapon" ? new Vector3( -6, -4, -80 ) : Inherited( key, e => e.ViewOffset ) ?? Vector3.Zero;
		return offset.WithY( -offset.y ) * Units.InchesPerUnit;
	}

	EquipSounds EquipSounds( string key ) => new( Inherited( key, e => e.SelectSound ), Inherited( key, e => e.HolsterSound ) );

	void ApplyNotifySounds( string weapon, string key, Dictionary<string, Base.WeaponViewPrefab.NotifyCue> sounds )
	{
		if ( !classes.TryGetValue( key, out var entry ) ) return;
		ApplyNotifySounds( weapon, entry.Parent, sounds );
		if ( entry.NotifySounds is null ) return;
		foreach ( var (notify, cue) in entry.NotifySounds )
		{
			if ( cue.Sample.Length == 0 ) sounds.Remove( notify );
			else if ( notify is "Notify_HandleSound" or "Notify_CanisterSound" )
			{
				float pitch = Inherited( weapon, e => e.FirePitchStart ).Value;
				sounds[notify] = cue with { MinPitch = pitch, MaxPitch = pitch + Inherited( weapon, e => e.FirePitchRand ).Value };
			}
			else sounds[notify] = cue;
		}
	}

	string WeaponIcon( string key, string ammo )
	{
		var icon = Inherited( key, e => e.Icon );
		return string.IsNullOrEmpty( icon ) ? Inherited( ammo, e => e.Texture ) : icon;
	}

	public RangedFloat FirearmPitch
	{
		get
		{
			var weapon = classes["Postal2Game/P2Weapon"];
			float pitch = weapon.FirePitchStart ?? 1;
			return new( pitch, pitch + weapon.FirePitchRand.GetValueOrDefault() );
		}
	}

	WeaponAssets assets;

	internal void RegisterBreakEffects( MountContext context, params string[] effects )
	{
		foreach ( var effect in effects )
			if ( effect is not null && classes.ContainsKey( effect ) ) assets.RegisterParticleEffect( context, effect );
	}

	internal float StumpDuration( string effect ) => effect is null ? 0 : Inherited( effect, e => e.SpewTime ) ?? 0;

	internal string RegisterParticleEffect( MountContext context, string effect ) => effect is not null && classes.ContainsKey( effect ) ? assets.RegisterParticleEffect( context, effect ) : null;

	internal string RegisterSpriteEffect( MountContext context, string effect ) => assets.RegisterSpriteEffect( context, effect );

	void RegisterItem( MountContext context, string key, string name, ResourceLoader<GameMount> prefab )
	{
		string path = $"entities/items/{name}.prefab";
		prefab.Tags.Add( "item" );
		context.Add( ResourceType.PrefabFile, path, prefab );
		itemPaths[key] = path;
	}

	public void Register( MountContext context, BaseFileSystem files )
	{
		ReadDefaults( files );
		if ( classes.ContainsKey( "Inventory/CellPhoneWeapon" ) )
			RegisterWorldModel( context, "Inventory/CellPhoneWeapon", "Inventory/CellPhoneWeapon", false );
		if ( classes.TryGetValue( "PLInventory/DualWieldPickup", out var can ) && can.Inventory is { } inventory && classes.TryGetValue( inventory, out var drink ) )
		{
			var pickup = new CaffeinergyPrefab( drink.Title, can.Model, drink.Icon, drink.DrinkSound );
			RegisterItem( context, "PLInventory/DualWieldPickup", "caffeinergy", pickup );
		}
		if ( classes.TryGetValue( "Inventory/CatPickup", out var catPickup ) && catPickup.Inventory is not null && classes.TryGetValue( catPickup.Inventory, out var item ) )
		{
			string model = $"models/{catPickup.Mesh}.vmdl";
			const string graph = "animations/items/cat.ag";
			context.Add( ResourceType.AnimationGraph, graph, new Base.LoopingClipGraph( model, "sit_on" ) );
			var pickup = new CatPickupPrefab( item.Title, model, item.Icon, graph );
			RegisterItem( context, "Inventory/CatPickup", "cat", pickup );
		}

		assets = new( this, files );
		foreach ( var (key, entry) in classes )
		{
			if ( !entry.DefaultsLoaded || !DerivesFrom( key, "Postal2Game/P2PowerupPickup" ) ) continue;
			var marker = Inherited( key, e => e.DesireMarker );
			bool money = marker == "Postal2Game/MoneyMarker";
			if ( !money && Inherited( key, e => e.Edible ) != true ) continue;
			var itemClass = Inherited( key, e => e.Inventory );
			if ( itemClass is null || Inherited( key, e => e.Model ) is not { } mesh ) continue;
			var radius = string.IsNullOrEmpty( marker ) ? 0 : Inherited( marker, e => e.ProjectileRadius ) ?? 0;
			var interval = string.IsNullOrEmpty( marker ) ? 0 : Inherited( marker, e => e.NotifyTime ) ?? 0;
			bool donut = string.Equals( marker, "Postal2Game/DonutMarker", StringComparison.OrdinalIgnoreCase );
			var pickup = new PowerupPrefab( Inherited( itemClass, e => e.Title ) ?? key.Split( '/' )[^1], mesh, Inherited( itemClass, e => e.Icon ), radius * Units.InchesPerUnit, interval, money || donut, (money || donut) && Inherited( marker, e => e.RunToDesire ) == true, money ? Inherited( key, e => e.AmountToAdd ) : null, money ? Inherited( key, e => e.FetchAnimalClass ) : null, Inherited( key, e => e.Mass ).Value, Inherited( key, e => e.AllowMovement ) == true );
			RegisterItem( context, key, key, pickup );
		}

		// Pickups identify distinct inventory weapons, including variants that inherit their display name.
		var weapons = classes.Values.Where( e => !string.IsNullOrEmpty( e.Inventory ) ).Select( e => e.Inventory ).ToHashSet( StringComparer.OrdinalIgnoreCase );
		// These inventory actions are granted directly by the game and have no weapon pickup.
		weapons.UnionWith( ["Inventory/HandsWeapon", "Inventory/FistsWeapon", "Inventory/FootWeapon", "AWPStuff/MightyFootWeapon",
			"Inventory/MatchesWeapon", "Inventory/UrethraWeapon", "Inventory/HandCuffsWeapon", "AWInventory/GaryHeadWeapon"] );
		if ( classes.ContainsKey( "Postal2Extras/P2EHandsWeapon" ) ) weapons.Add( "Postal2Extras/P2EHandsWeapon" );
		if ( classes.ContainsKey( "AWInventory/AWGrenadeWeapon" ) ) weapons.Add( "AWInventory/AWGrenadeWeapon" );
		var registeredAmmo = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		if ( classes.ContainsKey( "PLInventory/PLHandsWeapon" ) ) weapons.Add( "PLInventory/PLHandsWeapon" );
		foreach ( var key in new[] { "BasePeople/VomitProjectile", "PLFX/PLVomitProjectile", "Postal2Holidays/SkeletonProjectileZombie" } )
		{
			if ( !classes.ContainsKey( key ) ) continue;
			var trail = assets.RegisterSpriteEffect( context, Inherited( key, e => e.FluidTrail ), true );
			var blast = assets.RegisterExplosion( context, Inherited( key, e => e.ExplosionClass ), null, 0, spit: true );
			context.Add( ResourceType.PrefabFile, $"entities/projectiles/{key}.prefab", new VomitProjectilePrefab(
				Inherited( key, e => e.Model ), Inherited( key, e => e.Scale ).Value, Inherited( key, e => e.ProjectileRadius ).Value,
				Inherited( key, e => e.ProjectileMaxSpeed ).Value, Inherited( key, e => e.Acceleration ).Value, Inherited( key, e => e.Spin ).Value, classes["Engine/Projectile"].LifeSpan.Value, trail, blast,
				assets.RegisterSplat( context, Inherited( Inherited( key, e => e.SplatMaker ), e => e.SplatClass ) ) ) );
		}
		DervishEffects SpinEffects( MountContext mountContext, string pawn ) => new(
			assets.RegisterSpriteEffect( mountContext, Inherited( pawn, e => e.DustClass ), true ), assets.RegisterSpriteEffect( mountContext, Inherited( pawn, e => e.BloodMistClass ), true ),
			assets.RegisterWeaponSound( mountContext, Inherited( pawn, e => e.DervishMoveSound ), true ), assets.RegisterWeaponSound( mountContext, Inherited( pawn, e => e.DervishAttackSound ), true ),
			Inherited( pawn, e => e.DervishSoundRadius ).Value * Units.InchesPerUnit );
		const string spinGraph = "animations/projectiles/dervish.ag";
		if ( classes.ContainsKey( "People/CatPawn" ) && Inherited( "People/CatPawn", e => e.DervishMesh ) is { } spinMesh )
		{
			context.Add( ResourceType.AnimationGraph, spinGraph, new Base.LoopingClipGraph( $"models/{spinMesh}.vmdl", "spin" ) );
			CatEffects = SpinEffects( context, "People/CatPawn" );
		}
		if ( classes.TryGetValue( "Inventory/CatnipPickup", out var tin ) && tin.NipDish is not null && tin.NipLid is not null )
		{
			const string lid = "Inventory/BouncyProjectile";
			var pickup = new CatnipPrefab( Inherited( tin.Inventory, e => e.Title ), tin.Model, tin.NipDish, tin.NipLid,
				Inherited( tin.DesireMarker, e => e.ProjectileRadius ).Value * Units.InchesPerUnit, Inherited( tin.DesireMarker, e => e.NotifyTime ).Value,
				(Inherited( lid, e => e.ProjectileSpeed ) ?? 0) * Units.InchesPerUnit, (Inherited( lid, e => e.TossZ ) ?? 0) * Units.InchesPerUnit,
				classes[lid].YawSpinRate, assets.RegisterSpriteEffect( context, "FX/CatnipPuff", true ) );
			RegisterItem( context, "Inventory/CatnipPickup", "catnip", pickup );
		}
		const string torso = "Postal2Game/FireTorsoEmitter";
		context.Add( ResourceType.PrefabFile, Npcs.BodyFirePrefab.AssetPath, new Npcs.BodyFirePrefab(
			assets.RegisterSpriteEffect( context, torso, true ), Inherited( torso, e => e.LifeSpan ).Value,
			Inherited( torso, e => e.ProjectileDamage ).Value, Inherited( torso, e => e.FireHealth ).Value ) );
		const string blood = "FX/BloodBodyFeeder";
		const string spout = "BasePeople/BloodSpoutFeeder";
		var pool = RegisterPuddle( context, assets, files, blood );
		context.Add( ResourceType.PrefabFile, Npcs.PawnBlood.AssetPath, new Npcs.PawnBloodPrefab(
			assets.RegisterParticleEffect( context, "Postal2Game/BloodImpactMachineGun" ), assets.RegisterParticleEffect( context, "Postal2Game/BloodImpactHeadShot" ),
			assets.RegisterSplat( context, "Postal2Game/BloodMachineGunSplat" ), assets.RegisterSplat( context, "Postal2Game/BloodDripSplat" ), assets.RegisterSplat( context, "Postal2Game/BloodExplosionSplat" ),
			assets.RegisterParticleEffect( context, "FX/PoppedHeadEffects" ), Inherited( "FX/PoppedHeadEffects", e => e.ImpactRatio ).Value, assets.RegisterSpriteEffect( context, "FX/BloodChunksDripping", true ),
			assets.RegisterParticleEffect( context, "AWEffects/LimbBlood" ), assets.RegisterParticleEffect( context, "BasePeople/LimbExplode" ), Stream( context, spout ), assets.RegisterWeaponSound( context, Inherited( spout, e => e.SplashingSound ), true ),
			new( pool.Path, Inherited( spout, e => e.PuddleRate ).Value, Inherited( spout, e => e.PuddleDelay ).Value, Inherited( spout, e => e.FluidRadius ).Value ), pool, Inherited( blood, e => e.FlowDelay ).Value, Inherited( blood, e => e.FluidQuantity ).Value / pool.Rate ) );
		const string mist = "FX/PuncturedHeadEffects";
		Puncture = new( assets.RegisterParticleEffect( context, mist ), assets.RegisterLineEffect( context, "BasePeople/BloodSpoutFeeder", "StripEmitter", true ),
			Inherited( mist, e => e.ImpactRatio ).Value );
		ThroatSpout = assets.RegisterLineEffect( context, "BasePeople/ThroatBloodSpoutFeeder", "StripEmitter", true );
		VomitStream = Stream( context, "FX/PukePourFeeder" );
		const string bodyFeeder = "FX/UrineBodyFeeder";
		var bodyPool = RegisterPuddle( context, assets, files, bodyFeeder );
		BodyUrine = (bodyPool, Inherited( bodyFeeder, e => e.FlowDelay ).Value, Inherited( bodyFeeder, e => e.FluidQuantity ).Value / bodyPool.Rate);
		UrineStream = Stream( context, "FX/UrinePourFeeder" ) with { Puddle = RegisterPuddle( context, assets, files, "FX/UrinePourFeeder" ) };
		Npcs.PawnFluidStream.Settings Stream( MountContext context, string feeder ) => new( assets.RegisterLineEffect( context, feeder, "StripEmitter", true ),
			assets.RegisterSpriteEffect( context, Inherited( feeder, e => e.SplashClass ), true ), Inherited( feeder, e => e.PourSpeed ).Value,
			Inherited( feeder, e => e.PourLift ) ?? 0, Inherited( feeder, e => e.PourVariance ) ?? 0,
			Inherited( feeder, e => e.ArcSamples ).Value, Inherited( feeder, e => e.DripInterval ).Value );
		if ( weapons.Contains( "Inventory/PlagueWeapon" ) ) RegisterPlagueExplosion( context, assets );
		var tracer = ReadEmitters( "Postal2Game/BulletTracer", files ).Single();
		const string tracerMaterial = "materials/particles/Postal2Game/BulletTracer.vmat";
		context.Add( ResourceType.Material, tracerMaterial, new Base.StripMaterial( tracer.Texture, tracer.DrawStyle ) );
		context.Add( ResourceType.PrefabFile, BulletTracerPrefab.AssetPath, new BulletTracerPrefab( tracer, tracerMaterial ) );
		const string cat = "Inventory/CatRocket";
		const string variant = "AWPStuff/CatRocket2";
		string catMesh = $"models/{Inherited( cat, e => e.Mesh )}.vmdl";
		const string flightGraph = "animations/projectiles/cat.ag";
		const string catPath = "entities/projectiles/AWPStuff/CatRocket2.prefab";
		context.Add( ResourceType.AnimationGraph, flightGraph, new Base.LoopingClipGraph( catMesh, "fall" ) );
		var catIntro = Inherited( cat, e => e.StartSound );
		var catStart = assets.RegisterWeaponSound( context, catIntro );
		var catFlight = assets.RegisterWeaponSound( context, Inherited( cat, e => e.FlightSound ), true );
		var catBounce = assets.RegisterWeaponSound( context, Inherited( cat, e => e.BounceSound ) );
		var catTrail = assets.RegisterSpriteEffect( context, "FX/BloodChunksDripping", true );
		assets.RegisterParticleEffect( context, "FX/FoodCrumbs" );
		const string shockSteam = "Postal2Game/ShockerSteamEmitter";
		context.Add( ResourceType.PrefabFile, SteamPrefab.ShockPath, new SteamPrefab( assets.RegisterSpriteEffect( context, shockSteam, true ),
			null, classes[shockSteam].PlayTime.Value, classes[shockSteam].FinishTime.Value ) );
		var catExplosion = assets.RegisterParticleEffect( context, "FX/CatExplosion" );
		const string splat = "Postal2Game/BloodMachineGunSplat";
		var catSplat = assets.RegisterSplat( context, splat );
		context.Add( ResourceType.PrefabFile, CatProjectilePrefab.SilencerPath, Projectile( cat ) );
		if ( classes.ContainsKey( variant ) )
			context.Add( ResourceType.PrefabFile, catPath, Projectile( variant ) );

		if ( Inherited( "EDStuff/GrenadeLauncherWeapon", e => e.CatRocketClass ) is { Length: > 0 } catGrenade )
		{
			var round = Projectile( catGrenade, [ $"materials/{Inherited( "EDStuff/GrenadeLauncherWeapon", e => e.CatSkin )}.vmat" ] );
			if ( Inherited( catGrenade, e => e.MaxBounces ) is { } maxBounces )
				round.MaxBounces = maxBounces;
			// The M79 raises MaxSpeed after launch, preserving the initial velocity.
			round.MaxSpeed = 6000;
			context.Add( ResourceType.PrefabFile, $"entities/projectiles/{catGrenade}.prefab", round );
		}

		var pawnClass = Inherited( "EDStuff/GrenadeLauncherWeapon", e => e.CatGrenadeClass ) ?? "People/CatGrenadePawn";
		bool hasGrenadeCat = classes.ContainsKey( pawnClass ) && classes.ContainsKey( "Inventory/xCatGrenadeProjectile" );
		if ( hasGrenadeCat )
		{
			const string payload = "Inventory/xCatGrenadeProjectile";
			string model = $"models/{Inherited( pawnClass, e => e.Mesh )}.vmdl";
			const string graph = "animations/projectiles/grenade_cat.ag";
			context.Add( ResourceType.AnimationGraph, graph, new GrenadeCatGraph( model ) );
			context.Add( ResourceType.PrefabFile, $"entities/projectiles/{pawnClass}.prefab", new GrenadeCatPrefab( model, graph,
				Inherited( pawnClass, e => e.ProjectileRadius ).Value, Inherited( pawnClass, e => e.ProjectileHeight ).Value,
				Inherited( pawnClass, e => e.GroundSpeed ).Value, Inherited( pawnClass, e => e.AccelRate ).Value, Inherited( pawnClass, e => e.ProjectileHealth ).Value,
				Inherited( payload, e => e.Fuse ).Value, assets.RegisterWeaponSound( context, Inherited( pawnClass, e => e.ThrownSound ) ),
				Inherited( "EDStuff/GrenadeLauncherWeapon", e => e.CatSkin ) ?? Inherited( "Inventory/GrenadeWeapon", e => e.CatSkin ), Inherited( payload, e => e.Model ) ) );
		}

		CatProjectilePrefab Projectile( string type, string[] skins = null ) => new( catMesh, flightGraph,
			skins ?? Inherited( type, e => e.CatSkins ), Inherited( cat, e => e.ProjectileRadius ).Value, Inherited( cat, e => e.ProjectileHeight ).Value,
			Inherited( cat, e => e.ProjectileSpeed ).Value, Inherited( cat, e => e.Mass ).Value, Inherited( cat, e => e.Acceleration ).Value,
			Inherited( type, e => e.LifeSpan ).Value, Inherited( type, e => e.Lifetime ).GetValueOrDefault(), catStart,
			catIntro, catFlight, catBounce, catTrail, catExplosion, catSplat );

		var reticle = ReadReticle( files );
		float bob = (Inherited( "Postal2Game/P2Pawn", e => e.Bob ) ?? 0).Clamp( -0.01f, 0.01f );
		float groundSpeed = (Inherited( "Postal2Game/P2Pawn", e => e.GroundSpeed ) ?? 0) * Units.InchesPerUnit;
		foreach ( string key in weapons )
		{
			var motion = new Weapon.ViewMotion( bob, groundSpeed, Inherited( key, e => e.BobDamping ) ?? 0,
				new( Inherited( key, e => e.ShakeRotMag ) ?? default, Inherited( key, e => e.ShakeRotRate ) ?? default, Inherited( key, e => e.ShakeRotTime ) ?? 0 ),
				new( Inherited( key, e => e.ShakeOffsetMag ) ?? default, Inherited( key, e => e.ShakeOffsetRate ) ?? default, Inherited( key, e => e.ShakeOffsetTime ) ?? 0 ) );
			var crosshair = Inherited( key, e => e.NoHudReticle ) == true ? default : reticle with { HideOnReload = Inherited( key, e => e.NoHudReticleReload ) == true };
			if ( firearms.TryGetValue( key, out var firearm ) )
			{
				npcWeapons[key] = firearm.Id;
				var data = firearm.Data;
				data.CanBlockMelee = CanBlockMelee( key );
				data.Threat = WeaponThreat( key );
				data.Motion = motion;
				data.Crosshair = crosshair;
				data.BumpStartsFight = Inherited( key, e => e.BumpStartsFight ) ?? false;
				data.UsesDualFireClip = key == "Inventory/ShotGunWeapon";
				data.DualWield = DerivesFrom( key, "Postal2Game/P2DualWieldWeapon" )
					&& Inherited( key, e => e.DisableDualWielding ) != true
					&& string.IsNullOrEmpty( Inherited( key, e => e.LeftWeaponClass ) );
				data.CanDrop = Inherited( key, e => e.CanDrop ) ?? true;
				data.CanDropMultiplayer = Inherited( key, e => e.CanDropMultiplayer ) ?? true;
				data.ViewOffset = ViewOffset( key );
				data.FireOffset = Inherited( key, e => e.FireOffset ) ?? Vector3.Zero;
				data.TraceDistance = Inherited( key, e => e.TraceDistance ).Value;
				data.DrawSpeed = Inherited( key, e => e.DrawSpeed ).Value;
				data.IdleSpeed = Inherited( key, e => e.IdleSpeed ).Value;
				data.ShootSpeed = Inherited( key, e => e.PrimarySpeed ).Value;
				data.ShootSpeedVariation = Inherited( key, e => e.SpeedVariation ) ?? 0;
				data.ReloadSpeed = Inherited( key, e => e.ReloadSpeed ) ?? data.ReloadSpeed;
				if ( key == "EDStuff/BetaShotgunWeapon" ) data.ReloadTween = Weapon.FireTweenDuration;
				var actions = new AttackAnimations( data.ShootSpeed, data.ShootSpeedVariation, data.HasAlternateShot ? data.AlternateSpeed : 0, data.ReloadSpeed );
				bool usesFireTween = key is "Inventory/PistolWeapon" or "Inventory/ShotGunWeapon" or "Inventory/MachineGunWeapon";
				context.Add( ResourceType.AnimationGraph, $"animations/weapons/{firearm.Id}.ag", ViewGraph( data.ViewModel ) );
				if ( data.CatModel is not null )
					context.Add( ResourceType.AnimationGraph, $"animations/weapons/{firearm.Id}_cat.ag", ViewGraph( data.CatModel ) );
				WeaponViewGraph ViewGraph( string modelPath ) => new( modelPath, data.IdleSpeed, data.DrawSpeed, actions )
				{
					DualFire = data.UsesDualFireClip,
					DualReload = data.DualWield && data.ShotAmmoUse > 1,
					ZoomSpeed = data.ZoomSpeed, FireTween = usesFireTween ? Firearm.FireTweenDuration : 0, DeployBlend = usesFireTween ? 0 : 0.05f,
					AlternateTween = data.AlternatePellets > 0 ? Firearm.FireTweenDuration : 0, ReloadTween = data.ReloadTween
				};
				data.EquipSounds = EquipSounds( key );
				data.MuzzleRotation = Inherited( key, e => e.ViewMuzzleRotation ) ?? Rotation.Identity;
				if ( (data.Flashes[0].Texture is null || data.Flashes[0].Size == Vector2.Zero) && Inherited( key, e => e.FlashClass ) is { Length: > 0 } emitter )
					assets.RegisterFlash( context, data, key, emitter );
				if ( data.SupportsCat ) RegisterSilencer( context, data, key, firearm.Id );
				foreach ( var flash in data.Flashes )
					assets.RegisterSprite( context, flash.Texture, flash.SpritePath );
				string pickup = Inherited( key, e => e.Pickup );
				data.PickupModel = $"models/{Inherited( pickup, e => e.Model )}.vmdl";
				data.FetchAnimalClass = Inherited( pickup, e => e.FetchAnimalClass );
				data.PickupSkins = Inherited( pickup, e => e.Skins );
				// A fresh reloadable pickup supplies its shells in the magazine.
				data.MagazineOnlyPickup = Inherited( pickup, e => e.ReloadablePickup ) == true;
				data.DeadNpcAmmo = Inherited( pickup, e => e.DeadNpcAmmo ) ?? default;
				data.PickupAmmo = Inherited( pickup, e => e.AmmoGiveCount ) ?? 0;
				data.MultiplayerPickupAmmo = Inherited( pickup, e => e.MultiplayerAmmoGiveCount );
				string ammo = Inherited( key, e => e.Ammo );
				var damageType = Inherited( ammo, e => e.PrimaryDamageType );
				data.ShotgunDamage = string.Equals( damageType, "BaseFX/ShotGunDamage", StringComparison.OrdinalIgnoreCase );
				data.PistolHeadMultiplier = damageType switch { "BaseFX/BulletDamage" => 1, "BaseFX/SuperBulletDamage" => 2, _ => 0 };
				if ( data.ScopeCorner is not null )
				{
					string projectile = Inherited( ammo, e => e.Projectile );
					data.ProjectileSpeed = Inherited( projectile, e => e.ProjectileSpeed ).Value;
					data.ProjectileLife = Inherited( projectile, e => e.LifeSpan ).Value;
				}
				if ( key == "PLInventory/BeanBagWeapon" )
				{
					string bag = Inherited( ammo, e => e.Projectile );
					string impact = Inherited( bag, e => e.HitEffect );
					string impactPath = assets.RegisterSpriteEffect( context, impact );
					data.BeanBag = new( Inherited( bag, e => e.Model ), Inherited( bag, e => e.Scale ).Value, Inherited( bag, e => e.ProjectileSpeed ).Value,
						Inherited( bag, e => e.TossZ ) ?? 0, Inherited( bag, e => e.Acceleration ).Value, Inherited( bag, e => e.ProjectileRadius ).Value,
						Inherited( bag, e => e.LifeSpan ).Value, Inherited( bag, e => e.ProjectileDamage ).Value, Inherited( bag, e => e.MultiplayerDamage ) ?? 0, Inherited( bag, e => e.MomentumTransfer ).Value,
						Inherited( bag, e => e.BodyHit ), Inherited( bag, e => e.WallHit ), impactPath );
				}
				data.Ammo = RegisterAmmo( context, ammo, $"{data.Title} rounds" );
				data.StandardPelletDamage = Inherited( ammo, e => e.Damage ).Value;
				data.Damage = key == "AWPStuff/SawnOffWeapon" ? Inherited( ammo, e => e.AltDamage ).Value : data.StandardPelletDamage;
				if ( data.MaximumExecutionLevel > 0 ) data.ExecutionDamageMultiplier = Inherited( ammo, e => e.ExecutionDamageMultiplier ).Value;
				data.Momentum = Inherited( ammo, e => e.Momentum ).Value;
				data.Icon = WeaponIcon( key, ammo );
				data.UseBulletTracer = data.ScopeCorner is null && data.BeanBag is null;
				RegisterWorldModel( context, key, firearm.Id, data.UseBulletTracer, data.Silencer );
				continue;
			}
			if ( !DerivesFrom( key, "Postal2Game/P2Weapon" ) ) continue;
			string title = Inherited( key, e => e.Title );
			if ( key == "Postal2Extras/P2EHandsWeapon" ) title = "Enhanced Hands";
			if ( title is null ) continue;
			if ( key == "AWInventory/AWGrenadeWeapon" ) title += " (Apocalypse Weekend)";
			if ( key == "AWPStuff/MightyFootWeapon" ) title = "Mighty Foot";
			if ( key.EndsWith( "Reloadable", StringComparison.OrdinalIgnoreCase ) ) title += " (Reloadable)";
			string visuals = Inherited( key, e => e.Pickup );
			string model = Inherited( visuals, e => e.Model );
			if ( string.IsNullOrEmpty( model ) )
			{
				visuals = classes[key].Attachment;
				model = Inherited( visuals, e => e.Model );
			}
			string view = null;
			string viewMesh = Inherited( key, e => e.Mesh );
			MeleeSetup melee = null;
			WeaponSetup setup = null;
			GrenadeSetup grenade = null;
			ThrowableSetup throwable = null;
			if ( key is "Inventory/CowHeadWeapon" or "Inventory/ScissorsWeapon" )
				setup = throwable = RegisterThrowable( context, key, viewMesh, visuals, title );
			CatSilencer silencer = null;
			bool kick = key == "Inventory/FootWeapon" || DerivesFrom( key, "Inventory/FootWeapon" );
			bool shovel = key is "Inventory/ShovelWeapon" or "AWPStuff/PitchforkWeapon";
			bool fists = key is "Inventory/FistsWeapon" or "AWPStuff/DustersWeapon";
			bool sign = key == "P2R/ProtestSignWeapon";
			bool bali = key == "EDStuff/BaliWeapon";
			bool scythe = key == "AWInventory/ScytheWeapon";
			bool sledge = key == "AWInventory/SledgeWeapon";
			bool baseballBat = key == "AWPStuff/BaseballBatWeapon";
			bool shears = key == "EDStuff/ShearsWeapon";
			bool hammer = key == "PLInventory/HammerWeapon";
			bool axe = key == "EDStuff/AxeWeapon";
			bool katana = key == "PLInventory/PLSwordWeapon";
			bool machete = katana || key == "AWInventory/MacheteWeapon";
			if ( machete && !katana )
			{
				var projectile = classes["AWInventory/MacheteProjectile"];
				context.Add( ResourceType.PrefabFile, "entities/projectiles/machete.prefab", new MacheteProjectilePrefab(
					projectile.Model, assets.RegisterSpriteEffect( context, projectile.WakeClass, true ), projectile.FlightSound, projectile.FlightSoundInterval.Value,
					assets.RegisterSpriteEffect( context, "FX/SparkHitScissors" ), assets.RegisterSpriteEffect( context, "FX/SparkHitProjectile" ),
					assets.RegisterSpriteEffect( context, "FX/SmokeHitPuffGeneric" ), Inherited( "AWInventory/MacheteProjectile", e => e.ImpactSound ),
					new( projectile.ProjectileSpeed.Value * Units.InchesPerUnit, projectile.ProjectileMaxSpeed.Value * Units.InchesPerUnit,
						projectile.Spin.Value * (360f / 65536), projectile.ProjectileRadius.Value * Units.InchesPerUnit,
						projectile.FlightInterval.Value, projectile.FlightIntervals.Value, projectile.SeekInterval.Value, projectile.ReturnAcceleration.Value * Units.InchesPerUnit,
						projectile.ReturnRatio.Value, projectile.MaxReturnRatio.Value, projectile.ProjectileHeight.Value * Units.InchesPerUnit, projectile.BounceLimit.Value ),
					ProjectileAlertSize( projectile ),
					new( projectile.ProjectileDamage.Value, projectile.MultiplayerDamage.Value, projectile.MomentumTransfer.Value * Units.InchesPerUnit ) ) );
			}
			bool baton = hammer || key is "Inventory/BatonWeapon" or "PLInventory/PL_DildoWeapon";
			if ( scythe || machete || shears || sledge || axe || bali || kick || fists || shovel || sign || baton || baseballBat )
			{
				var attacks = new AttackAnimations( Inherited( key, e => e.PrimarySpeed ).Value, Inherited( key, e => e.SpeedVariation ) ?? 0, Inherited( key, e => e.AlternateSpeed ).Value );
				var ammo = Inherited( key, e => e.Ammo );
				FistSetup punches = null;
				if ( fists )
				{
					attacks = attacks with { Swings = FistSetup.Swings, RightPunchVariation = (Inherited( key, e => e.RightSpeedVariation ) ?? 0) / attacks.AlternateSpeed };
					int handSlot = Inherited( key, e => e.HandBloodSlot ).Value;
					var hand = Inherited( key, e => e.Skins )[handSlot];
					var overlays = Inherited( key, e => e.HandBloodSkins );
					var stages = new string[overlays.Length];
					for ( int i = 0; i < stages.Length; i++ )
					{
						string path = $"materials/weapons/{key}/hands_{i + 1}";
						context.Add( ResourceType.Material, path, new Base.MultipliedBitmap( hand, overlays[i] ) );
						stages[i] = path + ".vmat";
					}
					punches = new( new( Inherited( key, e => e.BloodSkins ), Inherited( key, e => e.BloodSlot ).Value, Inherited( key, e => e.WorldBloodSlot ).Value ),
						handSlot, stages, Inherited( ammo, e => e.Jab ).Value, Inherited( ammo, e => e.Uppercut ).Value,
						Inherited( ammo, e => e.Downward ).Value, Inherited( ammo, e => e.PlayerPunchScale ).Value, Inherited( ammo, e => e.PunchSounds ) );
					if ( key == "AWPStuff/DustersWeapon" )
						punches.LeftWorld = RegisterWorldModel( context, null, $"{key}_left", false, attachment: "AWPStuff/DustersSecondAttachment" );
				}
				float alert = (Inherited( key, e => e.AlertRadius ) ?? 0) * Units.InchesPerUnit;
				float throwAlert = (Inherited( key, e => e.AlertRadiusAlt ) ?? 0) * Units.InchesPerUnit;
				bool alertsOnSwing = scythe || machete || axe || shears || baseballBat;
				melee = new( viewMesh, attacks, Inherited( key, e => e.DrawSpeed ).Value, Inherited( key, e => e.PlayerReach ).Value, Inherited( key, e => e.NpcReach ).Value,
					fists ? 0 : Inherited( ammo, e => e.Damage ).Value, shovel, !bali && !baton,
					Inherited( ammo, e => e.ImpactSound ), sign ? Inherited( ammo, e => e.SignHitBody ) : Inherited( ammo, e => e.BodySound ),
					baseballBat ? Inherited( ammo, e => e.ImpactSound ) : Inherited( ammo, e => e.StabSound ) )
					{
						Fists = punches,
						PrimaryDamageTag = MeleeDamageTag( Inherited( ammo, e => e.PrimaryDamageType ) ),
						AlternateDamageTag = MeleeDamageTag( Inherited( ammo, e => e.AlternateDamageType ) ),
						PrimaryAlert = new( sledge || scythe ? alert : 0, alertsOnSwing ? alert : 0 ),
						SecondaryAlert = new( sledge || scythe ? throwAlert : axe ? alert : 0, shears || baseballBat ? alert : 0 ),
						IsBaton = baton, PawnFiringMode = Inherited( Inherited( key, e => e.Attachment ), e => e.FiringMode ),
						ThrowOffset = Inherited( key, e => e.FireOffset ) ?? Vector3.Zero,
						TraceAccuracy = sledge ? 0 : Inherited( key, e => e.TraceAccuracy ) ?? 0,
						MultiplayerDamage = scythe || machete || shears || baton || sledge ? Inherited( ammo, e => e.MultiplayerDamage ) : null
					};
				melee = melee with { WallImpact = (
					assets.RegisterSpriteEffect( context, sledge ? "AWEffects/SmokeHitPuffSledge" : "FX/SmokeHitPuffMelee" ),
					bali ? null : assets.RegisterSpriteEffect( context, "FX/DirtClodsMachineGun" ),
					bali || kick ? null : assets.RegisterSpriteEffect( context, "FX/SparkHitMachineGun" ),
					!fists && !baton && !bali, axe || shears, kick ) };
				if ( sledge || scythe )
				{
					var projectile = classes[scythe ? "AWInventory/ScytheProjectile" : "AWInventory/SledgeProjectile"];
					melee = melee with
					{
						SwingPrepSpeed = Inherited( key, e => e.SwingPrepSpeed ).Value,
						PrepVariation = Inherited( key, e => e.PrepVariation ).Value,
						Attacks = attacks with { AlternateSpeed = 0 },
						Throw = new( scythe, Inherited( key, e => e.ThrowPrepSpeed ).Value, attacks.AlternateSpeed, projectile.Model, projectile.ProjectileSpeed.Value,
							projectile.ProjectileRadius.Value, ProjectileAlertSize( projectile ), projectile.Spin.Value, projectile.FlightInterval.Value, projectile.FlightIntervals.Value,
							projectile.FallAcceleration.Value, projectile.ProjectileDamage.Value, projectile.MultiplayerDamage.Value, projectile.MomentumTransfer.Value, projectile.FlightSound, projectile.FlightSoundInterval.Value,
							projectile.ImpactSound, projectile.BodySound, classes["FX/SparkHitScissors"].ImpactSound, assets.RegisterSpriteEffect( context, projectile.WakeClass, true ),
							assets.RegisterSpriteEffect( context, "FX/SparkHitProjectile" ), assets.RegisterSpriteEffect( context, "FX/SmokeHitPuffMelee" ) ),
						AlternateSwingSound = assets.RegisterWeaponSound( context, Inherited( key, e => e.AltFireSound ) )
					};
				}
				if ( scythe || machete || shears || sledge || axe || hammer || bali || baseballBat || key is "Inventory/ShovelWeapon" or "Inventory/BatonWeapon" )
					melee = melee with { Blood = new( Inherited( key, e => e.BloodSkins ), Inherited( key, e => e.BloodSlot ).Value, Inherited( key, e => e.WorldBloodSlot ).Value ) };
				if ( machete ) melee = melee with
				{
					Machete = true,
					BladeProjectile = katana ? null : "entities/projectiles/machete.prefab",
					CatchSound = katana ? null : Inherited( key, e => e.CatchSound ),
					AimDirectedSwings = !katana,
					StabSound = Inherited( ammo, e => e.BodySound ),
					AlternateSwingSound = katana ? assets.RegisterWeaponSound( context, Inherited( key, e => e.AltFireSound ) ) : null,
					Attacks = attacks with { Swings = katana ? [new( "Shoot1a" ), new( "Shoot1b" ), new( "Shoot2", true )]
						: [new( "Shoot1Down1" ), new( "Shoot1Down2" ), new( "Shoot1Left" ), new( "Shoot1Right" )] }
				};
				if ( hammer ) melee = melee with
				{
					Attacks = attacks with { ShootSpeedVariation = 0, Swings = [new( "Shoot1Down1" ), new( "Shoot1Down2" ), new( "Shoot1Left", true ), new( "Shoot1Right", true )] }
				};
				if ( axe ) melee = melee with
				{
					ChargedDamage = Inherited( ammo, e => e.ChargedDamage ).Value,
					Attacks = attacks with { ChargeSpeed = Inherited( key, e => e.ChargeSpeed ).Value, ReleaseFrame = Inherited( key, e => e.ReleaseFrame ).Value,
						RightPunchVariation = (Inherited( key, e => e.RightSpeedVariation ) ?? 0) / attacks.AlternateSpeed,
						Swings = [new( "Shoot1Down1" ), new( "Shoot1Down2" ), new( "Shoot1Left" ), new( "Shoot1Right" )] }
				};
				if ( bali ) melee = melee with
				{
					Knife = (Inherited( ammo, e => e.AltDamage ).Value, Inherited( ammo, e => e.StabDamage ).Value, Inherited( ammo, e => e.BackstabSound )),
					Attacks = attacks with { Swings = [new( "Shoot1Down1" ), new( "Shoot1Down2" ), new( "Shoot1Right" ), new( "Shoot1Left" ), new( "Shoot1", true ), new( "Shoot1Left", true )] }
				};
				if ( kick ) melee = melee with
				{
					KickMomentum = Inherited( ammo, e => e.Momentum ).Value * (key == "AWPStuff/MightyFootWeapon" ? 4 : 1),
					KickFov = Inherited( key, e => e.DisplayFov ).Value,
					MissedKickRange = (Inherited( Inherited( key, e => e.NoHitMarker ), e => e.ProjectileRadius ) ?? 0) * Units.InchesPerUnit,
					Attacks = attacks with { AlternateSpeed = 0 }
				};
				if ( !fists ) melee = melee with { SwingSound = assets.RegisterWeaponSound( context, Inherited( key, e => e.FireSound ) ) };
				if ( hammer ) melee = melee with { AlternateSwingSound = assets.RegisterWeaponSound( context, Inherited( key, e => e.AltFireSound ) ) };
				setup = melee;
			}
			if ( !string.IsNullOrEmpty( viewMesh ) )
			{
				string mesh = $"models/{viewMesh}.vmdl";
				int mode = Inherited( key, e => e.FireMode ) ?? 0;
				string idle = Inherited( key, e => e.IdleAnims )?.ElementAtOrDefault( mode ) ?? "Idle";
				string draw = Inherited( key, e => e.SelectAnims )?.ElementAtOrDefault( mode ) ?? "Load";
				string graph = $"animations/weapons/{key}.ag";
				view = $"entities/parts/{key}_view.prefab";
				float drawSpeed = Inherited( key, e => e.DrawSpeed ).Value, idleSpeed = Inherited( key, e => e.IdleSpeed ).Value;
				bool smg = key == "EDStuff/MP5Weapon" || DerivesFrom( key, "EDStuff/MP5Weapon" );
				if ( key is "Inventory/MolotovWeapon" or "Inventory/GrenadeWeapon" or "AWInventory/AWGrenadeWeapon" or "Inventory/MrDKNadeWeapon" or "PLInventory/FGrenadeWeapon" or "EDStuff/DynamiteWeapon" )
				{
					bool molotov = key == "Inventory/MolotovWeapon";
					bool dynamite = key == "EDStuff/DynamiteWeapon";
					bool flashbang = key == "PLInventory/FGrenadeWeapon";
					string projectile = key[..^"Weapon".Length];
					string thrown = Inherited( key, e => e.Projectile ) ?? projectile + "Projectile";
					string dropped = Inherited( key, e => e.AlternateProjectile ) ?? projectile + "AltProjectile";
					string effect = molotov ? "FX/MolotovExplosion" : key is "Inventory/GrenadeWeapon" or "AWInventory/AWGrenadeWeapon" ? "FX/GrenadeExplosion" : projectile + "Explosion";
					if ( molotov )
					{
						RegisterFireExplosions( context, assets, files );
					}
					else assets.RegisterExplosion( context, effect, flashbang ? null : 1, flashbang ? 0 : 2, flashbang ? classes["PLGame/PLHud"] : null );
					var ammo = Inherited( key, e => e.Ammo );
					var ammoPath = RegisterAmmo( context, ammo, title );
					string puff = assets.RegisterSpriteEffect( context, "FX/SmokeHitPuffMelee" );
					var wick = molotov ? assets.RegisterSpriteEffect( context, "FX/MolotovWickFire", true ) : dynamite ? assets.RegisterSpriteEffect( context, "EDStuff/DynamiteSparkler", true ) : null;
					RegisterGrenade( context, thrown, effect, puff, null, flightEffect: wick );
					RegisterGrenade( context, dropped, effect, puff, flashbang || molotov || key == "AWInventory/AWGrenadeWeapon" ? null : ammoPath, explodeOnTouch: !dynamite && !molotov, flightEffect: wick,
						matchFuse: dynamite ? Inherited( projectile + "Projectile", e => e.Fuse ).Value : 0 );
					setup = grenade = new( mesh, thrown, dropped, ammoPath, Inherited( visuals, e => e.AmmoGiveCount ) ?? 0, drawSpeed,
						Inherited( key, e => e.ChargeIntroSpeed ).Value, Inherited( key, e => e.ChargeSpeed ).Value, Inherited( key, e => e.ChargeModifier ).Value,
						Inherited( key, e => e.PrimarySpeed ).Value, Inherited( key, e => e.AlternateSpeed ).Value, Inherited( key, e => e.ReloadSpeed ).Value,
						Inherited( key, e => e.FireOffset ).Value, Inherited( key, e => e.AltFireOffset ).Value, assets.RegisterWeaponSound( context, Inherited( key, e => e.FireSound ) ),
						molotov ? "Notify_ThrowMolotov" : dynamite ? "Notify_ThrowDynamite" : "Notify_ThrowGrenade", dynamite, key is "Inventory/GrenadeWeapon" or "AWInventory/AWGrenadeWeapon" || flashbang, assets.RegisterWeaponSound( context, Inherited( key, e => e.FuseSound ) ) )
					{
						CatRound = key == "Inventory/GrenadeWeapon" && hasGrenadeCat ? pawnClass : null,
						NpcCharge = key is "Inventory/GrenadeWeapon" or "AWInventory/AWGrenadeWeapon"
							? new( Inherited( key, e => e.ChargeDistanceRatio ).Value * Units.InchesPerUnit, (Inherited( key, e => e.AimError ) ?? 0) * Units.InchesPerUnit,
								new( Inherited( key, e => e.MinAimCharge ) ?? 0, Inherited( key, e => e.MaxAimCharge ).Value ) ) : null,
						PinSound = key == "Inventory/GrenadeWeapon" && hasGrenadeCat ? assets.RegisterWeaponSound( context, "WeaponSounds/grenade_pullpin" ) : null
					};
				}
				if ( smg || key == "EDStuff/GSelectWeapon" || DerivesFrom( key, "EDStuff/GSelectWeapon" ) )
				{
					ModeClips Mode( int i, float speed, float accuracy ) => new( Inherited( key, e => e.IdleAnims )[i], Inherited( key, e => e.SelectAnims )[i],
						Inherited( key, e => e.FireAnims )[i], Inherited( key, e => e.ReloadAnims )[i], Inherited( key, e => e.SwitchAnims )[i], speed, accuracy );
					var semi = Mode( 0, Inherited( key, e => e.PrimarySpeed ).Value, Inherited( key, e => e.SemiAccuracy ).Value );
					var burst = smg ? null : Mode( 1, Inherited( key, e => e.BurstSpeed ).Value, Inherited( key, e => e.BurstAccuracy ).Value );
					var auto = Mode( 2, Inherited( key, e => e.AlternateSpeed ).Value, Inherited( key, e => e.AutoAccuracy ).Value );
					float switchSpeed = Inherited( key, e => e.SwitchSpeed ).Value, reloadSpeed = Inherited( key, e => e.ReloadSpeed ) ?? 1;
					bool staged = key == "EDStuff/MP5Weapon" || Inherited( key, e => e.ThreeStageFire ) == true;
					var cycle = staged ? new AutoFireCycle( Inherited( key, e => e.FirePrep ), Inherited( key, e => e.PrepSpeed ).Value, Inherited( key, e => e.FireLoop ),
						Inherited( key, e => e.LoopSpeed ).Value, Inherited( key, e => e.FireEnd ), Inherited( key, e => e.EndSpeed ).Value ) : null;
					context.Add( ResourceType.AnimationGraph, graph, new SelectFireGraph( viewMesh, semi, burst, auto, idleSpeed, drawSpeed, switchSpeed, reloadSpeed, cycle ) );
					string ammo = Inherited( key, e => e.Ammo ), ammoPath = RegisterAmmo( context, ammo, null );
					string shot = Inherited( key, e => e.FireSound ), sound = $"sounds/weapons/{key}_fire.sound";
					context.Add( ResourceType.GameResource, sound, new WeaponSound( $"sounds/{shot}.vsnd", smg ? 0.5f : 1 ) );
					setup = new SelectFireSetup( viewMesh, semi, burst, auto, mode == 2, switchSpeed, reloadSpeed, drawSpeed, ammoPath, Inherited( key, e => e.ReloadCount ) ?? 0,
						Inherited( visuals, e => e.AmmoGiveCount ) ?? 0,
						Inherited( ammo, e => smg ? e.AltDamage : e.Damage ).Value, Inherited( ammo, e => e.Momentum ).Value,
						Inherited( key, e => e.TraceDistance ).Value, Inherited( key, e => e.FireOffset ) ?? Vector3.Zero, smg ? WeaponHolds.Rifle : WeaponHolds.Pistol, sound, cycle, Inherited( key, e => e.RefireWait ) ?? 0,
						Inherited( key, e => e.DisableDualWielding ) != true );
				}
				else if ( key is "Inventory/ClipboardWeapon" or "PLInventory/CanWeapon" or "PLInventory/PhotoWeapon" )
				{
					bool clipboard = key == "Inventory/ClipboardWeapon", photo = key == "PLInventory/PhotoWeapon";
					var speed = Inherited( key, e => e.PrimarySpeed ).Value;
					var gesture = new RequestGestureSetup( mesh, draw, clipboard ? "Gesture" : "Gesture_Begin", clipboard ? null : "Gesture_End",
						drawSpeed, speed, photo ? 0 : Inherited( key, e => e.SpeedVariation ) ?? 0, key switch
						{
							"Inventory/ClipboardWeapon" => ["DudeDialog/dude_petition1a", "DudeDialog/dude_petition1b", "DudeDialog/dude_petition2a", "DudeDialog/dude_petition2b", "DudeDialog/dude_petition3a", "DudeDialog/dude_petition3b"],
							"PLInventory/CanWeapon" => ["PL-Dialog/WednesdayA/Dude-2GenerousDonation", "PL-Dialog/WednesdayA/Dude-2HowAboutAnOffering",
								"PL-Dialog/WednesdayA/Dude-2SpareSomeCash", "PL-Dialog/WednesdayA/Dude-2WantToChipIn",
								"PL-Dialog/WednesdayA/Dude-3DonateToMyCharity", "PL-Dialog/WednesdayA/Dude-3LookIntoYourHeart",
								"PL-Dialog/WednesdayA/Dude-3MaybeIllStopBothering", "PL-Dialog/WednesdayA/Dude-3UnwantedCash",
								"PL-Dialog/WednesdayA/Dude-4DonateSomeMoney", "PL-Dialog/WednesdayA/Dude-4HandOverSomeCash",
								"PL-Dialog/WednesdayA/Dude-4HeresTheDeal", "PL-Dialog/WednesdayA/Dude-4ShowSomeGenerosity"],
							_ => Enumerable.Range( 1, 8 ).SelectMany( i => new[] { $"PL-Dialog/MondayA/Dude-LostDog{i}b", $"PL-Dialog/MondayA/Dude-LostDog{i}" } ).ToArray()
						} ) { AskTime = photo ? 98f / (30 * speed) : null };
					if ( clipboard )
					{
						var source = classes[key];
						gesture = gesture with { Petition = new( assets.RegisterWeaponSound( context, source.WritingSound ), Inherited( source.Ammo, e => e.MaxAmmo ).Value ) };
					}
					if ( !clipboard && !photo ) gesture = gesture with { Can = new( classes[key].Donation, assets.RegisterWeaponSound( context, classes[key].SingleCoin ), assets.RegisterWeaponSound( context, classes[key].MultipleCoins ) ) };
					gesture = gesture with { Offset = Inherited( key, e => e.FireOffset ) ?? Vector3.Zero,
						Reach = Inherited( key, e => e.TraceDistance ).Value, Radius = Inherited( key, e => e.AskRadius ).Value, PhotoEndDelay = classes[key].PhotoEndDelay };
					context.Add( ResourceType.AnimationGraph, graph, new RequestGestureGraph( gesture, idle, idleSpeed ) );
					setup = gesture;
				}
				else if ( key == "AWInventory/GaryHeadWeapon" )
					setup = RegisterGaryHead( context, assets, key, mesh, graph, idle, draw, idleSpeed, drawSpeed );
				else if ( key == "AWPStuff/FlameWeapon" )
					setup = RegisterFlamethrower( context, assets, key, visuals, RegisterAmmo( context, Inherited( key, e => e.Ammo ), title ), mesh, graph, idleSpeed, drawSpeed );
				else if ( key == "PLPawns/BucketWeapon" )
				{
					float prep = Inherited( key, e => e.StreamPrep ).Value, end = Inherited( key, e => e.StreamEnd ).Value;
					setup = new BucketSetup( mesh, drawSpeed, prep, end, RegisterAmmo( context, Inherited( key, e => e.Ammo ), title ), classes[key].MilkingSounds, classes[key].MilkMaterial );
					context.Add( ResourceType.AnimationGraph, graph, new StreamingWeaponGraph( mesh, idleSpeed, drawSpeed, prep, Inherited( key, e => e.PrimarySpeed ).Value,
						end, 0, new( "Holster", "Milk_Loop", "Load", [] ) ) );
				}
				else if ( key == "Inventory/ShockerWeapon" )
				{
					var ammo = Inherited( key, e => e.Ammo );
					var path = RegisterAmmo( context, ammo, title );
					var prep = Inherited( key, e => e.StreamPrep ).Value;
					var end = Inherited( key, e => e.StreamEnd ).Value;
					context.Add( ResourceType.AnimationGraph, graph, new StreamingWeaponGraph( mesh, idleSpeed, drawSpeed, prep, Inherited( key, e => e.PrimarySpeed ).Value, end, 1, new( "Shoot1Prep", "Shoot1", "Shoot1End", [] ) ) );
					setup = new ShockerSetup( mesh, path, Inherited( visuals, e => e.AmmoGiveCount ).Value, drawSpeed, prep, end,
						Inherited( key, e => e.FuelRate ).Value, Inherited( key, e => e.RechargeRate ).Value, Inherited( ammo, e => e.Damage ).Value, Inherited( key, e => e.TraceAccuracy ).Value,
						Inherited( key, e => e.PlayerReach ).Value, Inherited( key, e => e.NpcReach ).Value, Inherited( key, e => e.FireOffset ).Value,
						assets.RegisterWeaponSound( context, Inherited( key, e => e.StartSound ) ), assets.RegisterWeaponSound( context, Inherited( key, e => e.LoopSound ), true ),
						assets.RegisterWeaponSound( context, Inherited( key, e => e.EndSound ) ), assets.RegisterWeaponSound( context, Inherited( ammo, e => e.ImpactSound ) ), assets.RegisterLineEffect( context, "FX/ShockerPawnLightning", "BeamEmitter", false ) );
				}
				else if ( key is "AWPStuff/ChainsawWeapon" or "PLInventory/WeedWeapon" )
				{
					var ammo = Inherited( key, e => e.Ammo );
					var ammoPath = RegisterAmmo( context, ammo, title );
					var saw = new ChainsawSetup( mesh, ammoPath, Inherited( visuals, e => e.AmmoGiveCount ).Value, drawSpeed,
						Inherited( key, e => e.StreamPrep ).Value, Inherited( key, e => e.PrimarySpeed ).Value, Inherited( key, e => e.StreamEnd ).Value, Inherited( key, e => e.AlternateSpeed ).Value,
						Inherited( key, e => e.FuelRate ).Value, Inherited( key, e => e.HitInterval ).Value, Inherited( key, e => e.Damage ).Value,
						Inherited( key, e => e.PlayerReach ).Value, Inherited( key, e => e.NpcReach ).Value, assets.RegisterWeaponSound( context, Inherited( key, e => e.StartSound ) ),
						assets.RegisterWeaponSound( context, Inherited( key, e => e.IdleSound ), loop: true ), assets.RegisterWeaponSound( context, Inherited( key, e => e.LoopSound ), loop: true ),
						assets.RegisterWeaponSound( context, Inherited( key, e => e.EndSound ) ), assets.RegisterWeaponSound( context, Inherited( key, e => e.AltFireSound ) ),
						new( Inherited( key, e => e.BloodSkins ), 0, 0 ), classes[key].ChainSkins, Inherited( key, e => e.ImpactSound ), Inherited( key, e => e.BodySounds ),
						assets.RegisterSpriteEffect( context, "FX/SmokeHitPuffMelee" ), assets.RegisterSpriteEffect( context, "FX/DirtClodsMachineGun" ), assets.RegisterSpriteEffect( context, "FX/SparkHitMachineGun" ) )
					{ SeverTag = MeleeDamageTag( Inherited( key, e => e.PrimaryDamageType ) ), BodyTag = MeleeDamageTag( Inherited( key, e => e.BodyDamageType ) ),
						SpinUp = Inherited( key, e => e.SpinUp ) ?? 0, SpinDown = Inherited( key, e => e.SpinDown ) ?? 0, CutSpeedVariation = Inherited( key, e => e.SpeedVariation ) ?? 0 };
					if ( classes[key].WeedEmitter is { } shred )
					{
						string path = $"effects/{shred}.prefab";
						context.Add( ResourceType.PrefabFile, path, new Base.ParticleEmitterPrefab( ReadEmitters( shred, files, "MeshEmitter" ).Single(), null, Units.InchesPerUnit ) );
						saw = saw with { WeedMesh = classes[key].WeedMesh, WeedSound = classes[key].WeedSound, WeedEffect = path };
					}
					setup = saw;
					context.Add( ResourceType.AnimationGraph, graph, new StreamingWeaponGraph( mesh, idleSpeed, drawSpeed, saw.Prep, saw.Cut, saw.End, saw.Alternate, saw.Animations, swingTween: Weapon.FireTweenDuration ) );
				}
				else if ( key == "Inventory/MatchesWeapon" )
				{
					var match = classes["FX/FireMatch"];
					var flame = assets.RegisterSpriteEffect( context, "FX/FireMatch", true );
					const string smoke = "effects/FX/SmokeFireMatch.prefab";
					const string material = "materials/particles/FX/SmokeFireMatch.vmat";
					var strip = ReadEmitters( "FX/SmokeFireMatch", files, "StripEmitter" ).Single();
					context.Add( ResourceType.Material, material, new Base.StripMaterial( strip.Texture, strip.DrawStyle ) );
					context.Add( ResourceType.PrefabFile, smoke, new Base.ParticleEmitterPrefab( strip, null, Units.InchesPerUnit, stripMaterial: material ) );
					const string projectile = "entities/projectiles/FX/FireMatch.prefab";
					context.Add( ResourceType.PrefabFile, projectile, new MatchPrefab( flame, smoke, match.Acceleration.Value, match.ProjectileRadius.Value, match.FluidRadius.Value, match.LifeSpan.Value,
						Inherited( "FX/FireMatch", e => e.FadeTime ).Value, Inherited( "FX/FireMatch", e => e.WaitAfterFadeTime ).Value, match.Light ) );
					var speed = Inherited( key, e => e.PrimarySpeed ).Value;
					setup = new MatchboxSetup( mesh, projectile, Inherited( key, e => e.FireOffset ).Value, drawSpeed, speed );
					context.Add( ResourceType.AnimationGraph, graph, new WeaponViewGraph( mesh, idleSpeed, drawSpeed, new( speed, 0, 0 ) ) { FireTween = Weapon.FireTweenDuration } );
				}
				else if ( key == "Inventory/UrethraWeapon" )
				{
					const string feeder = "FX/UrinePourFeeder";
					const string steam = "FX/SteamEmitter";
					const string steamPath = "entities/fluids/FX/SteamEmitter.prefab";
					context.Add( ResourceType.PrefabFile, steamPath, new SteamPrefab( assets.RegisterSpriteEffect( context, steam, true ),
						assets.RegisterWeaponSound( context, classes[steam].SteamSound, true ), classes[steam].PlayTime.Value, classes[steam].FinishTime.Value ) );
					float prep = Inherited( key, e => e.StreamPrep ).Value, end = Inherited( key, e => e.StreamEnd ).Value;
					float fire = Inherited( key, e => e.PrimarySpeed ).Value;
					setup = new UrethraSetup( mesh, RegisterAmmo( context, Inherited( key, e => e.Ammo ), title ), Inherited( key, e => e.PickupAmmoCount ) ?? 0,
						drawSpeed, prep, fire, end, Inherited( key, e => e.FuelRate ).Value, Inherited( key, e => e.RechargeRate ).Value,
						Inherited( key, e => e.FireOffset ).Value.z, UrineStream.Speed, UrineStream.Lift, UrineStream.Variance,
						UrineStream.Effect, UrineStream.Splash, steamPath, UrineStream.Puddle, Inherited( feeder, e => e.FluidQuantity ).Value,
						UrineStream.Samples, UrineStream.Interval, assets.RegisterWeaponSound( context, Inherited( key, e => e.StartSound ) ), assets.RegisterWeaponSound( context, Inherited( key, e => e.LoopSound ), true ),
						assets.RegisterWeaponSound( context, Inherited( key, e => e.EndSound ) ) );
					context.Add( ResourceType.AnimationGraph, graph, new StreamingWeaponGraph( mesh, idleSpeed, drawSpeed, prep, fire, end, 0, new( "Shoot1Prep", "Shoot1", "Shoot1End", [] ) ) );
				}
				else if ( key == "Inventory/GasCanWeapon" )
				{
					var ammo = Inherited( key, e => e.Ammo );
					var ammoPath = RegisterAmmo( context, ammo, title );
					float alt = Inherited( key, e => e.AlternateSpeed ).Value;
					float prep = Inherited( key, e => e.StreamPrep ).Value, end = Inherited( key, e => e.StreamEnd ).Value;
					const string feeder = "FX/GasPourFeeder";
					var match = new MatchboxSetup( mesh, "entities/projectiles/FX/FireMatch.prefab", Inherited( key, e => e.FireOffset ).Value, drawSpeed, alt );
					setup = new GasCanSetup( match, ammoPath, Inherited( visuals, e => e.AmmoGiveCount ).Value, prep, end, Inherited( key, e => e.FuelRate ).Value,
						classes[key].PourRotation.Value, Inherited( feeder, e => e.PourSpeed ).Value, Inherited( feeder, e => e.PourLift ).Value,
						assets.RegisterLineEffect( context, feeder, "StripEmitter", true ), assets.RegisterSpriteEffect( context, Inherited( feeder, e => e.SplashClass ), true ),
						Inherited( feeder, e => e.ArcSamples ).Value, Inherited( feeder, e => e.DripInterval ).Value, RegisterFuelTrail( context, assets, files, feeder ), RegisterPuddle( context, assets, files, feeder ),
						assets.RegisterWeaponSound( context, Inherited( key, e => e.StartSound ) ),
						assets.RegisterWeaponSound( context, Inherited( key, e => e.LoopSound ), true ), assets.RegisterWeaponSound( context, Inherited( key, e => e.EndSound ) ) );
					context.Add( ResourceType.AnimationGraph, graph, new StreamingWeaponGraph( mesh, idleSpeed, drawSpeed, prep, Inherited( key, e => e.PrimarySpeed ).Value,
						end, alt, new( "Shoot1Prep", "Shoot1", "Shoot1End", ["Shoot2"] ), swingTween: Weapon.FireTweenDuration ) );
				}
				else if ( key is "Inventory/HandsWeapon" or "PLInventory/PLHandsWeapon" or "Postal2Extras/P2EHandsWeapon" )
				{
					var hands = new HandGestureSetup( mesh, Inherited( key, e => e.PrimarySpeed ).Value, Inherited( key, e => e.AlternateSpeed ).Value, Inherited( key, e => e.SpeedVariation ) ?? 0, drawSpeed, key != "PLInventory/PLHandsWeapon" );
					if ( key == "Postal2Extras/P2EHandsWeapon" )
					{
						var data = classes[key];
						hands = hands with { Carry = new( data.GrabReach, data.PropHoldDistance, data.PropThrowVelocity, Inherited( "Engine/KActor", e => e.Mass ).Value, data.PropThrowDuration,
							data.RagdollDistance, data.RagdollSpring, data.RagdollVelocity * Inherited( "Postal2Game/P2Pawn", e => e.Mass ).Value, data.RagdollDuration, data.ChargeColor, assets.RegisterWeaponSound( context, Inherited( key, e => e.FireSound ) ) ) };
					}
					context.Add( ResourceType.AnimationGraph, graph, new WeaponViewGraph( mesh, idleSpeed, drawSpeed ) { Gestures = hands } );
					setup = hands;
				}
				else if ( key == "PLInventory/EnsmallenWeapon" )
				{
					var helper = classes["PLInventory/EnsmallenHelper"];
					var speed = Inherited( key, e => e.PrimarySpeed ).Value;
					setup = new EnsmallenSetup( mesh, drawSpeed, speed, Inherited( key, e => e.PlayerReach ).Value,
						Inherited( key, e => e.FireOffset ).Value, helper.ShrinkScale.Value, helper.ShrinkDuration.Value,
						assets.RegisterWeaponSound( context, Inherited( key, e => e.FireSound ) ) );
					context.Add( ResourceType.AnimationGraph, graph, new EnsmallenGraph( mesh, idleSpeed, drawSpeed, speed ) );
				}
				else if ( key == "AWPStuff/CatLauncherWeapon" )
				{
					float fire = Inherited( key, e => e.PrimarySpeed ).Value;
					const string pawn = "AWPStuff/CatRocketPawn";
					const string nado = "entities/projectiles/AWPStuff/CatRocketPawn.prefab";
					string spinModel = $"models/{Inherited( pawn, e => e.DervishMesh )}.vmdl";
					context.Add( ResourceType.PrefabFile, nado, new CatNadoPrefab( catMesh, flightGraph, spinModel, spinGraph,
						Inherited( pawn, e => e.CatSkins ), Inherited( pawn, e => e.ProjectileRadius ).Value, Inherited( pawn, e => e.ProjectileHeight ).Value,
						Inherited( key, e => e.ProjectileSpeed ).Value, Inherited( pawn, e => e.DervishTimeMax ).Value,
						Inherited( pawn, e => e.DervishAccel ).Value, Inherited( pawn, e => e.DervishGroundSpeed ).Value, Inherited( "AWPStuff/CatRocketController", e => e.DervishEndRadius ).Value,
						Inherited( "AWPStuff/CatRocketController", e => e.DervishDamage ).Value, Inherited( "AWPStuff/CatRocketController", e => e.DervishAttachTime ).Value,
						DervishSeverHit( pawn, "AWPStuff/CatRocketController" ), SpinEffects( context, pawn ), catExplosion, assets.RegisterWeaponSound( context, Inherited( pawn, e => e.BlastAirSound ) ),
						assets.RegisterWeaponSound( context, Inherited( pawn, e => e.DervishEndSound ) ) ) );
					float variation = Inherited( key, e => e.SpeedVariation ).GetValueOrDefault();
					setup = new CatLauncherSetup( mesh, drawSpeed, fire, variation, Inherited( key, e => e.ModeSwitchSound ), catPath, nado,
						Inherited( key, e => e.FireOffset ).Value, assets.RegisterWeaponSound( context, Inherited( key, e => e.FireSound ) ) );
					context.Add( ResourceType.AnimationGraph, graph, new WeaponViewGraph( mesh, idleSpeed, drawSpeed, new( fire, variation, 0 ) ) { FireTween = Weapon.FireTweenDuration, DeployBlend = 0 } );
				}
				else if ( key is "Inventory/LauncherWeapon" or "AWPStuff/NukeWeapon" or "EDStuff/GrenadeLauncherWeapon" or "AWPStuff/AWPGrenadeLauncherWeapon" or "Inventory/BoxLauncherWeapon" or "Inventory/NapalmWeapon" or "Inventory/PlagueWeapon" )
				{
					var ammo = Inherited( key, e => e.Ammo );
					var ammoPath = RegisterAmmo( context, ammo, title );
					if ( key == "AWPStuff/NukeWeapon" )
					{
						float fire = Inherited( key, e => e.PrimarySpeed ).Value;
						float variation = Inherited( key, e => e.SpeedVariation ).GetValueOrDefault();
						setup = new MiniNukeSetup( mesh, ammoPath, Inherited( visuals, e => e.AmmoGiveCount ) ?? 0, drawSpeed, fire, variation,
							Inherited( key, e => e.FireOffset ).Value, Inherited( key, e => e.TraceDistance ).Value, Inherited( key, e => e.SeekerFuelMultiplier ).Value,
							Inherited( key, e => e.SeekerSound ), assets.RegisterWeaponSound( context, Inherited( key, e => e.FireSound ) ) );
						context.Add( ResourceType.AnimationGraph, graph, new WeaponViewGraph( mesh, idleSpeed, drawSpeed, new( fire, variation, 0 ) ) { FireTween = Weapon.FireTweenDuration, DeployBlend = 0 } );
					}
					else if ( key == "Inventory/PlagueWeapon" )
						setup = RegisterPlagueLauncher( context, assets, mesh, graph, ammoPath, visuals, idleSpeed, drawSpeed );
					else if ( key == "Inventory/NapalmWeapon" )
						setup = RegisterNapalmLauncher( context, assets, files, mesh, graph, ammoPath, visuals, idleSpeed, drawSpeed );
					else if ( key == "Inventory/BoxLauncherWeapon" )
					{
						const string projectile = "Inventory/BoxLauncherProjectile";
						const string path = "entities/projectiles/" + projectile + ".prefab";
						var box = classes[projectile];
						context.Add( ResourceType.PrefabFile, path, new BoxProjectilePrefab( box.Model, box.ProjectileSpeed.Value,
							Inherited( projectile, e => e.TossZ ) ?? 0, box.Spin.Value, box.ProjectileRadius.Value, box.Acceleration.Value,
							box.LifeSpan.Value, box.ProjectileDamage.Value, Inherited( projectile, e => e.ProjectileDamageRadius ).Value,
							Inherited( projectile, e => e.MultiplayerDamage ) ?? 0, box.MomentumTransfer.Value, box.BounceSound, classes[key].BoxColor, box.ContactSkin ) );
						var fire = Inherited( key, e => e.PrimarySpeed ).Value;
						var variation = Inherited( key, e => e.SpeedVariation ).GetValueOrDefault();
						setup = new BoxLauncherSetup( mesh, path, classes[key].ModeSwitchSound, ammoPath, Inherited( visuals, e => e.AmmoGiveCount ).Value,
							assets.RegisterWeaponSound( context, Inherited( key, e => e.FireSound ) ), Inherited( key, e => e.FireOffset ).Value, drawSpeed, fire, variation, classes[key].FireLines, classes[key].HitLines );
						context.Add( ResourceType.AnimationGraph, graph, new WeaponViewGraph( mesh, idleSpeed, drawSpeed, new( fire, variation, 0 ) ) { FireTween = Weapon.FireTweenDuration, DeployBlend = 0 } );
					}
					else if ( key == "AWPStuff/AWPGrenadeLauncherWeapon" )
					{
						var data = classes[key];
						float fire = Inherited( key, e => e.PrimarySpeed ).Value;
						float charge = data.ChargeSpeed.Value;
						float variation = Inherited( key, e => e.SpeedVariation ).GetValueOrDefault();
						setup = new SuperGrenadeLauncherSetup( mesh, ammoPath, Inherited( visuals, e => e.AmmoGiveCount ) ?? 0,
							Inherited( key, e => e.FireOffset ).Value, drawSpeed, fire, variation, charge, data.FuelRate.Value, Inherited( key, e => e.TraceDistance ).Value,
							data.ChargeDistanceRatio.Value, new( data.MinAimCharge.Value, data.MaxAimCharge.Value ),
							assets.RegisterWeaponSound( context, Inherited( key, e => e.TraditionalSound ) ), assets.RegisterWeaponSound( context, data.FireSound ),
							assets.RegisterWeaponSound( context, Inherited( key, e => e.StartSound ) ) );
						context.Add( ResourceType.AnimationGraph, graph, new LauncherGraph( mesh, idleSpeed, drawSpeed, charge, fire, directPrimary: true, fireVariation: variation ) );
					}
					else setup = key == "EDStuff/GrenadeLauncherWeapon"
						? RegisterGrenadeLauncher( context, assets, mesh, graph, ammoPath, visuals, idleSpeed, drawSpeed )
						: RegisterLauncher( context, assets, files, mesh, graph, ammoPath, visuals, idleSpeed, drawSpeed );
				}
				else if ( grenade is not null || throwable is not null || DerivesFrom( key, "Inventory/ScissorsWeapon" ) )
				{
					context.Add( ResourceType.AnimationGraph, graph, new ShotCycleGraph( mesh, idleSpeed, drawSpeed,
						Inherited( key, e => e.PrimarySpeed ).Value, Inherited( key, e => e.AlternateSpeed ).Value, Inherited( key, e => e.ReloadSpeed ).Value,
						grenade?.Prep ?? 0, grenade?.Charge ?? 0, throwable?.MaximumSpeedExtra ?? 0, cookFuse: grenade?.CookFuse == true ) );
				}
				else if ( sledge || scythe )
				{
					context.Add( ResourceType.AnimationGraph, graph, new WindupMeleeGraph( mesh, scythe ? "PullBackSwing" : "PrepSwing", scythe ? "ThrowIdle" : "SwingIdle", idleSpeed, drawSpeed,
						Inherited( key, e => e.SwingPrepSpeed ).Value, Inherited( key, e => e.ThrowPrepSpeed ).Value, Inherited( key, e => e.ThrowIdleSpeed ).Value,
						Inherited( key, e => e.PrimarySpeed ).Value, Inherited( key, e => e.AlternateSpeed ).Value, melee.PrepVariation, melee.Attacks.ShootSpeedVariation,
						Inherited( key, e => e.HolsterSpeed ).Value ) );
				}
				else if ( kick ) context.Add( ResourceType.AnimationGraph, graph, new KickGraph( mesh, melee.Attacks ) );
				else
				{
					var viewGraph = new WeaponViewGraph( mesh, idleSpeed, drawSpeed, melee?.Attacks, bali ? "Idle_Static" : idle, draw )
					{
						ReturningBlade = machete && !katana ? (Inherited( key, e => e.BladeWaitSpeed ).Value, Inherited( key, e => e.BladeWaitVariation ) ?? 0,
							Inherited( key, e => e.BladeCatchSpeed ).Value) : null,
						IdleVariations = key switch
						{
							"EDStuff/BaliWeapon" => [("Idle_Static", idleSpeed, 17), ("Idle", Inherited( key, e => e.AltIdleSpeed ).Value, 3)],
							"PLInventory/PLSwordWeapon" => [("Idle", idleSpeed, 6), ("Idle_Taunt1", idleSpeed, 1), ("Idle_Taunt2", idleSpeed, 1)],
							_ => null
						}
					};
					context.Add( ResourceType.AnimationGraph, graph, viewGraph );
				}
				var skins = Inherited( key, e => e.Skins );
				Base.WeaponViewPrefab viewPrefab;
				if ( setup is SelectFireSetup or GrenadeLauncherSetup or LauncherSetup or MiniNukeSetup )
				{
					var data = new FirearmData { ViewModel = mesh, Skins = skins, MuzzleBone = Inherited( key, e => e.Muzzle ), MuzzleRotation = Inherited( key, e => e.ViewMuzzleRotation ) ?? Rotation.Identity, MuzzleOffset = Inherited( key, e => e.MuzzleOffset ) ?? Vector3.Zero };
					data.UseBulletTracer = setup is SelectFireSetup;
					assets.RegisterFlash( context, data, key, Inherited( key, e => e.FlashClass ) );
					var gunView = new FirearmViewPrefab( data, graph );
					viewPrefab = gunView;
					if ( (setup is SelectFireSetup or GrenadeLauncherSetup or LauncherSetup) && Inherited( key, e => e.AttachCat ) == true )
					{
						data.AttachCat = true;
						RegisterSilencer( context, data, key, key );
						silencer = data.Silencer;
						data.KeepMuzzleFlash = setup is GrenadeLauncherSetup or LauncherSetup;
					}
				}
				else if ( setup is ShockerSetup )
					viewPrefab = new ShockerViewPrefab( mesh, graph, skins, assets.RegisterLineEffect( context, "FX/ShockerLightning", "BeamEmitter", true ), Inherited( key, e => e.MuzzleOffset ).Value );
				else viewPrefab = new Base.WeaponViewPrefab( mesh, graph, skins );
				viewPrefab.NotifyEffects = key switch
				{
					"Inventory/MolotovWeapon" => assets.RegisterNotifyEffects( context, true, "FX/FireMatchFPS", "FX/MolotovWickFireFPS" ),
					"EDStuff/DynamiteWeapon" => assets.RegisterNotifyEffects( context, true, "FX/FireMatchFPS", "FX2/DynamiteSparklerFPS" ),
					"AWPStuff/FlameWeapon" => assets.RegisterNotifyEffects( context, true, "FX/FireMatchFPS" ),
					"AWPStuff/ChainsawWeapon" => assets.RegisterNotifyEffects( context, false, "AWPStuffToo/EDPistolPuff", "FX2/MuzzleSmoke01" ),
					"EDStuff/GrenadeLauncherWeapon" => assets.RegisterNotifyEffects( context, false, "AWPStuffToo/EDPistolPuff" ),
					_ => null
				};
				ApplyNotifySounds( key, key, viewPrefab.NotifySounds );
				// These weapons attach the first-person mesh in script.
				var (socket, attachment) = key switch
				{
					"Inventory/MrDKNadeWeapon" => ("k", "Inventory/MrDKNade"),
					"PLInventory/FGrenadeWeapon" => ("Flash", "PLInventory/FGrenade"),
					"PLPawns/PartnerRadioWeapon" => (Inherited( key, e => e.ViewAttachmentBone ), "PLPawns/PartnerRadioBoltOn"),
					"P2R/ProtestSignWeapon" => ("shuvel", "P2R/ProtestSign"),
					"PLInventory/PL_DildoWeapon" => ("Wre", "PLInventory/PL_Dildo"),
					_ => (Inherited( key, e => e.ViewAttachmentBone ), Inherited( key, e => e.ViewAttachment ))
				};
				if ( !string.IsNullOrEmpty( socket ) && ReadAttachment( attachment, socket, files, out var frame ) is { } part )
				{
					if ( attachment == "Inventory/MrDKNade" && frame.HasValue )
					{
						string pose = $"animations/weapons/{key}_attachment.ag";
						context.Add( ResourceType.AnimationGraph, pose, new Base.FixedPoseGraph( part.Model, "s_base1", frame.Value ) );
						part = part with { PoseGraph = pose };
					}
					if ( part.Skinned ) viewPrefab.Attachment = part;
					else
					{
						viewPrefab.ModelPath = $"models/weapons/{key}_view.vmdl";
						context.Add( ResourceType.Model, viewPrefab.ModelPath, new Base.GameMount.RigidWeaponModel( mesh, part ) );
					}
				}
				if ( silencer is not null && viewPrefab is FirearmViewPrefab firearmView )
					context.Add( ResourceType.PrefabFile, silencer.ViewPath, firearmView.WithSilencer( graph ) );
				context.Add( ResourceType.PrefabFile, view, viewPrefab );
			}
			string world = kick || setup is UrethraSetup ? null : RegisterWorldModel( context, key, key, setup is SelectFireSetup, silencer );
			var pickupClass = Inherited( key, e => e.Pickup );
			var prefab = new InventoryPrefab( title, model, Inherited( visuals, e => e.Skins ), view, ViewOffset( key ), world )
			{
				Motion = motion,
				Crosshair = crosshair,
				Icon = WeaponIcon( key, Inherited( key, e => e.Ammo ) ),
				EquipSounds = kick ? default : EquipSounds( key ),
				CanDrop = Inherited( key, e => e.CanDrop ) ?? true,
				CanDropMultiplayer = Inherited( key, e => e.CanDropMultiplayer ) ?? true,
				FetchAnimalClass = Inherited( pickupClass, e => e.FetchAnimalClass ),
				ZombieGrab = Inherited( pickupClass, e => e.ZombieSearchChance ) is > 0 and { } chance
					? new( chance, (Inherited( pickupClass, e => e.ZombieSearchRadius ) ?? 0) * Units.InchesPerUnit, (Inherited( pickupClass, e => e.ProjectileRadius ) ?? 0) * Units.InchesPerUnit ) : null,
				Setup = setup,
				Threat = WeaponThreat( key ),
				CanBlockMelee = CanBlockMelee( key ),
				BumpStartsFight = Inherited( key, e => e.BumpStartsFight ) ?? false,
				MultiplayerPickupAmmo = Inherited( visuals, e => e.MultiplayerAmmoGiveCount ),
				MagazineOnlyPickup = Inherited( visuals, e => e.ReloadablePickup ) == true,
				Silencer = silencer,
				Slot = WeaponSlot( key, Inherited( key, e => e.Group ) ?? 1 )
			};
			if ( setup is SelectFireSetup or ThrowableSetup { CowHead: null } or GrenadeSetup { NpcCharge: not null } || setup is MeleeSetup swing && prefab.Threat.Rank > 0 && MeleeWeapon.HasNpcSwing( swing.PawnFiringMode ) )
				npcWeapons[key] = key;
			prefab.Tags.Add( "weapon" );
			context.Add( ResourceType.PrefabFile, $"entities/weapons/{key}.prefab", prefab );
		}

		foreach ( var (key, entry) in classes )
		{
			if ( !entry.DefaultsLoaded || !DerivesFrom( key, "Postal2Game/P2AmmoPickup" ) ) continue;
			if ( Inherited( key, e => e.Inventory ) is not { } ammo || !registeredAmmo.Contains( ammo ) ) continue;
			if ( Inherited( key, e => e.Model ) is not { } mesh || Inherited( key, e => e.AmmoAmount ) is not { } rounds ) continue;
			RegisterItem( context, key, key, new AmmoPickupPrefab( mesh, ammo, rounds, Inherited( key, e => e.MultiplayerAmmoAmount ) ?? 0 ) );
		}

		void RegisterSilencer( MountContext context, FirearmData data, string key, string id )
		{
			var attachment = Inherited( key, e => e.CatSilencerClass ) ?? "Postal2Game/xCatSilencer";
			var silencer = data.Silencer = new( $"models/{Inherited( attachment, e => e.Mesh )}.vmdl",
				$"animations/weapons/{id}_cat_world.ag", Inherited( key, e => e.CatSkin ), id, System.Math.Max( 1, Inherited( key, e => e.CatShots ) ?? 0 ), Inherited( key, e => e.CatAttachSound ), Inherited( key, e => e.CatFireSound ) );
			context.Add( ResourceType.AnimationGraph, silencer.GraphPath, key == "Inventory/LauncherWeapon" ? new Base.LoopingClipGraph( silencer.ModelPath, Inherited( key, e => e.CatIdle ) ) : new CatSilencerGraph( silencer.ModelPath, Inherited( key, e => e.CatIdle ), Inherited( key, e => e.CatFire ) ) );
			var catOffset = Inherited( key, e => e.CatOffset ) ?? Vector3.Zero;
			data.CatPlacement = new( catOffset.WithY( -catOffset.y ) * Units.InchesPerUnit, Inherited( key, e => e.CatRotation ) ?? Rotation.Identity, Inherited( key, e => e.CatScale ) ?? 1 );
			data.CatFlash = assets.RegisterViewEffect( context, Inherited( key, e => e.BloodFlashClass ) );
			data.CatBone = Inherited( key, e => e.CatBone );
		}

		string RegisterAmmo( MountContext context, string ammo, string fallbackTitle )
		{
			string path = $"ammo/{ammo}.ammo";
			if ( !registeredAmmo.Add( ammo ) ) return path;
			var pack = ammo switch
			{
				"Inventory/PistolBulletAmmoInv" or "PLInventory/RevolverAmmoInv" or "EDStuff/NineAmmoInv" => "FX/PistolBulletHitPack",
				"Inventory/MachineGunBulletAmmoInv" => "FX/MachinegunBulletHitPack",
				"Inventory/RifleAmmoInv" => "FX/RifleBulletHitPack",
				"Inventory/ShotGunBulletAmmoInv" => "FX/ShotgunBulletHitPack",
				_ => null
			};
			context.Add( ResourceType.GameResource, path, new Ammo( Inherited( ammo, e => e.Title ) ?? fallbackTitle,
				Inherited( ammo, e => e.MaxAmmo ).Value, Inherited( ammo, e => e.MaxAmmoMP ) ?? 0,
				pack is null ? null : assets.RegisterBulletHits( context, pack, ammo ) ) );
			return path;
		}
		ThrowableSetup RegisterThrowable( MountContext context, string key, string mesh, string pickup, string title )
		{
			var ammo = Inherited( key, e => e.Ammo );
			var ammoPath = RegisterAmmo( context, ammo, title );
			float primary = Inherited( key, e => e.PrimarySpeed ).Value, alternate = Inherited( key, e => e.AlternateSpeed ).Value;
			ThrowableSetup.Mode toss, drop;
			ThrowableSetup.CowHeadFlight? flight = null;
			if ( key == "Inventory/CowHeadWeapon" )
			{
				flight = RegisterCowHeadProjectile( context, catExplosion, assets.RegisterSpriteEffect( context, "FX/AnthPuff" ), assets.RegisterSpriteEffect( context, "FX/AnthBall", true ),
					assets.RegisterSpriteEffect( context, "FX/AnthCloud", true ), assets.RegisterWeaponSound( context, Inherited( key, e => e.IdleSound ), true ),
					Inherited( key, e => e.SpeedVariation ).GetValueOrDefault() / primary );
				toss = new( "CowHeadProjectile", "Notify_ThrowCowhead", Inherited( key, e => e.FireSound ) );
				drop = new( "CowHeadProjectile", "Notify_AltThrowCowhead", Inherited( key, e => e.AltFireSound ) );
			}
			else
			{
				var effects = (assets.RegisterSpriteEffect( context, "FX/SparkHitScissors" ), assets.RegisterSpriteEffect( context, "FX/SparkHitProjectile" ), assets.RegisterSpriteEffect( context, "FX/SmokeHitPuffGeneric" ));
				const string wake = "FX/ScissorsWake";
				var layers = ReadEmitters( wake, files );
				var wakePaths = new string[layers.Length];
				for ( int i = 0; i < layers.Length; i++ ) wakePaths[i] = assets.RegisterLayer( context, $"{wake}/{i}", layers[i], true );
				RegisterScissorsProjectile( context, "Inventory/ScissorsProjectile", effects, wakePaths );
				RegisterScissorsProjectile( context, "Inventory/ScissorsAltProjectile", effects, wakePaths );
				toss = new( "ScissorsProjectile", "Notify_ThrowScissors", Inherited( key, e => e.FireSound ), Inherited( key, e => e.PrimarySpeedMP ).Value / primary );
				drop = new( "ScissorsAltProjectile", "Notify_AltThrowScissors", Inherited( key, e => e.AltFireSound ), Inherited( key, e => e.AlternateSpeedMP ).Value / alternate );
			}
			return new( $"models/{mesh}.vmdl", ammoPath, Inherited( pickup, e => e.AmmoGiveCount ) ?? 0, Inherited( key, e => e.FireOffset ).Value,
				Inherited( key, e => e.DrawSpeed ).Value, Inherited( key, e => e.ReloadSpeed ).Value, primary, alternate, toss, drop, flight,
				Inherited( key, e => e.EmptyState ) == "EmptyDownWeapon" );
		}

	}

	void RegisterGrenade( MountContext context, string key, string effect, string puff, string pickupAmmo, bool explodeOnTouch = true, string flightEffect = null, float matchFuse = 0 )
	{
		bool armed = Inherited( key, e => e.Armed ).Value;
		var safe = Inherited( key, e => e.SafeBounceSpeed );
		var flight = new Grenade.FlightSettings( armed, Inherited( key, e => e.ProjectileSpeed ).Value * Units.InchesPerUnit,
			Inherited( key, e => e.ProjectileMaxSpeed ).Value * Units.InchesPerUnit, Inherited( key, e => armed ? e.MinChargeTime : e.MinTossTime ).Value,
			Inherited( key, e => e.UpRatio ).Value, Inherited( key, e => e.Spin ).Value * (MathF.Tau / 65536),
			-Inherited( key, e => e.Acceleration ).Value.z * Units.InchesPerUnit );
		string sound = null;
		if ( flightEffect is not null && Inherited( key, e => e.FuseSound ) is { } fuseSound )
		{
			sound = $"sounds/projectiles/{key}/fuse.sound";
			context.Add( ResourceType.GameResource, sound, new WeaponSound( $"sounds/{fuseSound}.vsnd", 3, 1 ) );
		}
		context.Add( ResourceType.PrefabFile, $"entities/projectiles/{key}.prefab", new GrenadePrefab( Inherited( key, e => e.Model ), Inherited( key, e => e.Scale ) ?? 1,
			Inherited( key, e => e.ProjectileRadius ).Value * Units.InchesPerUnit, flight, Inherited( key, e => e.Fuse ).Value, effect, pickupAmmo,
			Inherited( key, e => e.BounceSound ), puff, Inherited( key, e => e.MinimumBounceSpeed ).Value * Units.InchesPerUnit, explodeOnTouch, flightEffect, sound, matchFuse )
		{
			BreakSpeed = safe.HasValue ? armed ? 0 : safe.Value * Units.InchesPerUnit : null,
			Frag = key is "Inventory/GrenadeProjectile" or "Inventory/GrenadeAltProjectile" or "AWInventory/AWGrenadeProjectile" or "AWInventory/AWGrenadeAltProjectile"
				? (Inherited( key, e => e.ProjectileHealth ).Value, Inherited( key, e => e.Mass ).Value) : null
		} );
	}

	// Translate POSTAL 2's selector groups to the six Sandbox inventory buckets.
	static int WeaponSlot( string weapon, int group ) => weapon switch
	{
		"AWPStuff/ChainsawWeapon" or "PLInventory/WeedWeapon" => 0,
		"AWPStuff/FlameWeapon" or "PLInventory/BeanBagWeapon" => 2,
		"PLPawns/PartnerRadioWeapon" or "PLInventory/BoltonEditor" => 5,
		_ => group switch { 1 => 0, 2 => 1, 4 => 2, 3 or 8 => 3, 6 or 7 or 9 or 10 => 4, _ => 5 }
	};

	string RegisterWorldModel( MountContext context, string weapon, string id, bool useBulletTracer, CatSilencer silencer = null, string attachment = null )
	{
		attachment ??= Inherited( weapon, e => e.Attachment );
		// InventoryAttachment defaults to DT_Mesh. Static attachments explicitly select DT_StaticMesh.
		int drawType = Inherited( attachment, e => e.DrawType ) ?? 2;
		string path = $"entities/parts/{id}_world.prefab";
		var offset = Inherited( weapon, e => e.WorldOffset ) ?? Vector3.Zero;
		offset = offset.WithY( -offset.y ) * Units.InchesPerUnit;
		if ( drawType == 1 && Inherited( attachment, e => e.Texture ) is { Length: > 0 } texture )
		{
			string sprite = $"entities/parts/{id}_world.sprite";
			context.Add( ResourceType.GameResource, sprite, new Base.TextureSprite( $"textures/{texture}.vtex" ) );
			float size = Inherited( attachment, e => e.Scale ) ?? 1;
			context.Add( ResourceType.PrefabFile, path, new Base.WorldSpritePrefab( sprite, size * Units.InchesPerUnit, offset ) );
			return path;
		}
		string mesh = drawType switch { 2 => Inherited( attachment, e => e.Mesh ), 8 => Inherited( attachment, e => e.Model ), _ => null };
		if ( string.IsNullOrEmpty( mesh ) ) return null;

		var rotation = Inherited( weapon, e => e.WorldRotation ) ?? Rotation.Identity;
		var scale = (Inherited( attachment, e => e.Scale3D ) ?? Vector3.One) * (Inherited( attachment, e => e.Scale ) ?? 1);
		// This world mesh has its grip above and to one side of its origin.
		if ( weapon == "PLInventory/PL_DildoWeapon" )
			offset -= rotation * (new Vector3( 4.2f, 1.5f, 3.5f ) * scale);
		var transform = new Transform( offset, rotation, scale );
		var skins = Inherited( attachment, e => e.Skins );
		string flash = Inherited( attachment, e => e.WorldFlash );
		Base.WorldModelPrefab prefab;
		if ( Inherited( flash, e => e.Model ) is { Length: > 0 } flashMesh && Inherited( flash, e => e.DrawType ) == 8 )
		{
			var position = Inherited( attachment, e => e.WorldMuzzleOffset ) ?? Vector3.Zero;
			var muzzle = new Transform( position.WithY( -position.y ) * Units.InchesPerUnit, Inherited( attachment, e => e.WorldMuzzleRotation ) ?? Rotation.Identity );
			var world = new FirearmWorldPrefab( $"models/{mesh}.vmdl", skins, transform, drawType == 2, flashMesh, muzzle,
				Inherited( flash, e => e.Scale ) ?? 1, Inherited( flash, e => e.Scale3D ) ?? Vector3.One, useBulletTracer );
			if ( silencer is not null )
			{
				var catOffset = Inherited( attachment, e => e.WorldCatOffset ) ?? position;
				world.CatPlacement = muzzle.WithPosition( catOffset.WithY( -catOffset.y ) * Units.InchesPerUnit );
				world.Silencer = silencer;
			}
			prefab = world;
		}
		else if ( attachment == "EDStuff/ShearsAttachment" )
		{
			string graph = $"animations/weapons/{id}_world.ag";
			context.Add( ResourceType.AnimationGraph, graph, new AttachmentAttackGraph( mesh, "clip",
				Inherited( attachment, e => e.AttachmentDelay ).Value, Inherited( attachment, e => e.AttachmentSpeed ).Value ) );
			prefab = new Base.WorldModelPrefab( $"models/{mesh}.vmdl", skins, transform, true ) { AttackGraph = graph };
		}
		else prefab = new Base.WorldModelPrefab( $"models/{mesh}.vmdl", skins, transform, drawType == 2 );
		context.Add( ResourceType.PrefabFile, path, prefab );
		return path;
	}

	PuddleSetup RegisterPuddle( MountContext context, WeaponAssets assets, BaseFileSystem files, string feeder )
	{
		var puddle = Inherited( feeder, e => e.PuddleClass );
		var puddlePath = $"entities/fluids/{puddle}.prefab";
		string fire = null;
		if ( Inherited( puddle, e => e.FlammableFluid ) == true )
		{
			fire = "effects/gas_pool_fire.prefab";
			const string flame = "FX/FirePuddle";
			context.Add( ResourceType.PrefabFile, fire, new GroundFirePrefab( assets.RegisterGroundLayer( context, "FX/FireStarterRing", false ),
				assets.RegisterGroundLayer( context, flame, true ), 0, 0, 0, Inherited( flame, e => e.LifeSpan ).Value,
				Inherited( flame, e => e.FadeTime ).Value, Inherited( flame, e => e.WaitAfterFadeTime ).Value,
				assets.RegisterWeaponSound( context, Inherited( flame, e => e.LoopSound ), true ), Inherited( flame, e => e.ProjectileDamage ).Value,
				assets.RegisterSpriteEffect( context, "FX/FireWoof" ), ReadFireDetail( files ) ) );
		}
		context.Add( ResourceType.PrefabFile, puddlePath, new FluidPuddlePrefab( assets.RegisterSpriteEffect( context, puddle, true ),
			Inherited( feeder, e => e.AllowPuddleRipples ) == true ? assets.RegisterSpriteEffect( context, Inherited( puddle, e => e.RippleClass ), true ) : null,
			Inherited( puddle, e => e.FluidRadius ).Value, Inherited( puddle, e => e.MaxPuddleRadius ).Value, fire ) );
		return new( puddlePath, Inherited( feeder, e => e.PuddleRate ).Value, Inherited( feeder, e => e.PuddleDelay ).Value, Inherited( feeder, e => e.FluidRadius ).Value );
	}

}
