using Sandbox.Npcs;
using Sandbox.Npcs.Schedules;
using Sandbox.Npcs.Tasks;

namespace Unity.LittleKitty;

/// <summary>Plays a clip to its end, or for a while if it repeats.</summary>
internal sealed class ClipTask( string clip ) : BaseTask
{
	TimeUntil end;

	protected override void OnStart()
	{
		var npc = (CityNpc)Npc;
		npc.Clip = clip;
		npc.Animate();
		float length = npc.Renderer.Sequence.Duration;
		end = clip.EndsWith( '*' ) ? MathF.Max( Game.Random.Float( 3, 8 ), length ) : length;
	}

	protected override TaskResult OnUpdate() => end ? TaskResult.Success : TaskResult.Running;
}

/// <summary>Waits to be back on the ground, and gets up there.</summary>
internal sealed class MidairSchedule : BaseSchedule
{
	public string[] Landing { get; set; }
	public override int Priority => SchedulePriorities.Survival;
	public override bool Interruptible => false;

	protected override void OnStart()
	{
		((CityNpc)Npc).Clip = Landing.FirstOrDefault();
		AddTask( new LandTask() );
		foreach ( var clip in Landing ) AddTask( new ClipTask( clip ) );
	}

	protected override void OnEnd() => ((CityNpc)Npc).Clip = null;

	sealed class LandTask : BaseTask
	{
		protected override TaskResult OnUpdate() => ((CityNpc)Npc).IsMidair ? TaskResult.Running : TaskResult.Success;
	}
}

/// <summary>Stands in one place and does something.</summary>
internal sealed class ActSchedule : BaseSchedule
{
	public string[] Clips { get; set; }

	/// <summary>Said at the start.</summary>
	public string Line { get; set; }

	/// <summary>Who to face.</summary>
	public GameObject Target { get; set; }

	protected override void OnStart()
	{
		if ( Target.IsValid() ) Npc.Animation.SetLookTarget( Target );
		if ( Line is not null ) ((CityNpc)Npc).Say( Line );
		foreach ( var clip in Clips ) AddTask( new ClipTask( clip ) );
	}

	protected override void OnEnd()
	{
		((CityNpc)Npc).Clip = null;
		Npc.Animation.ClearLookTarget();
	}
}

/// <summary>Runs away from a place.</summary>
internal sealed class EscapeSchedule : BaseSchedule
{
	const float Distance = 600;

	public Vector3 Danger { get; set; }
	public override int Priority => SchedulePriorities.Survival;
	public override bool Interruptible => false;

	protected override void OnStart()
	{
		((CityNpc)Npc).Say( ((CityNpc)Npc).Who.Species.Scared );
		var away = (Npc.WorldPosition - Danger).WithZ( 0 ).Normal;
		if ( away.IsNearZeroLength ) away = Npc.WorldRotation.Forward;
		var target = Npc.WorldPosition + away * Rotation.FromYaw( Game.Random.Float( -40, 40 ) ) * Distance;
		AddTask( new MoveToTask( Npc.Movement.ProjectPoint( target ) ?? target, 20 ) { Speed = Npc.Movement.RunSpeed } );
	}
}

/// <summary>Stays close to someone.</summary>
internal sealed class TagAlongSchedule : BaseSchedule
{
	const float Close = 60, Far = 150;

	public GameObject Leader { get; set; }
	public override int Priority => SchedulePriorities.Ambient;

	protected override void OnStart()
	{
		float distance = Npc.WorldPosition.Distance( Leader.WorldPosition );
		if ( distance > Close ) AddTask( new MoveToTask( Leader, Close * 0.7f ) { Speed = distance > Far ? Npc.Movement.RunSpeed : Npc.Movement.WalkSpeed } );
		AddTask( new WaitTask( 0.3f ) );
	}

	protected override bool ShouldCancel() => !Leader.IsValid();
}

/// <summary>Walks up to a cat and pets it.</summary>
internal sealed class PetCatSchedule : BaseSchedule
{
	public CityNpc Cat { get; set; }

	protected override void OnStart()
	{
		AddTask( new MoveToTask( Cat.GameObject, 26 ) );
		AddTask( new PetTask( Cat ) );
		foreach ( var clip in new[] { "Human_PetCat_Crouch", "Human_PetCat_Pet*", "Human_PetCat_Stand" } ) AddTask( new ClipTask( clip ) );
	}

	protected override void OnEnd()
	{
		((CityNpc)Npc).Clip = null;
		Npc.Animation.ClearLookTarget();
	}

	protected override bool ShouldCancel() => !Cat.IsValid() || Cat.WorldPosition.Distance( Npc.WorldPosition ) > 500;

	sealed class PetTask( CityNpc cat ) : BaseTask
	{
		protected override void OnStart()
		{
			Npc.Animation.SetLookTarget( cat.GameObject );
			cat.Greet( Npc.GameObject );
		}

		protected override TaskResult OnUpdate() => TaskResult.Success;
	}
}

