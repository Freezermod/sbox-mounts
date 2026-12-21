using Sandbox;
using UnityMount.Resources;

namespace UnityMount.Phasmophobia;

public sealed class MountedTextureQuality : Component, Component.ExecuteInEditor
{
	[Property] public string ScenePath { get; set; }
	TimeUntil nextCheck;
	int appliedLimit;
	float probeScale = -1;

	protected override void OnEnabled()
	{
		appliedLimit = 0;
		probeScale = -1;
	}

	protected override void OnUpdate()
	{
		if ( nextCheck > 0 || string.IsNullOrEmpty( ScenePath ) ) return;
		var limit = UnitySurfaces.TextureLimit();
		nextCheck = 0.5f;
		var scale = MountedPostProcessing.Limit( PhasmophobiaMount.ProbeLighting );
		if ( appliedLimit == limit && probeScale == scale ) return;
		if ( Sandbox.Mounting.Directory.Get( "phasmophobia" )?.GetByPath( ScenePath ) is not PhasmophobiaScene scene ) return;
		if ( probeScale != scale )
		{
			scene.SetProbeScale( scale );
			probeScale = scale;
		}
		if ( scene.UpdateResolution( limit ) )
		{
			appliedLimit = 0;
			nextCheck = 0;
		}
		else appliedLimit = limit;
	}
}
