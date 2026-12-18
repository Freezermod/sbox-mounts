using Sandbox.Animation;

namespace Quake;

public sealed class Vore : Monster
{
	public enum Activity { Stand, Walk, Cast, Pain }
	[Sync( SyncFlags.FromHost )] public Activity Action { get; private set; }
	[Property] public Graph Cast { get; set; }
	[Property] public Graph Pain { get; set; }
	[Property] public string PainSound { get; set; }
	[Property] public string CastSound { get; set; }
	[Property] public string ReleaseSound { get; set; }
	protected override float GibThreshold => -90;
	private GameObject enemy;
	private TimeUntil finish, release;

	protected override void BeginWeaponAttack()
	{
		if ( !Networking.IsHost || finish > 0 || !Senses.IsValid() ) return;
		enemy = Senses.FindBestTarget();
		if ( !enemy.IsValid() ) return;
		PlayVoice( CastSound );
		Action = Activity.Cast;
		release = 0.8f;
		finish = 1.1f;
		if ( Movement is MonsterNavigation nav ) nav.HoldMovement( finish );
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( Networking.IsHost && Health > 0 )
		{
			if ( enemy.IsValid() && release <= 0 )
			{
				if ( Weapon is VoreSpike spike )
				{
					PlayVoice( ReleaseSound );
					spike.Release( GameObject, enemy );
				}
				enemy = null;
			}
			if ( finish <= 0 ) Action = IsTravelling ? Activity.Walk : Activity.Stand;
		}
		if ( !Renderer.IsValid() ) return;
		var graph = Action switch { Activity.Walk => TravelGraph, Activity.Cast => Cast, Activity.Pain => Pain, _ => Idle };
		if ( Renderer.Animation.Graph != graph ) Renderer.Animation.Graph = graph;
	}

	protected override void OnPain( float damage )
	{
		if ( NextPain > 0 ) return;
		enemy = null;
		Action = Activity.Pain;
		NextPain = 3;
		finish = 0.5f;
		PlayVoice( PainSound );
	}
}
