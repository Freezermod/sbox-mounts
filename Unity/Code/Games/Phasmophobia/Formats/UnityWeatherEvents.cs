using System.Collections.Generic;
using System.IO;

namespace UnityMount.Formats;

// Compile persistent UnityEvent calls into profile masks. The extra bit retains
// the scene's original state when the user selects the unmodified mount.
internal sealed class UnityWeatherEvents
{
	public static int All => UnityWeather.DefaultMask * 2 - 1;
	readonly Dictionary<long, (int Written, int Enabled)> rules = [];
	readonly UnityScene scene;
	public Dictionary<string, UnityAudio.Source> Loops { get; } = [];

	// Serialized AzureEffectsController order following the WindZone reference.
	static readonly string[] Channels = ["lightRainSoundFx", "mediumRainSoundFx", "heavyRainSoundFx",
		"lightWindSoundFx", "mediumWindSoundFx", "heavyWindSoundFx"];

	public UnityWeatherEvents( UnityScene scene )
	{
		this.scene = scene;
		foreach ( var behaviour in scene.Behaviours.Values )
		{
			if ( behaviour.Type is not ("WeatherObject" or "AzureEffectsController") || !scene.World( behaviour.Object ).Active ) continue;
			try
			{
				if ( behaviour.Type == "WeatherObject" ) Read( behaviour );
				else ReadLoops( behaviour );
			}
			catch ( System.Exception error ) when ( error is IOException or InvalidDataException )
			{
				// Leave unrecognized event layouts at their original scene state.
			}
		}
	}

	void ReadLoops( UnityScene.Behaviour behaviour )
	{
		using var refs = behaviour.Open();
		using var reader = scene.File.Open();
		refs.Reference();
		foreach ( var channel in Channels )
		{
			var target = refs.Reference();
			if ( target.File != 0 || !scene.File.Objects.TryGetValue( target.Id, out var entry ) ||
				entry.Class != UnityClass.AudioSource ) continue;
			reader.At( entry );
			// Volume starts at zero and is supplied by the active profile.
			if ( UnityAudio.ReadSource( reader, entry, animatedVolume: 1 ) is { Loop: true, Blend: 0 } source &&
				source.Clip.Id != 0 && scene.World( source.Object ).Active )
				Loops[channel] = source;
		}
	}

	void Read( UnityScene.Behaviour behaviour )
	{
		using var reader = behaviour.Open();
		var matches = 0;
		for ( int i = reader.Count( 4 ); i > 0; i-- )
		{
			var kind = reader.ReadInt32();
			if ( (uint)kind >= 31 || (1 << kind) >= UnityWeather.DefaultMask ) return;
			matches |= 1 << kind;
		}

		// Validate both branches before changing any state. Never invoke game code.
		var calls = new List<(long Id, int Mask, bool Enable)>();
		foreach ( var mask in new[] { matches, (UnityWeather.DefaultMask - 1) & ~matches } )
		for ( int i = reader.Count( 60 ); i > 0; i-- )
		{
			var target = reader.Reference();
			reader.SkipBlob(); // Assembly-qualified type
			var method = reader.Text();
			var mode = reader.ReadInt32();
			reader.Reference();
			reader.SkipBlob();
			reader.Skip( 8 );
			reader.SkipBlob();
			var value = reader.ReadBoolean();
			reader.Align();
			var state = reader.ReadInt32();
			if ( state is not (1 or 2) || target.File != 0 || !scene.File.Objects.TryGetValue( target.Id, out var entry ) ) continue;

			if ( entry.Class == UnityClass.GameObject && method == "SetActive" && mode == 6 )
				calls.Add( (target.Id, mask, value) );
			else if ( entry.Class is UnityClass.AudioSource or UnityClass.ParticleSystem &&
				mode == 1 && method is "Play" or "Stop" or "Pause" )
				calls.Add( (target.Id, mask, method == "Play") );
			else if ( method == "Fade" && mode == 6 && scene.Behaviours.TryGetValue( target.Id, out var manager ) &&
				manager.Type == "FogManager" && manager.Data.Length >= 24 )
			{
				using var refs = manager.Open();
				refs.Reference(); // VolumetricFogManager
				var volume = refs.Reference();
				if ( volume.File == 0 && scene.Behaviours.TryGetValue( volume.Id, out var fog ) && fog.Type == "VolumetricFog" )
					calls.Add( (volume.Id, mask, value) );
			}
		}
		if ( reader.BaseStream.Position != reader.BaseStream.Length ) return;
		foreach ( var (id, mask, enable) in calls )
		{
			var (written, active) = rules.GetValueOrDefault( id );
			rules[id] = (written | mask, enable ? active | mask : active & ~mask);
		}
	}

	public bool Controls( long component ) => rules.ContainsKey( component );

	public int Mask( long id, bool initial )
	{
		var (written, enabled) = rules.GetValueOrDefault( id );
		return initial ? All & ~written | enabled : enabled;
	}

	public int Hierarchy( long owner )
	{
		var mask = All;
		var remaining = scene.Placements.Count;
		for ( var id = owner; id != 0 && mask != 0; id = scene.Parent( id ) )
		{
			if ( remaining-- <= 0 || !scene.Placements.ContainsKey( id ) ) return 0;
			mask &= Mask( id, scene.Nodes.GetValueOrDefault( id ).Active );
		}
		return mask;
	}
}
