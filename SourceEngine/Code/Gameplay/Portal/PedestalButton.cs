namespace Source1.Portal;

[Title( "Pedestal Button" )]
public sealed class PedestalButton : Device
{
	[Property] public float Delay { get; set; } = 3;
	[Property] public Doo OnPressed { get; set; }
	[Property] public Doo OnReleased { get; set; }
	[Sync( SyncFlags.FromHost )] public bool Pressed { get; private set; }

	protected override IPressable.Tooltip Prompt => new( "Press button", "touch_app", null );
	TimeUntil _release;

	protected override void Use()
	{
		_release = Delay;
		if ( Pressed ) return;
		Pressed = true;
		RunDoo( OnPressed );
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || !Pressed || _release > 0 ) return;
		Pressed = false;
		RunDoo( OnReleased );
	}
}
