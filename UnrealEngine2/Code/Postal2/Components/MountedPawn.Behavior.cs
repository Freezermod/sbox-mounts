using Sandbox;
using Sandbox.Npcs;
using Sandbox.Npcs.Schedules;
using Sandbox.Npcs.Tasks;

namespace UnrealEngine2.Postal2.Npcs;

public sealed partial class MountedPawn
{
	[Property] public bool AnswersQuestions { get; set; }
	[Property] public float IdleFartChance { get; set; }
	[Property] public string[] FartSounds { get; set; }
	[Property] public VoiceLine[] PleasureResponses { get; set; }
	[Property] public float GrossThingRange { get; set; }
	[Property] public bool NoticesGrossThings { get; set; }
	[Property] public float IdleSneezeChance { get; set; }
	[Property] public VoiceLine[] Sneezes { get; set; }
	[Property] public CatchableCat Cat { get; set; }
	[Property] public float CatScareSpeed { get; set; }
	[Property] public string[] CallCat { get; set; }
	[Property] public string[] HateCat { get; set; }

	internal static bool IsRunningOnContact( BaseNpc npc, PlayerController player )
	{
		static bool Running( Vector3 velocity, float walk, float run ) =>
			run > walk && velocity.WithZ( 0 ).Length > (walk + run) * 0.5f;

		// Wish velocity survives the collision that stops the player.
		return player.IsValid() ? Running( player.WishVelocity, player.WalkSpeed, player.RunSpeed )
			: npc?.Movement is { } move && Running( GetVelocity( npc.GameObject ), move.WalkSpeed, move.RunSpeed );
	}

	internal void BumpedBy( BaseNpc npc )
	{
		var running = ActiveSchedule is EscapeSchedule;
		if ( npc is MountedPawn person )
		{
			if ( !running && Cat.FriendlyCalls )
			{
				if ( Game.Random.Float() < 0.16f ) person.Vocalize( person.CallCat );
			}
			else if ( (person.Police || person.Authority) && Game.Random.Float() < 0.16f )
				person.Vocalize( person.HateCat );
			else if ( Game.Random.Float() < (running ? 0.03f : 0.16f) )
				person.Vocalize( Game.Random.Float() < 0.5f ? person.CallCat : person.HateCat );
		}

		if ( running || danger.IsValid() ) return;
		danger = npc.GameObject;
		EndCurrentSchedule();
	}

	internal bool CanConverse => AnswersQuestions && !vomiting && !kicking && !opponent.IsValid() && !danger.IsValid()
		&& !(ActiveSchedule?.Priority >= SchedulePriorities.Combat);

	[Property] public string Gang { get; set; }
	[Property] public float SafeDistance { get; set; }
	float EscapeDistance => Police ? WitnessSafeDistance : SafeDistance;
	[Property] public float FriendlyDamageRemaining { get; set; }
	GameObject danger;
	const int BurningRun = -1;
	[Sync( SyncFlags.FromHost ), Change( nameof( OnScaredRunChanged ) )] int ScaredRun { get; set; }

	void OnScaredRunChanged( int before, int after )
	{
		if ( !Renderer.IsValid() ) return;
		var parameters = Renderer.Animation.Parameters;
		parameters.TrySet( "scared_run", after != 0 ? 1f : 0f );
		parameters.TrySet( "scared_style", after == BurningRun ? -1f : System.Math.Max( 0, after - 1 ) );
	}

