using Sandbox.Npcs;
using Sandbox.Npcs.Layers;
using Sandbox.Npcs.Schedules;

namespace Unity.LittleKitty;

/// <summary>Someone from Little Kitty, Big City, who goes about their day in it.</summary>
[Hide]
public sealed class CityNpc : BaseNpc, Component.IPressable, Component.IDamageable.IEvents
{
	/// <summary>Further down than anything in the city.</summary>
	const float DeepestFall = 3000;

	/// <summary>How many seconds they lie in one place before they have to get up.</summary>
	const float LongestRest = 5;

	/// <summary>How long they're off the ground before it's a fall, and not a step down.</summary>
	const float ShortestFall = 0.2f;

	/// <summary>How many degrees their body trails behind for each unit per second, and at most.</summary>
	const float Swing = 0.12f, WidestSwing = 50;

	/// <summary>The name of a <see cref="CastMember"/>.</summary>
	[Property] public string Character { get; set; }

	/// <summary>What plays while they stand still, with an asterisk if it repeats.</summary>
	[Sync( SyncFlags.FromHost )] internal string Clip { get; set; }

	/// <summary>Who they follow.</summary>
	[Sync( SyncFlags.FromHost )] GameObject Leader { get; set; }

	internal CastMember Who => field?.Name == Character ? field : field = Cast.Find( Character );
	public override string Faction => Who?.Species.Name ?? Factions.Citizen;

	string[][] acts;
	string[] idles, landing;
	GameObject greeting;
	Vector3? danger;
	Vector3 home;
	TimeUntil nextGreeting;
	TimeSince sinceGrounded, sinceMoving, sinceLying;
	Vector3 swing, lyingAt;
	bool mustLand;

	/// <summary>Whether they're falling, or something holds them in the air.</summary>
	internal bool IsMidair { get; private set; }

	protected override void SetupRelationships()
	{
		foreach ( var other in Who.Species.Fears ) SetRelationship( other, Disposition.Fearful );
		if ( IsGuard ) SetRelationship( Factions.Player, Disposition.Hostile );
	}

	/// <summary>The only one who isn't friendly to strangers.</summary>
	bool IsGuard => Who.Species.Use is null && !Who.Species.Flies;
	bool Wanders => Who.Species.Gaits.Length > 0;

	protected override void OnStart()
	{
		base.OnStart();
		home = WorldPosition;
		var clips = Renderer.Model.AnimationNames.ToHashSet();
		bool Has( string clip ) => clips.Contains( clip.TrimEnd( '*' ) );
		idles = [.. Who.Species.Idles.Where( Has )];
		landing = [.. Who.Species.Landing.Where( Has )];
		acts = [.. Who.Species.Acts.Concat( Who.Acts ).Where( a => a.All( Has ) )];
	}

	protected override void OnFixedUpdate()
	{
		base.OnFixedUpdate();
		if ( !Networking.IsHost ) return;
		// There are gaps between the buildings with nothing under them.
		if ( WorldPosition.z < home.z - DeepestFall ) StandUp( home );
		// Once they're let go, their body would drift on with the throw, and through the ground.
		if ( Movement is FlyingLayer flight && !PhysicsCarrier.IsValid() && GetComponent<Rigidbody>() is { Velocity.IsNearZeroLength: false } body )
			(flight.Velocity, body.Velocity) = (body.Velocity, 0);
		bool isLying = Renderer.IsValid() && Renderer.GetComponent<ModelPhysics>().IsValid() && !PhysicsCarrier.IsValid();
		if ( !isLying || WorldPosition.Distance( lyingAt ) > 20 ) (lyingAt, sinceLying) = (WorldPosition, 0);
		// With a limb stuck in the ground they'd never stop twitching, and only get up when they're still.
		else if ( sinceLying > LongestRest ) StandUp( GroundBelow( WorldPosition + Vector3.Up * 40, 80 ) ?? home );
	}

	/// <summary>Puts them on their feet somewhere else.</summary>
	void StandUp( Vector3 place )
	{
		// Being off resets everything that has to do with the fall, except for its speed.
		GameObject.Enabled = false;
		GetComponent<Rigidbody>( true ).Velocity = 0;
		WorldPosition = place;
		Transform.ClearInterpolation();
		GameObject.Enabled = true;
		(Clip, mustLand) = (landing.FirstOrDefault(), true);
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( !IsValid ) return;
		if ( !Tags.Has( "ragdoll" ) ) Animate();
		if ( !Networking.IsHost || !IsMidair || ActiveSchedule is MidairSchedule ) return;
		EndCurrentSchedule();
		mustLand = true;
		// It only shows once they're down, which can be before they think again.
		Clip = landing.FirstOrDefault();
	}

