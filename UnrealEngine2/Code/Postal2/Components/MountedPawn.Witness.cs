using Sandbox;
using Sandbox.Npcs;
using Sandbox.Npcs.Layers;
using Sandbox.Npcs.Schedules;
using Sandbox.Npcs.Tasks;

namespace UnrealEngine2.Postal2.Npcs;

public sealed partial class MountedPawn : Component.IDamageable.IEvents
{
	[Property] public VoiceLine[] FireRemarks { get; set; }
	[Property] public VoiceLine[] WatchingCrazy { get; set; }
	[Property] public float WitnessRange { get; set; }
	[Property] public float AnimalAttackRange { get; set; }
	[Property] public bool HearsAnimalAttacks { get; set; }
	[Property] public string[] AttackAnimal { get; set; }
	[Property] public float SwitchWeaponFrequency { get; set; }
	[Property] public bool GunCrazy { get; set; }
	[Property] public byte ViolenceTolerance { get; set; }
	[Property] public float Patience { get; set; }
	float? remainingPatience;
	float CurrentPatience => remainingPatience ?? Patience;
	[Property] public float Anger { get; set; }
	[Property] public float Reactivity { get; set; }
	[Property] public float Temper { get; set; }
	public record struct PoliceCommands( VoiceLine[] Freeze, VoiceLine[] DropWeapon, VoiceLine[] Disobeyed, VoiceLine[] PouringGas, VoiceLine[] UnderArrest, VoiceLine[] HoldStill, VoiceLine[] Miranda, VoiceLine[] Investigate, VoiceLine[] Thanks, VoiceLine[] PullUpPants );
	[Property] public VoiceLine[] Disgusted { get; set; }
	[Property] public PoliceCommands Commands { get; set; }
	[Property] public float GunfireHearingRange { get; set; }
	[Property] public float OrderRange { get; set; }
	[Property] public string Handcuffs { get; set; }
	[Property] public float Courage { get; set; }
	[Property] public string[] Screams { get; set; }
	const string PoliceOrder = "postal2.police_order";
	Stimulus? lastNoise;
	GameObject lastThreat;
	TimeUntil calm;
	BaseSchedule observation;

	Component bodyFire;

	[Property] public VoiceLine[] BumpedLines { get; set; }

	internal void ReactToBump( GameObject carrier, float runSpeed )
	{
		if ( Health <= 0 || ActiveSchedule is not WanderSchedule || observation is not null || opponent.IsValid() || danger.IsValid() || !IsLiveTarget( carrier ) ) return;
		var other = carrier.GetComponent<MountedPawn>();
		bool armed = carrier.GetComponent<BaseInventoryComponent>()?.ActiveItem is Weapons.Weapon { BumpStartsFight: true };
		bool hostile = carrier.GetComponent<PlayerController>().IsValid()
			? PlayerIsEnemy || (armed && !PlayerIsFriend)
			: armed && (other is null || (!other.Authority && !SameGang( other )));
		if ( hostile )
		{
			if ( HasUsableWeapon ) Confront( carrier );
			else FleeFromThreat( carrier );
			return;
		}

		if ( other is { Animal: true } || runSpeed <= 0 || GetVelocity( carrier ).Length <= 0.9f * runSpeed || BumpedLines is not { Length: > 0 } ) return;
		EndCurrentSchedule();
		observation = ComplainAboutBump( carrier );
	}

	BumpComplaintSchedule ComplainAboutBump( GameObject source )
	{
		var complaint = GetSchedule<BumpComplaintSchedule>();
		complaint.Source = source;
		return complaint;
	}

	sealed class BumpComplaintSchedule : BaseSchedule
	{
		public GameObject Source;
		public override int Priority => SchedulePriorities.Ambient;
		protected override void OnStart()
		{
			var pawn = (MountedPawn)Npc;
			Npc.Animation.SetLookTarget( Source );
			var line = pawn.Scene.GetSystem<DialogueVoices>().Next( pawn.DialogueClass, "lGetBumped", pawn.BumpedLines );
			AddTask( new ComplaintTask( line ) );
		}

		sealed class ComplaintTask( VoiceLine line ) : VoiceLineTask( line, line.Duration + Game.Random.Float() )
		{
			protected override void OnEnd()
			{
				if ( Status != TaskResult.Success ) return;
				var pawn = (MountedPawn)Npc;
				pawn.remainingPatience = System.MathF.Max( 0, pawn.CurrentPatience - 0.05f );
			}
		}

		protected override void OnEnd() => Npc.Animation.ClearLookTarget();
	}

	bool ConcernedAboutWeapon( Weapons.Weapon weapon ) => weapon is not null
		&& (weapon.Threat.Rank > ViolenceTolerance || (weapon.Violent && weapon.IsFiring));

	const float ViewConeDot = -0.7f;

	bool WatchesDrawnWeapon( Weapons.Weapon weapon, GameObject carrier ) => weapon.Threat.Rank > ViolenceTolerance
		&& weapon is not (Weapons.GasCan or Weapons.CowHeadWeapon) && (weapon.Threat.Rank < 3 || ZombieNear( carrier, carrier.WorldPosition ));

	[Property] public float SeeViewCone { get; set; }
	[Property] public float ReportLooksRadius { get; set; }

	void ReportDrawnWeapon()
	{
		if ( ReportLooksRadius <= 0 || inventory?.ActiveItem is not Weapons.Weapon { Threat.Rank: > 0 } weapon ) return;
		foreach ( var obj in Scene.FindInPhysics( new Sphere( WorldPosition, ReportLooksRadius ) ) )
			obj.GetComponent<MountedPawn>()?.NoticeDrawnWeapon( weapon );
	}

