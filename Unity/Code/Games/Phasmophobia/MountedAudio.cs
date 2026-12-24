using Sandbox;
using System;
using System.Runtime.CompilerServices;

namespace UnityMount.Phasmophobia;

public static class MountedAudio
{
	[ConVar( "phasmophobia_gain_db", Help = "Gain in dB for mounted Phasmophobia ambience and interactions." )]
	public static float GainDb { get; set; } = 8;

	// These banks have unusually low recorded peaks. Keep the same trim
	// for all takes in a bank so their relative levels survive playback.
	sealed record Trim( float Gain );
	static readonly ConditionalWeakTable<SoundFile, Trim> trims = new();

	internal static void SetTrim( SoundFile file, string name )
	{
		if ( file is null ) return;
		var gain = name switch
		{
			"TAN_Water_Dripping_Loop" or "TAN_Fridge_Ambience_Loop" or
			"Amb_Edgefield_Fauna_CricketsLP" or "Amb_Edgefield_Fauna_DistantBirdLP" => 3f,
			"Nights Ambience Neighborhood" or
			"TAN_Fan_Loop" or "TAN_Stove_Loop" or "TAN_Vacuum_On_Loop" or
			"TAN_Train_Moving_Loop" or "TAN_Train_Bell" or "TAN_Train_Steam" => 2f,
			_ when name.StartsWith( "Amb_Edgefield_Fauna_Magpie_", StringComparison.Ordinal ) => 3f,
			_ when name.StartsWith( "Amb_Edgefield_Fauna_Jackdaw_", StringComparison.Ordinal ) => 2f,
			_ => 1f
		};
		if ( gain > 1 ) trims.AddOrUpdate( file, new Trim( gain ) );
	}

	internal static float MixVolume( float volume, SoundFile file )
	{
		var db = float.IsFinite( GainDb ) ? Math.Clamp( GainDb, -60, 12 ) : 8;
		var level = Math.Clamp( volume * MathF.Pow( 10, db / 20 ), 0, 1 );
		return file is not null && trims.TryGetValue( file, out var trim ) ? level * trim.Gain : level;
	}

	internal static SoundHandle Play( string sample, Vector3 position, float volume, float pitch, float blend, float distance )
	{
		if ( Application.IsHeadless || string.IsNullOrEmpty( sample ) || SoundFile.Load( sample ) is not { IsValid: true } file )
			return null;

		var sound = Sound.PlayFile( file, MixVolume( volume, file ), pitch );
		if ( sound is null || !sound.IsValid() ) return null;
		sound.Position = position;
		sound.SpacialBlend = blend;
		sound.ListenLocal = blend == 0;
		sound.DistanceAttenuation = blend > 0;
		sound.Distance = distance;
		// Keep nearby interactions audible at arm's length. Sources with Unity
		// distance settings replace this default immediately after creation.
		sound.MinDistance = Math.Min( distance, 64 );
		// Unity spatial blend controls panning and attenuation. The level
		// mixer already handles separation between listener and source zones.
		sound.OcclusionEnabled = false;
		if ( blend > 0 && Game.ActiveScene is { } scene )
		{
			foreach ( var ambience in scene.GetAllComponents<MountedAmbience>() )
			{
				if ( ambience.Spatial() is not { } mixer ) continue;
				sound.ReverbEnabled = true;
				sound.Reverb = 1;
				sound.TargetMixer = mixer;
				break;
			}
		}
		return sound;
	}

	internal static SoundHandle PlayVariant( string[] samples, Vector3 position, float volume, float distance )
	{
		if ( samples is not { Length: > 0 } ) return null;
		var sample = samples[Random.Shared.Next( samples.Length )];
		return Play( sample, position, volume, 1, 1, distance );
	}
}

// Positions are local to the moving control, not the scene origin.
// Switches, door transients and interaction actions share the same routing.
public sealed class MountedEmitter
{
	[Property] public Vector3 Center { get; set; }
	[Property] public float? VolumeOverride { get; set; }
	[Property] public MountedInteraction Anchor { get; set; }
	[Property] public float Minimum { get; set; }
	[Property] public float Distance { get; set; }
	[Property] public float Pitch { get; set; }
	[Property] public float Blend { get; set; }
	[Property] public Curve Falloff { get; set; }
	[Property] public MountedAmbience Ambience { get; set; }
	[Property] public int Channel { get; set; } = -1;

	internal SoundHandle Play( Component owner, string path, float volume, Vector3? anchor = null )
	{
		var origin = anchor ?? (Anchor.IsValid() ? Anchor.WorldTransform : owner.WorldTransform).PointToWorld( Center );
		var sound = MountedAudio.Play( path, origin, VolumeOverride ?? volume, Pitch, Blend, Distance );
		if ( !sound.IsValid() ) return null;
		sound.MinDistance = Minimum;
		sound.Falloff = Falloff;
		if ( Ambience.IsValid() && Ambience.Route( Channel ) is { } mixer ) sound.TargetMixer = mixer;

		return sound;
	}

