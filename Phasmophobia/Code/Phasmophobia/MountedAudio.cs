using Sandbox;
using System;

namespace UnityMount.Phasmophobia;

public static class MountedAudio
{
	// One gain stage for all imported sounds. Point Hope surf is mixed separately.
	[ConVar( "phasmophobia_gain_db", Help = "Gain in dB for mounted Phasmophobia sounds except the Point Hope surf." )]
	public static float GainDb { get; set; } = 4;

	internal static float MixVolume( float volume )
	{
		var db = float.IsFinite( GainDb ) ? Math.Clamp( GainDb, -60, 12 ) : 4;
		return Math.Clamp( volume * MathF.Pow( 10, db / 20 ), 0, 1 );
	}

	internal static SoundHandle Play( string sample, Vector3 position, float volume, float pitch, float blend, float distance, bool preserveVolume = false )
	{
		if ( Application.IsHeadless || string.IsNullOrEmpty( sample ) || SoundFile.Load( sample ) is not { IsValid: true } file )
			return null;

		var sound = Sound.PlayFile( file, preserveVolume ? volume : MixVolume( volume ), pitch );
		if ( sound is null || !sound.IsValid() ) return null;
		sound.Position = position;
		sound.SpacialBlend = blend;
		sound.ListenLocal = blend == 0;
		sound.DistanceAttenuation = blend > 0;
		sound.Distance = distance;
		sound.OcclusionEnabled = blend >= 0.95f;
		return sound;
	}

	internal static SoundHandle PlayVariant( string[] samples, Vector3 position, float volume, float distance )
	{
		if ( samples is not { Length: > 0 } ) return null;
		var sample = samples[Random.Shared.Next( samples.Length )];
		return Play( sample, position, volume, 1, 1, distance );
	}
}

public sealed class MountedAmbientLoop : Component
{
	[Property] public MountedLight Power { get; set; }
	[Property] public string Sample { get; set; }
	[Property] public float Volume { get; set; }
	[Property] public float Pitch { get; set; } = 1;
	[Property] public float Blend { get; set; }
	[Property] public float Distance { get; set; }
	[Property] public float MinimumDistance { get; set; }
	[Property] public bool PreserveVolume { get; set; }
	[Property] public bool UseCurve { get; set; }
	[Property] public Curve Falloff { get; set; }

	SoundHandle playing;
	bool started;

	protected override void OnUpdate()
	{
		if ( Power.IsValid() && !Power.Powered )
		{
			if ( started ) StopLoop();
			return;
		}
		if ( started )
		{
			if ( !PreserveVolume && playing.IsValid() ) playing.Volume = MountedAudio.MixVolume( Volume );
			return;
		}
		started = true;
		playing = MountedAudio.Play( Sample, WorldPosition, Volume, Pitch, Blend, Distance, PreserveVolume );
		if ( playing is null ) return;
		playing.MinDistance = MinimumDistance;
		if ( UseCurve ) playing.Falloff = Falloff;
	}

	protected override void OnDisabled() => StopLoop();

	void StopLoop()
	{
		playing?.Stop( 0.05f );
		playing = null;
		started = false;
	}
}

public sealed class MountedAmbientRegion : Component
{
	[Property] public string[] Samples { get; set; } = [];
	[Property] public Vector3 Size { get; set; }
	[Property] public bool RandomHeight { get; set; }
	[Property] public float MinimumInterval { get; set; }
	[Property] public float MaximumInterval { get; set; }

	float next;
	SoundHandle playing;

	protected override void OnEnabled() => Schedule();

	protected override void OnDisabled()
	{
		playing?.Stop();
		playing = null;
	}

	protected override void OnUpdate()
	{
		if ( Time.Now < next || Application.IsHeadless ) return;
		Schedule();
		if ( playing is { IsPlaying: true } ) return;
		var offset = new Vector3( Fraction(), Fraction(), RandomHeight ? Fraction() : 0 ) * Size;
		var position = WorldTransform.PointToWorld( offset );
		playing = MountedAudio.PlayVariant( Samples, position, 0.35f, 500 );
	}

	void Schedule() => next = Time.Now + MinimumInterval + Random.Shared.NextSingle() * (MaximumInterval - MinimumInterval);
	static float Fraction() => Random.Shared.NextSingle() - 0.5f;
}

public sealed class MountedMovementSound : Component
{
	[Property] public string Sample { get; set; }
	[Property] public float Volume { get; set; }
	[Property] public float Pitch { get; set; } = 1;
	[Property] public float Distance { get; set; }
	[Property] public float MinimumDistance { get; set; }

	SoundHandle playing;

	/// <summary>Sets the strength of the creak from the current motion, between zero and one.</summary>
	public void UpdateSound( float motion, Vector3 position )
	{
		if ( !Enabled || !float.IsFinite( motion ) || motion <= 0 )
		{
			playing?.Stop( 0.08f );
			playing = null;
			return;
		}

		var amount = Math.Min( motion, 1 );
		var volume = Volume * amount;
		var pitch = Pitch * (0.8f + amount * 0.2f);
		if ( playing is null )
		{
			playing = MountedAudio.Play( Sample, position, volume, pitch, 1, Distance );
			if ( playing is null ) return;
			playing.MinDistance = MinimumDistance;
		}

		playing.Volume = MountedAudio.MixVolume( volume );
		playing.Pitch = pitch;
		playing.Position = position;
	}

	protected override void OnDisabled()
	{
		playing?.Stop();
		playing = null;
	}
}
