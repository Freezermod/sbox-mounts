namespace Source1.Portal2;

[Title( "Aerial Faith Plate" )]
public sealed class FaithPlate : PlayerTrigger
{
	[Property] public float PlayerSpeed { get; set; } = 750;
	[Property] public float PhysicsSpeed { get; set; } = 900;
	[Property] public bool Vertical { get; set; }

	readonly AnimationPlayer _animation = new();
	static readonly (string, bool)[] Clips = [("idle", true), ("angled", false), ("straightup", false)];

	protected override void ActivateActor( GameObject actor )
	{
		if ( actor.GetComponent<Rigidbody>() is not { MotionEnabled: true } body ) return;
		var direction = Vertical ? Vector3.Up : (Vector3.Forward + Vector3.Up).Normal;
		Launch( body, WorldRotation * direction );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void Launch( Rigidbody body, Vector3 direction )
	{
		if ( body.IsValid() && !body.IsProxy )
		{
			if ( body.GetComponent<PlayerController>() is { } player )
				player.Jump( direction * PlayerSpeed );
			else
				body.Velocity = direction * PhysicsSpeed;
		}

		if ( Application.IsDedicatedServer ) return;
		if ( _animation.IsReady ) _animation.Play( Vertical ? "straightup" : "angled", restart: true );
		GameObject.PlaySound( Sounds.Sound( "catapult.powerup", "portal2" ) );
	}

	protected override void OnUpdate()
	{
		if ( Application.IsDedicatedServer || !_animation.Ensure( GetComponent<SkinnedModelRenderer>(), Clips ) ) return;
		if ( _animation.Finished && _animation.Current != "idle" ) _animation.Play( "idle" );
		_animation.Tick();
	}

	protected override void OnDestroy() => _animation.Dispose();
}
