using System;
using Sandbox.Npcs;

namespace Source1.Hl2;

/// <summary>Plays the burrow-out activity for an antlion spawned by a burrow maker.</summary>
[Title( "HL2 Unburrow" )]
[Category( "Half-Life 2" )]
[Alias( "Source1.Hl2Unburrow", "Hl2Unburrow" )]
public sealed class Unburrow : CreatureBehaviour
{
	[Property] public string Activity { get; set; } = "ACT_ANTLION_BURROW_OUT";
	[Property] public string Sound { get; set; } = "NPC_Antlion.BurrowOut";
	[Sync( SyncFlags.FromHost )] bool Digging { get; set; }
	TimeSince _started;
	bool _done;
	string _clip;

	public override string Animation => Digging ? _clip : null;
	public override IEnumerable<(string Name, bool Loop)> AnimationChoices => [(_clip, false)];

	protected override void OnConfigure( Model model, ModelSequences sequences ) => _clip = sequences.FindActivity( Activity );

	/// <summary>Host think; true while still digging out.</summary>
	public override bool Think( GameObject target )
	{
		if ( _done || _clip is null )
			return false;

		if ( !Digging )
		{
			Digging = true;
			_started = 0;
		}

		if ( _started < Duration( _clip, 0 ) )
			return true;

		Digging = false;
		_done = true;
		return false;
	}

}

[Hide]
public sealed class AntlionBugbaitRun : CreatureBehaviour
{
	string _run;
	SoundHandle _loop;
	[Sync( SyncFlags.FromHost )] bool Investigating { get; set; }

	protected override void OnConfigure( Model model, ModelSequences sequences ) =>
		_run = sequences.FindActivity( "ACT_ANTLION_RUN_AGITATED" );

	public override IEnumerable<(string Name, bool Loop)> AnimationChoices => [(_run, true)];

	public override string TranslateActivity( string activity ) =>
		Investigating && activity is "ACT_WALK" or "ACT_RUN" ? _run : null;

	public override bool Think( GameObject target )
	{
		Investigating = Npc.HasCommandGoal;
		return false;
	}

	protected override void OnUpdate()
	{
		if ( Application.IsHeadless ) return;
		if ( _run is null || !Npc.IsValid() || Npc.CurrentSequence != _run ) StopLoop();
		else if ( !_loop.IsValid() && Sounds.Sound( "NPC_Antlion.LoopingAgitated", MountContent.Of( GameObject ) ) is { } sound )
			_loop = GameObject.PlaySound( sound );
	}

	void StopLoop()
	{
		_loop?.Stop();
		_loop = null;
	}

	protected override void OnDisabled() => StopLoop();
}

public class AntlionNpc : CreatureNpc
{
	private protected override float MeleeForceScale => 5;
	private protected override float StrikeReach( string hitEvent ) => hitEvent == "AE_ANTLION_MELEE_POUNCE" ? 64 : MeleeRange;

	private protected override Vector3 PlayerShove( GameObject target, string hitEvent )
	{
		if ( hitEvent is not ("AE_ANTLION_MELEE_HIT1" or "AE_ANTLION_MELEE_HIT2" or "AE_ANTLION_MELEE_POUNCE") ) return default;
		var facing = Rotation.LookAt( target.WorldPosition - WorldPosition );
		return facing.Forward * (hitEvent == "AE_ANTLION_MELEE_HIT2" ? 350 : 250) - facing.Right;
	}

	TimeUntil _nextAcknowledgement;

	protected override void OnCommandReceived()
	{
		if ( _nextAcknowledgement > 0 ) return;
		_nextAcknowledgement = 1;
		PlayCreatureSound( "NPC_Antlion.Distracted" );
	}

	float _healthBeforeHit;
	DamageInfo _overkillHit;

	protected override void OnDamaged( Component.IDamageable.DamageEvent hit )
	{
		_overkillHit = hit.AcceptedDamage > _healthBeforeHit + 20 ? hit.DamageInfo : null;
		base.OnDamaged( hit );
	}