	internal static SoundHandle PlayVariant( Component owner, MountedEmitter emitter, string[] samples,
		Vector3 fallback, float volume, float distance )
	{
		if ( emitter is null ) return MountedAudio.PlayVariant( samples, fallback, volume, distance );
		return samples is { Length: > 0 } ? emitter.Play( owner, samples[Random.Shared.Next( samples.Length )], volume ) : null;
	}
}

public sealed class MountedAmbientLoop : Component
{
	[Property] public MountedLight Power { get; set; }
	[Property] public MountedInteraction Breaker { get; set; }
	[Property] public ModelRenderer Fountain { get; set; }
	[ConVar( "phasmophobia_weather_audio", Help = "Volume multiplier for weather-controlled loops (0 muted, 1 authored, 2 maximum)." )]
	public static float WeatherVolume { get; set; } = 1;
	[Property] public MountedAmbience Ambience { get; set; }
	[Property] public int Channel { get; set; } = -1;
	[Property] public bool WeatherControlled { get; set; }
	float flow = 1;
	[Property] public string Sample { get; set; }
	[Property] public float Volume { get; set; }
	[Property] public float Pitch { get; set; } = 1;
	[Property] public float Blend { get; set; }
	[Property] public float Distance { get; set; }
	[Property] public float MinimumDistance { get; set; }
	[Property] public bool SurfaceRain { get; set; }
	[Property] public bool Logarithmic { get; set; }
	[Property] public bool RandomStart { get; set; }
	[Property] public bool UseCurve { get; set; }
	[Property] public Curve Falloff { get; set; }

	SoundHandle playing;
	float retryAt;

	protected override void OnUpdate()
	{
		if ( !Active ) return;
		var level = Volume;
		if ( WeatherControlled && float.IsFinite( WeatherVolume ) ) level *= Math.Clamp( WeatherVolume, 0, 2 );
		if ( Fountain.IsValid() )
		{
			// The fountain's two-second power transition drives both water and audio.
			var previous = flow;
			flow = Math.Clamp( flow + (Breaker.IsValid() && !Breaker.Running ? -0.5f : 0.5f) * Time.Delta, 0, 1 );
			var amount = flow * flow * (3 - 2 * flow);
			if ( previous != flow ) Fountain.Attributes.Set( "UnityFlow", amount );
			level *= amount;
		}
		// Large scenes can contain hundreds of window emitters.
		var distant = WeatherControlled && Blend >= 1 && Scene.Camera is { } camera &&
			camera.WorldPosition.Distance( WorldPosition ) > Distance;
		if ( distant || level <= 0 || flow <= 0 || (Power.IsValid() && !Power.Powered) )
		{
			if ( playing is not null ) StopLoop();
			return;
		}
		// s&box applies full distance attenuation even with partial spatial
		// blend. Approximate Unity's dry portion without a second sound handle.
		var mixed = (UseCurve || Logarithmic) && Blend is > 0 and < 1 && Distance > 0;
		if ( mixed && Scene.Camera is { } listener )
		{
			var distance = Math.Min( Distance, listener.WorldPosition.Distance( WorldPosition ) );
			var attenuation = UseCurve ? Falloff.Evaluate( distance / Distance )
				: distance <= MinimumDistance ? 1 : MinimumDistance / distance;
			level *= 1 - Blend + Blend * Math.Clamp( attenuation, 0, 1 );
		}
		if ( playing.IsValid() && playing.IsPlaying )
		{
			if ( SurfaceRain && Time.Now >= nextRainCheck ) UpdateRainOcclusion();
			playing.Volume = MountedAudio.MixVolume( level, playing.SoundFile );
			return;
		}
		if ( Time.Now < retryAt || Application.IsHeadless ) return;
		retryAt = Time.Now + 2;
		playing = MountedAudio.Play( Sample, WorldPosition, level, Pitch, Blend, Distance );
		if ( playing is null ) return;
		if ( RandomStart && playing.SoundFile.Duration > 0 )
			playing.Time = Random.Shared.NextSingle() * playing.SoundFile.Duration;
		if ( mixed ) playing.DistanceAttenuation = false;
		if ( SurfaceRain ) UpdateRainOcclusion();
		if ( Ambience.IsValid() && Ambience.Route( Channel ) is { } mixer ) playing.TargetMixer = mixer;
		playing.MinDistance = MinimumDistance;
		if ( UseCurve && !mixed ) playing.Falloff = Falloff;
	}

	float nextRainCheck;

