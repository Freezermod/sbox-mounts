using Sandbox.Animation;

namespace Quake;

public sealed class DeathKnight : Monster
{
	public enum Activity { Stand, Run, Slice, Smash, Sweeps, Charge, Volley, Pain }
	[Sync( SyncFlags.FromHost )] public Activity Action { get; private set; }
	[Property] public Graph Slice { get; set; }
	[Property] public Graph Smash { get; set; }
	[Property] public Graph Sweeps { get; set; }
	[Property] public Graph Charge { get; set; }
	[Property] public Graph Volley { get; set; }
	[Property] public Graph Pain { get; set; }
	[Property] public Model Spike { get; set; }
	[Property] public string SlashSound { get; set; }
	[Property] public string ShotSound { get; set; }
	[Property] public string ImpactSound { get; set; }
	[Property] public string PainSound { get; set; }
	protected override float GibThreshold => -40;
	private static readonly int[] SliceSteps = [9, 6, 13, 4, 7, 15, 8, 2, 0, 3];
	private static readonly int[] SmashSteps = [1, 13, 9, 11, 10, 7, 12, 2, 3, 0, 0];
	private static readonly int[] SweepSteps = [2, 0, 0, 0, 0, 0, 1, 4, 5, 3, 2, 2, 0, 0, 0, 1, 1, 3, 4, 6, 7, 3];
	private static readonly int[] ChargeSteps = [20, 25, 18, 16, 14, 20, 21, 13, 20, 20, 18, 16, 14, 25, 21, 13];
	private int[] attackSteps;
	private GameObject enemy;
	private TimeSince elapsed;
	private TimeUntil finish, nextCharge;
	private int nextFrame;
	private DeathKnightMeleeSequence meleeSequence;

	protected override void BeginWeaponAttack()
	{
		if ( !Networking.IsHost || finish > 0 || !Senses.IsValid() ) return;
		enemy = Senses.FindBestTarget();
		if ( !enemy.IsValid() ) return;
		var delta = enemy.WorldPosition - WorldPosition;
		if ( delta.LengthSquared < 80 * 80 )
		{
			if ( !meleeSequence.IsValid() )
			{
				var level = Level.IsValid() ? Level : Scene.GetAll<LevelTransition>()
					.FirstOrDefault( entry => LevelTransition.MapRoot( entry ) is not null );
				meleeSequence = (level?.GameObject ?? Scene).GetOrAddComponent<DeathKnightMeleeSequence>();
			}
			Action = meleeSequence.Next();
			PlayVoice( SlashSound );
		}
		else if ( nextCharge <= 0 && System.MathF.Abs( delta.z ) <= 20 )
		{
			Action = Activity.Charge;
			nextCharge = 2;
		}
		else Action = Activity.Volley;

		attackSteps = Action switch
		{
			Activity.Slice => SliceSteps, Activity.Smash => SmashSteps, Activity.Sweeps => SweepSteps,
			Activity.Charge => ChargeSteps, _ => null
		};
		finish = (attackSteps?.Length ?? 11) * 0.1f;
		elapsed = 0;
		nextFrame = 1;
	}

	internal static bool Strikes( Activity action, int frame ) => action switch
	{
		Activity.Slice or Activity.Smash => frame is >= 5 and <= 9,
		Activity.Sweeps => frame is >= 4 and <= 6 or >= 10 and <= 12 or >= 17 and <= 19,
		Activity.Charge => frame is >= 6 and <= 11,
		_ => false
	};

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( Networking.IsHost && Health > 0 )
		{
			while ( enemy.IsValid() && nextFrame <= (attackSteps?.Length ?? 11) && elapsed >= (nextFrame - 1) * 0.1f )
			{
				int frame = nextFrame++;
				if ( Action == Activity.Volley && frame is >= 6 and <= 11 ) Shoot( frame - 8 );
				else if ( attackSteps is not null )
				{
					SwordStep( enemy, attackSteps[frame - 1] );
					if ( Strikes( Action, frame ) ) SwordStrike( enemy );
				}
			}
			if ( finish <= 0 )
			{
				enemy = null;
				Action = IsTravelling ? Activity.Run : Activity.Stand;
			}
		}
		if ( !Renderer.IsValid() ) return;
		var graph = Action switch { Activity.Run => TravelGraph, Activity.Slice => Slice, Activity.Smash => Smash, Activity.Sweeps => Sweeps,
			Activity.Charge => Charge, Activity.Volley => Volley, Activity.Pain => Pain, _ => Idle };
		if ( Renderer.Animation.Graph != graph ) Renderer.Animation.Graph = graph;
	}

	private void Shoot( int offset )
	{
		var aim = Rotation.FromYaw( 6 * offset ) * (enemy.WorldPosition - WorldPosition).Normal;
		var start = WorldPosition + Vector3.Up * 32 + aim.WithZ( -aim.z ) * 20;
		var velocity = aim.WithZ( aim.z + Game.Random.Float( -0.05f, 0.05f ) ) * 300;
		if ( velocity.IsNearlyZero() ) return;
		PlayVoice( ShotSound );
		Nail.Launch( GameObject, GameObject, Spike, new Transform( start, Rotation.LookAt( velocity ) ), 9, velocity.Length, 6, ImpactSound, impact: Nail.ImpactKind.Knight );
	}

	protected override void OnPain( float damage )
	{
		if ( NextPain > 0 ) return;
		PlayVoice( PainSound );
		if ( NextPain >= -5 && Game.Random.Float( 0, 30 ) > damage ) return;
		enemy = null;
		Action = Activity.Pain;
		finish = 0.5f;
		NextPain = 1;
	}
}

public sealed class DeathKnightSword : MonsterAttack { }

[Hide]
public sealed class DeathKnightMeleeSequence : Component
{
	private DeathKnight.Activity next = DeathKnight.Activity.Slice;

	internal DeathKnight.Activity Next()
	{
		var attack = next;
		next = attack == DeathKnight.Activity.Sweeps ? DeathKnight.Activity.Slice : attack + 1;
		return attack;
	}
}