	protected virtual bool ShouldGib( DamageInfo hit )
	{
		if ( hit.Tags.Has( "dissolve" ) || hit.Tags.Has( "nevergib" ) ) return false;
		return hit == _overkillHit || hit.Tags.Has( "alwaysgib" ) || hit.Tags.Has( DamageTags.Explosion );
	}

	protected override void OnDeath( Component.IDamageable.DeathEvent death )
	{
		var hit = death.DamageInfo;
		var vehicle = (hit.Weapon ?? hit.Attacker)?.Root.Tags.Has( "vehicle" ) == true;
		if ( vehicle && ShouldGib( hit ) )
			EmitDeathSound( "NPC_Antlion.RunOverByVehicle", WorldPosition, MountContent.Of( GameObject ) );

		base.OnDeath( death );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	internal static void EmitDeathSound( string name, Vector3 position, string mount )
	{
		if ( !Application.IsHeadless && Sounds.Sound( name, mount ) is { } sound )
			Sound.Play( sound, position );
	}

	bool _wings;
	SoundHandle _wingSound;

	internal void SetWings( bool open )
	{
		if ( open == _wings ) return;
		_wings = open;
		Renderer?.SetBodyGroup( 1, open ? 1 : 0 );
		if ( open )
		{
			if ( !Application.IsHeadless && Sounds.Sound( "NPC_Antlion.WingsOpen", MountContent.Of( GameObject ) ) is { } sound )
				_wingSound = GameObject.PlaySound( sound );
		}
		else
		{
			_wingSound?.Stop();
			_wingSound = null;
		}
	}

	protected override void OnDisabled()
	{
		SetWings( false );
		base.OnDisabled();
	}

	private protected override bool IsFullFlinch( string activity ) => activity is "ACT_ANTLION_FLIP" or "ACT_ANTLION_ZAP_FLIP";

	internal void FlipFromZap( bool electric )
	{
		if ( !IsOnGround || PhysicsCarrier.IsValid() ) return;
		if ( PlayFullFlinch( electric ? "ACT_ANTLION_ZAP_FLIP" : "ACT_ANTLION_FLIP", 0 ) && electric )
			PlayCreatureSound( "NPC_Antlion.ZappedFlip" );
	}

	protected override void OnDamaging( Component.IDamageable.DamageEvent hit )
	{
		_healthBeforeHit = Health;
		base.OnDamaging( hit );
		if ( PhysicsCarrier?.GetComponent<BarnacleNpc>() is not null && hit.Instigator != PhysicsCarrier )
			hit.Cancelled = true;
		else if ( Flinching ) hit.AcceptedDamage *= 4;
	}

	private protected override void ReactToHit( Component.IDamageable.DamageEvent hit )
	{
		var info = hit.DamageInfo;
		if ( !IsOnGround || PhysicsCarrier.IsValid() ) return;
		var impact = info.Tags.Has( DamageTags.Explosion ) || info.Tags.Has( DamageTags.Crush ) || info.Tags.Has( "impact" );
		if ( !info.Tags.Has( "physgun" ) && !(impact && hit.AcceptedDamage >= 25) ) return;
		if ( PlayFullFlinch( "ACT_ANTLION_FLIP", 0 ) )
			Launch( (info.Position - info.Origin).WithZ( 0 ).Normal * Game.Random.Float( 500, 1000 ) + Vector3.Up * 64 );
	}
}

public sealed class AntlionWorkerNpc : AntlionNpc
{
	bool _burst;

	protected override bool ShouldGib( DamageInfo hit ) =>
		!hit.Tags.Has( "dissolve" ) && !hit.Tags.Has( "nevergib" ) && !hit.Tags.Has( "drown" );

	protected override void OnDeath( Component.IDamageable.DeathEvent death )
	{
		_burst = ShouldGib( death.DamageInfo );
		base.OnDeath( death );
	}

