using System.Linq;
using Sandbox;
using Sandbox.Animation;
using Sandbox.Npcs;
using Sandbox.Npcs.Schedules;
using Sandbox.Npcs.Tasks;

namespace UnrealEngine2.Postal2.Npcs;

public sealed partial class MountedPawn : BaseNpc, Component.IDamageable
{
	class ApproachMovingTargetTask( GameObject target, float radius ) : MoveToTask( target, radius )
	{
		Vector3 lastGoal = target.WorldPosition;

		protected override TaskResult OnUpdate()
		{
			var result = base.OnUpdate();
			if ( result != TaskResult.Success || target.WorldPosition.DistanceSquared( lastGoal ) <= radius * radius ) return result;
			// The target can move between the final path update and arrival.
			lastGoal = target.WorldPosition;
			var destination = target.GetBounds().ClosestPoint( Npc.WorldPosition );
			if ( destination.DistanceSquared( Npc.WorldPosition ) <= radius * radius ) return result;
			Npc.Movement.MoveTo( destination, radius, Speed );
			return TaskResult.Running;
		}
	}

	[Property] public bool ForbidRagdoll { get; set; }
	[Property] public bool Stationary { get; set; }
	[Property] public string AlternateDeathGraph { get; set; }
	[Property] public string DeathGraph { get; set; }

	[Property] public bool Complains { get; set; }
	[Property] public string[] DeathSounds { get; set; }
	[Property] public string[] IdleSounds { get; set; }
	[Property] public Vector2 IdleInterval { get; set; }
	[Property] public bool UsesZombieController { get; set; }
	[Property] public Vector2 PainInterval { get; set; }
	[Property] public float IdleChance { get; set; }
	[Property] public float HitStrength { get; set; } = 1;
	[Property] public int RandomHitPoses { get; set; }
	[Property] public float AnthraxScale { get; set; } = 1;
	TimeUntil nextIdle, nextPain;
	TimeUntil recoil;
	bool reacting;
	SoundHandle voice;
	bool idleVoice;
	float lastYaw;

	protected override void OnStart()
	{
		base.OnStart();
		inventory = GetComponent<BaseNpcInventory>();
		if ( inventory.IsValid() )
		{
			if ( Networking.IsHost && StartingWeapons is not null )
			{
				foreach ( var path in StartingWeapons )
					if ( FindWeapon( path ) is null ) inventory.Pickup( path );
				// A saved NPC keeps its inventory, including any weapons it has already lost.
				StartingWeapons = null;
			}
			inventory.ActiveItemChanged += UpdateWeaponPose;
			UpdateWeaponPose( null, inventory.ActiveItem );
		}
		if ( Renderer.IsValid() )
		{
			// A late join can receive the limb mask before the animation graph is ready.
			UpdateLimbPose( 0, MissingLimbs );
			lastYaw = Renderer.WorldRotation.Yaw();
			// The network object ID gives each bystander the same walk on every peer.
			var style = (uint)GameObject.Id.GetHashCode() % (Zombie ? 10u : 2u);
			Renderer.Animation.Parameters.TrySet( "walk_style", (float)style );
		}
		if ( Zombie ) nextWalkMoan = WalkCheckInterval;
		if ( Networking.IsHost && Zombie && ReportLooksRadius > 0 ) reportZombieAt = 1;
		if ( IdleInterval.y > 0 ) nextIdle = Game.Random.Float( IdleInterval.x, IdleInterval.y );
	}

	protected override void OnDestroy()
	{
		clapping?.Stop();
		runningSound?.Stop();
		if ( inventory.IsValid() ) inventory.ActiveItemChanged -= UpdateWeaponPose;
		base.OnDestroy();
	}

	[Property] public bool Immune { get; set; }
	[Property] public float DamageScale { get; set; } = 1;

