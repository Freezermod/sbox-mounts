using Sandbox;
using Sandbox.Rendering;
using System;

namespace UnityMount.Phasmophobia;

// Keep the controller on the map root so disabling the volume is reversible.
public sealed class MountedPostProcessing : Component, Component.ExecuteInEditor
{
	[ConVar( "phasmophobia_post_processing", Help = "Toggle all mounted camera effects. World fog and lights are independent." )]
	public static bool ApplyEffects { get; set; } = true;

	[ConVar( "phasmophobia_pp_tonemapping", Help = "Apply the desktop profile's tone curve." )]
	public static bool ToneMapping { get; set; } = true;

	[ConVar( "phasmophobia_pp_ao", Help = "Ambient occlusion multiplier (0 off, 1 default)." )]
	public static float Occlusion { get; set; } = 1;

	[ConVar( "phasmophobia_pp_bloom", Help = "Bloom multiplier (0 off, 1 profile)." )]
	public static float BloomScale { get; set; } = 1;

	[ConVar( "phasmophobia_pp_exposure", Help = "Multiplier on the profile's exposure in stops (0 off, 1 profile)." )]
	public static float Exposure { get; set; } = 1;

	[ConVar( "phasmophobia_pp_contrast", Help = "Multiplier on profile log contrast (0 off, 1 profile)." )]
	public static float Contrast { get; set; } = 1;

	[ConVar( "phasmophobia_pp_indirect", Help = "Experimental screen-space diffuse bounce (0 off by default, 0–2)." )]
	public static float Indirect { get; set; }
	[ConVar( "phasmophobia_pp_indirect_radius", Help = "Maximum distance between visible surfaces for diffuse bounce in metres (0.5–6)." )]
	public static float IndirectRadius { get; set; } = 3;

	[ConVar( "phasmophobia_pp_sharpness", Help = "Local sharpening strength (0 off, 0–1)." )]
	public static float Sharpness { get; set; }

	[Property] public GameObject Effects { get; set; }
	[Property] public float ProfileBloom { get; set; }

	internal static float Limit( float value, float max = 2 ) => float.IsFinite( value ) ? Math.Clamp( value, 0, max ) : 0;

	protected override void OnUpdate()
	{
		if ( !Effects.IsValid() ) return;
		if ( Effects.Enabled != ApplyEffects ) Effects.Enabled = ApplyEffects;
		if ( !ApplyEffects ) return;
		var tone = Effects.GetComponent<Tonemapping>( true );
		if ( tone.IsValid() && tone.Enabled != ToneMapping ) tone.Enabled = ToneMapping;
		var ao = Effects.GetComponent<AmbientOcclusion>( true );
		if ( ao.IsValid() )
		{
			var intensity = 0.8f * Limit( Occlusion );
			if ( ao.Intensity != intensity ) ao.Intensity = intensity;
			if ( ao.Enabled != (intensity > 0) ) ao.Enabled = intensity > 0;
		}
		var bloom = Effects.GetComponent<Bloom>( true );
		if ( bloom.IsValid() )
		{
			var strength = ProfileBloom * Limit( BloomScale );
			if ( bloom.Strength != strength ) bloom.Strength = strength;
			if ( bloom.Enabled != (strength > 0) ) bloom.Enabled = strength > 0;
		}
	}
}

public sealed class MountedCameraGrade : BasePostProcess<MountedCameraGrade>
{
	[Property] public float ExposureStops { get; set; }
	[Property] public float ContrastOffset { get; set; }

	Material material;

	public override void Render()
	{
		if ( !MountedPostProcessing.ApplyEffects ) return;
		var exposure = GetWeighted( x => x.ExposureStops, 0f ) * MountedPostProcessing.Limit( MountedPostProcessing.Exposure );
		var contrast = GetWeighted( x => x.ContrastOffset, 0f ) * MountedPostProcessing.Limit( MountedPostProcessing.Contrast );
		var indirect = MountedPostProcessing.Limit( MountedPostProcessing.Indirect );
		var sharpness = MountedPostProcessing.Limit( MountedPostProcessing.Sharpness, 1 );
		if ( exposure == 0 && contrast == 0 && indirect == 0 && sharpness == 0 ) return;
		material ??= Material.FromShader( "shaders/unity/phasmophobia_grade.shader" );
		if ( material.IsError ) return;
		Attributes.Set( "PhasmGrade", new Vector4( MathF.Pow( 2, exposure ), Math.Clamp( 1 + contrast, 0.5f, 2 ), indirect, sharpness ) );
		var radius = Math.Max( 0.5f, MountedPostProcessing.Limit( MountedPostProcessing.IndirectRadius, 6 ) );
		Attributes.Set( "PhasmRadius", radius * Resources.UnityCoordinates.UnitsPerMeter );
		Blit( BlitMode.WithBackbuffer( material, Stage.BeforePostProcess, -100, indirect > 0 ), "Phasmophobia camera" );
	}
}
