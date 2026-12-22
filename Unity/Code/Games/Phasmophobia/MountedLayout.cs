using Sandbox;

namespace UnityMount.Phasmophobia;

public sealed class MountedLayout : Component, Component.ExecuteInEditor
{
	[Property] public GameObject Barriers { get; set; }
	[Property] public int Number { get; set; }

	protected override void OnUpdate()
	{
		if ( !Barriers.IsValid() ) return;
		var selected = PhasmophobiaMount.Restricted == Number;
		if ( Barriers.Enabled == selected ) return;
		Barriers.Enabled = selected;
		if ( selected ) Log.Info( $"{GameObject.Name} layout: {Barriers.Name}" );
	}
}