	void UpdateRainOcclusion()
	{
		// Rain is emitted by the roof itself. Ignore only a nearby underside
		// facing the listener, keeping walls and more distant ceilings.
		nextRainCheck = Time.Now + 0.1f;
		if ( Scene.Camera is not { } camera ) return;
		var hit = Scene.Trace.Ray( camera.WorldPosition, WorldPosition ).Run();
		var underside = hit.Hit && -hit.Normal.z > hit.Normal.WithZ( 0 ).Length;
		playing.OcclusionEnabled = !underside || hit.EndPosition.Distance( WorldPosition ) > MinimumDistance;
	}

	protected override void OnDisabled() => StopLoop();

	internal void StopLoop()
	{
		playing?.Stop( 0.05f );
		playing = null;
		retryAt = 0;
	}
}

public sealed class MountedAmbientRegion : Component
{
	[ConVar( "phasmophobia_staged_ambience", Help = "Include random footsteps, creaks, knocks, voices and bush rustles in ambient zones." )]
	public static bool StagedAmbience { get; set; }
	[Property] public string[] EnvironmentSamples { get; set; }
	[Property] public string[] Samples { get; set; } = [];
	[Property] public float Volume { get; set; } = 0.35f;
	[Property] public float Pitch { get; set; } = 1;
	[Property] public float Blend { get; set; } = 1;
	[Property] public float Distance { get; set; } = 800;
	[Property] public float MinimumDistance { get; set; } = 120;
	[Property] public bool UseCurve { get; set; }
	[Property] public Curve Falloff { get; set; }
	[Property] public Vector3 Size { get; set; }
	[Property] public bool RandomHeight { get; set; }
	[Property] public MountedAmbience Ambience { get; set; }
	[Property] public int Channel { get; set; } = -1;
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
		var bank = StagedAmbience ? Samples : EnvironmentSamples ?? Samples;
		if ( bank.Length == 0 || (bank.Length < Samples.Length && Random.Shared.Next( Samples.Length ) >= bank.Length) ) return;
		var offset = Vector3.Zero;
		if ( Size.LengthSquared > 0 )
		{
			// A single prison region spans 76 metres. Sample the nearby part
			// of its oriented box so most events don't start beyond earshot.
			var listener = Scene.Camera;
			var local = listener.IsValid() ? WorldTransform.PointToLocal( listener.WorldPosition ) : Vector3.Zero;
			var half = Size * 0.5f;
			var radius = Distance * 0.45f;
			offset = new Vector3( SampleAxis( local.x, half.x, radius ), SampleAxis( local.y, half.y, radius ),
				RandomHeight ? SampleAxis( local.z, half.z, radius ) : 0 );
		}
		var sample = bank[Random.Shared.Next( bank.Length )];
		playing = MountedAudio.Play( sample, WorldTransform.PointToWorld( offset ), Volume, Pitch, Blend, Distance );
		if ( !playing.IsValid() ) return;
		playing.MinDistance = MinimumDistance;
		if ( UseCurve ) playing.Falloff = Falloff;
		if ( Ambience.IsValid() && Ambience.Route( Channel ) is { } mixer ) playing.TargetMixer = mixer;
	}

	void Schedule()
	{
		var interval = MinimumInterval + Random.Shared.NextSingle() * (MaximumInterval - MinimumInterval);
		// Preserve each controller's relative cadence. Filtering staged
		// clips should not cause wildlife to inherit all their time slots.
		next = Time.Now + interval;
	}
	static float SampleAxis( float listener, float half, float radius )
	{
		var center = Math.Clamp( listener, -half, half );
		var min = Math.Max( -half, center - radius );
		var max = Math.Min( half, center + radius );
		return min + Random.Shared.NextSingle() * (max - min);
	}
}

public sealed class MountedMovementSound : Component
{
	[Property] public MountedAmbience Ambience { get; set; }
	[Property] public int Channel { get; set; } = -1;
	[Property] public string Sample { get; set; }
	[Property] public float Volume { get; set; }
	[Property] public float Pitch { get; set; } = 1;
	[Property] public float Distance { get; set; }
	[Property] public float MinimumDistance { get; set; }
	[Property] public float Blend { get; set; } = 1;
	[Property] public bool UseCurve { get; set; }
	[Property] public Curve Falloff { get; set; }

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
			playing = MountedAudio.Play( Sample, position, volume, pitch, Blend, Distance );
			if ( playing is null ) return;
			if ( Ambience.IsValid() && Ambience.Route( Channel ) is { } mixer ) playing.TargetMixer = mixer;
			playing.MinDistance = MinimumDistance;
			if ( UseCurve ) playing.Falloff = Falloff;
		}

		playing.Volume = MountedAudio.MixVolume( volume, playing.SoundFile );
		playing.Pitch = pitch;
		playing.Position = position;
	}

	protected override void OnDisabled()
	{
		playing?.Stop();
		playing = null;
	}
}