	void NoticeAttacker( IDamageable.DamageEvent hit, bool zombieBladeHit )
	{
		if ( Zombie )
		{
			if ( !Stationary && (hit.AcceptedDamage > 0 || zombieBladeHit) && opponent != hit.Instigator && Hunt( hit.Instigator ) )
				EndCurrentSchedule();
			return;
		}
		if ( Stationary || (SafeDistance <= 0 && BiteDamage <= 0 && !Cat.IsValid() && CowCalmDownChance < 0 && Rearing is null && !HasUsableWeapon) ) return;
		var attacker = hit.Instigator;
		if ( !attacker.IsValid() || attacker == GameObject ) return;
		var player = attacker.GetComponent<PlayerController>();
		var pawn = attacker.GetComponent<BaseNpc>();
		if ( !player.IsValid() && !pawn.IsValid() ) return;
		if ( EnemyAbandonRadius > 0 )
		{
			if ( !IsLiveTarget( opponent ) && pawn is MountedPawn { Animal: true, EnemyAbandonRadius: <= 0 } )
			{
				opponent = attacker;
				EndCurrentSchedule();
			}
			return;
		}
		if ( Rearing is not null )
		{
			if ( hit.AcceptedDamage <= 0 ) return;
			var tags = hit.DamageInfo.Tags;
			bool rearUp = Rearing.Weekend && tags.Has( "melee" ) && (tags.Has( "crush" ) || tags.Has( "sever" ));
			if ( !rearUp && pawn is MountedPawn { Animal: true } ) return;
			if ( (ActiveSchedule as RearUpSchedule ?? observation as RearUpSchedule) is { } reacting )
			{
				if ( !IsLiveTarget( reacting.Attacker ) ) reacting.Attacker = attacker;
				return;
			}
			if ( ActiveSchedule is ChargeSchedule charge && !rearUp )
			{
				float chance = Game.Random.Float();
				if ( chance < 0.15f )
				{
					EndCurrentSchedule();
					observation = PrepareRearUp( attacker, chance < 0.075f ? "gore" : "buck" );
				}
				else if ( charge.Target != attacker )
				{
					EndCurrentSchedule();
					ChargeAt( attacker );
				}
			}
			else
			{
				EndCurrentSchedule();
				observation = PrepareRearUp( attacker, Rearing.Gesture );
			}
			return;
		}
		if ( CowCalmDownChance >= 0 )
		{
			if ( hit.AcceptedDamage > 0 ) ScareCow();
			return;
		}
		if ( HandleDervishHit( attacker, hit.AcceptedDamage ) ) return;
		if ( ShockCycle > 0 && (shockSource.IsValid() || CowerRate != 0) )
		{
			if ( CowerRate > 0 && hit.AcceptedDamage > 0 ) PleadOrCry( false );
			return;
		}
		if ( BiteDamage > 0 )
		{
			Retaliate( attacker );
			return;
		}
		if ( player.IsValid() && FriendlyDamageRemaining > 0 )
		{
			FriendlyDamageRemaining -= hit.AcceptedDamage;
			if ( FriendlyDamageRemaining > 0 ) return;
		}
		if ( SameGang( pawn as MountedPawn ) ) return;
		if ( Health >= FleeBelowHealth && HasUsableWeapon )
		{
			if ( (Police || Authority) && pawn is MountedPawn ally && (ally.Authority || ally.FriendOfAuthority) ) return;
			if ( Police && pawn is not MountedPawn { Animal: true } )
			{
				var weapon = hit.DamageInfo.Weapon?.GetComponent<BaseCombatWeapon>();
				bool threat = weapon is Weapons.Weapon postal ? postal.Violent : weapon.IsValid()
					|| hit.DamageInfo.Tags.Has( "bullet" ) || hit.DamageInfo.Tags.Has( "buckshot" );
				if ( !threat ) return;
			}
			if ( opponent == attacker ) return;
			opponent = attacker;
			EndCurrentSchedule();
			return;
		}
		if ( ActiveSchedule is BegSchedule )
		{
			PleadOrCry( false );
			if ( hit.AcceptedDamage > 0 && CrawlHull.IsValid() && Health <= MaxHealth * 0.4f && Health / MaxHealth < Game.Random.Float() )
			{
				EndCurrentSchedule();
				var crawl = GetSchedule<WoundedCrawlSchedule>();
				crawl.Attacker = attacker;
				observation = crawl;
				return;
			}
			if ( !hit.DamageInfo.Tags.Has( "shock" ) && Game.Random.Float() >= Health / MaxHealth * 0.25f ) return;
			danger = attacker;
			EndCurrentSchedule();
			return;
		}
		if ( ActiveSchedule is EscapeSchedule escape && escape.Attacker == attacker ) return;
		opponent = null;
		if ( BegChance > 0 && !hit.DamageInfo.Tags.Has( "shock" ) && Game.Random.Float() < BegChance )
		{
			danger = null;
			var beg = GetSchedule<BegSchedule>();
			beg.Attacker = attacker;
			EndCurrentSchedule();
			observation = beg;
			return;
		}
		if ( SafeDistance > 0 && pawn is not MountedPawn { Authority: true } && Game.Random.Float() < 0.1f )
		{
			danger = null;
			EndCurrentSchedule();
			SearchForPolice( attacker, attacker.WorldPosition, SafeDistance );
			return;
		}
		danger = attacker;
		EndCurrentSchedule();
	}

