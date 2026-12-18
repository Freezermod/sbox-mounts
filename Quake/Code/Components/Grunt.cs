using Sandbox.Animation;

namespace Quake;

public sealed class Grunt : Monster
{
	[Property] public Graph Attack { get; set; }
	[Property] public Graph Pain { get; set; }
	[Property] public Graph PainB { get; set; }
	[Property] public Graph PainC { get; set; }
	[Property] public string FireSound { get; set; }
	[Property] public string PainSound { get; set; }
	[Property] public string PainSound2 { get; set; }
	public enum Activity { Idle, Run, Attack, Pain, PainB, PainC }
	[Sync( SyncFlags.FromHost )] public Activity Action { get; private set; }

	private TimeUntil finish;
	private TimeUntil fire = float.PositiveInfinity;

	protected override void BeginWeaponAttack()
	{
		if ( finish > 0 ) return;
		Action = Activity.Attack;
		finish = 0.9f;
		if ( Movement is MonsterNavigation nav ) nav.HoldMovement( finish );
		fire = 0.4f;
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( Networking.IsHost && Health > 0 )
		{
			if ( fire <= 0 )
			{
				fire = float.PositiveInfinity;
				if ( Weapon is GruntGun gun )
				{
					PlayVoice( FireSound );
					gun.Discharge();
				}
			}
			if ( finish <= 0 )
				Action = IsTravelling ? Activity.Run : Activity.Idle;
		}
		if ( !Renderer.IsValid() ) return;
		var graph = Action switch { Activity.Run => TravelGraph, Activity.Attack => Attack, Activity.Pain => Pain, Activity.PainB => PainB, Activity.PainC => PainC, _ => Idle };
		if ( Renderer.Animation.Graph != graph ) Renderer.Animation.Graph = graph;
	}

	protected override float GibThreshold => -35;

	protected override void OnPain( float damage )
	{
		if ( NextPain > 0 ) return;
		fire = float.PositiveInfinity;
		float roll = Game.Random.Float();
		Action = roll < 0.2f ? Activity.Pain : roll < 0.6f ? Activity.PainB : Activity.PainC;
		NextPain = Action == Activity.Pain ? 0.6f : 1.1f;
		finish = Action switch { Activity.Pain => 0.6f, Activity.PainB => 1.4f, _ => 1.3f };
		PlayVoice( Action == Activity.Pain ? PainSound : PainSound2 );
	}
}

public sealed class GruntGun : PelletWeapon
{
	public override void PrimaryAttack() => PostWeaponEvent( MonsterAttack.Windup );

	public override Transform GetMuzzleTransform() => Holder is Sandbox.Npcs.BaseNpc npc ? new Transform( npc.EyePosition, npc.WorldRotation ) : WorldTransform;

	protected override Vector3 PelletOrigin => Holder is Sandbox.Npcs.BaseNpc npc && npc.GetComponent<BoxCollider>()?.GetWorldBounds() is { } bounds
		? npc.WorldPosition.WithZ( bounds.Mins.z + bounds.Size.z * 0.7f )
		: base.PelletOrigin;

	internal void Discharge() => FirePellets( 4, new Vector2( 0.1f, 0.1f ) );
}
