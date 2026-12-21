using Sandbox;

namespace UnityMount.Phasmophobia;

// Lives on the map root so it can re-enable the volume even while effects are off.
public sealed class MountedPostProcessing : Component, Component.ExecuteInEditor
{
	[ConVar( "phasmophobia_post_processing", Help = "Apply mounted Phasmophobia camera effects (ambient occlusion, tonemapping, exposure and bloom). World fog and lights are independent." )]
	public static bool ApplyEffects { get; set; } = true;

	[Property] public GameObject Effects { get; set; }

	protected override void OnUpdate()
	{
		if ( Effects.IsValid() && Effects.Enabled != ApplyEffects )
			Effects.Enabled = ApplyEffects;
	}
}