	protected override BaseSchedule SelectSchedule()
	{
		if ( MustCrawl ) return GetSchedule<WoundedCrawlSchedule>();
		var body = defeatedBody;
		defeatedBody = null;
		if ( shockSource.IsValid() ) return GetSchedule<ShockedSchedule>();
		if ( PanickingOnFire ) return GetSchedule<RunOnFireSchedule>();
		if ( flashReaction is not null ) return flashReaction;
		if ( caughtPickup.IsValid() ) return GetSchedule<CatchProjectileSchedule>();
		if ( blockingUntil > 0 ) return GetSchedule<BlockMeleeSchedule>();
		if ( scaredCowRuns > 0 ) return SelectCowRun();
		if ( SelectStartleReaction() is { } reaction ) return reaction;
		if ( RaptorRoarTime > 0 && !Stationary && Senses.FindBestTarget() is { } prey )
		{
			var approach = GetSchedule<RaptorApproachSchedule>();
			approach.Target = prey;
			return approach;
		}
		if ( zombiePickup.IsValid() ) return GetSchedule<ZombieGrabSchedule>();
		if ( Zombie && !Stationary && SelectZombiePursuit() is { } pursuit ) return pursuit;
		if ( EnemyAbandonRadius > 0 && !Stationary )
		{
			FindProtectedPlayer();
			if ( !IsLiveTarget( opponent ) || !WithinPlayerRange( opponent ) ) opponent = Senses?.FindBestTarget();
		}
		if ( SelectGunfight() is { } gunfight ) return gunfight;
		if ( Cat.IsValid() && ActiveSchedule is not RestNearPersonSchedule && !danger.IsValid() && Senses.VisibleThreats.Count > 0 )
			return FleeThreat( Senses.VisibleThreats[0] );
		if ( danger.IsValid() )
		{
			float distance = BiteDamage > 0 ? (WorldPosition - danger.WorldPosition).WithZ( 0 ).Length + Game.Random.Float( 300, 600 ) * Units.InchesPerUnit : EscapeDistance;
			var escape = Cat.IsValid() ? FleeThreat( danger ) : EscapeFrom( danger, distance );
			danger = null;
			return escape;
		}
		if ( insultedBy.IsValid() ) return GetSchedule<InsultSchedule>();
		if ( lookForTrouble ) return GetSchedule<LookForTroubleSchedule>();
		if ( WitnessReaction() is { } alert ) return alert;
		if ( RecognitionRange > 0 && ActiveSchedule is not RecognizePlayerSchedule && retryRecognition <= 0 && Senses?.FindBestTarget() is { } target && target.GetComponent<PlayerController>().IsValid() )
		{
			var recognize = GetSchedule<RecognizePlayerSchedule>();
			recognize.Player = target;
			return recognize;
		}
		if ( PlayerIsEnemy && SafeDistance > 0 && Senses?.FindNearestVisible( Disposition.Fearful )?.GetComponent<PlayerController>() is { } player
			&& !HasViolentWeapon )
		{
			var offset = (WorldPosition - player.WorldPosition).WithZ( 0 );
			if ( GiveSpace( player.GameObject, player.EyeTransform.Rotation.Forward, offset, SafeDistance ) is { } shy ) return shy;
		}
		if ( hurtByOwner && Hero.IsValid() ) return GetSchedule<CompanionSchedule>();
		if ( fetchTarget.IsValid() && (!IsLiveTarget( quarry ) || fetchTarget is FoodPickup && fetchPartner == quarry) )
			return GetSchedule<FetchSchedule>();
		if ( IsLiveTarget( quarry ) )
		{
			if ( ActiveSchedule is FetchSchedule fetch && fetch.IsFetchingFoodFrom( quarry ) ) return fetch;
			return GetSchedule<DogAttackSchedule>();
		}
		if ( HateGangTag is { Length: > 0 } && Senses.FindBestTarget() is { } enemy && HatesGang( enemy ) )
		{
			quarry = enemy;
			return GetSchedule<DogAttackSchedule>();
		}
		// On giving up the attack (25%), the dog sometimes marks the body (35%).
		if ( body.IsValid() && Game.Random.Float() < 0.25f * 0.35f )
		{
			var mark = GetSchedule<MarkBodySchedule>();
			mark.Body = body;
			return mark;
		}
		if ( IsLiveTarget( watchTarget ) ) return WatchPerson( watchTarget, growl: watchTarget != Hero );
		if ( ActiveSchedule is null && Tags.Has( "postal2_headdog" ) && Mouth.IsValid() && BiteDuration > 0 )
		{
			foreach ( var head in Scene.GetAllComponents<ZombieHead>() )
			{
				if ( head.Dissolving || head.GameObject.Parent != head.Scene ) continue;
				var eat = GetSchedule<EatZombieHeadSchedule>();
				eat.Head = head;
				return eat;
			}
		}
		if ( readyForThrow.Partner.IsValid() ) return GetSchedule<ReadyForThrowSchedule>();
		if ( ListeningToRequest ) return GetSchedule<ConversationSchedule>();
		if ( passerby.IsValid() ) return GetSchedule<GreetingSchedule>();
		if ( Hero.IsValid() && wantsAttention ) return GetSchedule<AskForAttentionSchedule>();
		if ( Hero.IsValid() && affection > 0 ) return GetSchedule<CompanionSchedule>();
		if ( kickBody.IsValid() ) return GetSchedule<KickBodySchedule>();
		if ( searchBody.IsValid() ) return GetSchedule<SearchBodySchedule>();
		if ( Cat is { Resting: true } ) return GetSchedule<RestNearPersonSchedule>();
		if ( catPartner.IsValid() ) return GetSchedule<InvestigateCatSchedule>();
		if ( ActiveSchedule is null && !Stationary && !Hero.IsValid() && RestDurations.Loop > 0 && Game.Random.Float() < 0.4f )
			return GetSchedule<IdleDogSchedule>();
		if ( ActiveSchedule is null )
		{
			remainingPatience = null;
			if ( DrawWeaponWhenIdle || RiotMode ) DrawFirearm();
			else if ( HolsterFrequency > 0 && inventory.IsValid() && inventory.ActiveItem is BaseCombatWeapon
				&& Game.Random.Float() <= HolsterFrequency ) inventory.Switch( null, allowHolster: true );
			ReportDrawnWeapon();
		}
		if ( ActiveSchedule is PhoneCallSchedule ongoing ) return ongoing;
		if ( !Stationary && protectedPlayer.IsValid() )
		{
			if ( Formation is not null ) return GetSchedule<FormationSchedule>();
			var follow = GetSchedule<FollowSchedule>();
			follow.Target = protectedPlayer.GameObject;
			return follow;
		}
		if ( !Stationary && Protest.IsValid() && Protest.Route.Length > 0 ) return GetSchedule<ProtestSchedule>();
		if ( Stationary || BeingMilked ) return GetSchedule<IdleSchedule>();
		if ( ActiveSchedule is null && Phone.IsValid() && Game.Random.Float() < Call.Chance ) return GetSchedule<PhoneCallSchedule>();
		if ( ActiveSchedule is null && Grazing is not null && ChooseGrazing() is { } grazing ) return grazing;
		return Animal || Zombie ? GetSchedule<WanderSchedule>() : GetSchedule<BystanderWanderSchedule>();
	}