/// <summary>Barks at someone who comes too close.</summary>
internal sealed class GuardSchedule : BaseSchedule
{
	public GameObject Target { get; set; }
	public override int Priority => SchedulePriorities.Combat;

	protected override void OnStart()
	{
		Npc.Animation.SetLookTarget( Target );
		AddTask( new ClipTask( "Shiba_Bark_01" ) );
		((CityNpc)Npc).Say( "sfx_dog_shiba_bark" );
	}

	protected override void OnEnd()
	{
		((CityNpc)Npc).Clip = null;
		Npc.Animation.ClearLookTarget();
	}

	protected override bool ShouldCancel() => !BaseNpc.IsLiveTarget( Target );
}

/// <summary>Hops a little further along the ground.</summary>
internal sealed class HopSchedule : BaseSchedule
{
	protected override void OnStart()
	{
		var target = Npc.WorldPosition + Rotation.FromYaw( Game.Random.Float( 360 ) ).Forward * Game.Random.Float( 8, 24 );
		if ( ((CityNpc)Npc).GroundBelow( target + Vector3.Up * 6, 12 ) is { } ground ) AddTask( new MoveToTask( ground, 1 ) );
		AddTask( new WaitTask( Game.Random.Float( 0.3f, 1.5f ) ) );
	}
}

/// <summary>Flies up and lands somewhere else.</summary>
internal sealed class FlySchedule : BaseSchedule
{
	public Vector3? Danger { get; set; }
	public override int Priority => SchedulePriorities.Survival;
	public override bool Interruptible => false;

	protected override void OnStart()
	{
		var npc = (CityNpc)Npc;
		if ( Danger is not null ) npc.Say( npc.Who.Species.Scared );
		float speed = npc.Movement.RunSpeed;
		if ( FindLanding( npc ) is var (top, ground) )
		{
			AddTask( new MoveToTask( top, 40 ) { Speed = speed } );
			AddTask( new MoveToTask( ground, 2 ) { Speed = speed } );
		}
		else if ( npc.GroundBelow( npc.WorldPosition, 5000 ) is { } below ) AddTask( new MoveToTask( below, 2 ) { Speed = speed } );
		else AddTask( new WaitTask( 1 ) );
	}

	/// <summary>A place to land that's away from danger, and a point to get there over.</summary>
	(Vector3 Top, Vector3 Ground)? FindLanding( CityNpc npc )
	{
		var start = npc.WorldPosition + Vector3.Up * 2;
		float yaw = Danger is { } danger ? Rotation.LookAt( (start - danger).WithZ( 0 ) ).Yaw() : Game.Random.Float( 360 );
		for ( int i = 0; i < 10; i++ )
		{
			var direction = Rotation.FromYaw( yaw + Game.Random.Float( -1, 1 ) * (40 + i * 15) ).Forward;
			var up = npc.Scene.Trace.Ray( start, start + direction * 80 + Vector3.Up * Game.Random.Float( 100, 300 ) ).IgnoreGameObjectHierarchy( npc.GameObject ).Run();
			var top = Vector3.Lerp( start, up.EndPosition, 0.9f );
			var over = npc.Scene.Trace.Ray( top, top + direction * Game.Random.Float( 250, 900 ) ).IgnoreGameObjectHierarchy( npc.GameObject ).Run();
			if ( over.Distance < 150 ) continue;
			if ( npc.GroundBelow( top + direction * over.Distance * 0.9f, 3000 ) is { } ground ) return (top, ground);
		}
		return null;
	}
}

/// <summary>Floats to somewhere close by, or away from danger.</summary>
internal sealed class DriftSchedule : BaseSchedule
{
	public Vector3? Danger { get; set; }

	protected override void OnStart()
	{
		var npc = (CityNpc)Npc;
		var start = npc.WorldPosition;
		float speed = Danger is null ? npc.Movement.WalkSpeed : npc.Movement.RunSpeed;
		float yaw = Danger is { } danger ? Rotation.LookAt( (start - danger).WithZ( 0 ) ).Yaw() : npc.WorldRotation.Yaw();
		for ( int i = 0; i < 8; i++ )
		{
			var direction = Rotation.FromYaw( yaw + Game.Random.Float( -1, 1 ) * (40 + i * 20) ).Forward;
			var path = npc.Scene.Trace.Ray( start, start + direction * Game.Random.Float( 80, 200 ) ).IgnoreGameObjectHierarchy( npc.GameObject ).Run();
			if ( path.Distance < 40 || npc.GroundBelow( start + direction * path.Distance * 0.9f, npc.Who.Species.Hover + 60 ) is not { } ground ) continue;
			AddTask( new MoveToTask( ground, 4 ) { Speed = speed } );
			return;
		}
		// Someone left them high up, or in a corner.
		if ( npc.GroundBelow( start, 5000 ) is { } below ) AddTask( new MoveToTask( below, 4 ) { Speed = npc.Movement.RunSpeed } );
		AddTask( new WaitTask( 0.5f ) );
	}
}
