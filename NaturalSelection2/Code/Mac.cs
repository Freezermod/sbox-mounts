using Sandbox.Npcs;
using Sandbox.Npcs.Layers;
using System;

namespace NS2;

[Title( "MAC" ), Category( "Natural Selection 2" )]
public sealed class Mac : Ns2Npc, Component.IDamageable
{
	protected override Vector3 GetEngagementPoint() => EyePosition;

	const float Scale = MapLoader.Scale;
	const float IdleSoundInterval = 25;
	[Sync( SyncFlags.FromHost )] float armor { get; set; } = 50;
	float IDamageable.Armour { get => armor; set => armor = Math.Clamp( value, 0, 50 ); }
	float IDamageable.MaxArmour => 50;
	const float ArrivalDistance = 0.01f * Scale;
	Vector3 anchor;
	bool AtAnchor => (WorldPosition - anchor).WithZ( 0 ).LengthSquared <= ArrivalDistance * ArrivalDistance;
	Component target;
	float targetRadius;
	Vector3? backPosition;
	TimeUntil nextIdleSearch, nextPositionCheck, nextWeld, inCombat;
	TimeSince age;
	[Sync( SyncFlags.FromHost )] TimeSince AnimationTime { get => age; set => age = value; }
	[Sync( SyncFlags.FromHost )] SparkAnimationGraph.Playback.BodyPose pose { get; set; }
	[Sync( SyncFlags.FromHost )] TimeUntil flinchEnd { get; set; }
	SupportPain pain;
	internal const string PainSound = "marine/structures/mac/pain";
	SparkAnimationGraph.Playback graph;
	SoundHandle thrusters;
	[Sync( SyncFlags.FromHost )] bool moving { get; set; }
	[Sync( SyncFlags.FromHost )] bool welding { get; set; }
	TimeUntil nextWeldEffect, nextIdleSound;
	GameObject leftJet, rightJet;
	TimeUntil nextJetLoop;

	internal static void RegisterSounds( MountContext context )
	{
		foreach ( var cue in new[] { "weld", "thrusters", "idle" } )
		{
			var path = $"marine/structures/mac/{cue}";
			context.Add( ResourceType.GameResource, $"sounds/{path}.sound", new SparkSoundLoader( path ) );
		}
	}

	internal static void Configure( GameObject root, SkinnedModelRenderer renderer )
	{
		renderer.LocalScale = Vector3.One * 0.75f;
		root.GetComponent<ModelHitboxes>( true ).Enabled = false;

		var movement = new GameObject( root, true, "Movement" );
		movement.Tags.Add( "ns2_movement" );
		var collider = movement.AddComponent<CapsuleCollider>();
		collider.Start = Vector3.Up * (0.5f * Scale);
		collider.End = Vector3.Up * (0.7f * Scale);
		collider.Radius = 0.5f * Scale;
		var body = root.AddComponent<Rigidbody>();
		body.EnableImpactDamage = false;
		var agent = root.AddComponent<NavMeshAgent>();
		agent.Acceleration = 7 * 3.5f * Scale;
		agent.Radius = collider.Radius;
		agent.Height = 1.2f * Scale;
		agent.Enabled = false;
		root.AddComponent<NavigationLayer>().RunSpeed = 7 * Scale;
		root.AddComponent<AnimationLayer>().EnableFootstepSounds = false;
		var npc = root.AddComponent<Mac>();
		npc.DisplayName = "MAC";
		npc.Faction = Factions.Ally;
		npc.MaxHealth = npc.Health = 300;
		npc.EyeHeight = 0.4f * Scale;
		npc.Renderer = renderer;
	}

	protected override void OnStart()
	{
		base.OnStart();
		// The MAC's damage hulls take their scale from the evaluated bones.
		Renderer.SceneModel.Update( 0 );
		GetComponent<ModelHitboxes>( true ).Enabled = true;
		nextIdleSound = IdleSoundInterval;
		if ( !Application.IsDedicatedServer ) Renderer.CreateAttachments = true;
		pain = GetComponent<SupportPain>();
		pain?.StartListening( flinchEnd );
		if ( !Networking.IsHost ) return;
		anchor = WorldPosition;
		AnimationTime = 0;
		graph = CreatePlayback( Renderer.Model.ResourcePath );
	}

