using Sandbox;
using UnityMount.Resources;

namespace UnityMount.Phasmophobia;

public sealed class MountedTextureQuality : Component, Component.ExecuteInEditor
{
	[Property] public string ScenePath { get; set; }
	TimeUntil nextCheck;
	int appliedLimit;

	protected override void OnEnabled() => appliedLimit = 0;

	protected override void OnUpdate()
	{
		if ( nextCheck > 0 || string.IsNullOrEmpty( ScenePath ) ) return;
		var limit = UnitySurfaces.TextureLimit();
		nextCheck = 0.5f;
		if ( appliedLimit == limit ) return;
		if ( Sandbox.Mounting.Directory.Get( "phasmophobia" )?.GetByPath( ScenePath ) is not PhasmophobiaScene scene ) return;
		if ( scene.UpdateResolution( limit ) )
		{
			appliedLimit = 0;
			nextCheck = 0;
		}
		else appliedLimit = limit;
	}
}