	internal void NoticeDrawnWeapon( Weapons.Weapon weapon )
	{
		var carrier = weapon.Holder;
		var source = carrier.GameObject;
		var other = carrier as MountedPawn;
		if ( other is not null && (other == this || Police) ) return;
		var threat = weapon.Threat;
		if ( Health <= 0 || Stationary || Animal || (!Police && (Authority || SafeDistance <= 0)) || (other is null && PlayerIsFriend)
			|| observation is not null ) return;
		bool concerning = Police ? threat.Rank > ViolenceTolerance || weapon is Weapons.GasCan or Weapons.CowHeadWeapon
			: ConcernedAboutWeapon( weapon );
		if ( SameGang( other ) )
		{
			if ( concerning && ActiveSchedule is WanderSchedule && !IsLiveTarget( opponent )
				&& other.opponent != GameObject && WillReturnFire( other.opponent, helpingGangmate: true ) && CanWitness( source ) )
				Confront( other.opponent );
			return;
		}
		bool noticesPants = !Police && weapon is Weapons.Urethra && PantsDownRemarks is not null;
		if ( other is { Authority: true } || (!concerning && !noticesPants && (Police || !threat.Gross)) ) return;
		var rangeSquared = threat.RecognitionDistance * threat.RecognitionDistance;
		var distanceSquared = WorldPosition.DistanceSquared( source.WorldPosition );
		if ( ActiveSchedule is not WanderSchedule && !(Police && ActiveSchedule is InvestigateSchedule)
			&& !(ActiveSchedule is IdentifyWeaponSchedule inspectWeapon && inspectWeapon.Weapon == weapon && distanceSquared < rangeSquared)
			&& !(ActiveSchedule is WatchThreatSchedule && other is null && !Police && threat.Rank > ViolenceTolerance) ) return;
		if ( distanceSquared >= rangeSquared * (Police ? 4 : 1) ) return;
		var offset = (WorldPosition - source.WorldPosition).WithZ( 0 );
		var distance = offset.Length;
		var forward = (carrier is PlayerController player ? player.EyeTransform.Rotation : source.WorldRotation).Forward.WithZ( 0 ).Normal;
		if ( distance < 1 || forward.Dot( offset.Normal ) <= ViewConeDot || !CanWitness( source ) ) return;
		if ( Police )
		{
			if ( distanceSquared >= rangeSquared )
			{
				var inspect = GetSchedule<IdentifyWeaponSchedule>();
				inspect.Weapon = weapon;
				observation = inspect;
			}
			else if ( WatchesDrawnWeapon( weapon, source ) )
			{
				var watch = GetSchedule<WatchThreatSchedule>();
				watch.Weapon = weapon;
				observation = watch;
			}
			else if ( !HasViolentWeapon )
			{
				if ( threat.Rank >= 3 && weapon is not (Weapons.GasCan or Weapons.CowHeadWeapon) )
					FleeFromThreat( source );
				return;
			}
			else if ( weapon is Weapons.CowHeadWeapon head )
			{
				var watch = GetSchedule<WatchCowHeadSchedule>();
				watch.Head = head;
				observation = watch;
			}
			else
			{
				if ( threat.Rank < 3 && weapon is not Weapons.GasCan ) return;
				var warn = GetSchedule<PoliceWarningSchedule>();
				warn.Suspect = carrier as Component;
				warn.WatchingGasCan = weapon is Weapons.GasCan;
				observation = warn;
			}
			EndCurrentSchedule();
			return;
		}

		if ( ZombieNear( source, source.WorldPosition ) ) return;
		if ( noticesPants )
		{
			if ( source != opponent && Game.Random.Float() < Curiosity )
			{
				var watch = GetSchedule<CommentOnPantsSchedule>();
				watch.Weapon = weapon;
				observation = watch;
				EndCurrentSchedule();
				return;
			}
		}
		else if ( threat.Gross && Game.Random.Float() < 0.25f )
		{
			var watch = GetSchedule<DisgustSchedule>();
			watch.Player = source;
			observation = watch;
			EndCurrentSchedule();
			return;
		}
		if ( !concerning ) return;
		GetComponent<CarriedAccessories>()?.Drop();
		if ( HasUsableWeapon && Game.Random.Float() < Courage )
		{
			if ( threat.Rank > ViolenceTolerance && (other is null || GunCrazy || Defends( other.opponent )) ) Confront( source );
			else
			{
				var watch = GetSchedule<WatchThreatSchedule>();
				watch.Weapon = weapon;
				observation = watch;
				EndCurrentSchedule();
			}
			return;
		}

		var safeRange = SafeDistance * (0.3f * threat.Rank);
		if ( distance >= safeRange - 70 * Units.InchesPerUnit ) return;
		if ( GiveSpace( source, forward, offset, safeRange ) is not { } schedule ) return;
		observation = schedule;
		EndCurrentSchedule();
	}

	GiveSpaceSchedule GiveSpace( GameObject source, Vector3 forward, Vector3 offset, float safeRange )
	{
		float distance = offset.Length;
		if ( distance > safeRange - 70 * Units.InchesPerUnit ) distance = 256 * Units.InchesPerUnit;
		var side = Vector3.Cross( Vector3.Up, offset.Normal );
		if ( side.Dot( forward ) > 0 ) side = -side;
		if ( FindStepDestination( WorldPosition + side * ((safeRange - distance) * 0.5f) ) is not { } point ) return null;
		return MoveAway( source, point, distance < safeRange * 0.3f || Game.Random.Float() > CurrentPatience );
	}

	GiveSpaceSchedule MoveAway( GameObject source, Vector3 destination, bool run, int watchRank = 0 )
	{
		var move = GetSchedule<GiveSpaceSchedule>();
		move.Destination = destination;
		move.Source = source;
		move.Run = run;
		move.WatchRank = watchRank;
		return move;
	}

	void NotifyGrossThing()
	{
		foreach ( var obj in Scene.FindInPhysics( new Sphere( WorldPosition, GrossThingRange ) ) )
		{
			if ( obj.GetComponent<MountedPawn>() is not { NoticesGrossThings: true } witness || witness == this
				|| witness.Health <= 0 || witness.ActiveSchedule is not WanderSchedule || witness.observation is not null
				|| Game.Random.Float() >= 0.5f || !witness.CanWitness( GameObject ) ) continue;
			var watch = witness.GetSchedule<DisgustSchedule>();
			watch.Player = GameObject;
			witness.observation = watch;
			witness.EndCurrentSchedule();
		}
	}

	sealed class DisgustSchedule : BaseSchedule
	{
		public GameObject Player;
		public override int Priority => SchedulePriorities.Alert;
		protected override void OnStart()
		{
			var pawn = (MountedPawn)Npc;
			Npc.Animation.SetLookTarget( Player );
			AddTask( new WaitTask( 2 - pawn.Reactivity ) );
			if ( pawn.Disgusted is { Length: > 0 } lines )
				AddTask( new SurprisedLineTask( Player, pawn.Scene.GetSystem<DialogueVoices>().Next( pawn.DialogueClass, "lSomethingIsGross", lines ) ) );
		}
		protected override void OnEnd() => Npc.Animation.ClearLookTarget();
	}

	sealed class WatchThreatSchedule : BaseSchedule
	{
		public Weapons.Weapon Weapon;
		public override int Priority => SchedulePriorities.Alert;

		protected override void OnStart()
		{
			if ( !Weapon.IsValid() || !Weapon.IsActive || Weapon.Holder is not { } holder ) return;
			var pawn = (MountedPawn)Npc;
			Npc.Animation.SetLookTarget( holder.GameObject );
			if ( pawn.Police && holder is PlayerController player )
			{
				AddTask( new WatchSmallWeaponTask( player ) );
				return;
			}
			AddTask( new WatchThreatTask( holder.GameObject, Weapon.Threat.Rank ) );
		}

		protected override void OnEnd() => Npc.Animation.ClearLookTarget();

		sealed class WatchSmallWeaponTask( PlayerController player ) : BaseTask
		{
			TimeUntil check;
			bool lostSight;

			protected override TaskResult OnUpdate()
			{
				if ( !player.IsValid() ) return TaskResult.Success;
				if ( check > 0 ) return TaskResult.Running;
				var pawn = (MountedPawn)Npc;
				bool visible = pawn.HasLineOfSight( player.GameObject );
				if ( !visible && lostSight ) return TaskResult.Success;
				// Regaining sight restarts the observation delay before the officer evaluates the weapon.
				if ( visible && !lostSight )
				{
					if ( player.GetComponent<BaseInventoryComponent>()?.ActiveItem is not Weapons.Weapon weapon || !pawn.WatchesDrawnWeapon( weapon, player.GameObject ) )
						return TaskResult.Success;
					float range = 2 * player.BodyRadius + 60 * Units.InchesPerUnit * weapon.Threat.Rank;
					var toOfficer = pawn.WorldPosition - player.WorldPosition;
					if ( !weapon.Threat.Melee && toOfficer.LengthSquared <= range * range && player.EyeTransform.Rotation.Forward.Dot( toOfficer.Normal ) > ViewConeDot )
					{
						var warning = pawn.GetSchedule<PoliceWarningSchedule>();
						warning.Suspect = weapon.Holder as Component;
						pawn.observation = warning;
						return TaskResult.Success;
					}
				}
				lostSight = !visible;
				check = visible ? 1 - pawn.Reactivity : 3;
				return TaskResult.Running;
			}
		}


	}