	protected override GameObject CreateRagdoll()
	{
		if ( !_burst || !Renderer.IsValid() || Renderer.Model is not { } model ||
			ModelSequences.Of( model ).FindActivity( "ACT_ANTLION_WORKER_EXPLODE" ) is not { } clip )
			return base.CreateRagdoll();

		var corpse = new GameObject( false, "Antlion Worker" );
		corpse.WorldTransform = Renderer.WorldTransform;
		corpse.AddComponent<SkinnedModelRenderer>().CopyFrom( Renderer );
		corpse.AddComponent<PropAnimation>().Sequence = clip;
		var burst = corpse.AddComponent<AntlionWorkerBurst>();
		burst.Configure( model, clip, GetComponent<NpcProjectileAttack>() );
		corpse.Enabled = true;
		corpse.NetworkSpawn( true, null );
		return corpse;
	}
}

[Hide]
public sealed class AntlionWorkerBurst : Component
{
	SourceModelSequenceData _sequence;
	float _duration, _radius, _damage;
	int _nextEvent;
	TimeSince _started;

	internal void Configure( Model model, string clip, NpcProjectileAttack attack )
	{
		_sequence = ModelSequences.Of( model ).Get( clip );
		_duration = model.AnimationClips()[clip].Duration;
		_radius = attack?.Skill( "sk_antlion_worker_burst_radius", 160 ) ?? 160;
		_damage = attack?.Skill( "sk_antlion_worker_burst_damage", 50 ) ?? 50;
		_started = 0;
	}

	internal static string Scream( Scene scene, Vector3 center ) => SourceWaterMap.IsUnderwater( scene, center )
		? "NPC_Antlion.PoisonBurstScreamSubmerged" : "NPC_Antlion.PoisonBurstScream";

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _sequence is null ) return;
		var events = _sequence.Events;
		while ( _nextEvent < events.Length && events[_nextEvent].Cycle * _duration <= _started )
		{
			var name = events[_nextEvent++].Name;
			var center = GameObject.GetBounds().Center;
			if ( name == "AE_ANTLION_WORKER_EXPLODE_SCREAM" )
				AntlionNpc.EmitDeathSound( Scream( Scene, center ), WorldPosition, MountContent.Of( GameObject ) );
			if ( name != "AE_ANTLION_WORKER_EXPLODE" ) continue;
			AntlionNpc.EmitDeathSound( "NPC_Antlion.PoisonBurstExplode", WorldPosition, MountContent.Of( GameObject ) );
			if ( !SourceWaterMap.IsUnderwater( Scene, center ) )
				NpcBlast.RadiusDamage( Scene, WorldPosition, _radius, _damage, GameObject, ["poison"], GameObject );
			GameObject.Destroy();
			return;
		}
		if ( _started >= _duration ) GameObject.Destroy();
	}
}

public sealed partial class AntlionGuardNpc : CreatureNpc
{
	internal override void MeleeHullAttack( GameObject target, string hitEvent )
	{
		MeleeSound( GetComponent<AntlionGuard>().Shove( this, target ) );
	}
	private protected override bool IsFullFlinch( string activity ) =>
		activity?.StartsWith( "ACT_ANTLIONGUARD_PHYSHIT_", StringComparison.Ordinal ) == true;

	protected override void OnDamaging( Component.IDamageable.DamageEvent damage )
	{
		base.OnDamaging( damage );
		var info = damage.DamageInfo;
		if ( info.Tags.Has( "combineball" ) ) damage.AcceptedDamage = 50;
		if ( info.Attacker != GameObject && info.Attacker?.GetComponent<AntlionGuardNpc>() is not null )
			damage.Cancelled = true;
		if ( (info.Tags.Has( DamageTags.Crush ) || info.Tags.Has( "impact" )) && !info.Tags.Has( "vehicle" ) && !info.Tags.Has( "combineball" ) )
		{
			if ( info.Weapon?.GetComponentInParent<PhyscannonThrow>()?.FirstImpact != true ) damage.Cancelled = true;
			damage.AcceptedDamage = MathF.Min( damage.AcceptedDamage, 100 );
		}
	}