	protected override void Think()
	{
		if ( nextIdleSearch <= 0 )
		{
			target = FindWeldTarget();
			if ( !target.IsValid() && AtAnchor ) nextIdleSearch = 0.35f;
		}
		UpdateWeldPosition();
		if ( !target.IsValid() || nextWeld > 0 || target is not IDamageable { Health: > 0 } hp ) return;
		if ( WorldPosition.Distance( target.WorldPosition ) >= 2.5f * Scale + targetRadius ) return;
		if ( target.GameObject.Tags.Has( "structure" ) )
		{
			if ( hp.Health >= hp.MaxHealth && hp.Armour >= hp.MaxArmour ) return;
			float health = Math.Clamp( hp.MaxHealth - hp.Health, 0, 15 );
			hp.Health += health;
			hp.Armour = Math.Min( hp.MaxArmour, hp.Armour + 15 - health );
		}
		else
		{
			if ( hp.Armour >= hp.MaxArmour ) return;
			hp.Armour = Math.Min( hp.MaxArmour, hp.Armour + 5 );
		}
		if ( target is Ns2Npc npc ) npc.RecordHeal( HealFeedback.External );
		nextWeld = 0.5f;
	}

	void UpdateWeldPosition()
	{
		float speed = (inCombat > 0 ? 5.5f : 7) * Scale;
		if ( !target.IsValid() )
		{
			Animation.SetLookTarget( null );
			if ( !AtAnchor ) Movement.MoveTo( anchor, ArrivalDistance, speed );
			else if ( Movement.MoveTarget.HasValue ) Movement.Stop();
			return;
		}

		var obj = target.GameObject;
		Animation.SetLookTarget( obj );
		targetRadius = target.GetComponentInChildren<Collider>()?.LocalBounds.Size.WithZ( 0 ).Length * 0.5f ?? 0.1f * Scale;
		float distance = WorldPosition.Distance( target.WorldPosition ) - targetRadius;
		if ( distance < 2.5f * Scale && IsPlayerTarget( target ) )
		{
			if ( nextPositionCheck < 0 )
			{
				nextPositionCheck = 0.4f;
				var forward = target.GetComponent<PlayerController>()?.EyeTransform.Forward ?? target.WorldRotation.Forward;
				backPosition = BackPosition( WorldPosition, target.WorldPosition, forward, targetRadius );
			}
			if ( backPosition is { } position )
			{
				Movement.MoveTo( position, 0, speed, obj );
				return;
			}
		}
		if ( distance > 2 * Scale ) Movement.MoveTo( target.WorldPosition, targetRadius + 2 * Scale, speed, obj );
		else Movement.Stop();
	}

	static Vector3? BackPosition( Vector3 origin, Vector3 target, Vector3 forward, float radius )
	{
		forward = forward.WithZ( 0 ).Normal;
		var offset = (origin - target).WithZ( 0 );
		if ( offset.Length >= 1.5f * Scale && Vector3.Dot( forward, offset.Normal ) <= 0.866f ) return null;
		var back = target - forward * (radius + 1.6f * Scale);
		var side = Vector3.Cross( Vector3.Up, forward ) * (2 * Scale);
		return origin.DistanceSquared( back - side ) < origin.DistanceSquared( back + side ) ? back - side : back + side;
	}

	static bool IsPlayerTarget( Component candidate ) => candidate.GameObject.Tags.HasAny( "ns2_marine", "ns2_exo" ) || candidate.GetComponent<PlayerController>().IsValid();

	bool OtherMacIsWelding( Component candidate )
	{
		foreach ( var mac in Scene.GetAllComponents<Mac>() )
			if ( mac != this && mac.Faction == Faction && mac.target == candidate && mac.nextWeld > 0 ) return true;
		return false;
	}

	void WeldEffect()
	{
		if ( GameResource.Load<SoundEvent>( "mount://ns2/sounds/marine/structures/mac/weld.sound" ) is { } sound )
			GameObject.PlaySound( sound );
		if ( Renderer.GetAttachmentObject( "fxnode_welder" ) is { } nozzle )
			CinematicLoader.Play( "cinematics/marine/mac/weld.cinematic", nozzle.WorldPosition, nozzle.WorldRotation, nozzle );
	}