	sealed class WatchCowHeadSchedule : BaseSchedule
	{
		public Weapons.CowHeadWeapon Head;
		public override int Priority => SchedulePriorities.Alert;
		protected override bool ShouldCancel() => !Head.IsValid() || !Head.IsActive || Head.Holder is not PlayerController;
		protected override void OnStart()
		{
			if ( ShouldCancel() ) return;
			var player = (PlayerController)Head.Holder;
			Npc.Animation.SetLookTarget( player.GameObject );
			AddTask( new WatchHeadTask( player, this ) );
		}
		protected override void OnEnd() => Npc.Animation.ClearLookTarget();

		sealed class WatchHeadTask( PlayerController player, WatchCowHeadSchedule schedule ) : BaseTask
		{
			TimeUntil nextCheck;
			bool aimed;
			protected override void OnStart() => nextCheck = 2 - ((MountedPawn)Npc).Reactivity;
			protected override TaskResult OnUpdate()
			{
				if ( nextCheck > 0 ) return TaskResult.Running;
				var pawn = (MountedPawn)Npc;
				nextCheck = 2 - pawn.Reactivity;
				if ( !pawn.HasLineOfSight( player.GameObject ) )
				{
					if ( Game.Random.Float() < pawn.Curiosity )
						schedule.AddTask( new MoveToTask( player.GameObject ) { Speed = pawn.Movement.WalkSpeed } );
					return TaskResult.Success;
				}
				if ( schedule.Head.IsThrowing )
				{
					var warn = pawn.GetSchedule<PoliceWarningSchedule>();
					warn.Suspect = player;
					pawn.observation = warn;
					return TaskResult.Success;
				}
				var offset = pawn.WorldPosition - player.WorldPosition;
				bool pointed = offset.Length < 200 * Units.InchesPerUnit && player.EyeTransform.Rotation.Forward.Dot( offset.Normal ) > 0.995f;
				if ( pointed && !aimed && pawn.Disgusted is { Length: > 0 } lines )
				{
					var line = pawn.Scene.GetSystem<DialogueVoices>().Next( pawn.DialogueClass, "lSomethingIsGross", lines );
					pawn.PlayVoice( line.Path, false, interrupt: true );
					nextCheck += line.Duration;
				}
				aimed = pointed;
				return TaskResult.Running;
			}
		}
	}

	void OrderedToStop( GameObject officer )
	{
		if ( SafeDistance <= 0 || Health <= 0 ) return;
		var attacker = opponent ?? (ActiveSchedule as EscapeSchedule)?.Attacker;
		if ( IsLiveTarget( attacker ) && attacker.GetComponent<BaseNpc>() is not { Health: <= 0 } ) return;
		if ( HasUsableWeapon ) Confront( officer );
		else FleeFromThreat( officer );
	}

	void AnnounceOrder()
	{
		if ( OrderRange > 0 ) EmitStimulus( PoliceOrder, OrderRange );
	}

	sealed class PoliceOrderTask( VoiceLine line ) : VoiceLineTask( line )
	{
		protected override void OnStart()
		{
			base.OnStart();
			((MountedPawn)Npc).AnnounceOrder();
		}
	}

	sealed class PrepareArrestSchedule : BaseSchedule
	{
		public GameObject Suspect;
		bool closingDistance;
		public override int Priority => SchedulePriorities.Alert;

		public bool InRange( MountedPawn pawn )
		{
			const float range = 400 * Units.InchesPerUnit;
			return pawn.WorldPosition.DistanceSquared( Suspect.WorldPosition ) <= range * range;
		}

		public bool CanApproach( MountedPawn pawn )
		{
			if ( !IsLiveTarget( Suspect ) ) return false;
			var held = Suspect.GetComponent<BaseInventoryComponent>()?.ActiveItem;
			return (held is not BaseCombatWeapon || held is Weapons.Weapon { Violent: false } and not Weapons.Urethra)
				&& pawn.HasLineOfSight( Suspect );
		}

		protected override bool ShouldCancel()
		{
			var pawn = (MountedPawn)Npc;
			if ( !CanApproach( pawn ) ) return true;
			if ( !InRange( pawn ) ) return !closingDistance;
			closingDistance = false;
			return false;
		}
		protected override void OnCancelled()
		{
			var pawn = (MountedPawn)Npc;
			if ( Suspect.IsValid() && IsLiveTarget( Suspect ) && pawn.HasLineOfSight( Suspect ) )
				pawn.opponent = Suspect;
		}
		protected override void OnStart()
		{
			var pawn = (MountedPawn)Npc;
			if ( !CanApproach( pawn ) || pawn.Commands.UnderArrest is not { Length: > 0 } lines ) return;
			Npc.Animation.SetLookTarget( Suspect );
			closingDistance = !InRange( pawn );
			if ( closingDistance ) AddTask( new MoveToTask( Suspect, 300 * Units.InchesPerUnit ) { Speed = pawn.Movement.RunSpeed } );
			AddTask( new PoliceOrderTask( Game.Random.FromArray( lines ) ) );
			AddTask( new MoveToTask( Suspect, 100 * Units.InchesPerUnit ) { Speed = pawn.Movement.WalkSpeed } );
			if ( pawn.Commands.HoldStill is { Length: > 0 } holdStill )
				AddTask( new VoiceLineTask( Game.Random.FromArray( holdStill ) ) );
			if ( pawn.Handcuffs is not null ) AddTask( new DrawCuffsTask() );
			if ( pawn.Commands.Miranda is { Length: > 0 } rights )
				AddTask( new PoliceOrderTask( Game.Random.FromArray( rights ) ) );
		}
		protected override void OnEnd()
		{
			var pawn = (MountedPawn)Npc;
			if ( pawn.inventory?.ActiveItem is { } item && item.GameObject.PrefabInstanceSource == pawn.Handcuffs )
				pawn.inventory.Switch( null, allowHolster: true );
			Npc.Animation.ClearLookTarget();
		}

		sealed class DrawCuffsTask : BaseTask
		{
			protected override TaskResult OnUpdate()
			{
				var pawn = (MountedPawn)Npc;
				pawn.EquipWeapon( pawn.Handcuffs );
				return TaskResult.Success;
			}
		}
	}

	sealed class PoliceWarningSchedule : BaseSchedule
	{
		public Component Suspect;
		public bool WatchingGasCan;
		MountedPawn leader;
		bool IsMoving => Suspect is PlayerController player ? player.WishVelocity.WithZ( 0 ).LengthSquared > 0 : Suspect is BaseNpc npc && npc.Movement.IsMoving;
		float BodyRadius => Suspect is PlayerController player ? player.BodyRadius : Suspect.GetComponent<CapsuleCollider>()?.Radius ?? 0;
		TimeSince? orderAge;
		public override int Priority => SchedulePriorities.Alert;
		protected override bool ShouldCancel() => !Suspect.IsValid() || !IsLiveTarget( Suspect.GameObject );
		protected override void OnStart()
		{
			if ( ShouldCancel() ) return;
			var pawn = (MountedPawn)Npc;
			Npc.Animation.SetLookTarget( Suspect.GameObject );
			leader = FindLeader( pawn );
			AddTask( new OrderTask( this, Suspect.GameObject ) );
		}