	[Property] public string[] FireScreams { get; set; }
	[Property] public GameObject BodyFirePrefab { get; set; }
	internal BodyFire Burning { get; private set; }
	[Property] public float FireScale { get; set; } = 1;
	[Property] public string[] HurtSounds { get; set; }

	[Property] public string BloodEffect { get; set; }
	[Property] public float BodyImpactInterval { get; set; }
	[Property] public bool PoolsBlood { get; set; }
	[Property] public float BloodOffset { get; set; }
	bool poolOnDeath;

	protected override void OnDamaged( IDamageable.DamageEvent hit )
	{
		deathSplit = Health <= 0 && waistCut == hit.DamageInfo ? (hit.DamageInfo.Tags.Has( "double_shell" ) ? Waist with { Sound = null } : Waist) : null;
		waistCut = null;
		punctureDirection = null;
		var zombieBladeHit = SurvivesDismemberment && hit.DamageInfo.Damage > 0 && hit.DamageInfo.Tags.Has( "machete" );
		if ( hit.AcceptedDamage <= 0 && !zombieBladeHit && !(TakesHitsWithoutDamage && hit.DamageInfo.Damage > 0) ) return;
		if ( Networking.IsHost && Protest.IsValid() && hit.AcceptedDamage > 0 && hit.Instigator.IsValid() && hit.Instigator != GameObject )
			Protest.Disrupt( hit.Instigator );
		if ( CowHead.Model is not null && !CowHeadLost && hit.AcceptedDamage > 0 )
			CowHeadLost = CowHead.Apply( Renderer, hit.DamageInfo, WorldRotation.Forward, CollisionCenter, ref cowHeadDamage, BloodEffect );
		var bloody = hit.AcceptedDamage > 0 && BloodEffect is not null && PawnBlood.MakesBlood( hit.DamageInfo );
		if ( bloody )
		{
			var info = hit.DamageInfo;
			var center = CollisionCenter;
			var point = info.Position == Vector3.Zero ? center : info.Position;
			var outward = (point - center).Normal;
			PawnBlood.Impact( BloodEffect, GameObject, center, point, (outward * BloodOffset).WithZ( outward.z * BloodOffset * 0.75f ),
				info.Impulse ?? point - info.Origin, ShotgunHead.IsValid() && point.z >= ShotgunHead.WorldPosition.z + HeadHitOffset );
		}
		poolOnDeath = PoolsBlood && bloody && Health <= 0;
		if ( armorHits is not null && armorHits.TryGetValue( hit, out var armorHit ) )
		{
			Armour = System.MathF.Max( 0, Armour - armorHit.Absorbed );
			armorHits.Remove( hit );
		}
		if ( Networking.IsHost && !Zombie && Limbs.Bones is { Length: > 0 } && hit.DamageInfo.Tags.Has( "super_rifle" )
			&& hit.DamageInfo.Damage >= Health + hit.AcceptedDamage - 30 && HitRegion( hit.DamageInfo ) is >= 0 and var limb )
			SeverLimb( limb, false );
		if ( !throatCut && ThroatSpout is not null && Neck.IsValid() && hit.AcceptedDamage > 0 && hit.DamageInfo.Tags.Has( "bali" )
			&& hit.DamageInfo.Damage >= Health + hit.AcceptedDamage - 30 && HitRegion( hit.DamageInfo ) == -1 )
		{
			CutThroat( hit.DamageInfo );
			if ( Health > 0 ) return;
		}
		if ( Health <= 0 )
		{
			if ( Networking.IsHost && BloodEffect is not null && !HeadSevered && SeverableHead.IsValid() && HeadshotScale( hit.DamageInfo, out _, out var burst ) )
			{
				if ( burst )
				{
					HeadSevered = true;
					BurstHead( HeadBurst, hit.DamageInfo.Position );
					if ( BloodEffect is not null ) PawnBlood.BurstDrips( BloodEffect, GameObject, CollisionCenter, hit.DamageInfo.Impulse ?? Vector3.Zero, Game.Random.Int( 0, 3 ) );
				}
				else
				{
					var impulse = hit.DamageInfo.Impulse ?? Vector3.Zero;
					if ( Game.Random.Float() <= 0.5f )
						PlayBloodMist( Puncture.Mist, hit.DamageInfo.Position, impulse * Puncture.ImpactRatio, GetVelocity( GameObject ) );
					else if ( !throatCut )
						punctureDirection = new Vector3( -Game.Random.Float() * impulse.x, -Game.Random.Float() * impulse.y, 0 ) / Units.InchesPerUnit;
				}
			}
			if ( Networking.IsHost && !Zombie && ExplosionDismemberment && Limbs.Bones is { Length: > 0 } && hit.DamageInfo.Tags.Has( "explosion" ) )
			{
				var region = BlastRegion();
				if ( region < 4 ) SeverLimb( region, false );
				else if ( region == 4 ) deathSplit = Waist with { Sound = null };
			}
			GetComponent<CarriedAccessories>()?.Drop();
			DropCaughtProjectile();
			if ( DeathSounds is { Length: > 0 } ) PlaySoundAt( Game.Random.FromArray( DeathSounds ), EyePosition );
			return;
		}
		if ( MustCrawl && ActiveSchedule is not WoundedCrawlSchedule )
		{
			GetSchedule<WoundedCrawlSchedule>().Attacker = hit.Instigator;
			GetComponent<CarriedAccessories>()?.Drop();
			TossWeapon();
			EndCurrentSchedule();
			return;
		}
		if ( hit.AcceptedDamage > 0 && hit.DamageInfo.Tags.Has( "shock" ) && Cat is not { Whirling: true } )
		{
			bool reacts = Cat.IsValid() || BiteDamage > 0 || ShockCycle > 0;
			if ( Animation.IsGrounded && !PanickingOnFire && IsLiveTarget( hit.Instigator ) )
			{
				if ( CowerRate == 0 && ShockSteamPrefab.IsValid() ) RefreshShockSteam( hit.DamageInfo.Position );
				if ( reacts ) ReceiveShock( hit.Instigator );
			}
			if ( reacts ) return;
		}
		if ( SafeDistance > 0 ) GetComponent<CarriedAccessories>()?.Drop();
		if ( hit.DamageInfo.Tags.Has( "burn" ) && !Burning.IsValid() && BodyFirePrefab.IsValid()
			&& hit.DamageInfo.Weapon.IsValid() && !GetComponentInChildren<FireDamage>().IsValid() )
		{
			var fire = BodyFirePrefab.Clone( new Transform( WorldTransform.PointToLocal( GameObject.GetBounds().Center ) ), GameObject );
			Burning = fire.GetComponent<BodyFire>();
			Burning.Ignite( this, hit.Instigator );
			fire.NetworkSpawn();
			if ( PanickingOnFire ) StartFirePanic( hit.Instigator );
			if ( FireScreams is not null )
			{
				var sounds = FireScreams.Length > 0 && (Screams is not { Length: > 0 } || Game.Random.Float() < 0.5f) ? FireScreams : Screams;
				if ( sounds is { Length: > 0 } )
				{
					PlayVoice( Game.Random.FromArray( sounds ), false, interrupt: true );
					nextPain = Game.Random.Float( PainInterval.x, PainInterval.y );
				}
			}
		}
		if ( flashReaction is { Panic: false } && hit.AcceptedDamage > 0 && IsLiveTarget( hit.Instigator ) && hit.Instigator != GameObject )
		{
			EndCurrentSchedule();
			flashReaction = null;
		}
		bool zombieReaction = UsesZombieController && (hit.AcceptedDamage > 0 || zombieBladeHit);
		if ( ActiveSchedule is WoundedCrawlSchedule )
		{
			if ( hit.AcceptedDamage > 0 && hit.Instigator.IsValid() ) CryWhenWounded();
			return;
		}
		if ( zombieReaction ) ReactToZombieHit( hit );
		bool wasSpinning = Cat is { Whirling: true };
		if ( flashReaction is null && !PanickingOnFire ) NoticeAttacker( hit, zombieBladeHit );
		bool ownerHit = LimpsWhenOwnerHits && Hero.IsValid() && hit.Instigator == Hero;
		bool interruptPain = ownerHit || zombieReaction;
		// Knocking a cat out of its spin also triggers the falling cry on horizontal hits.
		if ( Cat is { Whirling: false, ThrownSound: { } thrown } && (wasSpinning || hit.DamageInfo.Impulse is { z: not 0 }) )
			PlayVoice( thrown, false, interrupt: true );
		else if ( interruptPain || nextPain <= 0 )
		{
			if ( BiteDamage > 0 && danger.IsValid() ) PlayVoice( Whimper, false );
			else Vocalize( HeadSevered ? SpitSounds : HurtSounds, interrupt: interruptPain );
			nextPain = Game.Random.Float( PainInterval.x, PainInterval.y );
		}
		if ( hit.DamageInfo.Tags.Has( "burn" ) || (RandomHitPoses == 0 && hit.DamageInfo.Tags.Has( "shock" )) ) return;
		if ( !Renderer.IsValid() || !Renderer.Animation.Parameters.TryGetFloat( "hit_weight", out _ ) ) return;
		var local = WorldTransform.PointToLocal( hit.DamageInfo.Position ) - Vector3.Up * Renderer.LocalPosition.z;
		var direction = local.Normal;
		React( RandomHitPoses > 0 ? Game.Random.Int( 0, RandomHitPoses - 1 ) : direction.x < 0 ? 0 : direction.x > 0.9f || local.z <= 0 ? 1 : direction.y < 0 ? 2 : 3 );
	}