	Component FindWeldTarget()
	{
		if ( (WorldPosition - anchor).WithZ( 0 ).Length > 14 * Scale ) return null;
		Component best = null;
		float closest = float.MaxValue;
		bool foundPlayer = false;
		foreach ( var hp in Scene.GetAllComponents<IDamageable>() )
		{
			if ( hp is not Component c || c is Mac || hp.Health <= 0 || hp.MaxHealth <= 0 ) continue;
			if ( AlienTargeting.IsIgnoredPlayer( c.GameObject ) ) continue;
			bool structure = c.GameObject.Tags.Has( "structure" );
			if ( structure ? hp.Health >= hp.MaxHealth && hp.Armour >= hp.MaxArmour : hp.Armour >= hp.MaxArmour ) continue;
			bool player = IsPlayerTarget( c );
			if ( !player && (foundPlayer || !structure && !c.GameObject.Tags.Has( "ns2_exosuit" )) ) continue;
			if ( GetDisposition( c.GameObject ) != Disposition.Friendly && !(c is BaseNpc npc && npc.Faction == Faction) ) continue;
			if ( (anchor - c.WorldPosition).WithZ( 0 ).LengthSquared > 144 * Scale * Scale ) continue;
			float distance = WorldPosition.DistanceSquared( c.WorldPosition );
			if ( best.IsValid() && foundPlayer == player && distance >= closest ) continue;
			if ( player && OtherMacIsWelding( c ) ) continue;
			best = c;
			closest = distance;
			foundPlayer = player;
		}
		return best;
	}

	protected override void OnUpdate()
	{
		if ( GameObject.IsDestroyed ) return;
		base.OnUpdate();
		if ( !IsValid ) return;
		if ( Health > 0 ) pain?.UpdateSound( flinchEnd );
		if ( Networking.IsHost )
		{
			moving = Health > 0 && Movement?.Status == MovementLayer.MovementStatus.Moving;
			welding = Health > 0 && nextWeld > 0;
		}
		if ( !Application.IsDedicatedServer )
		{
			if ( Health > 0 && nextIdleSound <= 0 )
			{
				nextIdleSound = IdleSoundInterval;
				if ( GameResource.Load<SoundEvent>( "mount://ns2/sounds/marine/structures/mac/idle.sound" ) is { } idle )
					GameObject.PlaySound( idle );
			}
			if ( welding && nextWeldEffect < 0 )
			{
				nextWeldEffect = 0.5f;
				WeldEffect();
			}
			if ( moving )
			{
				if ( thrusters is null && GameResource.Load<SoundEvent>( "mount://ns2/sounds/marine/structures/mac/thrusters.sound" ) is { } sound )
					thrusters = GameObject.PlaySound( sound );
			}
			else StopThrusters();
			if ( moving && Renderer.Active && Graphics.IsAvailable )
			{
				if ( nextJetLoop <= 0 )
				{
					var left = PlayJet( ref leftJet, "fxnode_jet1" );
					var right = PlayJet( ref rightJet, "fxnode_jet2" );
					nextJetLoop = Math.Max( left, right );
				}
			}
			else StopJets();
		}
		var output = Renderer.Animation.IsValid ? Renderer.Animation.Parameters : null;
		float intensity = AlienWounds.Intensity( flinchEnd );
		output?.Set( "intensity", intensity );
		if ( !Networking.IsHost )
		{
			pose.Write( output, age );
			return;
		}
		if ( graph is null ) return;
		graph.Set( "alive", Health > 0 ? 1 : 0 );
		graph.Set( "flinch", intensity > 0 ? 1 : 0 );
		// Autonomous welding runs as a side task. Spark only requests "run" for explicit orders.
		graph.Set( "move", "idle" );
		graph.Set( "activity", nextWeld > 0 ? "build" : "none" );
		graph.Update( age, output );
		pose = graph.GetBodyPose();
	}

	void StopThrusters()
	{
		thrusters?.Stop();
		thrusters = null;
	}

	float PlayJet( ref GameObject jet, string attachment )
	{
		if ( Renderer.GetAttachmentObject( attachment ) is not { } nozzle ) return 0;
		jet ??= new GameObject( nozzle, true, "Jet" ) { NetworkMode = NetworkMode.Never };
		return CinematicLoader.Play( "cinematics/marine/mac/jet.cinematic", nozzle.WorldPosition, nozzle.WorldRotation, jet );
	}

	void StopJets()
	{
		leftJet?.Destroy();
		rightJet?.Destroy();
		leftJet = rightJet = null;
		nextJetLoop = 0;
	}

	protected override void OnDisabled()
	{
		StopThrusters();
		StopJets();
		base.OnDisabled();
	}

	protected override void OnDamaging( IDamageable.DamageEvent hit ) => SupportDamage.Absorb( hit, this, armor );

	protected override void OnDamaged( IDamageable.DamageEvent hit )
	{
		var previousArmor = armor;
		(armor, flinchEnd) = SupportDamage.Apply( hit, this, armor, MaxHealth, flinchEnd );
		if ( hit.AcceptedDamage > 0 || armor < previousArmor ) inCombat = 3;
	}

	protected override GameObject CreateRagdoll() => graph is null ? NpcCorpse.Attach( base.CreateRagdoll(), 1.5f ) : NpcCorpse.Animate( Renderer, graph, age );
}