		MountedPawn FindLeader( MountedPawn pawn )
		{
			foreach ( var obj in pawn.Scene.FindInPhysics( new Sphere( pawn.WorldPosition, 2048 * Units.InchesPerUnit ) ) )
			{
				var other = obj.GetComponent<MountedPawn>();
				if ( other is null || other == pawn || other.Health <= 0 ) continue;
				bool leading = (other.observation ?? other.ActiveSchedule) switch
				{
					PoliceWarningSchedule warning => warning.leader == other && warning.Suspect == Suspect,
					PrepareArrestSchedule arrest => arrest.Suspect == Suspect.GameObject,
					_ => false
				};
				if ( leading && !pawn.Scene.Trace.Ray( pawn.EyePosition, other.EyePosition ).IgnoreDynamic()
					.WithoutTags( "trigger", "npc", "player", "ragdoll" ).Run().Hit )
					return other;
			}
			return pawn;
		}
		protected override void OnEnd()
		{
			orderAge = null;
			leader = null;
			WatchingGasCan = false;
			Suspect = null;
			Npc.Animation.ClearLookTarget();
		}

		sealed class OrderTask( PoliceWarningSchedule warning, GameObject suspect ) : BaseTask
		{
			TimeUntil nextOrder;
			bool? askedToFreeze;
			bool checkedTarget;
			bool backingArrest;
			bool approaching;
			Stimulus? initialNoise;
			Vector3 lastSeen;
			protected override void OnStart()
			{
				initialNoise = Npc.Senses.Disturbance;
				if ( warning.WatchingGasCan ) nextOrder = 2 - ((MountedPawn)Npc).Reactivity;
				lastSeen = suspect.WorldPosition;
			}
			protected override TaskResult OnUpdate()
			{
				var pawn = (MountedPawn)Npc;
				if ( approaching && pawn.Movement.Status != MovementLayer.MovementStatus.Moving )
					StopApproach();
				var shot = pawn.Senses.Disturbance;
				var leader = warning.leader;
				bool hasLeader = leader.IsValid() && leader.Health > 0 && leader != pawn;
				bool leaderEngaged = hasLeader && leader.opponent == suspect;
				if ( shot is { Kind: StimulusKinds.Gunshot } && shot != initialNoise
					&& (shot.Value.Source == suspect || (leaderEngaged && shot.Value.Source == warning.leader.GameObject)) )
				{
					pawn.lastNoise = shot;
					pawn.Confront( suspect );
					return TaskResult.Success;
				}
				if ( hasLeader && (leader.observation ?? leader.ActiveSchedule) is PrepareArrestSchedule arresting && arresting.Suspect == suspect )
				{
					warning.WatchingGasCan = false;
					backingArrest = true;
					return TaskResult.Running;
				}
				if ( backingArrest && hasLeader && !leaderEngaged ) return TaskResult.Success;
				backingArrest = false;
				if ( leader != pawn && !leaderEngaged && !(leader.IsValid() && leader.Health > 0
					&& leader.ActiveSchedule is PoliceWarningSchedule other && other.leader == leader && other.Suspect == warning.Suspect) )
					warning.leader = warning.FindLeader( pawn );
				if ( !checkedTarget && warning.Suspect is BaseNpc npc && warning.leader.ActiveSchedule is PoliceWarningSchedule { orderAge: { } age } && age >= 0.1f )
				{
					checkedTarget = true;
					if ( GunfireTarget( npc )?.GetComponent<PlayerController>().IsValid() == true )
					{
						pawn.Confront( suspect );
						return TaskResult.Success;
					}
				}
				if ( warning.leader != pawn ) return TaskResult.Running;
				if ( nextOrder > 0 ) return TaskResult.Running;
				var held = suspect.GetComponent<BaseInventoryComponent>()?.ActiveItem;
				if ( warning.WatchingGasCan && held is not Weapons.GasCan )
				{
					nextOrder = 2 - pawn.Reactivity;
					return Game.Random.Float() > pawn.Curiosity * 0.5f ? TaskResult.Success : TaskResult.Running;
				}
				bool visible = pawn.HasLineOfSight( suspect );
				if ( warning.WatchingGasCan && held is Weapons.GasCan { IsPouring: false } heldCan )
				{
					nextOrder = 2 - pawn.Reactivity;
					float range = heldCan.Threat.RecognitionDistance + warning.BodyRadius;
					bool distant = pawn.WorldPosition.DistanceSquared( suspect.WorldPosition ) > range * range;
					if ( visible && !distant ) return TaskResult.Running;
					if ( distant || Game.Random.Float() < pawn.Curiosity )
					{
						var approach = distant ? new MoveToTask( suspect, range ) : new MoveToTask( suspect );
						approach.Speed = pawn.Movement.WalkSpeed;
						warning.AddTask( approach );
						warning.AddTask( new OrderTask( warning, suspect ) );
					}
					return TaskResult.Success;
				}
				if ( !visible )
				{
					pawn.observation = pawn.Investigate( lastSeen, pawn.Movement.RunSpeed );
					return TaskResult.Success;
				}
				lastSeen = suspect.WorldPosition;
				if ( warning.WatchingGasCan )
				{
					warning.WatchingGasCan = false;
					if ( pawn.Commands.PouringGas is { Length: > 0 } linesAboutGas )
					{
						var warningLine = Game.Random.FromArray( linesAboutGas );
						pawn.PlayVoice( warningLine.Path, false, interrupt: true );
						nextOrder = warningLine.Duration;
					}
					return TaskResult.Running;
				}
				if ( askedToFreeze.HasValue && held is Weapons.GasCan { IsPouring: true } )
				{
					pawn.Confront( suspect );
					return TaskResult.Success;
				}
				bool moving = warning.IsMoving;
				if ( !moving && (held is not BaseCombatWeapon || held is Weapons.Weapon { Violent: false } and not (Weapons.GasCan or Weapons.Urethra)) )
				{
					var arrest = pawn.GetSchedule<PrepareArrestSchedule>();
					arrest.Suspect = suspect;
					if ( arrest.CanApproach( pawn ) ) pawn.observation = arrest;
					return TaskResult.Success;
				}
				if ( askedToFreeze.HasValue && warning.Suspect is BaseNpc )
				{
					pawn.Confront( suspect );
					return TaskResult.Success;
				}
				if ( askedToFreeze == false && pawn.Anger > Game.Random.Float() )
				{
					if ( pawn.Commands.Disobeyed is { Length: > 0 } replies )
						pawn.PlayVoice( Game.Random.FromArray( replies ).Path, false, interrupt: true );
					pawn.Confront( suspect );
					return TaskResult.Success;
				}
				if ( askedToFreeze == moving ) pawn.Anger = System.MathF.Min( 1, pawn.Anger + pawn.Temper );
				askedToFreeze = moving;
				var lines = moving ? pawn.Commands.Freeze : held is Weapons.Urethra ? pawn.Commands.PullUpPants : pawn.Commands.DropWeapon;
				if ( lines is not { Length: > 0 } ) return TaskResult.Success;
				warning.orderAge = 0;
				suspect.GetComponent<MountedPawn>()?.OrderedToStop( pawn.GameObject );
				pawn.AnnounceOrder();
				var line = Game.Random.FromArray( lines );
				pawn.PlayVoice( line.Path, false, interrupt: true );
				var stopDistance = (400 + 700 * (1 - pawn.Anger)) * Units.InchesPerUnit;
				var approachDistance = stopDistance + warning.BodyRadius;
				if ( pawn.WorldPosition.DistanceSquared( lastSeen ) >= approachDistance * approachDistance )
				{
					pawn.Movement.MoveTo( lastSeen, stopDistance, pawn.Movement.RunSpeed, suspect );
					approaching = true;
				}
				nextOrder = line.Duration + (moving && warning.Suspect is BaseNpc ? 0 : pawn.Patience * (moving ? 2 : 4)) + 0.1f;
				return TaskResult.Running;
			}

			protected override void OnEnd() => StopApproach();

			void StopApproach()
			{
				if ( approaching ) Npc.Movement.Stop();
				approaching = false;
			}
		}
	}

