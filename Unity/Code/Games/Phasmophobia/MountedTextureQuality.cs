using Sandbox;
using UnityMount.Resources;

namespace UnityMount.Phasmophobia;

public sealed class MountedTextureQuality : Component, Component.ExecuteInEditor
{
	[Property] public string ScenePath { get; set; }
	[Property] public Vector2 ProbeBias { get; set; }
	TimeUntil nextCheck;
	int appliedLimit;
	float probeScale = -1;
	Vector4 probeOptions;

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
		var options = PhasmophobiaMount.ProbeOptions( ProbeBias );
		var updateLighting = probeScale != scale || probeOptions != options;
		if ( appliedLimit == limit && !updateLighting ) return;
		if ( Sandbox.Mounting.Directory.Get( "phasmophobia" )?.GetByPath( ScenePath ) is not PhasmophobiaScene scene ) return;
		if ( updateLighting )
		{
			scene.SetProbeLighting( scale, options );
			probeOptions = options;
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
