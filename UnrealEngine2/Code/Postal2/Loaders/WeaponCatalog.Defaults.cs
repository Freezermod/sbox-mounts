using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;
using UnrealEngine2.Formats;

namespace UnrealEngine2.Postal2.Weapons;

internal sealed partial class WeaponCatalog
{
	// Classes whose defaults we read directly, in addition to descendants of DefaultsRoots.
	static readonly HashSet<string> DefaultClasses = new( StringComparer.OrdinalIgnoreCase )
	{
		"AWEffects/VomitSplat", "AWEffects/VomitSplatMaker",
		"AWInventory/AWGrenadeAltProjectile", "AWInventory/AWGrenadeProjectile", "AWInventory/GaryHeadBurnProjectile",
		"AWInventory/GaryHeadHomingProjectile", "AWInventory/GaryHeadProjectile", "AWInventory/MacheteProjectile",
		"AWInventory/ProjectileAlert", "AWInventory/ScytheProjectile", "AWInventory/SledgeProjectile",
		"AWPStuff/CatRocket2", "AWPStuff/CatRocketPawn", "AWPStuff/FlameProjectile", "AWPStuff/MiniNukeExplosion",
		"AWPStuff/NukeProjectile", "AWPStuff/NukeSeekingProjectile",
		"AWPStuffToo/DynamicFireStarterRingSmall",
		"BaseFX/Anth", "BaseFX/BulletHitPack", "BaseFX/Explosion", "BaseFX/FireEmitter", "BaseFX/MeatExplosion",
		"BaseFX/Splat",
		"BasePeople/BloodSpoutFeeder", "BasePeople/ThroatBloodSpoutFeeder", "BasePeople/VomitProjectile",
		"EDStuff/CatRocketGrenade", "EDStuff/DynamiteAltProjectile", "EDStuff/DynamiteExplosion",
		"EDStuff/DynamiteProjectile", "EDStuff/GrenadeLauncherProjectile",
		"Engine/Actor", "Engine/Inventory", "Engine/InventoryAttachment", "Engine/KActor", "Engine/Pawn",
		"Engine/Projectile", "Engine/Weapon",
		"FPSGame/FPSPawn",
		"FX/AnthBall", "FX/AnthCloud", "FX/AnthPuff", "FX/BloodBodyFeeder", "FX/BloodPuddle", "FX/BodyEffects",
		"FX/BulletSparkPack", "FX/ChemPillar", "FX/DynamicFireStarterRing", "FX/FireMatch", "FX/FireNapalmPuddle",
		"FX/FireNapalmStreak", "FX/FirePillar", "FX/FirePuddle", "FX/FireStarterFollow", "FX/FireStarterRing",
		"FX/FireStreak", "FX/FluidFeeder", "FX/FluidPosFeeder", "FX/FluidPourFeeder", "FX/FluidPuddle", "FX/FluidTrail",
		"FX/GasPourFeeder", "FX/GasPuddle", "FX/GasTrail", "FX/GrenadeExplosion", "FX/MachinegunBulletHitPack",
		"FX/MachineGunBulletSplat", "FX/MolotovExplosion", "FX/NapalmExplosion", "FX/NapalmPourFeeder",
		"FX/NapalmStarterFollow", "FX/NapalmTrail", "FX/PistolBulletHitPack", "FX/PistolBulletSplat",
		"FX/PlagueExplosion", "FX/PoppedHeadEffects", "FX/PukePourFeeder", "FX/PuncturedHeadEffects",
		"FX/RifleBulletHitPack", "FX/RocketExplosion", "FX/ShotgunBulletHitPack", "FX/ShotGunBulletSplat",
		"FX/SmokeHitPuff", "FX/SteamEmitter", "FX/StumpBlood", "FX/UrineBodyFeeder", "FX/UrinePourFeeder",
		"FX/UrinePuddle", "FX/UrinePuddleNoBubbles", "FX/VomitExplosion",
		"Inventory/BouncyProjectile", "Inventory/BoxLauncherProjectile", "Inventory/CatInv", "Inventory/CatPickup",
		"Inventory/CatRocket", "Inventory/CowHeadProjectile", "Inventory/GrenadeAltProjectile",
		"Inventory/GrenadeProjectile", "Inventory/LauncherProjectile", "Inventory/LauncherSeekingProjectile",
		"Inventory/LauncherSeekingProjectileTrad", "Inventory/MolotovAltProjectile", "Inventory/MolotovProjectile",
		"Inventory/MrDKNadeAltProjectile", "Inventory/MrDKNadeExplosion", "Inventory/MrDKNadeProjectile",
		"Inventory/NapalmProjectile", "Inventory/PlagueBounceProjectile", "Inventory/PlagueProjectile",
		"Inventory/RifleProjectile", "Inventory/ScissorsAltProjectile", "Inventory/ScissorsProjectile",
		"Inventory/xCatGrenadeProjectile",
		"People/AWCatController", "People/CatGrenadePawn", "People/CatPawn",
		"PLFX/PLVomitProjectile",
		"PLGame/PLHud",
		"PLInventory/BeanBagGunProjectile", "PLInventory/DualWieldInv", "PLInventory/DualWieldPickup",
		"PLInventory/EnsmallenHelper", "PLInventory/FGrenadeAltProjectile", "PLInventory/FGrenadeExplosion",
		"PLInventory/FGrenadeProjectile",
		"Postal2Game/AnimalPawn", "Postal2Game/BloodDripSplat", "Postal2Game/BloodExplosionSplat",
		"Postal2Game/BloodMachineGunSplat", "Postal2Game/DayBlocker", "Postal2Game/FireTorsoEmitter",
		"Postal2Game/P2Explosion", "Postal2Game/P2Pawn", "Postal2Game/P2PowerupPickup", "Postal2Game/P2Projectile",
		"Postal2Game/P2Weapon", "Postal2Game/ShockerSteamEmitter", "Postal2Game/xCatSilencer",
		"Postal2Holidays/BoneExplosion", "Postal2Holidays/SkeletonProjectileZombie",
	};

	void ReadDefaults( BaseFileSystem files )
	{
		bool NeedsDefaults( KeyValuePair<string, Entry> pair )
		{
			if ( pair.Value.Export.Size == 0 ) return false;
			if ( DefaultClasses.Contains( pair.Key ) ) return true;
			if ( string.Equals( pair.Value.Parent, "Postal2Game/xCatSilencer", StringComparison.OrdinalIgnoreCase ) ) return true;

			var entry = pair.Value;
			do
			{
				if ( DefaultsRoots.Contains( entry.Parent ) ) return true;
			} while ( classes.TryGetValue( entry.Parent, out entry ) );
			return false;
		}

		foreach ( var group in classes.Where( NeedsDefaults ).GroupBy( pair => pair.Value.Source ) )
		{
			using var stream = files.OpenRead( group.Key.Path );
			foreach ( var (_, entry) in group ) ReadDefaults( entry, stream );
		}
	}

