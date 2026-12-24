using Sandbox;
using Sandbox.Animation;
using Sandbox.Mapping;

namespace SourceEngine2.Base;

[Hide]
sealed class ButtonAnimation : Component
{
	[Property] public Button Button { get; set; }
	[Property] public Graph On { get; set; }
	[Property] public Graph Off { get; set; }

	bool active;

	protected override void OnUpdate()
	{
		if ( !Button.IsValid() || Button.IsOn == active || GetComponent<SkinnedModelRenderer>() is not { } renderer ) return;
		active = Button.IsOn;
		renderer.Animation.Graph = active ? On : Off;
	}
}