	internal void Animate()
	{
		if ( !Renderer.IsValid() || idles is not { Length: > 0 } ) return;
		var velocity = Animation.MoveVelocity;
		bool isHeld = Animation.IsCarried;
		if ( !isHeld && (Animation.IsGrounded || Who.Species.Flies) ) sinceGrounded = 0;
		if ( velocity.Length > 5 ) sinceMoving = 0;
		// Lying on someone else doesn't count as the ground, but it isn't a fall either.
		IsMidair = isHeld || sinceGrounded > ShortestFall && sinceMoving < 0.5f;
		Hang( IsMidair ? velocity.WithZ( 0 ) : 0 );
		if ( IsMidair )
		{
			var species = Who.Species;
			var (clip, pace) = isHeld ? species.Held : species.Falling;
			if ( !Renderer.Model.AnimationNames.Contains( clip.TrimEnd( '*' ) ) ) (clip, pace) = species.Kicking;
			Play( clip, pace );
			return;
		}
		float speed = (Who.Species.Flies ? velocity : velocity.WithZ( 0 )).Length / Who.Size;
		var gaits = Who.Species.Gaits;
		if ( Clip is not null || speed < 5 || gaits.Length == 0 )
		{
			Play( Clip ?? idles[0], 1 );
			return;
		}
		// Gaits change where the next one is as close to its own speed.
		int gait = 0;
		while ( gait < gaits.Length - 1 && speed * speed > gaits[gait].Speed * gaits[gait + 1].Speed ) gait++;
		Play( gaits[gait].Clip + '*', speed / gaits[gait].Speed );
	}

	/// <summary>Lets the feet trail behind a body that's carried around by its middle.</summary>
	void Hang( Vector3 velocity )
	{
		if ( velocity.IsNearZeroLength && swing.IsNearZeroLength ) return;
		swing = Vector3.Lerp( swing, WorldRotation.Inverse * velocity * Swing, Math.Min( Time.Delta * 6, 1 ) );
		if ( swing.Length < 0.1f ) swing = 0;
		var turn = Rotation.FromAxis( Vector3.Up.Cross( swing ).Normal, Math.Min( swing.Length, WidestSwing ) );
		var middle = Vector3.Up * Who.Species.Hull.z * Who.Size / 2;
		Renderer.LocalRotation = turn;
		Renderer.LocalPosition = middle - turn * middle;
	}

	void Play( string clip, float rate )
	{
		var sequence = Renderer.Sequence;
		sequence.PlaybackRate = Math.Clamp( rate, 0.5f, 2.5f );
		var name = clip.TrimEnd( '*' );
		if ( sequence.Name == name ) return;
		sequence.Looping = clip.EndsWith( '*' );
		sequence.Name = name;
	}

	protected override BaseSchedule SelectSchedule()
	{
		if ( mustLand )
		{
			mustLand = false;
			var midair = GetSchedule<MidairSchedule>();
			midair.Landing = landing;
			return midair;
		}
		if ( danger is null && Senses.IsValid() )
		{
			if ( Senses.VisibleThreats is [var threat, ..] ) danger = threat.WorldPosition;
			else if ( Senses.Disturbance is { } noise ) danger = noise.Position;
		}
		bool hovers = Who.Species.Hover > 0;
		if ( Who.Species.Flies && !hovers ) return SelectFlight();
		if ( hovers && danger is not null ) return Drift();

		if ( IsGuard && Senses.VisibleHostiles.FirstOrDefault() is { } intruder )
		{
			danger = null;
			var guard = GetSchedule<GuardSchedule>();
			guard.Target = intruder;
			return guard;
		}
		if ( danger is { } place && Wanders )
		{
			danger = null;
			var escape = GetSchedule<EscapeSchedule>();
			escape.Danger = place;
			return escape;
		}
		danger = null;
		if ( greeting.IsValid() ) return Greeting( greeting );
		if ( IsLiveTarget( Leader ) )
		{
			var follow = GetSchedule<TagAlongSchedule>();
			follow.Leader = Leader;
			return follow;
		}

		if ( nextGreeting && !IsGuard && Senses.FindNearestVisible( "player" ) is { } player && player.WorldPosition.Distance( WorldPosition ) < 150 )
			return Greeting( player );
		if ( hovers ) return Drift();
		float choice = Game.Random.Float();
		if ( Wanders && choice < 0.45f ) return GetSchedule<WanderSchedule>();
		if ( Who.Species.Name == "person" && choice < 0.6f && Senses.FindNearestVisible( "npc" )?.GetComponent<CityNpc>() is { Who.Species.Name: "cat" } cat )
		{
			var pet = GetSchedule<PetCatSchedule>();
			pet.Cat = cat;
			return pet;
		}
		return SelectAct();
	}