	sealed class IdentifyWeaponSchedule : BaseSchedule
	{
		public Weapons.Weapon Weapon;
		public override int Priority => SchedulePriorities.Alert;
		protected override bool ShouldCancel() => !Weapon.IsValid() || !Weapon.IsActive || Weapon.Holder is not PlayerController player
			|| Npc.WorldPosition.DistanceSquared( player.WorldPosition ) < Weapon.Threat.RecognitionDistance * Weapon.Threat.RecognitionDistance;
		protected override void OnCancelled()
		{
			if ( Weapon.IsValid() && Weapon.IsActive && Weapon.Holder is PlayerController )
				((MountedPawn)Npc).NoticeDrawnWeapon( Weapon );
		}
		protected override void OnStart()
		{
			if ( ShouldCancel() ) return;
			var player = (PlayerController)Weapon.Holder;
			Npc.Animation.SetLookTarget( player.GameObject );
			AddTask( new WatchTask( player, this ) );
		}
		protected override void OnEnd() => Npc.Animation.ClearLookTarget();

		sealed class WatchTask( PlayerController player, IdentifyWeaponSchedule schedule ) : BaseTask
		{
			TimeUntil check;
			protected override void OnStart() => check = 2;
			protected override TaskResult OnUpdate()
			{
				if ( check > 0 ) return TaskResult.Running;
				var pawn = (MountedPawn)Npc;
				if ( !pawn.HasLineOfSight( player.GameObject ) ) return TaskResult.Success;
				if ( Game.Random.Float() < pawn.Curiosity )
				{
					schedule.AddTask( new MoveToTask( player.GameObject ) { Speed = pawn.Movement.WalkSpeed } );
					return TaskResult.Success;
				}
				check = 2;
				return TaskResult.Running;
			}
		}
	}

	sealed class GiveSpaceSchedule : BaseSchedule
	{
		public Vector3 Destination;
		public GameObject Source;
		public bool Run;
		public int WatchRank;
		public override int Priority => SchedulePriorities.Alert;
		protected override void OnStart()
		{
			var pawn = (MountedPawn)Npc;
			if ( !Run ) pawn.remainingPatience = System.MathF.Max( 0, pawn.CurrentPatience - 0.05f );
			AddTask( new MoveToTask( Destination ) { Speed = Run ? Npc.Movement.RunSpeed : Npc.Movement.WalkSpeed } );
			AddTask( new LookAtTask( Source ) );
			if ( WatchRank > 0 ) AddTask( new WatchThreatTask( Source, WatchRank ) );
		}
		protected override void OnEnd() => Npc.Animation.ClearLookTarget();
	}

	BaseSchedule WitnessReaction()
	{
		if ( bodyFire.IsValid() )
		{
			var watch = GetSchedule<WatchFireSchedule>();
			watch.Fire = bodyFire;
			return watch;
		}
		if ( observation is { } pending )
		{
			observation = null;
			return pending;
		}
		if ( Senses?.Disturbance is not { Kind: StimulusKinds.Gunshot or PoliceOrder or Weapons.Kick.MissStimulus or Weapons.Explosion.Noise } noise || noise == lastNoise ) return null;
		lastNoise = noise;
		if ( CowCalmDownChance >= 0 || Rearing is not null )
		{
			if ( ActiveSchedule is BackKickSchedule or ScaredCowSchedule or RearUpSchedule or ChargeSchedule ) return null;
			if ( Rearing is not null ) return PrepareRearUp( null, Game.Random.Float() <= 0.5f ? Rearing.Gesture : "idle" );
			scaredCowRuns = 2;
			return SelectCowRun();
		}
		if ( WitnessRange <= 0 && Cat is not { HearsDanger: true } ) return null;
		if ( calm > 0 || (ActiveSchedule?.Priority >= SchedulePriorities.Alert && ActiveSchedule is not WatchPersonSchedule) ) return null;
		if ( Cat is { HearsDanger: true } ) return EscapeNoise( noise.Position );
		if ( BiteDamage > 0 )
		{
			if ( ActiveSchedule is FetchSchedule { Carrying: true } ) return null;
			var source = IsLiveTarget( noise.Source ) ? noise.Source : null;
			var shooter = source?.GetComponent<BaseNpc>();
			var combatTarget = GunfireTarget( shooter );
			if ( source == Hero && CanHelpCompanion( combatTarget, defending: false ) )
			{
				quarry = combatTarget;
				return GetSchedule<DogAttackSchedule>();
			}
			bool defending = combatTarget == Hero && CanHelpCompanion( source, defending: true );
			if ( source is not null && (defending || (GunCrazy && noise.Kind == StimulusKinds.Gunshot) || HatesGang( source )) )
			{
				quarry = source;
				return GetSchedule<DogAttackSchedule>();
			}
			if ( ActiveSchedule is WatchPersonSchedule watch )
			{
				if ( watch.Staring ) observation = WatchPerson( source, alerted: true );
				return null;
			}
			return WatchPerson( source, alerted: true );
		}
		if ( noise.Kind is StimulusKinds.Gunshot or Weapons.Explosion.Noise or Weapons.Kick.MissStimulus && !Animal && (Police || SafeDistance > 0)
			&& PlayerIsFriend && noise.Source.IsValid() && noise.Source.GetComponent<PlayerController>().IsValid() )
			return Police ? null : ObserveSource( noise.Source );
		if ( noise.Kind == StimulusKinds.Gunshot && (Police || SafeDistance > 0) && noise.Source.IsValid() )
		{
			if ( ZombieNear( noise.Source, noise.Position ) ) return ObserveSource( noise.Source );
		}
		if ( noise.Kind == Weapons.Explosion.Noise )
		{
			if ( Police ) return InvestigateBlast( noise );
			if ( Animal || SafeDistance <= 0 ) return null;
			bool friendly = noise.Source.IsValid() && SameGang( noise.Source.GetComponent<MountedPawn>() );
			float distance = (WorldPosition - noise.Position).WithZ( 0 ).Length;
			float safe = HasViolentWeapon ? System.MathF.Max( 150 * Units.InchesPerUnit, SafeDistance * 0.5f ) : SafeDistance;
			if ( !friendly && noise.Source.IsValid() && distance < safe && (!HasViolentWeapon || Courage <= Game.Random.Float()) )
				return EscapeNoise( noise.Position, safe );
			return Watch( noise.Position );
		}
		if ( noise.Kind == Weapons.Kick.MissStimulus )
			return !Animal && noise.Source.IsValid() ? Watch( noise.Position, noise.Source ) : null;
		if ( noise.Kind == StimulusKinds.Gunshot && !Police && SafeDistance > 0 && noise.Source.IsValid() )
		{
			var source = noise.Source;
			bool player = source.GetComponent<PlayerController>().IsValid();
			var shooter = source.GetComponent<BaseNpc>();
			bool sameGang = SameGang( shooter as MountedPawn );
			var attacked = GunfireTarget( shooter );
			var target = sameGang ? attacked : source;
			bool responds = sameGang || Defends( attacked ) || ((player || (GunCrazy && shooter.IsValid())) && HasLineOfSight( source ));
			if ( responds )
			{
				if ( target.IsValid() && target != GameObject && WillReturnFire( target, sameGang ) )
				{
					opponent = target;
					return SelectGunfight();
				}
				if ( player ) return Watch( noise.Position, source );
			}
			if ( shooter.IsValid() && !sameGang ) return Watch( noise.Position, source );
		}
		if ( noise.Kind == PoliceOrder && (Animal || (!Police && HasViolentWeapon && Courage > Game.Random.Float())) ) return null;
		if ( noise.Kind == PoliceOrder && Police && HasViolentWeapon && noise.Source.IsValid()
			&& noise.Source.GetComponent<MountedPawn>() is { ActiveSchedule: PoliceWarningSchedule order } officer && officer != this )
		{
			var investigate = GetSchedule<InvestigateOrderSchedule>();
			investigate.Officer = officer;
			investigate.Suspect = order.Suspect;
			investigate.TargetPosition = noise.Position;
			investigate.Speed = Movement.RunSpeed;
			return investigate;
		}
		return Police ? Investigate( noise.Position ) : Watch( noise.Position );
	}