	static void ReadDefaults( Entry entry, System.IO.Stream stream )
	{
		var (name, _, package) = entry.Source;
		using var reader = new ExportReader( stream, package, entry.Export );
		reader.SeekClassDefaults();
		while ( reader.ReadTag( out var tag ) )
		{
			switch ( tag.Name )
			{
				case "Bob" when tag.Type == 4: entry.Bob = reader.ReadSingle(); break;
				case "BobDamping" when tag.Type == 4: entry.BobDamping = reader.ReadSingle(); break;
				case "ShakeRotMag" when tag.Type == 10: entry.ShakeRotMag = reader.ReadVector(); break;
				case "ShakeRotRate" when tag.Type == 10: entry.ShakeRotRate = reader.ReadVector(); break;
				case "ShakeRotTime" when tag.Type == 4: entry.ShakeRotTime = reader.ReadSingle(); break;
				case "ShakeOffsetMag" when tag.Type == 10: entry.ShakeOffsetMag = reader.ReadVector(); break;
				case "ShakeOffsetRate" when tag.Type == 10: entry.ShakeOffsetRate = reader.ReadVector(); break;
				case "ShakeOffsetTime" when tag.Type == 4: entry.ShakeOffsetTime = reader.ReadSingle(); break;
				case "ItemName": entry.Title = reader.ReadName(); break;
				case "RotationRate" when tag.Type == 10 && tag.End - stream.Position == 12:
					reader.ReadInt32();
					entry.YawSpinRate = reader.ReadInt32() * (MathF.Tau / 65536);
					break;
				case "NipLidMesh": entry.NipLid = Reference(); break;
				case "NipBottomMesh": entry.NipDish = Reference(); break;
				case "bRunToDesire": entry.RunToDesire = tag.BoolValue; break;
				case "DesireMarkerClass": entry.DesireMarker = Reference(); break;
				case "projalertclass": entry.ProjectileAlert = Reference(); break;
				case "NoHitMarkerMade": entry.NoHitMarker = Reference(); break;
				case "AmountToAdd" when tag.Type == 4: entry.AmountToAdd = reader.ReadSingle(); break;
				case "NotifyTime": entry.NotifyTime = reader.ReadInt32(); break;
				case "bNoHudReticle": entry.NoHudReticle = tag.BoolValue; break;
				case "bNoHudReticleReload": entry.NoHudReticleReload = tag.BoolValue; break;
				case "bAllowMovement": entry.AllowMovement = tag.BoolValue; break;
				case "bEdible": entry.Edible = tag.BoolValue; break;
				case "PowerupName": entry.Title = reader.ReadName(); break;
				case "Icon" when tag.Type == 5 && entry.Parent is "Postal2Game/P2PowerupInv" or "Postal2Game/OwnedInv": entry.Icon = Reference(); break;
				case "DrinkSound" when tag.Type == 5: entry.DrinkSound = Reference(); break;
				case "RecognitionDist": entry.RecognitionDist = reader.ReadSingle(); break;
				case "bBumpStartsFight": entry.BumpStartsFight = tag.BoolValue; break;
				case "bMeleeWeapon": entry.MeleeWeapon = tag.BoolValue; break;
				case "bWeaponIsGross": entry.Gross = tag.BoolValue; break;
				case "firingstyle" when tag.Type == 1: entry.FiringStyle = reader.ReadByte(); break;
				case "ViolenceRank": entry.ViolenceRank = reader.ReadByte(); break;
				case "AIRating": entry.AiRating = reader.ReadSingle(); break;
				case "InventoryGroup": entry.Group = reader.ReadByte(); break;
				case "AmmoName": entry.Ammo = Reference(); break;
				case "DropClass" when tag.Type == 5:
				case "AltFireProjClass" when tag.Type == 5: entry.AlternateProjectile = Reference(); break;
				case "FireExplosionClass" when tag.Type == 5:
				case "explclass" when tag.Type == 5: entry.ExplosionClass = Reference(); break;
				case "SeekAdjust" when tag.Type == 10: entry.SeekAdjust = reader.ReadVector(); break;
				case "AccSeekMag": entry.SeekThrust = reader.ReadSingle(); break;
				case "StartTime" when tag.Type == 4: entry.SeekStart = reader.ReadSingle(); break;
				case "UpdateTime" when tag.Type == 4: entry.SeekInterval = reader.ReadSingle(); break;
				case "SeekRandFreq": entry.SeekRandomChance = reader.ReadSingle(); break;
				case "SeekRandMag": entry.SeekRandomMagnitude = reader.ReadSingle(); break;
				case "StartSound" when tag.Type == 5: entry.StartSound = Reference(); break;
				case "throwclass" when tag.Type == 5:
				case "ProjClass" when tag.Type == 5:
				case "FireProjClass" when tag.Type == 5:
				case "ProjectileClass" when tag.Type == 5: entry.Projectile = Reference(); break;
				case "speed" when tag.Type == 4: entry.ProjectileSpeed = reader.ReadSingle(); break;
				case "MaxSpeed" when tag.Type == 4: entry.ProjectileMaxSpeed = reader.ReadSingle(); break;
				case "Damage" when tag.Type == 4: entry.ProjectileDamage = reader.ReadSingle(); break;
				case "DamageDistMag": entry.CloudRadius = reader.ReadSingle(); break;
				case "DamageRadius" when tag.Type == 4: entry.ProjectileDamageRadius = reader.ReadSingle(); break;
				case "DamageMP" when tag.Type == 4: entry.MultiplayerDamage = reader.ReadSingle(); break;
				case "TraceAccuracy" when tag.Type == 4: entry.TraceAccuracy = reader.ReadSingle(); break;
				case "WritingSound": entry.WritingSound = Reference(); break;
				case "MoneyReceivedLittle": entry.SingleCoin = Reference(); break;
				case "MoneyReceivedLots": entry.MultipleCoins = Reference(); break;
				case "ProgressBarColor" when tag.Type == 10 && entry.Parent == "Inventory/HandsWeapon":
					uint argb = reader.ReadUInt32();
					entry.ChargeColor = new Color32( (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, (byte)(argb >> 24) );
					break;
				case "ActorCheckDistance": entry.GrabReach = reader.ReadSingle(); break;
				case "RagdollSpringConstant": entry.RagdollSpring = reader.ReadSingle(); break;
				case "RagdollThrowVelocity": entry.RagdollVelocity = reader.ReadSingle(); break;
				case "RagdollThrowDuration": entry.RagdollDuration = reader.ReadSingle(); break;
				case "KActorThrowDuration": entry.PropThrowDuration = reader.ReadSingle(); break;
				case "ActorPolicies" when tag.Type == 9 && entry.Parent == "Inventory/HandsWeapon":
					for ( int n = reader.ReadIndex(); n > 0 && stream.Position < tag.End; n-- )
					{
						string actor = null;
						float distance = 0, velocity = 0;
						while ( reader.ReadTag( tag, out var field ) )
						{
							if ( field.Name == "ActorClass" ) actor = Reference();
							if ( field.Name == "HoldDistance" ) distance = reader.ReadSingle();
							if ( field.Name == "ThrowVelocity" ) velocity = reader.ReadSingle();
							stream.Position = field.End;
						}
						if ( actor == "Engine/KActor" ) (entry.PropHoldDistance, entry.PropThrowVelocity) = (distance, velocity);
						if ( actor == "Postal2Game/P2Pawn" ) entry.RagdollDistance = distance;
					}
					break;
				case "DonationTable" when tag.Type == 9:
					for ( int n = reader.ReadIndex(); n > 0 && stream.Position < tag.End; n-- )
					{
						string pawn = null;
						Vector2 range = default;
						while ( reader.ReadTag( tag, out var field ) )
						{
							if ( field.Name == "PawnClass" ) pawn = reader.ReadObjectName();
							if ( field.Name == "MoneyGiven" ) range = reader.ReadRange( field );
							stream.Position = field.End;
						}
						if ( pawn == "P2MoCapPawn" ) entry.Donation = range;
					}
					break;
				case "PhotoGestureEndDelay": entry.PhotoEndDelay = reader.ReadRange( tag ); break;
				case "AskRadius": entry.AskRadius = reader.ReadSingle(); break;
				case "TraceDist": entry.TraceDistance = reader.ReadSingle(); break;
				case "FireEffectSizeMod": entry.FlameGrowth = reader.ReadSingle(); break;
				case "FireEffectsClass" when tag.Type == 5:
				case "WakeEffectClass" when tag.Type == 5: entry.WakeClass = Reference(); break;
				case "MolotovFuse":
				case "DynamiteFuse" when tag.Type == 5: entry.FuseSound = Reference(); break;
				case "FlyingSound" when tag.Type == 5: entry.FlightSound = Reference(); break;
				case "FlySoundTime": entry.FlightSoundInterval = reader.ReadSingle(); break;
				case "DamageTypeInflicted" when tag.Type == 5: entry.PrimaryDamageType = Reference(); break;
				case "BodyDamage" when tag.Type == 5: entry.BodyDamageType = Reference(); break;
				case "AltDamageTypeInflicted" when tag.Type == 5: entry.AlternateDamageType = Reference(); break;
				case "MyDamageType": entry.DamageType = Reference(); break;
				case "Health" when tag.Type == 4: entry.FireHealth = reader.ReadSingle(); break;
				case "Quantity" when tag.Type == 4: entry.FluidQuantity = reader.ReadSingle(); break;
				case "Health" when tag.Type == 2: entry.ProjectileHealth = reader.ReadInt32(); break;
				case "Mass" when tag.Type == 4: entry.Mass = reader.ReadSingle(); break;
				case "VelDampen" when tag.Type == 4: entry.Rebound = reader.ReadSingle(); break;
				case "StartSpinMag": entry.Spin = reader.ReadSingle(); break;
				case "WeaponSpeedPrep": entry.StreamPrep = reader.ReadSingle(); break;
				case "WeaponSpeedEnd": entry.StreamEnd = reader.ReadSingle(); break;
				case "ShockerHit": entry.ImpactSound = Reference(); break;
				case "AmmoGainRate": entry.RechargeRate = reader.ReadSingle(); break;
				case "ThrowMod" when tag.Type == 4: entry.ThrowMod = reader.ReadSingle(); break;
				case "AmmoUseRate": entry.FuelRate = reader.ReadSingle(); break;
				case "BurningSound": entry.LoopSound = Reference(); break;
				case "FuelingSound":
				case "CatStartFlying":
				case "RocketLaunch": entry.StartSound = Reference(); break;
				case "CatFlying":
				case "RocketFlying": entry.FlightSound = Reference(); break;
				case "SeekingChargeMultiplier": entry.SeekerFuelMultiplier = reader.ReadInt32(); break;
				case "TradSwitchSound": entry.TraditionalSound = Reference(); break;
				case "NewSwitchSound": entry.ModernSound = Reference(); break;
				case "SeekerSound": entry.SeekerSound = Reference(); break;
				case "TargetRadius" when tag.Type == 4: entry.SeekRadius = reader.ReadSingle(); break;
				case "SeekReadjustFreq": entry.SeekInterval = reader.ReadSingle(); break;
				case "ReadjustSpeed": entry.SeekTurn = reader.ReadSingle(); break;
				case "SeekingAccelerationMag": entry.SeekThrust = reader.ReadSingle(); break;
				case "GravAccZ": entry.SeekGravity = reader.ReadSingle(); break;
				case "InitialAmmoCost": entry.InitialFuel = reader.ReadSingle(); break;
				case "BlastOffVelMag": entry.BlastOffSpeed = reader.ReadSingle(); break;
				case "ForwardAccelerationMag": entry.Thrust = reader.ReadSingle(); break;
				case "DefaultFuelTime": entry.DefaultFuel = reader.ReadSingle(); break;
				case "FallAfterNoFuelTime": entry.FallTime = reader.ReadSingle(); break;
				case "DeltaTimeForHit": entry.HitInterval = reader.ReadSingle(); break;
				case "SpinUpTime" when tag.Type == 4: entry.SpinUp = reader.ReadSingle(); break;
				case "SpinDownTime" when tag.Type == 4: entry.SpinDown = reader.ReadSingle(); break;
				case "WeedMesh": entry.WeedMesh = Reference(); break;
				case "WeedHitEmitter": entry.WeedEmitter = Reference(); break;
				case "WeedHitSound": entry.WeedSound = Reference(); break;
				case "soundStart" when tag.Type == 5: entry.StartSound = Reference(); break;
				case "BuzzingSound":
				case "IdleSound" when tag.Type == 5: entry.IdleSound = Reference(); break;
				case "soundLoop1" when tag.Type == 5: entry.LoopSound = Reference(); break;
				case "soundEnd" when tag.Type == 5: entry.EndSound = Reference(); break;
				case "bArmed": entry.Armed = tag.BoolValue; break;
				case "MinChargeTime": entry.MinChargeTime = reader.ReadSingle(); break;
				case "MinTossTime": entry.MinTossTime = reader.ReadSingle(); break;
				case "FirstBounceSpinMag": entry.BounceSpin = reader.ReadSingle(); break;
				case "RotDampen": entry.SpinDamping = reader.ReadSingle(); break;
				case "CowHeadBounce":
				case "NapalmBounce":
				case "GrenadeBounce": entry.BounceSound = Reference(); break;
				case "MinExtraSoundSpeed": entry.MinimumRepeatSoundSpeed = reader.ReadSingle(); break;
				case "MinSpeedForSelfDamage": entry.MinimumSelfDamageSpeed = reader.ReadSingle(); break;
				case "BurnSkin" when tag.Type == 5: entry.BurnSkin = Reference(); break;
				case "FireClass" when tag.Type == 5: entry.TrailFire = Reference(); break;
				case "DistToParticleRatio": entry.ParticleSpacing = reader.ReadSingle(); break;
				case "DefCollRadius": entry.FireRadius = reader.ReadSingle(); break;
				case "DefCollHeight": entry.FireHeight = reader.ReadSingle(); break;
				case "StarterClass" when tag.Type == 5: entry.TrailStarter = Reference(); break;
				case "velmag" when tag.Type == 4: entry.VelocityMagnitude = reader.ReadSingle(); break;
				case "VelMax" when tag.Type == 4: entry.ImpactSpeed = reader.ReadSingle(); break;
				case "timemax" when tag.Type == 4: entry.PuffTimeMax = reader.ReadSingle(); break;
				case "timediv" when tag.Type == 4: entry.PuffTimeDivisor = reader.ReadSingle(); break;
				case "timeminratio" when tag.Type == 4: entry.PuffMinLifeRatio = reader.ReadSingle(); break;
				case "mysparkclass" when tag.Type == 5: entry.SparkClass = Reference(); break;
				case "mysmokeclass" when tag.Type == 5: entry.SmokeClass = Reference(); break;
				case "mydirtclass" when tag.Type == 5: entry.DirtClass = Reference(); break;
				case "splatmakerclass" when tag.Type == 5: entry.SplatMaker = Reference(); break;
				case "mysplatclass" when tag.Type == 5: entry.SplatClass = Reference(); break;
				case "RandSpark": entry.SparkChance = reader.ReadSingle(); break;
				case "RandDirt": entry.DirtChance = reader.ReadSingle(); break;
				case "RandSmokeSound": entry.WallSoundChance = reader.ReadSingle(); break;
				case "RandSparkSound": entry.RicochetChance = reader.ReadSingle(); break;
				case "WallHit" when tag.Type == 5 && name == "BaseFX": (entry.WallSounds ??= new string[2])[tag.ArrayIndex] = Reference(); break;
				case "Lifetime" when tag.Type == 4: entry.Lifetime = reader.ReadSingle(); break;
				case "MaxTraceDistance" when tag.Type == 2: entry.ProjectorDepth = reader.ReadInt32(); break;
				case "sizerange": entry.SplatSizeRange = reader.ReadSingle(); break;
				case "sizestart": entry.SplatSizeStart = reader.ReadSingle(); break;
				case "TexSprites" when name == "AWEffects" && tag.Type == 5:
				case "BloodSprites" when tag.Type == 5:
				case "ProjTexture" when tag.Type == 5:
					string path = MaterialPath();
					if ( tag.Name != "ProjTexture" )
					{
						if ( (entry.BloodSprites?.Length ?? 0) <= tag.ArrayIndex ) Array.Resize( ref entry.BloodSprites, tag.ArrayIndex + 1 );
						entry.BloodSprites[tag.ArrayIndex] = path;
					}
					else entry.ProjectedMaterial = path;
					break;
				case "RicHit" when tag.Type == 5: (entry.Ricochets ??= new string[2])[tag.ArrayIndex] = Reference(); break;
				case "TrailClass" when tag.Type == 5: entry.FluidTrail = Reference(); break;
				case "QuantityPerHit": entry.PuddleRate = reader.ReadSingle(); break;
				case "StartingTime" when tag.Type == 4: entry.FlowDelay = reader.ReadSingle(); break;
				case "TimeToMakePuddle": entry.PuddleDelay = reader.ReadSingle(); break;
				case "RadMax": entry.MaxPuddleRadius = reader.ReadSingle(); break;
				case "bCanBeDamaged": entry.FlammableFluid = tag.BoolValue; break;
				case "bAllowPuddleRipples": entry.AllowPuddleRipples = tag.BoolValue; break;
				case "RippleClass" when tag.Type == 5: entry.RippleClass = Reference(); break;
				case "PuddleClass" when tag.Type == 5: entry.PuddleClass = Reference(); break;
				case "UseColRad":
				case "UseColRadius": entry.FluidRadius = reader.ReadSingle(); break;
				case "ArcMax" when tag.Type == 2: entry.ArcSamples = reader.ReadInt32(); break;
				case "SteamSound" when tag.Type == 5: entry.SteamSound = Reference(); break;
				case "PlayTime" when tag.Type == 4: entry.PlayTime = reader.ReadSingle(); break;
				case "FinishUpTime" when tag.Type == 4: entry.FinishTime = reader.ReadSingle(); break;
				case "SplashClass" when tag.Type == 5: entry.SplashClass = Reference(); break;
				case "SpawnDripTime": entry.DripInterval = reader.ReadSingle(); break;
				case "InitialPourSpeed": entry.PourSpeed = reader.ReadSingle(); break;
				case "InitialSpeedZPlus": entry.PourLift = reader.ReadSingle(); break;
				case "SpeedVariance" when tag.Type == 4: entry.PourVariance = reader.ReadSingle(); break;
				case "MinSpeedForBounce": entry.MinimumBounceSpeed = reader.ReadSingle(); break;
				case "DetonateTime": entry.Fuse = reader.ReadSingle(); break;
				case "ExplosionMarkerMade": entry.ExplosionMarker = Reference(); break;
				case "DelayToNotifyTime": entry.BlastNotifyDelay = reader.ReadSingle(); break;
				case "DelayToHurtTime": entry.BlastDelay = reader.ReadSingle(); break;
				case "GasRadius": entry.GasRadius = reader.ReadSingle(); break;
				case "GasDamage": entry.GasDamage = reader.ReadSingle(); break;
				case "ExplosionRadius": entry.BlastRadius = reader.ReadSingle(); break;
				case "MaxSafeBounceSpeed": entry.SafeBounceSpeed = reader.ReadSingle(); break;
				case "breakclass": entry.BreakEffect = Reference(); break;
				case "SpawnClass" when tag.Type == 5:
				case "puddclass": entry.PuddleEffect = Reference(); break;
				case "CheckTime" when tag.Type == 4: entry.CheckTime = reader.ReadSingle(); break;
				case "FirePuddleTime": entry.PuddleTime = reader.ReadSingle(); break;
				case "UseRadius": entry.UseRadius = reader.ReadSingle(); break;
				case "GrowTime": entry.GrowTime = reader.ReadSingle(); break;
				case "BallHeight": entry.BallHeight = reader.ReadSingle(); break;
				case "ballclass": entry.FireballEffect = Reference(); break;
				case "pillclass": entry.PillarEffect = Reference(); break;
				case "ExplosionDamage": entry.BlastDamage = reader.ReadSingle(); break;
				case "ExplosionMag": entry.BlastForce = reader.ReadSingle(); break;
				case "FlashbangFill": entry.FlashFill = Reference(); break;
				case "FlashbangOverlay": entry.FlashOverlay = Reference(); break;
				case "FlashbangRing": entry.FlashRing = Reference(); break;
				case "ExplodeSound" when tag.Type == 5:
				case "FlashExplodeSound":
				case "ExplodingSound":
				case "GrenadeExplodeAir": entry.BlastAirSound = Reference(); break;
				case "GrenadeExplodeGround": entry.BlastGroundSound = Reference(); break;
				case "UpRatio": entry.UpRatio = reader.ReadSingle(); break;
				case "FallAcc": entry.FallAcceleration = reader.ReadSingle(); break;
				case "FlyTimeInterval": entry.FlightInterval = reader.ReadSingle(); break;
				case "SeekThrowerTime": entry.SeekInterval = reader.ReadSingle(); break;
				case "ReturnMag": entry.ReturnAcceleration = reader.ReadSingle(); break;
				case "ReturnRatio": entry.ReturnRatio = reader.ReadSingle(); break;
				case "ReturnRatioMax": entry.MaxReturnRatio = reader.ReadSingle(); break;
				case "FlyTimesLeft": entry.FlightIntervals = reader.ReadInt32(); break;
				case "TossZ": entry.TossZ = reader.ReadSingle(); break;
				case "MomentumTransfer": entry.MomentumTransfer = reader.ReadSingle(); break;
				case "CollisionRadius": entry.ProjectileRadius = reader.ReadSingle(); break;
				case "CollisionHeight" when tag.Type == 4: entry.ProjectileHeight = reader.ReadSingle(); break;
				case "BounceMax" when tag.Type == 2: entry.BounceLimit = reader.ReadInt32(); break;
				case "BumpReadjustFreq": entry.BounceInterval = reader.ReadSingle(); break;
				case "VelDampenThink": entry.RecoveryDamping = reader.ReadSingle(); break;
				case "JumpstartMag": entry.JumpSpeed = reader.ReadSingle(); break;
				case "BouncingSound":
				case "BounceSound" when tag.Type == 5:
				case "RocketBounce": entry.BounceSound = Reference(); break;
				case "BounceMax" when tag.Type == 1: entry.BounceLimit = reader.ReadByte(); break;
				case "Velocity" when tag.Type == 10: entry.Velocity = reader.ReadVector(); break;
				case "Acc" when tag.Type == 10:
				case "Acceleration": entry.Acceleration = reader.ReadVector(); break;
				case "FireRotator": entry.PourRotation = ReadRotation(); break;
				case "FireOffset": entry.FireOffset = reader.ReadVector(); break;
				case "AltFireOffset": entry.AltFireOffset = reader.ReadVector(); break;
				case "WeaponSpeedShoot1MP": entry.PrimarySpeedMP = reader.ReadSingle(); break;
				case "WeaponSpeedShoot2MP": entry.AlternateSpeedMP = reader.ReadSingle(); break;
				case "ChargeDistRatio": entry.ChargeDistanceRatio = reader.ReadSingle(); break;
				case "AimError": entry.AimError = reader.ReadSingle(); break;
				case "ChargeTimeMaxAI": entry.MaxAimCharge = reader.ReadSingle(); break;
				case "ChargeTimeMinAI": entry.MinAimCharge = reader.ReadSingle(); break;
				case "ChargeTimeModifier": entry.ChargeModifier = reader.ReadSingle(); break;
				case "ScissorsWallStick": entry.WallHit = Reference(); break;
				case "ScissorsBodyStick": entry.BodyHit = Reference(); break;
				case "HitEffect" when tag.Type == 5: entry.HitEffect = Reference(); break;
				case "LightBrightness" when tag.Type == 4: entry.Light.Brightness = reader.ReadSingle(); break;
				case "LightRadius" when tag.Type == 4: entry.Light.Radius = reader.ReadSingle(); break;
				case "LightHue": entry.Light.Hue = reader.ReadByte(); break;
				case "LightSaturation": entry.Light.Saturation = reader.ReadByte(); break;
				case "FadeTime": entry.FadeTime = reader.ReadSingle(); break;
				case "WaitAfterFadeTime": entry.WaitAfterFadeTime = reader.ReadSingle(); break;
				case "SplashingSound" when tag.Type == 5: entry.SplashingSound = Reference(); break;
				case "spewtime" when tag.Type == 4: entry.SpewTime = reader.ReadSingle(); break;
				case "ImpactRatio": entry.ImpactRatio = reader.ReadSingle(); break;
				case "LifeSpan": entry.LifeSpan = reader.ReadSingle(); break;
				case "MomentumHitMag": entry.Momentum = reader.ReadSingle(); break;
				case "DisplayFOV": entry.DisplayFov = reader.ReadSingle(); break;
				case "BotHit":
				case "FootKickWall":
				case "BatonHit":
				case "WallHitSound" when tag.Type == 5:
				case "ScissorsBounce" when tag.Type == 5:
				case "scythehitwall":
				case "SledgeHitWall":
				case "MacheteHitWall":
				case "machetehitwall":
				case "PunchWall":
				case "SignHitWall":
				case "BatCrack":
				case "ShovelHitWall": entry.ImpactSound = Reference(); break;
				case "FleshHit" when package.Names[entry.Export.Object.Name] is "PistolBulletAmmoInv" or "MachineGunBulletAmmoInv" or "ShotGunBulletAmmoInv" or "NineAmmoInv":
					(entry.BodySounds ??= new string[4])[tag.ArrayIndex] = Reference(); break;
				case "FleshHit":
				case "ScytheHitBody":
				case "SledgeHitBody":
				case "MacheteHitBody":
				case "BatSmash":
				case "ShovelHitBody": entry.BodySound = Reference(); break;
				case "SignHitBody": entry.SignHitBody = Reference(); break;
				case "SignStab":
				case "ShovelStab": entry.StabSound = Reference(); break;
				case "PunchSounds": entry.PunchSounds = reader.ReadArray( tag, Reference ); break;
				case "HitWallSound" when tag.Type == 5: entry.ImpactSound = Reference(); break;
				case "BodySound" when tag.Type == 9: entry.BodySounds = reader.ReadArray( tag, Reference ); break;
				case "DamageJab": entry.Jab = reader.ReadInt32(); break;
				case "DamageUppercut": entry.Uppercut = reader.ReadInt32(); break;
				case "DamageDownward": entry.Downward = reader.ReadInt32(); break;
				case "NonLethalDamageBoost": entry.PlayerPunchScale = reader.ReadSingle(); break;
				case "MaxAmmo": entry.MaxAmmo = reader.ReadInt32(); break;
				case "MaxAmmoMP": entry.MaxAmmoMP = reader.ReadInt32(); break;
				case "PickupAmmoCount": entry.PickupAmmoCount = reader.ReadInt32(); break;
				case "DeadNPCAmmoGiveRange": entry.DeadNpcAmmo = reader.ReadRange( tag ); break;
				case "MPAmmoGiveCount": entry.MultiplayerAmmoGiveCount = reader.ReadInt32(); break;
				case "AmmoAmount" when tag.Type == 2: entry.AmmoAmount = reader.ReadInt32(); break;
				case "MPAmmoAmount": entry.MultiplayerAmmoAmount = reader.ReadInt32(); break;
				case "AmmoGiveCount": entry.AmmoGiveCount = reader.ReadInt32(); break;
				case "bReloadableWeaponPickup": entry.ReloadablePickup = tag.BoolValue; break;
				case "DamageAmount" when tag.Type == 4: entry.Damage = reader.ReadSingle(); break;
				case "DamageAmountMP" when tag.Type == 4: entry.MultiplayerDamage = reader.ReadSingle(); break;
				case "StabHit": entry.BackstabSound = Reference(); break;
				case "StabDamageAmount" when tag.Type == 4: entry.StabDamage = reader.ReadSingle(); break;
				case "AltDamageAmount" when tag.Type == 4: entry.AltDamage = reader.ReadSingle(); break;
				case "ExecutingDamageMultiplier" when tag.Type == 4: entry.ExecutionDamageMultiplier = reader.ReadSingle(); break;
				case "OverrideHUDIcon": entry.Icon = Reference(); break;
				case "Texture": entry.Texture = Reference(); break;
				case "cocksound": NotifySound( "Notify_Cock" ); break;
				case "WeaponFirePitchStart": entry.FirePitchStart = reader.ReadSingle(); break;
				case "WeaponFirePitchRand": entry.FirePitchRand = reader.ReadSingle(); break;
				case "SqueakSound":
					var squeak = Reference();
					(entry.NotifySounds ??= new())["Notify_WMDSqueak"] = new( squeak, 1.96f, 2.04f );
					entry.NotifySounds["Notify_WMDSqueak2"] = new( squeak, 1.46f, 1.54f );
					break;
				case "CanisterSound": NotifySound( "Notify_CanisterSound" ); break;
				case "HandleSound": NotifySound( "Notify_HandleSound" ); break;
				case "SlideBackSound": NotifySound( "Notify_SlideBack" ); break;
				case "SlideSnapSound": NotifySound( "Notify_SlideSnap" ); break;
				case "PullCordSound1": NotifySound( "Notify_PlayPullCord1" ); break;
				case "PullCordSound2": NotifySound( "Notify_PlayPullCord2" ); break;
				case "PrepStartSound": NotifySound( "Notify_PlayPrepStart" ); break;
				case "PrepEndSound": NotifySound( "Notify_PlayPrepEnd" ); break;
				case "InventoryType": entry.Inventory = Reference(); break;
				case "Mesh": entry.Mesh = Reference(); break;
				case "FreezeFrame" when tag.Type == 4: entry.FreezeFrame = reader.ReadSingle(); break;
				case "DrawType": entry.DrawType = reader.ReadByte(); break;
				case "DrawScale": entry.Scale = reader.ReadSingle(); break;
				case "DrawScale3D": entry.Scale3D = reader.ReadVector(); break;
				case "ThirdPersonRelativeLocation": entry.WorldOffset = reader.ReadVector(); break;
				case "ThirdPersonRelativeRotation": entry.WorldRotation = ReadRotation(); break;
				case "animdelay" when tag.Type == 4: entry.AttachmentDelay = reader.ReadSingle(); break;
				case "AnimSpeed" when tag.Type == 4: entry.AttachmentSpeed = reader.ReadSingle(); break;
				case "MuzzleFlashClass": entry.WorldFlash = Reference(); break;
				case "MuzzleOffset" when tag.Type == 10 || tag.Type == 11: entry.WorldMuzzleOffset = reader.ReadVector(); break;
				case "bCanThrow": entry.CanDrop = tag.BoolValue; break;
				case "bCanThrowMP": entry.CanDropMultiplayer = tag.BoolValue; break;
				case "bDisableDualWielding": entry.DisableDualWielding = tag.BoolValue; break;
				case "bThreeStageFire": entry.ThreeStageFire = tag.BoolValue; break;
				case "LeftWeaponOverrideClass": entry.LeftWeaponClass = Reference(); break;
				case "bAttachCat": entry.AttachCat = tag.BoolValue; break;
				case "StartShotsWithCat": entry.CatShots = reader.ReadInt32(); break;
				case "CatBoneName": entry.CatBone = reader.ReadObjectName(); break;
				case "CatFireSound": entry.CatFireSound = Reference(); break;
				case "CatRelativeLocation": entry.CatOffset = reader.ReadVector(); break;
				case "CatRelativeRotation": entry.CatRotation = ReadRotation(); break;
				case "CatScale": entry.CatScale = reader.ReadSingle(); break;
				case "CatGrenadeClass": entry.CatGrenadeClass = Reference(); break;
				case "GroundSpeed" when tag.Type == 4: entry.GroundSpeed = reader.ReadSingle(); break;
				case "AccelRate" when tag.Type == 4: entry.AccelRate = reader.ReadSingle(); break;
				case "Thrown" when tag.Type == 5: entry.ThrownSound = Reference(); break;
				case "CatSilencerClass": entry.CatSilencerClass = Reference(); break;
				case "CatRocketClass": entry.CatRocketClass = Reference(); break;
				case "MaxBounces" when tag.Type == 2: entry.MaxBounces = reader.ReadInt32(); break;
				case "CatOffset": entry.WorldCatOffset = reader.ReadVector(); break;
				case "CatIdleAnim": entry.CatIdle = package.Names[reader.ReadIndex()]; break;
				case "CatFireAnim": entry.CatFire = package.Names[reader.ReadIndex()]; break;
				case "CatSkin": entry.CatSkin = Reference(); break;
				case "CatViolateSound": entry.CatAttachSound = Reference(); break;
				case "MuzzleRotationOffset": entry.WorldMuzzleRotation = ReadRotation(); break;
				case "PlayerViewOffset": entry.ViewOffset = reader.ReadVector(); break;
				case "FireMode" when tag.Type == 1: entry.FireMode = reader.ReadByte(); break;
				case "SwitchAnims" when tag.Type == 9: entry.SwitchAnims = reader.ReadArray( tag, reader.ReadObjectName ); break;
				case "FireAnims" when tag.Type == 9: entry.FireAnims = reader.ReadArray( tag, reader.ReadObjectName ); break;
				case "ReloadAnims" when tag.Type == 9: entry.ReloadAnims = reader.ReadArray( tag, reader.ReadObjectName ); break;
				case "WeaponSpeedSwitch": entry.SwitchSpeed = reader.ReadSingle(); break;
				case "PrepFireAnim": entry.FirePrep = reader.ReadObjectName(); break;
				case "NoAmmoChangeState": entry.EmptyState = reader.ReadObjectName(); break;
				case "LoopFireAnim": entry.FireLoop = reader.ReadObjectName(); break;
				case "EndFireAnim": entry.FireEnd = reader.ReadObjectName(); break;
				case "WeaponSpeedPrepFire": entry.PrepSpeed = reader.ReadSingle(); break;
				case "WeaponSpeedWait": entry.BladeWaitSpeed = reader.ReadSingle(); break;
				case "WeaponSpeedWaitRand": entry.BladeWaitVariation = reader.ReadSingle(); break;
				case "WeaponSpeedCatch": entry.BladeCatchSpeed = reader.ReadSingle(); break;
				case "WeaponCatchSound": entry.CatchSound = Reference(); break;
				case "WeaponSpeedLoopFire": entry.LoopSpeed = reader.ReadSingle(); break;
				case "WeaponSpeedEndFire": entry.EndSpeed = reader.ReadSingle(); break;
				case "WeaponSpeedPullBackRand": entry.PrepVariation = reader.ReadSingle(); break;
				case "WeaponSpeedPullBackSwing": entry.SwingPrepSpeed = reader.ReadSingle(); break;
				case "WeaponSpeedHolster": entry.HolsterSpeed = reader.ReadSingle(); break;
				case "WeaponSpeedPullBackThrow": entry.ThrowPrepSpeed = reader.ReadSingle(); break;
				case "WeaponSpeedThrowIdle": entry.ThrowIdleSpeed = reader.ReadSingle(); break;
				case "WeaponSpeedReload": entry.ReloadSpeed = reader.ReadSingle(); break;
				case "FiringWaitTime": entry.RefireWait = reader.ReadSingle(); break;
				case "WeaponSpeedBurst": entry.BurstSpeed = reader.ReadSingle(); break;
				case "TraceAccuracyBurst": entry.BurstAccuracy = reader.ReadSingle(); break;
				case "TraceAccuracySemi": entry.SemiAccuracy = reader.ReadSingle(); break;
				case "TraceAccuracyAuto": entry.AutoAccuracy = reader.ReadSingle(); break;
				case "HolsterSound": entry.HolsterSound = Reference(); break;
				case "SelectSound": entry.SelectSound = Reference(); break;
				case "FireSound" when tag.Type == 5: entry.FireSound = Reference(); break;
				case "AltFireSound" when tag.Type == 5: entry.AltFireSound = Reference(); break;
				case "MFClass" when tag.ArrayIndex == 0: entry.FlashClass = Reference(); break;
				case "BloodMFClass": entry.BloodFlashClass = Reference(); break;
				case "MFBoneName": entry.Muzzle = reader.ReadObjectName(); break;
				case "MFRelativeRotation": entry.ViewMuzzleRotation = ReadRotation(); break;
				case "sparkoffset":
				case "MFRelativeLocation": entry.MuzzleOffset = reader.ReadVector(); break;
				case "MFSizeRange" when tag.ArrayIndex == 0: entry.FlashSize = reader.ReadRange( tag ); break;
				case "MFScale" when tag.ArrayIndex == 0: entry.FlashScale = reader.ReadRange( tag ); break;
				case "MFLifetime" when tag.ArrayIndex == 0: entry.FlashLife = reader.ReadRange( tag ); break;
				case "ReloadCount" when tag.Type == 1: entry.ReloadCount = reader.ReadByte(); break;
				case "IdleAnims" when tag.Type == 9: entry.IdleAnims = reader.ReadArray( tag, reader.ReadObjectName ); break;
				case "SelectAnims" when tag.Type == 9: entry.SelectAnims = reader.ReadArray( tag, reader.ReadObjectName ); break;
				case "WeaponSpeedAltIdle": entry.AltIdleSpeed = reader.ReadSingle(); break;
				case "WeaponSpeedIdle": entry.IdleSpeed = reader.ReadSingle(); break;
				case "WeaponSpeedShoot1": entry.PrimarySpeed = reader.ReadSingle(); break;
				case "WeaponSpeedShoot1Rand": entry.SpeedVariation = reader.ReadSingle(); break;
				case "WeaponSpeedShoot2": entry.AlternateSpeed = reader.ReadSingle(); break;
				case "WeaponSpeedShoot2Rand": entry.RightSpeedVariation = reader.ReadSingle(); break;
				case "WeaponSpeedCharge": entry.ChargeSpeed = reader.ReadSingle(); break;
				case "WeaponSpeedChargeIntro": entry.ChargeIntroSpeed = reader.ReadSingle(); break;
				case "StartFrame" when tag.Type == 4: entry.ReleaseFrame = reader.ReadSingle(); break;
				case "MaxDamageAmount" when tag.Type == 4: entry.ChargedDamage = reader.ReadSingle(); break;
				case "PercentToShrinkTarget": entry.ShrinkScale = reader.ReadSingle(); break;
				case "TimeToShrinkTarget": entry.ShrinkDuration = reader.ReadSingle(); break;
				case "AlertRadiusAlt" when tag.Type == 4: entry.AlertRadiusAlt = reader.ReadSingle(); break;
				case "AlertRadius" when tag.Type == 4: entry.AlertRadius = reader.ReadSingle(); break;
				case "PlayerMeleeDist": entry.PlayerReach = reader.ReadSingle(); break;
				case "NPCMeleeDist": entry.NpcReach = reader.ReadSingle(); break;
				case "WeaponSpeedLoad": entry.DrawSpeed = reader.ReadSingle(); break;
				case "BloodSkins" when tag.Type == 9:
				case "BloodTextures": entry.BloodSkins = Base.SkinLoader.Read( reader, tag, package, name ); break;
				case "BloodSkins2" when tag.Type == 9: entry.ChainSkins = Base.SkinLoader.Read( reader, tag, package, name ); break;
				case "BloodSkinIndex": entry.BloodSlot = reader.ReadInt32(); break;
				case "FistsBloodTextures": entry.HandBloodSkins = Base.SkinLoader.Read( reader, tag, package, name ); break;
				case "FistBloodSkinIndex": entry.HandBloodSlot = reader.ReadInt32(); break;
				case "ThirdPersonBloodSkinIndex": entry.WorldBloodSlot = reader.ReadInt32(); break;
				case "HackLegFreq": entry.HackLegChance = reader.ReadSingle(); break;
				case "SeverDamageAmt": entry.SeverDamage = reader.ReadSingle(); break;
				case "DervishSeverClass": entry.DervishSeverClass = Reference(); break;
				case "DervishDamageAmt": entry.DervishDamage = reader.ReadSingle(); break;
				case "TotalAttachTime": entry.DervishAttachTime = reader.ReadSingle(); break;
				case "DervishAccel": entry.DervishAccel = reader.ReadSingle(); break;
				case "DervishGroundSpeed": entry.DervishGroundSpeed = reader.ReadSingle(); break;
				case "DervishEndRadius": entry.DervishEndRadius = reader.ReadSingle(); break;
				case "DustClass": entry.DustClass = Reference(); break;
				case "BloodMistClass": entry.BloodMistClass = Reference(); break;
				case "DervishEndSound": entry.DervishEndSound = Reference(); break;
				case "DervishMoveSound": entry.DervishMoveSound = Reference(); break;
				case "DervishAttackSound": entry.DervishAttackSound = Reference(); break;
				case "DervishRadius": entry.DervishSoundRadius = reader.ReadSingle(); break;
				case "DervishMesh": entry.DervishMesh = Reference(); break;
				case "DervishTimeMax": entry.DervishTimeMax = reader.ReadSingle(); break;
				case "CatSkins": entry.CatSkins = Base.SkinLoader.Read( reader, tag, package, name ); break;
				case "Skins": entry.Skins = Base.SkinLoader.Read( reader, tag, package, name ); break;
				case "StaticMesh": entry.Model = Reference(); break;
				case "SwitchSound" when tag.Type == 5: entry.ModeSwitchSound = Reference(); break;
				case "CurrentColor" when tag.Type == 5: entry.BoxColor = Reference(); break;
				case "MilkTex": entry.MilkMaterial = MaterialPath(); break;
				case "MilkingSounds" when tag.Type == 9: entry.MilkingSounds = reader.ReadArray( tag, Reference ); break;
				case "DudeCommentaryFire" when tag.Type == 9: entry.FireLines = reader.ReadArray( tag, Reference ); break;
				case "DudeCommentaryHit" when tag.Type == 9: entry.HitLines = reader.ReadArray( tag, Reference ); break;
				case "UseSkin" when tag.Type == 5: entry.ContactSkin = Reference(); break;
				case "FiringMode" when tag.Type == 6: entry.FiringMode = reader.ReadObjectName(); break;
				case "AttachmentClass": entry.Attachment = Reference(); break;
				case "FPAttachmentClass": entry.ViewAttachment = Reference(); break;
				case "FPAttachmentBone":
				case "RadioBoltonBone": entry.ViewAttachmentBone = reader.ReadObjectName(); break;
				case "ZombieSearchFreq": entry.ZombieSearchChance = reader.ReadSingle(); break;
				case "ZombieCheckRad": entry.ZombieSearchRadius = reader.ReadSingle(); break;
				case "AnimalClassString": entry.FetchAnimalClass = reader.ReadName(); break;
				case "PickupClass": entry.Pickup = Reference(); break;
			}
			stream.Position = tag.End;
		}

		entry.DefaultsLoaded = true;

		void NotifySound( string notify ) => (entry.NotifySounds ??= new())[notify] = new( Reference() );

		string MaterialPath()
		{
			int id = reader.ReadIndex();
			return Base.GameMount.MaterialPath( package.ClassName( id ), package.ObjectPath( id, name ) ) + ".vmat";
		}

		string Reference()
		{
			int id = reader.ReadIndex();
			return id == 0 ? "" : package.ObjectPath( id, name );
		}
		Rotation ReadRotation()
		{
			const float degrees = 360f / 65536;
			return Rotation.From( -reader.ReadInt32() * degrees, -reader.ReadInt32() * degrees, reader.ReadInt32() * degrees );
		}
	}

	UnrealParticleEmitter[] ReadEmitters( string key, BaseFileSystem files, string type = "SpriteEmitter" )
	{
		var entry = classes[key];
		var (owner, path, package) = entry.Source;
		string baseClass = type == "StripEmitter" ? "BaseFX/StripEmitter" : $"Engine/{type}";
		using var stream = files.OpenRead( path );
		using var reader = new ExportReader( stream, package, entry.Export );
		reader.SeekClassDefaults();
		while ( reader.ReadTag( out var tag ) )
		{
			if ( tag.Name == "Emitters" )
			{
				var indices = reader.ReadArray( tag, reader.ReadIndex );
				var layers = new List<UnrealParticleEmitter>( indices.Length );
				foreach ( int id in indices )
				{
					if ( id <= 0 ) continue;
					var export = package.Exports[id - 1];
					var classPath = package.ObjectPath( export.Class, owner );
					if ( !classPath.Equals( baseClass, StringComparison.OrdinalIgnoreCase ) && !DerivesFrom( classPath, baseClass ) ) continue;
					var parent = DefaultsFor( classPath );
					using var sprite = new ExportReader( stream, package, export );
					layers.Add( UnrealParticleEmitter.Read( sprite, package, owner, parent ) );
				}
				if ( layers.Count > 0 ) return layers.ToArray();
			}
			stream.Position = tag.End;
		}
		throw new System.IO.InvalidDataException( $"Missing {type} on {key}." );

		UnrealParticleEmitter DefaultsFor( string classPath )
		{
			if ( emitterDefaults.TryGetValue( classPath, out var cached ) ) return cached;
			var derived = classes[classPath];
			var parent = DefaultsFor( derived.Parent );
			using var source = files.OpenRead( derived.Source.Path );
			using var fields = new ExportReader( source, derived.Source.Package, derived.Export );
			fields.SeekClassDefaults();
			return emitterDefaults[classPath] = UnrealParticleEmitter.Read( fields, derived.Source.Package, derived.Source.Name, parent );
		}
	}

	Base.WeaponViewPrefab.Part ReadAttachment( string key, string socket, BaseFileSystem files, out float? freezeFrame )
	{
		freezeFrame = null;
		string mesh = null, staticMesh = null;
		byte? drawType = null;
		float? scale = null;
		string[] skins = null;
		while ( key is not null && classes.TryGetValue( key, out var entry ) )
		{
			if ( entry.Export.Size == 0 || key == "Engine/Actor" ) break;
			if ( !entry.DefaultsLoaded )
			{
				using var stream = files.OpenRead( entry.Source.Path );
				ReadDefaults( entry, stream );
			}
			freezeFrame ??= entry.FreezeFrame;
			drawType ??= entry.DrawType;
			mesh ??= entry.Mesh;
			staticMesh ??= entry.Model;
			scale ??= entry.Scale;
			skins ??= entry.Skins;
			key = entry.Parent;
		}
		string selected = drawType == 2 ? mesh : staticMesh;
		return string.IsNullOrEmpty( selected ) ? null : new( socket, $"models/{selected}.vmdl", scale ?? 1, skins, drawType == 2 );
	}
}