	Vector3? FindStepDestination( Vector3 goal, GameObject ignore = null, bool followWall = false )
	{
		var agent = GetComponent<NavMeshAgent>();
		if ( !agent.IsValid() ) return null;
		var center = Vector3.Up * (agent.Height * 0.5f);
		var ray = Scene.Trace.Ray( WorldPosition + center, goal + center ).Radius( agent.Radius )
			.IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger" );
		if ( ignore.IsValid() ) ray = ray.IgnoreGameObjectHierarchy( ignore );
		var trace = ray.Run();
		if ( trace.StartedSolid ) return null;
		var end = trace.EndPosition - center;
		if ( !followWall ) return Scene.NavMesh.GetClosestPoint( end, agent.Radius );

		// LambController.GetMovePointOrHugWalls spends the remaining distance along the clearer side.
		float remaining = goal.Distance( WorldPosition ) * (1 - trace.Fraction);
		if ( trace.Hit && remaining > EscapeSchedule.EndRadius + agent.Radius )
		{
			var along = Vector3.Cross( Vector3.Up, trace.Normal ).Normal * remaining;
			var start = trace.EndPosition + trace.Normal * agent.Radius;
			var left = ray.FromTo( start, start + along ).Run();
			var right = ray.FromTo( start, start - along ).Run();
			bool goLeft = left.Fraction == right.Fraction ? Game.Random.Float() < 0.5f : left.Fraction > right.Fraction;
			end = (goLeft ? left : right).EndPosition - center;
		}
		return Movement.ProjectPoint( end );
	}

