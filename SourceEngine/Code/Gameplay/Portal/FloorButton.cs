namespace Source1.Portal;

[Title( "Floor Button" )]
public sealed class FloorButton : PlayerTrigger
{
	[Sync( SyncFlags.FromHost )] public bool Pressed { get; private set; }

	protected override void OccupancyChanged( GameObject actor, bool inside ) => Pressed = Occupants.Count > 0;

	protected override void OnDisabledChanged( bool previous, bool disabled )
	{
		base.OnDisabledChanged( previous, disabled );
		if ( disabled && Networking.IsHost ) Pressed = false;
	}
}