	private protected override void ReactToHit( Component.IDamageable.DamageEvent damage )
	{
		if ( NextFlinch > 0 ) return;
		var info = damage.DamageInfo;
		var blast = (info.Tags.Has( DamageTags.Explosion ) || info.Tags.Has( "blast" )) && damage.AcceptedDamage > 25;
		var thrown = (info.Tags.Has( DamageTags.Crush ) || info.Tags.Has( "impact" )) && damage.AcceptedDamage >= 20
			&& Health + damage.AcceptedDamage >= MaxHealth * 0.25f && info.Weapon?.GetComponentInParent<PhyscannonThrow>()?.FirstImpact == true;
		var before = (Health + damage.AcceptedDamage) / MaxHealth;
		var after = Health / MaxHealth;
		var crossedPhase = (before >= 0.95f && after < 0.95f && after > 0.9f)
			|| MathF.Ceiling( before * 5 ) != MathF.Ceiling( after * 5 );
		if ( !blast && !thrown && !info.Tags.Has( "combineball" ) && !(info.Tags.Has( DamageTags.Bullet ) && crossedPhase) )
			return;

		var direction = (info.Position - GameObject.GetBounds().Center).WithZ( 0 );
		var front = WorldRotation.Forward.Dot( direction ) > 0;
		var left = WorldRotation.Left.Dot( direction );
		var side = front ? (left > 0 ? "FR" : "FL") : (left < 0 ? "RR" : "RL");
		if ( PlayFullFlinch( "ACT_ANTLIONGUARD_PHYSHIT_" + side, 8 ) )
			GetComponent<Charge>()?.Interrupt();
	}
}

/// <summary>The Guard sweeps through props, shocks loose bodies near the impact and throws a struck player.</summary>
[Title( "HL2 Antlion Guard" )]
[Category( "Half-Life 2" )]
[Alias( "Source1.Hl2AntlionGuard", "Hl2AntlionGuard" )]
public sealed class AntlionGuard : Component
{
	internal bool Shove( AntlionGuardNpc npc, GameObject target )
	{
		var center = CombatNpc.Body( GameObject ).Center;
		var offset = CombatNpc.Body( target ).Center - center;
		var forward = WorldRotation.Forward;
		var inCone = offset.Length < npc.MeleeRange && offset.WithZ( 0 ).Normal.Dot( forward.WithZ( 0 ).Normal ) >= 0.7f;
		var end = center + (inCone ? offset : forward * npc.MeleeRange);
		var damage = Npcs.IsPlayer( target ) ? npc.PlayerAttackDamage ?? npc.AttackDamage : npc.AttackDamage;
		var (victim, impact, _) = npc.TraceMelee( center, end, center, damage, hitAnyCharacter: true );
		// The hull inflicts slash damage before the shove's club impact.
		if ( victim.IsValid() ) npc.Damage( victim, center, impact, "melee", damage, impulse: (CombatNpc.Body( victim ).Center - center).Normal * DamageForce.FromDamage( damage ) );
		GetComponent<Charge>()?.ImpactPush( impact, 100, 250 );
		if ( !victim.IsValid() ) return false;
		npc.Damage( victim, center, impact, "melee", damage );
		if ( Npcs.IsPlayer( victim ) && Npcs.HealthOf( victim ) is { Health: > 0 } )
			Npcs.Knockback( victim, forward * 400 + WorldRotation.Up * 150 );
		return true;
	}
}

/// <summary>
/// npc_antlion's jump, ShouldJump and SCHED_ANTLION_JUMP: toward an enemy whose position 1.25 to 2.5 seconds ahead is over 512 units off,
/// it plays ACT_ANTLION_JUMP_START and leaves the ground at AE_ANTLION_START_JUMP on CAI_MoveProbe::CalcJumpLaunchVelocity's arc to
/// four hull widths past that point, within IsJumpLegal's 512 rise and drop, 1024 reach and 640 apex. It glides with its wings out (bodygroup 1, NPC_Antlion.WingsOpen), hurts the first enemy it
/// flies into (sk_antlion_air_attack_dmg) and lands on ACT_ANTLION_LAND, swiping a player enemy within 100 units.
/// </summary>
[Title( "HL2 Antlion Jump" )]
[Category( "Half-Life 2" )]
[Alias( "Source1.Hl2AntlionJump", "Hl2AntlionJump" )]
public sealed class AntlionJump : CreatureBehaviour
{
	const float JumpMin = 128;
	const float NearTarget = 512;
	const float MaxRise = 512;
	const float MaxDrop = 512;
	const float MaxDistance = 1024;
	const float MaxHorizontalSpeed = 350;
	const float SourceGravity = 600;
	const float Overshoot = 128;
	const float RetestDistance = 128;
	const float MaxAirTime = 4;

