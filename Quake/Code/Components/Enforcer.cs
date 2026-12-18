using Sandbox.Animation;

namespace Quake;

public sealed class Enforcer : Monster
{
	private FrameInterpolation pose;

	public enum Activity { Idle, Run, Attack, PainA, PainB, PainC, PainD }
	[Sync( SyncFlags.FromHost )] public Activity Action { get; private set; }
	[Sync( SyncFlags.FromHost )] public TimeSince AttackTime { get; private set; }
	[Property] public Graph Attack { get; set; }
	[Property] public Graph[] Pain { get; set; }
	[Property] public Model Bolt { get; set; }
	[Property] public string FireSound { get; set; }
	[Property] public string ImpactSound { get; set; }
	[Property] public string PainSound { get; set; }
	[Property] public string PainSound2 { get; set; }
	protected override float GibThreshold => -35;

	private GameObject enemy;
	private TimeUntil finish;
	private int shots;

	protected override void BeginWeaponAttack()
	{
		if ( !Networking.IsHost || finish > 0 || !Senses.IsValid() ) return;
		enemy = Senses.FindBestTarget();
		if ( !enemy.IsValid() ) return;
		Action = Activity.Attack;
		AttackTime = 0;
		finish = 1.4f;
		if ( Movement is MonsterNavigation nav ) nav.HoldMovement( finish );
		shots = 0;
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( Networking.IsHost && Health > 0 )
		{
			while ( Action == Activity.Attack && enemy.IsValid() && shots < 2 && AttackTime >= 0.5f + shots * 0.4f )
			{
				shots++;
				var origin = WorldPosition + WorldRotation.Forward * 30 + WorldRotation.Right * 8.5f + Vector3.Up * 40;
				var direction = enemy.WorldPosition - WorldPosition;
				if ( direction.IsNearlyZero() ) continue;
				PlayVoice( FireSound );
				Nail.Launch( GameObject, GameObject, Bolt, new Transform( origin, Rotation.LookAt( direction ) ), 15, 600, 5, ImpactSound, impact: Nail.ImpactKind.Laser );
			}
			if ( finish <= 0 ) Action = IsTravelling ? Activity.Run : Activity.Idle;
		}
		if ( !Renderer.IsValid() ) return;
		var graph = Action switch { Activity.Run => TravelGraph, Activity.Attack => Attack, >= Activity.PainA => Pain?.ElementAtOrDefault( (int)Action - (int)Activity.PainA ), _ => Idle };
		pose.SetGraph( Renderer, graph );
		if ( Action == Activity.Attack )
		{
			int frame = System.Math.Clamp( (int)(AttackTime * 10), 0, 13 );
			pose.Show( Renderer, frame >= 8 ? frame - 4 : frame );
		}
	}

	protected override void OnPain( float damage )
	{
		if ( NextPain > 0 ) return;
		float roll = Game.Random.Float();
		Action = roll < 0.2f ? Activity.PainA : roll < 0.4f ? Activity.PainB : roll < 0.7f ? Activity.PainC : Activity.PainD;
		finish = Action switch { Activity.PainA => 0.4f, Activity.PainB => 0.5f, Activity.PainC => 0.8f, _ => 1.9f };
		NextPain = Action == Activity.PainD ? 2 : 1;
		PlayVoice( roll < 0.5f ? PainSound : PainSound2 );
	}
}

public sealed class LaserRifle : MonsterAttack { }