	sealed class BystanderWanderSchedule : BaseSchedule
	{
		protected override void OnStart()
		{
			var pawn = (MountedPawn)Npc;
			if ( pawn.FartSounds is { Length: > 0 } sounds && Game.Random.Float() < pawn.IdleFartChance )
			{
				pawn.Movement.Stop();
				pawn.NotifyGrossThing();
				PlaySoundAt( Game.Random.FromArray( sounds ), pawn.WorldPosition, distance: 128 * Units.InchesPerUnit, pitch: Game.Random.Float( 0.96f, 1.04f ) );
				AddTask( new WaitTask( 1 ) );
				if ( pawn.PleasureResponses is { Length: > 0 } responses )
					AddTask( new DialogueTask( pawn, "lPleasureResponse", responses, 0 ) );
				else AddTask( new WaitTask( Game.Random.Float() ) );
				return;
			}
			if ( pawn.IdleSneezeChance > 0 && Game.Random.Float() < pawn.IdleSneezeChance )
			{
				bool walking = Game.Random.Float() < 0.5f;
				if ( !walking ) pawn.Movement.Stop();
				pawn.PlayGesture( walking ? "pl_walk_sneeze" : "pl_s_sneeze" );
				var line = pawn.Sneezes is { Length: > 0 } lines ? pawn.Scene.GetSystem<DialogueVoices>().Next( pawn.DialogueClass, "lSneezing", lines ) : default;
				if ( line.Path is not null ) pawn.PlayVoice( line.Path, false, interrupt: true );
				if ( !walking )
				{
					AddTask( new WaitTask( line.Duration + Game.Random.Float() ) );
					return;
				}
			}
			// WalkToTarget stays at walking pace even on long paths.
			if ( Npc.Scene.NavMesh.GetRandomPoint( Npc.WorldPosition, 300f ) is { } target )
				AddTask( new MoveToTask( target, 20f ) { Speed = Npc.Movement.WalkSpeed } );
			AddTask( new WaitTask( Game.Random.Float( 1f, 3f ) ) );
			if ( !Npc.Renderer.Animation.Parameters.TryGetFloat( "glance_direction", out _ ) ) return;
			int roll = Game.Random.Int( 0, 9 );
			if ( roll < 4 ) AddTask( new GlanceTask( System.Math.Min( roll, 2 ) ) );
		}
	}

	sealed class GlanceTask( int direction ) : BaseTask
	{
		protected override TaskResult OnUpdate()
		{
			((MountedPawn)Npc).Glance( direction );
			return TaskResult.Success;
		}
	}

	internal bool CanCatchCat => !(ActiveSchedule?.Priority >= SchedulePriorities.Survival)
		|| ActiveSchedule is EscapeSchedule { Hissing: true };

	EscapeSchedule EscapeFrom( GameObject attacker, float distance )
	{
		var escape = GetSchedule<EscapeSchedule>();
		escape.Attacker = attacker;
		escape.NoisePosition = null;
		escape.Distance = distance;
		return escape;
	}

	sealed class HissTask( EscapeSchedule escape, float duration ) : WaitTask( duration )
	{
		protected override void OnStart()
		{
			base.OnStart();
			escape.Hissing = true;
			Npc.Animation.SetLookTarget( escape.Attacker );
			((MountedPawn)Npc).PlayHiss();
		}

