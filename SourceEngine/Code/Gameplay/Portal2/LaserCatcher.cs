namespace Source1.Portal2;

[Title( "Laser Catcher" )]
public sealed class LaserCatcher : Component
{
	[Property] public Doo OnPowered { get; set; }
	[Property] public Doo OnUnpowered { get; set; }
	[Sync( SyncFlags.FromHost )] public bool Powered { get; private set; }

	int _sources;
	bool? _lit;
	SoundHandle _hum;
	static readonly (string, bool)[] Clips = [("idle", true), ("spin", true)];
	readonly AnimationPlayer _animation = new();

	internal void Connect()
	{
		if ( ++_sources != 1 ) return;
		Powered = true;
		RunDoo( OnPowered );
	}

	internal void Disconnect()
	{
		if ( --_sources != 0 ) return;
		Powered = false;
		RunDoo( OnUnpowered );
	}

	protected override void OnUpdate()
	{
		if ( Application.IsDedicatedServer ) return;
		var renderer = GetComponent<SkinnedModelRenderer>();
		if ( !_animation.Ensure( renderer, Clips ) ) return;
		if ( _lit != Powered )
		{
			renderer.MaterialGroup = renderer.Model.GetMaterialGroupName( Powered ? 1 : 0 );
			_animation.Play( Powered ? "spin" : "idle" );
			if ( _lit.HasValue )
				GameObject.PlaySound( Sounds.Sound( Powered ? "prop_laser_catcher.poweron" : "prop_laser_catcher.poweroff", "portal2" ) );
			_lit = Powered;
			_hum?.Stop();
			if ( Powered ) _hum = GameObject.PlaySound( Sounds.Sound( "prop_laser_catcher.powerloop", "portal2" ) );
		}
		_animation.Tick();
	}

	protected override void OnDisabled()
	{
		_hum?.Stop();
		_lit = null;
	}

	protected override void OnDestroy() => _animation.Dispose();
}