	sealed class InvestigateOrderSchedule : InvestigateSchedule
	{
		public MountedPawn Officer;
		public Component Suspect;

		protected override void OnStart()
		{
			base.OnStart();
			AddTask( new CheckOrderTask( Officer, Suspect ) );
		}

		sealed class CheckOrderTask( MountedPawn officer, Component suspect ) : BaseTask
		{
			protected override TaskResult OnUpdate()
			{
				var pawn = (MountedPawn)Npc;
				if ( officer.IsValid() && officer.ActiveSchedule is PoliceWarningSchedule order && order.Suspect == suspect
					&& suspect.IsValid()
					&& pawn.CanWitness( suspect.GameObject ) && pawn.HasLineOfSight( officer.GameObject ) )
				{
					pawn.DrawFirearm();
					var warning = pawn.GetSchedule<PoliceWarningSchedule>();
					warning.Suspect = suspect;
					pawn.observation = warning;
				}
				return TaskResult.Success;
			}
		}
	}

	BaseSchedule InvestigateBlast( Stimulus noise )
	{
		var source = noise.Source;
		if ( !IsLiveTarget( source ) ) return null;
		if ( source.GetComponent<MountedPawn>() is { } ally && (ally.Authority || ally.FriendOfAuthority) ) return null;
		if ( !HasViolentWeapon ) return EscapeNoise( noise.Position, WitnessSafeDistance );

		var blast = Scene.Trace.Ray( EyePosition, noise.Position ).IgnoreDynamic().IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger" ).Run();
		if ( blast.Hit )
		{
			bool nearby = WorldPosition.DistanceSquared( source.WorldPosition ) <= GunfireHearingRange * GunfireHearingRange;
			return Investigate( nearby ? source.WorldPosition : noise.Position, Movement.RunSpeed );
		}
		if ( !CanWitness( source ) ) return Investigate( noise.Position );
		if ( source.GetComponent<BaseInventoryComponent>()?.ActiveItem is Weapons.Weapon { Violent: true } weapon )
		{
			var warning = GetSchedule<PoliceWarningSchedule>();
			warning.Suspect = weapon.Holder as Component;
			return warning;
		}
		var arrest = GetSchedule<PrepareArrestSchedule>();
		arrest.Suspect = source;
		return arrest.CanApproach( this ) && arrest.InRange( this ) ? arrest : Investigate( source.WorldPosition, Movement.RunSpeed );
	}

	BaseSchedule ObserveSource( GameObject source ) => HasLineOfSight( source ) ? Watch( source.WorldPosition, source ) : Investigate( source.WorldPosition, Movement.RunSpeed );

	bool ZombieNear( GameObject source, Vector3 position )
	{
		const float range = 2000 * Units.InchesPerUnit;
		// Pawn origins are at the feet. Check visibility from the weapon carrier's body.
		var height = source.GetComponent<BaseNpc>()?.EyeHeight ?? source.GetComponent<PlayerController>()?.BodyHeight ?? 0;
		var origin = position + Vector3.Up * (height * 0.5f);
		foreach ( var npc in Scene.GetSystem<NpcSystem>().Npcs )
		{
			if ( npc is not MountedPawn { Zombie: true, Health: > 0 } zombie || zombie.WorldPosition.DistanceSquared( position ) > range * range ) continue;
			if ( !Scene.Trace.Ray( origin, zombie.CollisionCenter ).IgnoreGameObjectHierarchy( source )
				.IgnoreGameObjectHierarchy( zombie.GameObject ).IgnoreDynamic().WithoutTags( "trigger" ).Run().Hit ) return true;
		}
		return false;
	}

	static GameObject GunfireTarget( BaseNpc shooter ) => shooter is MountedPawn pawn ? pawn.opponent : (shooter?.ActiveSchedule as CombatEngageSchedule)?.Target;

	bool SameGang( MountedPawn other ) => Gang is { Length: > 0 } && Gang == other?.Gang;

	bool Defends( GameObject target ) => target.IsValid() && (target == GameObject || SameGang( target.GetComponent<MountedPawn>() )
		|| (PlayerIsFriend && target.GetComponent<PlayerController>().IsValid()));

	bool WillReturnFire( GameObject target, bool helpingGangmate = false ) => HasUsableWeapon && Health >= FleeBelowHealth
		&& IsLiveTarget( target ) && (helpingGangmate || Courage > Game.Random.Float());

	EscapeSchedule EscapeNoise( Vector3 origin, float? distance = null )
	{
		var escape = GetSchedule<EscapeSchedule>();
		escape.NoisePosition = origin;
		escape.Distance = distance ?? WorldPosition.Distance( origin ) + Senses.SightRange;
		return escape;
	}

	InvestigateSchedule Investigate( Vector3 point, float? speed = null )
	{
		var investigate = GetSchedule<InvestigateSchedule>();
		investigate.TargetPosition = point;
		investigate.Speed = speed;
		return investigate;
	}

	WatchNoiseSchedule Watch( Vector3 point, GameObject interest = null, GameObject victim = null )
	{
		var watch = GetSchedule<WatchNoiseSchedule>();
		watch.Position = point;
		watch.Interest = interest;
		watch.Victim = victim;
		return watch;
	}

	sealed class WatchNoiseSchedule : BaseSchedule
	{
		public Vector3 Position { get; set; }
		public GameObject Interest { get; set; }
		public GameObject Victim { get; set; }
		Stimulus? lastShot;
		TimeUntil nextInterestCheck;

		protected override bool ShouldCancel()
		{
			if ( Interest is null ) return false;
			if ( !Interest.IsValid() ) return true;
			var pawn = (MountedPawn)Npc;
			if ( nextInterestCheck <= 0 )
			{
				nextInterestCheck = Game.Random.Float( 1, 2 );
				var actor = Interest.GetComponent<BaseNpc>();
				var target = GunfireTarget( actor );
				if ( IsLiveTarget( target ) && target != pawn.GameObject )
				{
					bool ally = pawn.SameGang( actor as MountedPawn );
					if ( ally || (pawn.PlayerIsFriend && target.GetComponent<PlayerController>().IsValid()) )
					{
						pawn.opponent = ally ? target : Interest;
						return true;
					}
				}
			}
			if ( pawn.Senses?.Disturbance is not { Kind: StimulusKinds.Gunshot } shot || shot.Source != Interest || shot == lastShot ) return false;
			lastShot = shot;
			if ( pawn.Police || pawn.SafeDistance <= 0 ) return false;
			bool friendlyPlayer = pawn.PlayerIsFriend && Interest.GetComponent<PlayerController>().IsValid();
			if ( !pawn.HasLineOfSight( Interest ) )
			{
				if ( !friendlyPlayer ) return false;
				pawn.observation = pawn.Investigate( shot.Position, pawn.Movement.RunSpeed );
				return true;
			}
			if ( friendlyPlayer || pawn.ZombieNear( shot.Source, shot.Position ) ) return false;

			if ( pawn.WillReturnFire( Interest ) )
				pawn.opponent = Interest;
			else
				pawn.observation = pawn.EscapeNoise( shot.Position, pawn.SafeDistance );
			return true;
		}
		public override int Priority => SchedulePriorities.Alert;
		protected override void OnStart()
		{
			Npc.GetComponent<CarriedAccessories>()?.Drop();
			nextInterestCheck = 0;
			lastShot = Npc.Senses?.Disturbance;
			if ( Interest.IsValid() && Interest.GetComponent<PlayerController>().IsValid() )
			{
				Npc.Animation.SetLookTarget( Position );
				AddTask( new WaitTask( Game.Random.Float() ) );
				var lines = ((MountedPawn)Npc).Surprised;
				AddTask( new SurprisedLineTask( Interest, lines is { Length: > 0 } ? Game.Random.FromArray( lines ) : default, gesture: true ) );

				AddTask( new WatchPlayerTask( Interest, Game.Random.Float( 1, 2 ) * (Game.Random.Int( 5, 13 ) + 2) ) );
			}
			else
			{
				AddTask( Interest.IsValid() ? new LookAtTask( Interest ) : new LookAtTask( Position ) );
				AddTask( Interest.IsValid() && Interest.GetComponent<BaseNpcInventory>()?.ActiveItem is Weapons.Weapon { Threat.Rank: > 0 } weapon
					? new WatchThreatTask( Interest, weapon.Threat.Rank ) : new WaitTask( 1f ) );
			}
		}
		protected override void OnEnd() => Npc.Animation.ClearLookTarget();
	}