	/// <summary>Stands in for the jump links of Source paths: an enemy this far above or below is jumped to from closer than 512.</summary>
	const float UnreachableHeight = 72;

	public enum Phase { None, WindUp, Air, Land }
	[Sync( SyncFlags.FromHost )] Phase State { get; set; }
	string _windUp, _glide, _land;
	float _launchTime;
	TimeSince _phase;
	TimeUntil _nextJump;
	Vector3 _velocity;
	Vector3 _lastAttempt;
	GameObject _target;
	bool _airHit;
	Leap.Flight _flight;
	Phase _observedPhase;
	IReadOnlyDictionary<string, float> _skill = new Dictionary<string, float>();

	public override IEnumerable<(string Name, bool Loop)> AnimationChoices => [(_windUp, false), (_glide, true), (_land, false)];
	public override string Animation => State switch { Phase.WindUp => _windUp, Phase.Air => _glide ?? _windUp, Phase.Land => _land, _ => null };

	protected override async void OnStart() => _skill = await SkillData.Read( MountContent.Of( GameObject ), "skill_episodic.cfg" );

	protected override void OnConfigure( Model model, ModelSequences sequences )
	{
		_windUp = sequences.FindActivity( "ACT_ANTLION_JUMP_START" );
		_glide = sequences.FindActivity( "ACT_GLIDE" );
		_land = sequences.FindActivity( "ACT_ANTLION_LAND" );
		var launch = sequences.Get( _windUp )?.Events.FirstOrDefault( e => e.Name == "AE_ANTLION_START_JUMP" );
		_launchTime = (launch?.Cycle ?? 0.5f) * Duration( _windUp, 0 );
	}

	/// <summary>Host think; true from the wind-up until the landing is over.</summary>
	public override bool Think( GameObject target )
	{
		var npc = Npc;
		if ( _windUp is null )
			return false;

		switch ( State )
		{
			case Phase.None:
				if ( !ShouldJump( target ) )
					return false;
				_target = target;
				Enter( Phase.WindUp );
				npc.Movement?.Stop();
				return true;

			case Phase.WindUp:
				WorldRotation = Rotation.Slerp( WorldRotation, Rotation.LookAt( _velocity.WithZ( 0 ) ), Time.Delta * 8 );
				if ( _phase < _launchTime )
					return true;
				_flight = Leap.TakeOff( npc, _velocity );
				_nextJump = Game.Random.Int( 2, 6 );
				_airHit = false;
				Enter( Phase.Air );
				return true;

			case Phase.Air:
				if ( !_airHit && _target.IsValid() && Leap.Touching( GameObject, _target ) )
				{
					_airHit = true;
					var damage = _skill.Get( "sk_antlion_air_attack_dmg", 0 );
					npc.Damage( _target, WorldPosition, Npcs.CapturePoint( _target ), "melee", damage, impulse: Vector3.Up * DamageForce.FromDamage( damage ) );
				}
				if ( _phase > 0.2f && npc.IsOnGround || _phase > MaxAirTime )
					Landed();
				return true;

			case Phase.Land:
				npc.Movement?.Stop();
				if ( _phase < Duration( _land, 0 ) )
					return true;
				Leap.Land( npc, _flight );
				State = Phase.None;
				return false;
		}
		return false;
	}

	void Enter( Phase phase )
	{
		State = phase;
		_phase = 0;
	}

	/// <summary>CheckLanding: wings shut, NPC_Antlion.Land, and a swipe at a player enemy in reach. Landing damage stays off until the land clip ends.</summary>
	void Landed()
	{
		var npc = Npc;
		Enter( Phase.Land );
		PlaySound( "NPC_Antlion.Land" );
		if ( Npcs.IsPlayer( _target ) )
			npc.MeleeHullAttack( _target, "AE_ANTLION_MELEE_HIT1" );
	}

