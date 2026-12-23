using Sandbox;

namespace UnityMount.Phasmophobia;

public sealed class MountedReflections : Component, Component.ExecuteInEditor
{
	[ConVar( "phasmophobia_reflections", Help = "Baked reflection intensity (0 off, 0.25 night default, 1 original probe intensities, 2 maximum)." )]
	public static float Strength { get; set; } = 0.25f;

	[ConVar( "phasmophobia_ssr", Help = "Allow engine screen-space reflections on mounted surface materials. Does not change other games or spawned s&box props." )]
	public static bool ScreenSpace { get; set; }

	[ConVar( "phasmophobia_parallax", Min = 0, Max = 2, Help = "Height-map depth multiplier on materials with authored parallax. 0 disables, 1 uses the original depth." )]
	public static float Parallax { get; set; } = 1;

	[Property] public EnvmapProbe[] Probes { get; set; } = [];
	[Property] public float[] Intensities { get; set; } = [];
	float applied;

	protected override void OnEnabled() => applied = -1;

	protected override void OnUpdate()
	{
		var scale = MountedPostProcessing.Limit( Strength );
		if ( scale == applied ) return;
		for ( var i = 0; i < Probes.Length && i < Intensities.Length; i++ )
			if ( Probes[i].IsValid() ) Probes[i].TintColor = Color.White * (scale * Intensities[i]);
		applied = scale;
	}
}