	void ConsiderDrawingWeapon()
	{
		if ( (GunCrazy || Game.Random.Float() < SwitchWeaponFrequency) && HasViolentWeapon ) DrawFirearm();
	}

	sealed class WatchThreatTask( GameObject shooter, int rank ) : BaseTask
	{
		readonly float interval = Game.Random.Float( 0, 0.5f ) + 0.1f - rank / 10f;
		readonly int patience = Game.Random.Int( 0, 12 ) + rank + 5;
		TimeUntil nextCheck;
		int missed;

		protected override void OnStart()
		{
			var pawn = (MountedPawn)Npc;
			pawn.ConsiderDrawingWeapon();
		}

		protected override TaskResult OnUpdate()
		{
			if ( !IsLiveTarget( shooter ) ) return TaskResult.Success;
			if ( nextCheck > 0 ) return TaskResult.Running;
			nextCheck = interval;
			var pawn = (MountedPawn)Npc;
			if ( shooter.GetComponent<BaseInventoryComponent>()?.ActiveItem is not Weapons.Weapon { Violent: true } weapon || !pawn.HasLineOfSight( shooter ) )
				return ++missed > patience ? TaskResult.Success : TaskResult.Running;

			missed = 0;
			if ( pawn.Stationary || weapon.Threat.Rank <= 0 ) return TaskResult.Running;
			var offset = pawn.WorldPosition - shooter.WorldPosition;
			var horizontal = offset.WithZ( 0 );
			if ( pawn.HasViolentWeapon )
			{
				float safe = System.MathF.Max( 150 * Units.InchesPerUnit, pawn.SafeDistance * 0.5f );
				if ( horizontal.Length >= safe - 70 * Units.InchesPerUnit || horizontal.IsNearlyZero() ) return TaskResult.Running;
				if ( pawn.Movement.ProjectPoint( pawn.WorldPosition + horizontal.Normal * safe ) is not { } point ) return TaskResult.Running;
				pawn.observation = pawn.MoveAway( shooter, point, run: true, watchRank: weapon.Threat.Rank );
				return TaskResult.Success;
			}
			var forward = shooter.GetComponent<PlayerController>()?.EyeTransform.Rotation.Forward ?? shooter.WorldRotation.Forward;
			if ( offset.Length <= weapon.Threat.RecognitionDistance && forward.Dot( offset.Normal ) > 0.995f
				&& Game.Random.Float() <= pawn.Reactivity + (pawn.Reactivity + 1) * 0.5f )
			{
				float range = pawn.SafeDistance * 1.1f;
				pawn.observation = Game.Random.Float() > pawn.CurrentPatience ? pawn.EscapeFrom( shooter, range )
					: pawn.GiveSpace( shooter, forward, horizontal, range );
				if ( pawn.observation is not null ) return TaskResult.Success;
			}
			if ( horizontal.Length >= pawn.SafeDistance - 70 * Units.InchesPerUnit ) return TaskResult.Running;
			pawn.FleeFromThreat( shooter );
			return TaskResult.Success;
		}
	}

	sealed class WatchPlayerTask( GameObject player, float duration ) : WaitTask( duration )
	{
		Stimulus? previous;
		TimeUntil nextComment;

		protected override void OnStart()
		{
			base.OnStart();
			previous = Npc.Senses?.Disturbance;
			((MountedPawn)Npc).ConsiderDrawingWeapon();
		}

		protected override TaskResult OnUpdate()
		{
			var pawn = (MountedPawn)Npc;
			if ( Npc.Senses?.Disturbance is { Kind: Weapons.Kick.MissStimulus } kick && kick.Source == player && kick != previous )
			{
				previous = kick;
				if ( nextComment <= 0 && pawn.WatchingCrazy is { Length: > 0 } lines && player.GetComponent<BaseInventoryComponent>()?.ActiveItem is Weapons.Kick foot
					&& pawn.WorldPosition.Distance( player.WorldPosition ) > 2 * foot.PlayerRange && Game.Random.Float() < 0.1f )
				{
					var line = Game.Random.FromArray( lines );
					pawn.PlayVoice( line.Path, false, interrupt: true );
					nextComment = line.Duration + Game.Random.Float();
				}
			}
			return nextComment > 0 ? TaskResult.Running : base.OnUpdate();
		}
	}

	sealed class SurprisedLineTask( GameObject interest, VoiceLine line, bool gesture = false ) : WaitTask( line.Duration )
	{
		protected override void OnStart()
		{
			base.OnStart();
			if ( interest.IsValid() ) Npc.Animation.SetLookTarget( interest );
			var pawn = (MountedPawn)Npc;
			if ( line.Path is not null ) pawn.PlayVoice( line.Path, false );
			if ( gesture ) pawn.GestureWhileTalking();
		}
	}

	sealed class WatchFireSchedule : BaseSchedule
	{
		public Component Fire { get; set; }
		public override int Priority => SchedulePriorities.Alert;
		protected override void OnStart()
		{
			Npc.Animation.SetLookTarget( Fire.GameObject.Root );
			AddTask( new WatchTask( Fire ) );
		}
		protected override void OnEnd()
		{
			((MountedPawn)Npc).bodyFire = null;
			Npc.Animation.ClearLookTarget();
		}

		sealed class WatchTask( Component fire ) : BaseTask
		{
			readonly float interestInterval = Game.Random.Float( 1f, 2f );
			TimeUntil nextInterestCheck;
			TimeUntil nextSightCheck;
			protected override void OnStart() => nextInterestCheck = interestInterval;