	BaseSchedule SelectFlight()
	{
		var place = danger;
		danger = null;
		if ( place is not null || GroundBelow( WorldPosition + Vector3.Up * 2, 8 ) is null || Game.Random.Float() < 0.04f )
		{
			var fly = GetSchedule<FlySchedule>();
			fly.Danger = place;
			return fly;
		}
		return Who.Species.Gaits.Length > 1 && Game.Random.Float() < 0.5f ? GetSchedule<HopSchedule>() : SelectAct();
	}

	BaseSchedule Drift()
	{
		var drift = GetSchedule<DriftSchedule>();
		(drift.Danger, danger) = (danger, null);
		return drift;
	}

	BaseSchedule SelectAct()
	{
		var act = GetSchedule<ActSchedule>();
		bool isIdle = acts.Length == 0 || Game.Random.Float() < 0.5f;
		act.Clips = isIdle ? [Game.Random.FromArray( idles )] : Game.Random.FromArray( acts );
		act.Line = Game.Random.Float() < 0.25f ? Voice( "curious_light" ) : null;
		act.Target = null;
		return act;
	}

	BaseSchedule Greeting( GameObject visitor )
	{
		greeting = null;
		nextGreeting = Game.Random.Float( 20, 40 );
		var act = GetSchedule<ActSchedule>();
		act.Clips = Who.Species.Greeting.Length > 0 ? Who.Species.Greeting : [idles[0]];
		act.Line = Voice( "hi" );
		act.Target = visitor;
		return act;
	}

	/// <summary>People have their own sounds for each mood, and everyone else has one voice.</summary>
	string Voice( string mood ) => Who.Species.Name == "person" ? $"{Who.Voice}_{mood}" : Who.Voice;

	/// <summary>Stops what they're doing for someone who wants something from them.</summary>
	internal void Greet( GameObject visitor )
	{
		if ( ActiveSchedule is { Interruptible: false } ) return;
		EndCurrentSchedule();
		greeting = visitor;
	}

	protected override void OnDamaging( IDamageable.DamageEvent damage )
	{
		base.OnDamaging( damage );
		// Only being slammed into something has a normal, and the game paints blood there.
		damage.DamageInfo.Normal = 0;
	}

	protected override void OnDamaged( IDamageable.DamageEvent damage )
	{
		Say( Who.Species.Hurt ?? Voice( "shocked" ) );
		danger = damage.Instigator.IsValid() ? damage.Instigator.WorldPosition : WorldPosition;
		Leader = null;
		// A hard landing hurts as well, but they still have to get up from it.
		if ( ActiveSchedule is not MidairSchedule ) EndCurrentSchedule();
	}

	protected override void OnCarryStarted( GameObject carrier )
	{
		base.OnCarryStarted( carrier );
		if ( Networking.IsHost ) Say( Who.Species.Hurt ?? Voice( "shocked" ) );
	}

	protected override void OnCarryStopped( GameObject carrier )
	{
		base.OnCarryStopped( carrier );
		if ( carrier.Root == Leader ) return;
		danger = carrier.WorldPosition;
	}

	void IDamageable.IEvents.OnDying( IDamageable.DyingEvent death )
	{
		if ( death.Victim != GameObject ) return;
		death.Cancelled = true;
		Health = MaxHealth;
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	internal void Say( string sound ) => CitySounds.Play( sound, WorldPosition, GameObject );

	/// <summary>The closest level ground under a point.</summary>
	internal Vector3? GroundBelow( Vector3 from, float distance )
	{
		var trace = Scene.Trace.Ray( from, from + Vector3.Down * distance ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "npc", "player", "trigger", "water" ).Run();
		return trace.Hit && !trace.StartedSolid && trace.Normal.z > 0.8f ? trace.HitPosition : null;
	}

	bool IPressable.CanPress( IPressable.Event e ) => Who.Species.Use is not null;

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) => Who.Species.Use switch
	{
		"Pet" => new( "Pet", "pets", Who.Title ),
		"Follow" when Leader.IsValid() => new( "Stop following", "person_off", Who.Title ),
		"Follow" => new( "Follow", "follow_the_signs", Who.Title ),
		_ => new( "Talk", "chat", Who.Title )
	};

	bool IPressable.Press( IPressable.Event e )
	{
		Use( e.Source.GameObject );
		return true;
	}

	[Rpc.Host]
	void Use( GameObject player )
	{
		if ( !player.IsValid() || player.WorldPosition.Distance( WorldPosition ) > 200 ) return;
		if ( Who.Species.Use == "Follow" )
		{
			Leader = Leader.IsValid() ? null : player;
			Say( Who.Voice );
			EndCurrentSchedule();
			return;
		}
		if ( Who.Species.Name == "cat" ) Say( "vo_cat_protagonist_effort_purr" );
		Greet( player );
	}
}