	bool ShouldJump( GameObject target )
	{
		if ( !target.IsValid() || !_nextJump || !Npc.IsOnGround )
			return false;

		var dot = MathF.Max( WorldRotation.Forward.Dot( target.WorldRotation.Forward ), 0.5f );
		var predicted = target.WorldPosition + Velocity( target ) * dot * 2.5f;
		var delta = predicted - WorldPosition;
		if ( delta.Length < JumpMin || delta.Length < NearTarget && MathF.Abs( delta.z ) < UnreachableHeight )
			return false;

		if ( _lastAttempt.Distance( predicted ) < RetestDistance )
		{
			_nextJump = Game.Random.Float( 1, 2 );
			return false;
		}

		var land = predicted + delta.WithZ( 0 ).Normal * Overshoot;
		var floor = Scene.Trace.Ray( land + Vector3.Up * 32, land - Vector3.Up * 96 ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger", "player", "npc" ).Run();
		if ( !floor.Hit )
		{
			_nextJump = Game.Random.Float( 1, 2 );
			return false;
		}
		land = floor.EndPosition;
		var from = WorldPosition;
		var gravity = MathF.Max( Scene.PhysicsWorld.Gravity.Length, 1 );
		var velocity = LaunchVelocity( from, land, gravity );
		var apex = velocity.z * velocity.z / (2 * gravity);
		if ( land.z - from.z > MaxRise || from.z - land.z > MaxDrop || apex > MaxRise * 1.25f || from.Distance( land ) > MaxDistance || !Clear( from, land, velocity, gravity, target ) )
		{
			_nextJump = Game.Random.Float( 1, 2 );
			return false;
		}

		_lastAttempt = predicted;
		_velocity = velocity;
		return true;
	}

	static Vector3 Velocity( GameObject target ) => target.GetComponent<PlayerController>() is { } controller && controller.IsValid() ? controller.Velocity
		: target.GetComponent<NavMeshAgent>() is { } agent && agent.IsValid() ? agent.Velocity
		: target.GetComponent<Rigidbody>()?.Velocity ?? Vector3.Zero;

	/// <summary>
	/// CalcJumpLaunchVelocity: high enough to cover the rise and to keep the horizontal speed under GetMaxJumpSpeed. The cap is
	/// scaled from sv_gravity to this scene's gravity, so a jump of a given length rises as high as in Half-Life 2.
	/// </summary>
	static Vector3 LaunchVelocity( Vector3 from, Vector3 to, float gravity )
	{
		var step = to.z - from.z;
		var flat = (to - from).WithZ( 0 );
		var distance = flat.Length;
		var horizontalTime = distance / (MaxHorizontalSpeed * MathF.Sqrt( gravity / SourceGravity ));
		var height = MathF.Max( 0.5f * gravity * (horizontalTime * 0.5f) * (horizontalTime * 0.5f), step );
		var rise = MathF.Sqrt( 2 * height / gravity );
		var fall = MathF.Sqrt( 2 * MathF.Abs( height - step ) / gravity );
		var velocity = flat.Normal * (distance / (rise + fall));
		velocity.z = MathF.Sqrt( 2 * gravity * height );
		return velocity;
	}

	/// <summary>JumpMoveLimit's ten steps along the arc, at body height.</summary>
	bool Clear( Vector3 from, Vector3 to, Vector3 velocity, float gravity, GameObject target )
	{
		var time = (to - from).WithZ( 0 ).Length / MathF.Max( velocity.WithZ( 0 ).Length, 1 );
		var lift = Vector3.Up * GameObject.GetBounds().Size.z * 0.5f;
		var previous = from + lift;
		for ( var i = 1; i <= 10; i++ )
		{
			var t = time * i / 10;
			var point = from + velocity * t + Vector3.Down * (0.5f * gravity * t * t) + lift;
			var tr = Scene.Trace.Ray( previous, point ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger" ).Run();
			if ( tr.Hit && tr.GameObject?.Root != target.Root )
				return false;
			previous = point;
		}
		return true;
	}

	protected override void OnUpdate()
	{
		if ( _observedPhase == State ) return;
		_observedPhase = State;
		if ( Npc is AntlionNpc antlion && State is Phase.Air or Phase.Land )
			antlion.SetWings( State == Phase.Air );
	}
}