			protected override TaskResult OnUpdate()
			{
				if ( !fire.IsValid() || !fire.Active ) return TaskResult.Success;
				if ( nextSightCheck > 0 ) return TaskResult.Running;
				nextSightCheck = 0.25f;
				var pawn = (MountedPawn)Npc;
				var actor = fire.GameObject.Root;
				if ( !IsLiveTarget( actor ) || pawn.WorldPosition.DistanceSquared( actor.WorldPosition ) > pawn.WitnessRange * pawn.WitnessRange
					|| !pawn.CanWitness( actor ) ) return TaskResult.Success;
				if ( nextInterestCheck > 0 ) return TaskResult.Running;
				nextInterestCheck = interestInterval;
				if ( actor.GetComponent<MountedPawn>() is { Animal: false } burning )
				{
					var attacker = fire is BodyFire body ? body.Attacker : burning.opponent;
					if ( attacker == actor || !IsLiveTarget( attacker ) ) return TaskResult.Running;
					var threat = pawn.SameGang( burning ) ? attacker
						: pawn.PlayerIsFriend && attacker.GetComponent<PlayerController>().IsValid() ? actor : null;
					if ( threat.IsValid() && threat != pawn.GameObject )
					{
						if ( pawn.Health >= pawn.FleeBelowHealth && pawn.HasUsableWeapon ) pawn.opponent = threat;
						else pawn.danger = threat;
						return TaskResult.Success;
					}
				}
				else if ( actor.GetComponent<PlayerController>().IsValid() && pawn.FireRemarks is { Length: > 0 } lines && Game.Random.Float() < 0.6f )
				{
					var line = Game.Random.FromArray( lines );
					pawn.PlayVoice( line.Path, false, interrupt: true );
					nextInterestCheck = interestInterval + line.Duration + Game.Random.Float();
				}
				return TaskResult.Running;
			}
		}
	}

	void AlertAnimalAttackWitnesses( GameObject victim = null )
	{
		foreach ( var obj in Scene.FindInPhysics( new Sphere( WorldPosition, AnimalAttackRange ) ) )
			if ( obj != victim && obj.GetComponent<MountedPawn>() is { } witness && witness != this )
				witness.WitnessAnimalAttack( this, victim );
	}

	void WitnessAnimalAttack( MountedPawn animal, GameObject victim = null )
	{
		var attacker = animal.GameObject;
		if ( Health <= 0 || !HearsAnimalAttacks || opponent.IsValid() || (calm > 0 && lastThreat == attacker) ) return;
		if ( DogFriend && victim != GameObject && attacker.Tags.Has( "postal2_dog" ) ) return;
		if ( WorldPosition.DistanceSquared( animal.WorldPosition ) > animal.AnimalAttackRange * animal.AnimalAttackRange ) return;
		if ( CowCalmDownChance >= 0 || Rearing is not null )
		{
			StartledByAnimal( animal );
			return;
		}
		if ( BiteDamage > 0 )
		{
			if ( ActiveSchedule is FetchSchedule { Carrying: true } ) return;
			if ( victim.IsValid() && affection > 0 && victim == Hero ) { HelpCompanion( attacker, defending: true ); return; }
			if ( victim.IsValid() && animal.Hero == Hero && Hero.IsValid() && Hero.GetComponent<PlayerController>().IsValid()
				&& HelpCompanion( victim, defending: false ) ) return;
			if ( ActiveSchedule?.Priority >= SchedulePriorities.Alert && ActiveSchedule is not WatchPersonSchedule { Staring: true } ) return;
			if ( HatesGang( attacker ) ) quarry = attacker;
			else observation = WatchPerson( attacker, alerted: true );
		}
		else if ( Cat is { HearsDanger: true } )
		{
			if ( ActiveSchedule?.Priority >= SchedulePriorities.Survival ) return;
			observation = EscapeNoise( animal.WorldPosition );
		}
		else if ( !Police && PlayerIsFriend && animal.Hero.IsValid() && animal.Hero.GetComponent<PlayerController>().IsValid() )
			observation = Watch( animal.WorldPosition );
		else if ( HasUsableWeapon )
		{
			opponent = attacker;
			Vocalize( AttackAnimal );
		}
		else
			danger = attacker;

		lastThreat = attacker;
		calm = 3f;
		EndCurrentSchedule();
	}

	void IDamageable.IEvents.OnDamaged( IDamageable.DamageEvent hit )
	{
		var victim = hit.Victim;
		var attacker = hit.Instigator;
		if ( !Networking.IsHost || Health <= 0 || WitnessRange <= 0 || hit.AcceptedDamage <= 0
			|| victim == GameObject || !victim.IsValid()
			|| opponent.IsValid() ) return;
		if ( !victim.GetComponent<BaseNpc>().IsValid() && !victim.GetComponent<PlayerController>().IsValid() ) return;
		if ( hit.DamageInfo.Tags.Has( "burn" ) && !Police && BiteDamage <= 0 && !bodyFire.IsValid()
			&& !(ActiveSchedule?.Priority >= SchedulePriorities.Alert) && !danger.IsValid()
			&& WorldPosition.DistanceSquared( victim.WorldPosition ) <= WitnessRange * WitnessRange
			&& FindBodyFire( victim ) is { Active: true } fire && CanWitness( victim ) )
		{
			EndCurrentSchedule();
			bodyFire = fire;
			return;
		}
		if ( attacker == GameObject || victim == attacker || !attacker.IsValid() || (calm > 0 && lastThreat == attacker) ) return;
		var actor = attacker.GetComponent<BaseNpc>();
		if ( !actor.IsValid() && !attacker.GetComponent<PlayerController>().IsValid() ) return;
		if ( WorldPosition.DistanceSquared( victim.WorldPosition ) > WitnessRange * WitnessRange ) return;
		if ( actor is MountedPawn other && (SameGang( other ) || (Police && (other.Authority || other.FriendOfAuthority))) ) return;
		bool shot = hit.DamageInfo.Tags.Has( "bullet" ) || hit.DamageInfo.Tags.Has( "buckshot" );
		if ( !shot )
		{
			var weapon = hit.DamageInfo.Weapon?.GetComponent<BaseCombatWeapon>();
			if ( !weapon.IsValid() || weapon is Weapons.Weapon { Violent: false } ) return;
		}

		if ( BiteDamage > 0 )
		{
			if ( victim == Hero ) HelpCompanion( attacker, defending: true );
			else if ( attacker == Hero ) HelpCompanion( actor is MountedPawn owner ? owner.opponent : victim, defending: false );
			return;
		}
		bool friend = !Police && PlayerIsFriend && attacker.GetComponent<PlayerController>().IsValid();
		if ( !(friend && shot) && (!CanWitness( victim ) || !CanWitness( attacker )) ) return;
		lastThreat = attacker;
		calm = 3f;
		if ( friend )
			observation = HasLineOfSight( attacker ) ? Watch( victim.WorldPosition, attacker, victim ) : Investigate( attacker.WorldPosition, Movement.RunSpeed );
		else if ( HasUsableWeapon && Health >= FleeBelowHealth && (Police || Game.Random.Float() < Courage) )
		{
			bool helpingGang = SameGang( victim.GetComponent<MountedPawn>() );
			if ( Police || GunCrazy || helpingGang || attacker.GetComponent<PlayerController>().IsValid() )
				opponent = attacker;
			else
				observation = Watch( attacker.WorldPosition, victim: victim );
		}
		else if ( SafeDistance > 0 )
		{
			danger = attacker;
			Vocalize( Screams );
		}
		else return;
		EndCurrentSchedule();
	}

	bool CanWitness( GameObject actor )
	{
		var direction = (actor.WorldPosition - WorldPosition).Normal;
		return WorldRotation.Forward.Dot( direction ) > SeeViewCone && HasLineOfSight( actor );
	}

	bool HasLineOfSight( GameObject actor )
	{
		var point = actor.GetComponent<BaseNpc>()?.EyePosition ?? actor.GetComponent<PlayerController>()?.EyeTransform.Position ?? actor.GetBounds().Center;
		var trace = Scene.Trace.Ray( EyePosition, point ).IgnoreGameObjectHierarchy( GameObject )
			.IgnoreGameObjectHierarchy( actor ).WithoutTags( "trigger" ).Run();
		return !trace.Hit;
	}
}
