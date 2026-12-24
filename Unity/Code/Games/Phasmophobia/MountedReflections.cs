using Sandbox;

namespace UnityMount.Phasmophobia;

public sealed class MountedProbeLink
{
	[Property] public int Index { get; set; }
	[Property] public MountedLightSwitch Switch { get; set; }
	[Property] public float Weight { get; set; }
}

public sealed class MountedReflections : Component, Component.ExecuteInEditor
{
	[ConVar( "phasmophobia_reflections", Help = "Baked reflection intensity (0 off, 0.25 night default, 1 original probe intensities, 2 maximum)." )]
	public static float Strength { get; set; } = 0.25f;

	[ConVar( "phasmophobia_reflection_circuits", Help = "Experimentally scale room captures by active light-switch weights instead of using the baked intensities." )]
	public static bool FollowCircuits { get; set; }

	[ConVar( "phasmophobia_ssr", Help = "Allow engine screen-space reflections on mounted surface materials. Does not change other games or spawned s&box props." )]
	public static bool ScreenSpace { get; set; }

	[ConVar( "phasmophobia_parallax", Min = 0, Max = 2, Help = "Height-map depth multiplier on materials with authored parallax. 0 disables, 1 uses the original depth." )]
	public static float Parallax { get; set; } = 1;

	[Property] public EnvmapProbe[] Probes { get; set; } = [];
	[Property] public float[] Intensities { get; set; } = [];
	[Property] public MountedProbeLink[] Links { get; set; } = [];
	float[] weights, applied;

	void ResetWeights()
	{
		weights = new float[Probes.Length];
		applied = new float[Probes.Length];
		System.Array.Fill( applied, -1 );
	}

	protected override void OnUpdate()
	{
		if ( weights?.Length != Probes.Length ) ResetWeights();
		var scale = MountedPostProcessing.Limit( Strength );
		// A switch reference alone does not establish that an unpowered
		// room loses its entire baked reflection.
		System.Array.Fill( weights, 1 );
		if ( FollowCircuits )
		{
			// Multiple circuits can light the same capture. Use the strongest
			// active contribution without multiplying a shared baked image.
			foreach ( var link in Links )
				if ( (uint)link.Index < weights.Length ) weights[link.Index] = 0;
			foreach ( var link in Links )
			{
				if ( (uint)link.Index >= weights.Length || !link.Switch.IsValid() ) continue;
				foreach ( var light in link.Switch.Lights )
				{
					if ( !light.IsValid() || !light.Powered ) continue;
					weights[link.Index] = System.Math.Max( weights[link.Index], link.Weight );
					break;
				}
			}
		}
		for ( var i = 0; i < Probes.Length && i < Intensities.Length; i++ )
		{
			var intensity = scale * Intensities[i] * weights[i];
			if ( applied[i] == intensity || !Probes[i].IsValid() ) continue;
			// A black room capture would still consume the full probe weight,
			// masking the sky behind it when the lights are switched off.
			Probes[i].Enabled = intensity > 0;
			Probes[i].TintColor = new Color( intensity, intensity, intensity, 1 );
			applied[i] = intensity;
		}
	}
}

// Runtime-created models can lose the shader's framebuffer request when
// the renderer is rebuilt, including when a movable prop wakes up.
public sealed class MountedRefraction : Component
{
	protected override void OnUpdate()
	{
		var draw = GetComponent<ModelRenderer>()?.SceneObject;
		if ( draw.IsValid() && !draw.Flags.WantsFrameBufferCopy )
			draw.Flags.WantsFrameBufferCopy = true;
	}
}
