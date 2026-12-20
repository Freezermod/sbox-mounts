namespace Source1.Portal;

[Title( "Cube Dispenser" )]
public sealed class CubeDispenser : Device
{
	[Property] public SkinnedModelRenderer Cover { get; set; }
	[Sync( SyncFlags.FromHost )] public bool Open { get; private set; }
	protected override IPressable.Tooltip Prompt => new( "Dispense cube", "inventory_2", null );

	static readonly (string, bool)[] Clips = [("idle_closed", true), ("open", false), ("close", false)];
	readonly AnimationPlayer _animation = new();
	GameObject _cube;
	bool _opening;

	protected override void Use()
	{
		if ( !_animation.IsReady || Open || (_animation.Current == "close" && !_animation.Finished) ) return;
		Open = true;
	}

	protected override void OnUpdate()
	{
		if ( !_animation.Ensure( Cover, Clips ) ) return;
		if ( _opening != Open )
		{
			_opening = Open;
			_animation.Play( Open ? "open" : "close", restart: true );
			if ( Mount == "portal2" && !Application.IsDedicatedServer )
				GameObject.PlaySound( Sounds.Sound( Open ? "World.DropperIrisOpen" : "World.DropperIrisClose", Mount ) );
		}
		_animation.Tick();
		if ( !Networking.IsHost || !Open || !_animation.Finished ) return;

		Open = false;
		if ( Entities.Prefab( Mount, "storage_cube" ) is not { } prefab ) return;
		if ( _cube.IsValid() ) _cube.Destroy();
		_cube = GameObject.GetPrefab( prefab.ResourcePath ).Clone( WorldPosition, WorldRotation );
		if ( Networking.IsActive ) _cube.NetworkSpawn();
	}

	protected override void OnDestroy()
	{
		_animation.Dispose();
		if ( Networking.IsHost && _cube.IsValid() ) _cube.Destroy();
	}
}