		protected override void OnEnd()
		{
			escape.Hissing = false;
			Npc.Animation.ClearLookTarget();
		}
	}

	class EscapeSchedule : BaseSchedule
	{
		public const float EndRadius = 70 * Units.InchesPerUnit;
		bool FleeingAttacker => !NoisePosition.HasValue && Npc is MountedPawn { Animal: false };
		public GameObject Attacker { get; set; }
		public bool Hissing { get; set; }
		public Vector3? NoisePosition { get; set; }
		public float Distance { get; set; }
		public override int Priority => SchedulePriorities.Survival;
		public override bool Interruptible => false;
		protected override bool ShouldCancel() => !NoisePosition.HasValue && !IsLiveTarget( Attacker );

		protected override void OnEnd()
		{
			NoisePosition = null;
			((MountedPawn)Npc).ScaredRun = 0;
		}

		protected override void OnStart()
		{
			if ( ShouldCancel() ) return;
			if ( Npc is MountedPawn { SafeDistance: > 0, Animal: false } bystander )
			{
				bystander.GetComponent<CarriedAccessories>()?.Drop();
				bystander.TossWeapon();
			}
			if ( Npc is MountedPawn { Cat: not null } cat )
			{
				if ( cat.hissBeforeEscape )
				{
					cat.hissBeforeEscape = false;
					AddTask( new HissTask( this, cat.Cat.HissDuration ) );
				}
				else cat.Vocalize( cat.HurtSounds, interrupt: true );
			}
			var origin = NoisePosition ?? Attacker.WorldPosition;
			if ( FindDestination( origin ) is { } target )
			{
				var pawn = (MountedPawn)Npc;
				if ( pawn.Renderer.Animation.Parameters.TryGetFloat( "scared_run", out _ ) )
					UpdateRunStyle( pawn, origin );
				if ( FleeingAttacker )
					AddTask( new FleeAttackerTask( target, Attacker ) { Speed = Npc.Movement.RunSpeed } );
				else
					AddEscapeMove( new MoveToTask( target ) { Speed = Npc.Movement.RunSpeed } );
			}
		}

		protected virtual void AddEscapeMove( MoveToTask move ) => AddTask( move );

		static void UpdateRunStyle( MountedPawn pawn, Vector3 origin )
		{
			var threat = (origin - pawn.WorldPosition).Normal;
			if ( pawn.Animal || threat.Dot( pawn.WorldRotation.Forward ) < -0.5f )
				pawn.ScaredRun = 1;
			else if ( pawn.ScaredRun <= 1 )
				pawn.ScaredRun = Game.Random.Int( 2, 3 );
		}

		protected virtual Vector3? FindDestination( Vector3 origin )
		{
			var offset = (Npc.WorldPosition - origin).WithZ( 0 );
			var away = offset.Length > 0 ? offset.Normal : Npc.WorldRotation.Forward;
			// FleeFromAttacker requests a run from the pawn, even when the shot came from far away.
			if ( FleeingAttacker )
			{
				var start = Npc.WorldPosition;
				var pawn = (MountedPawn)Npc;
				if ( pawn.FindStepDestination( start + away * Distance, followWall: true ) is { } point && point.Distance( start ) > EndRadius )
					return point;
				return Npc.Scene.NavMesh.GetRandomPoint( start, Distance );
			}
			return offset.Length >= Distance ? null : Npc.Movement.ProjectPoint( Npc.WorldPosition + away * (Distance - offset.Length) );
		}

		sealed class FleeAttackerTask( Vector3 target, GameObject attacker ) : MoveToTask( target, EndRadius )
		{
			protected override TaskResult OnUpdate()
			{
				// CalcScaredRunAnim changes as the escape route turns relative to the attacker.
				var pawn = (MountedPawn)Npc;
				if ( pawn.ScaredRun != 0 ) UpdateRunStyle( pawn, attacker.WorldPosition );
				return base.OnUpdate();
			}

			protected override void OnEnd()
			{
				base.OnEnd();
				if ( Status != TaskResult.Success || !IsLiveTarget( attacker ) ) return;
				var pawn = (MountedPawn)Npc;
				pawn.observation ??= pawn.Watch( attacker.WorldPosition, attacker );
			}
		}
	}
}