	void Vocalize( string[] sounds, bool idle = false, bool interrupt = false )
	{
		if ( sounds is { Length: > 0 } ) PlayVoice( Game.Random.FromArray( sounds ), idle, interrupt );
	}

	class VoiceLineTask( VoiceLine line, float? duration = null ) : WaitTask( duration ?? line.Duration )
	{
		protected override void OnStart()
		{
			base.OnStart();
			((MountedPawn)Npc).PlayVoice( line.Path, false, interrupt: true );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void PlayVoice( string path, bool idle, bool interrupt = false, float pitch = 1 )
	{
		if ( Application.IsDedicatedServer || path is null || (!interrupt && voice.IsValid() && voice.IsPlaying && (idle || !idleVoice)) ) return;
		StartVoice( path, idle, pitch );
	}

	void StartVoice( string path, bool idle, float pitch = 1 )
	{
		if ( !Renderer.IsValid() || SoundFile.Load( path ) is not { } sound ) return;
		voice?.Stop();
		idleVoice = idle;
		voice = PawnVoice.Speak( this, sound, Mouth );
		if ( voice.IsValid() ) voice.Pitch = pitch;
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	internal static void PlaySoundAt( string path, Vector3 position, float volume = 1, float distance = 0, float pitch = 1 )
	{
		if ( Application.IsDedicatedServer || SoundFile.Load( path ) is not { } sound ) return;
		var handle = Sound.PlayFile( sound );
		if ( !handle.IsValid() ) return;
		handle.Position = position;
		handle.Volume = volume;
		handle.Pitch = pitch;
		if ( distance > 0 ) handle.Distance = distance;
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void React( int direction )
	{
		if ( !Renderer.IsValid() || !Renderer.Animation.Parameters.TrySet( "hit_direction", (float)direction ) ) return;
		recoil = 0.3f;
		reacting = true;
	}

	protected override GameObject CreateRagdoll()
	{
		if ( Cat is { Whirling: true } ) Cat.SpinPhase = CatchableCat.DervishPhase.Idle;
		if ( !Renderer.IsValid() || Renderer.Model is null ) return null;
		bool simulate = !ForbidRagdoll && Renderer.Model.Physics is { Parts.Count: > 0 };
		Graph graph = null;
		if ( !simulate )
		{
			var death = AlternateDeathGraph is not null && Game.Random.Float() < 0.5f ? AlternateDeathGraph : DeathGraph;
			if ( death is null || (graph = Graph.Load( death )) is null ) return null;
		}
		if ( deathSplit is { } split && split.GetModels( Renderer.Model, out var upper, out var lower ) )
		{
			MakeCorpse( simulate, graph, lower, false );
			return MakeCorpse( simulate, graph, upper, true );
		}
		return MakeCorpse( simulate, graph );
	}

	GameObject MakeCorpse( bool simulate, Graph graph, Model half = null, bool upper = false )
	{
		// Clone preserves the model's local scale. Supply only the scale inherited from the pawn.
		var transform = Renderer.WorldTransform.WithScale( WorldScale );
		var body = Renderer.GameObject.Clone( transform, startEnabled: false, name: $"{DisplayName} corpse" );
		body.Tags.Add( "removable", "corpse" );
		foreach ( var hitbox in body.GetComponentsInChildren<ManualHitbox>( true ) ) hitbox.Destroy();
		var renderer = body.GetComponent<SkinnedModelRenderer>( true );
		if ( half is not null ) SetCorpseHalf( renderer, half, upper );
		if ( simulate )
		{
			body.Tags.Add( "ragdoll" );
			renderer.UseAnimGraph = false;
			var physics = body.AddComponent<ModelPhysics>();
			physics.Model = renderer.Model;
			physics.Renderer = renderer;
			using ( Scene.BatchGroup() ) body.Enabled = true;
			physics.CopyBonesFrom( Renderer, true );
			CorpseImpact.Attach( physics, BloodEffect, BodyImpactInterval );
			Limbs.PoseRagdoll( Renderer, physics, MissingLimbs );
		}
		else
		{
			renderer.Animation.Graph = graph;
			body.Enabled = true;
		}
		if ( half is not null ) (deathSplit ?? Waist).Finish( renderer, body.GetComponent<ModelPhysics>(), upper );
		if ( CowHead.Model is not null && !CowHeadLost )
		{
			var cow = body.AddComponent<CowCorpseHead>();
			cow.Settings = CowHead;
			cow.Damage = cowHeadDamage;
			cow.Blood = BloodEffect;
		}
		if ( simulate && Limbs.Bones is { Length: > 0 } )
		{
			var cuts = body.AddComponent<CorpseDamage>();
			cuts.Limbs = Limbs;
			cuts.Waist = Waist;
			cuts.BloodEffect = BloodEffect;
			cuts.Half = upper || MissingPelvis ? CorpseDamage.BodyHalf.Upper : half is null ? CorpseDamage.BodyHalf.Whole : CorpseDamage.BodyHalf.Lower;
			cuts.Missing = MissingLimbs | (half is null ? 0 : upper ? 12 : 3);
			if ( !HeadSevered && SeverableHead.IsValid() && (half is null || upper) )
			{
				cuts.Neck = renderer.GetBoneObject( "MALE01 neck" );
				cuts.Head = renderer.GetComponentsInChildren<ModelRenderer>( true ).FirstOrDefault( r => r.GameObject.Name == SeverableHead.GameObject.Name );
				cuts.Burst = HeadBurst;
				cuts.NeckSpout = Puncture.Spout;
				cuts.HeadPhysics = new( HeadRadius, HeadMass, HeadLaunchSpeed, NeckCutSound );
			}
		}
		if ( BodyNoticeRadius > 0 && BodyNoticeInterval > 0 )
		{
			var marker = body.AddComponent<DeadBodyMarker>();
			marker.Range = BodyNoticeRadius;
			marker.Interval = BodyNoticeInterval;
		}
		body.NetworkSpawn( true, null );
		if ( half is not null ) (deathSplit ?? Waist).Bleed( body, upper );
		if ( poolOnDeath && !throatCut && !HeadSevered && punctureDirection is null && (half is null || !upper)
			&& renderer.GetBoneObject( "MALE01 pelvis" ) is { } pelvis )
			PawnBlood.StartPool( BloodEffect, pelvis );
		if ( BloodEffect is not null && (punctureDirection is not null || (HeadSevered && !Zombie)) && !throatCut && (half is null || upper) && renderer.GetBoneObject( "MALE01 neck" ) is { } neck )
		{
			var vomit = HeadSevered ? Renderer.GetComponentsInChildren<PawnFluidStream>().FirstOrDefault( x => x.IsVomiting ) : null;
			BloodSpout.Attach( neck, Puncture.Spout, BloodEffect, direction: punctureDirection ?? Vector3.Zero, vomit: vomit );
		}
		return body;
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( reportZombieAt is { } report && report <= 0 )
		{
			reportZombieAt = null;
			if ( Networking.IsHost && Health > 0 ) ReportZombie();
		}
		if ( Networking.IsHost && Zombie && Health > 0 && ActiveSchedule is Sandbox.Npcs.Schedules.WanderSchedule ) CheckWalkMoan();
		if ( InAnimalRun && StampedeShakeInterval > 0 && !Application.IsDedicatedServer && Health > 0 && nextGroundShake <= 0 ) ShakeGround();
		if ( coveringShooter is not null ) UpdateCoveringCrouch();
		if ( Networking.IsHost && Cat.IsValid() ) CheckForCat();
		if ( Networking.IsHost && Talkative > 0 ) CheckForPasserby();
		if ( Networking.IsHost && !Zombie && Hero is not null ) UpdateCompanion();
		if ( Networking.IsHost && Health > 0 && IdleInterval.y > 0 )
		{
			if ( EnemyAbandonRadius > 0 && opponent.IsValid() ) nextIdle += Time.Delta;
			else if ( nextIdle <= 0 )
			{
				nextIdle = Game.Random.Float( IdleInterval.x, IdleInterval.y );
				if ( IdleChance == 0 || (Animation.IsValid() && Animation.MoveVelocity.Length < 1 && Game.Random.Float() < IdleChance) ) Vocalize( IdleSounds, idle: true );
			}
		}
		if ( reacting && Renderer.IsValid() )
		{
			float remaining = recoil;
			Renderer.Animation.Parameters.TrySet( "hit_weight", HitStrength * (1 - System.MathF.Abs( remaining / 0.15f - 1 )).Clamp( 0, 1 ) );
			reacting = remaining > 0;
		}
		if ( !Stationary && Renderer.IsValid() && Animation.IsValid() )
		{
			if ( EnemyAbandonRadius > 0 )
			{
				var target = Animation.LookObject;
				float pose = Animation.IsLooking && target.IsValid() && target.GetComponent<BaseNpc>().IsValid() && inventory?.ActiveItem is BaseCombatWeapon
					? 1 + ((target.Id.GetHashCode() ^ GameObject.Id.GetHashCode()) & 1) : 0;
				Renderer.Animation.Parameters.TrySet( "pistol_aim", pose );
			}
			if ( Animal ) Renderer.Animation.Parameters.TrySet( "airborne", !Animation.IsGrounded );
			var velocity = Animation.MoveVelocity.WithZ( 0 );
			Renderer.Animation.Parameters.TrySet( "move_groundspeed", velocity.Length );
			if ( inventory.IsValid() && !Animal )
				Renderer.Animation.Parameters.TrySet( "move_side", velocity.Normal.Dot( Renderer.WorldRotation.Left ) );
			float yaw = Renderer.WorldRotation.Yaw();
			float delta = Angles.NormalizeAngle( yaw - lastYaw );
			lastYaw = yaw;
			Renderer.Animation.Parameters.TrySet( "move_rotationspeed", Time.Delta > 0 ? System.MathF.Abs( delta ) / Time.Delta : 0 );
		}
	}
}
