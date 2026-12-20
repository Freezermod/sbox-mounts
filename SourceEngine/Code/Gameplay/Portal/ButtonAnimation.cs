namespace Source1.Portal;

[Hide]
public sealed class ButtonAnimation : Component
{
	[Property] public PedestalButton Pedestal { get; set; }
	[Property] public FloorButton Floor { get; set; }
	[Property] public GameObject Plunger { get; set; }
	[Property] public bool Underground { get; set; }

	static readonly (string, bool)[] Modern = [("idle", true), ("BindPose", true), ("down", false), ("up", false)];
	static readonly (string, bool)[] Antique = [("release_idle", true), ("press", false), ("release", false)];
	readonly AnimationPlayer _animation = new();
	bool? _pressed;

	protected override void OnUpdate()
	{
		var model = GetComponent<MountedModel>();
		if ( !Plunger.IsValid() && !_animation.Ensure( model.Renderer, Underground ? Antique : Modern ) ) return;
		var pressed = Pedestal.IsValid() ? Pedestal.Pressed : Floor.Pressed;
		if ( pressed != _pressed )
		{
			if ( !Plunger.IsValid() && (_pressed.HasValue || pressed) )
				_animation.Play( Underground ? (pressed ? "press" : "release") : (pressed ? "down" : "up"), restart: true );
			if ( !Underground && model.MountName == "portal2" )
				model.Renderer.MaterialGroup = model.Renderer.Model.GetMaterialGroupName( pressed ? 1 : 0 );
			if ( _pressed.HasValue && !Application.IsDedicatedServer )
				GameObject.PlaySound( Sounds.Sound( Cue( pressed ), model.MountName ) );
			_pressed = pressed;
		}
		if ( Plunger.IsValid() )
		{
			// Portal's button top is parented to a nine-unit func_door moving at 25 units/s.
			var height = Plunger.LocalPosition.z.Approach( pressed ? -9 : 0, 25 * Time.Delta );
			Plunger.LocalPosition = Vector3.Up * height;
		}
		else _animation.Tick();
	}

	string Cue( bool down )
	{
		if ( Pedestal.IsValid() || Plunger.IsValid() ) return down ? "Portal.button_down" : "Portal.button_up";
		if ( Underground ) return down ? "Portal.OGButtonDepress" : "Portal.OGButtonRelease";
		return down ? "Portal.ButtonDepress" : "Portal.ButtonRelease";
	}

	protected override void OnDestroy() => _animation.Dispose();
}
