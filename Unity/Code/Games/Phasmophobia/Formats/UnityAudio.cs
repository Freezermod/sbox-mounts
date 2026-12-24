using System;
using System.IO;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace UnityMount.Formats;

internal static class UnityAudio
{
	internal readonly record struct Clip( string Name, int Channels, int Rate, float Duration, StreamingData Stream );
	internal readonly record struct AttenuationKey( float Time, float Value, float InSlope, float OutSlope );
	internal readonly record struct Source( long Object, ObjectRef Clip, float Volume, float Pitch, float Blend, float MinDistance,
		float MaxDistance, int Rolloff, AttenuationKey[] Attenuation, bool Autoplay, bool Loop, ObjectRef Mixer, AttenuationKey[] Pan );
	internal readonly record struct Switch( ObjectRef[] Toggle, ObjectRef[] On, ObjectRef[] Off );
	internal readonly record struct Door( ObjectRef[] Close, ObjectRef[] Open, float CloseVolume, ObjectRef LoopSource, ObjectRef Noise = default );
	internal readonly record struct Region( ObjectRef Box, ObjectRef[] Clips, bool RandomHeight, float MinInterval, float MaxInterval );

	internal readonly record struct ReverbZone( long Object, float Inner, float Outer, float Send );

	internal static ReverbZone? ReadReverb( UnityReader reader )
	{
		var owner = reader.Reference().Id;
		if ( !reader.ReadBoolean() ) return null;
		reader.Align();
		var inner = reader.ReadSingle();
		var outer = reader.ReadSingle();
		var preset = reader.ReadInt32();
		var room = reader.ReadInt32();
		reader.Skip( 20 ); // HF level, decay, HF ratio, reflections and delay
		var late = reader.ReadInt32();
		if ( preset == 0 || !float.IsFinite( inner + outer ) || inner < 0 || outer < inner || outer <= 0 ) return null;
		// Unity stores room and relative late reverb levels in millibels.
		var send = MathF.Pow( 10, Math.Clamp( room + (float)late, -10000, 0 ) / 2000 );
		return new( owner, inner, outer, send );
	}

	internal static ObjectRef[] ReadClipArray( UnityReader reader, long end )
	{
		if ( end - reader.BaseStream.Position < 4 ) return null;
		var count = reader.ReadInt32();
		if ( count is < 0 or > 64 || end - reader.BaseStream.Position < count * 12L ) return null;
		var clips = new ObjectRef[count];
		for ( var i = 0; i < clips.Length; i++ ) clips[i] = reader.Reference();
		return clips;
	}

	internal static ObjectRef[][] ReadFootsteps( UnityReader reader, long end )
	{
		// The Footstep component stores a fixed header followed by the surface clip arrays.
		if ( end - reader.BaseStream.Position < 92 ) return [];
		reader.Skip( 92 );
		var banks = new ObjectRef[29][];
		for ( var i = 0; i < banks.Length; i++ )
		{
			banks[i] = ReadClipArray( reader, end );
			if ( banks[i] is null ) return [];
		}
		return reader.BaseStream.Position == end ? banks : [];
	}

	internal static Asset[][] ReadPlayerFootsteps( Workspace content )
	{
		var file = content.GetFile( "resources.assets" );
		if ( file is null ) return [];
		using var reader = file.Open();
		foreach ( var entry in file.Objects.Values )
		{
			if ( entry.Class != UnityClass.MonoBehaviour ) continue;
			reader.At( entry );
			reader.Skip( 16 ); // GameObject, enabled flag and padding
			if ( content.ScriptName( file, reader.Reference() ) != "FootstepController" ) continue;
			reader.SkipBlob();
			reader.Skip( 12 ); // AudioSource
			var banks = new Asset[28][];
			for ( var i = 0; i < banks.Length; i++ )
			{
				var clips = ReadClipArray( reader, entry.Offset + entry.Size );
				if ( clips is null ) break;
				banks[i] = clips.Select( clip => content.Resolve( file, clip, UnityClass.AudioClip ) ).OfType<Asset>().ToArray();
			}
			if ( banks[^1] is { Length: > 0 } ) return banks;
		}
		return [];
	}

	internal static Clip ReadClip( Asset asset )
	{
		using var reader = asset.Open();
		var name = reader.Text();
		reader.Skip( 4 ); // Load type
		var channels = reader.ReadInt32();
		var rate = reader.ReadInt32();
		reader.Skip( 4 ); // Bits per sample
		var duration = reader.ReadSingle();
		reader.Skip( 12 ); // Loading flags
		var path = reader.Text();
		var offset = reader.ReadInt64();
		var size = reader.ReadInt64();
		if ( size <= 0 || size > int.MaxValue || offset < 0 || string.IsNullOrEmpty( path ) )
			throw new InvalidDataException( "Invalid AudioClip resource range." );
		return new( name, channels, rate, duration, new( offset, (int)size, path ) );
	}

	internal static Source? ReadSource( UnityReader reader, ObjectEntry entry, float? animatedVolume = null, bool activated = false )
	{
		var owner = reader.Reference().Id;
		var enabled = reader.ReadBoolean();
		reader.Align();
		var mixer = reader.Reference();
		var legacy = reader.Reference();
		var clip = reader.Reference();
		if ( clip.Id == 0 ) clip = legacy;
		var playOnAwake = reader.ReadBoolean();
		reader.Align();
		var volume = reader.ReadSingle();
		var pitch = reader.ReadSingle();
		var loop = reader.ReadBoolean();
		var muted = reader.ReadBoolean();
		if ( animatedVolume.HasValue ) volume = animatedVolume.Value;
		// An empty Noise emitter may start at zero and receive its one-shot
		// level at invocation. It has no idle clip to start as ambience.
		if ( (!enabled && !activated && !animatedVolume.HasValue) || muted || !float.IsFinite( volume ) ||
			volume < 0 || (volume == 0 && (playOnAwake || clip.Id != 0)) ||
			!float.IsFinite( pitch ) || pitch <= 0 ) return null;

		reader.Align();
		reader.Skip( 8 ); // Priority and Doppler
		var minimum = reader.ReadSingle();
		var maximum = reader.ReadSingle();
		reader.Skip( 4 ); // Stereo pan
		var rolloff = reader.ReadInt32();
		reader.Skip( 4 ); // Effect and spatializer flags
		var end = entry.Offset + entry.Size;
		var curve = ReadCurve( reader, end );
		var pan = ReadCurve( reader, end );
		var blend = pan.Length == 0 ? 0 : pan[0].Value;
		if ( !float.IsFinite( blend ) || !float.IsFinite( minimum ) || !float.IsFinite( maximum ) ) return null;
		return new( owner, clip, volume, pitch, Math.Clamp( blend, 0, 1 ), minimum, maximum, rolloff, curve, playOnAwake, loop, mixer, pan );
	}

	static AttenuationKey[] ReadCurve( UnityReader reader, long end )
	{
		var count = reader.Count( 28 );
		if ( count * 28L + 12 > end - reader.BaseStream.Position )
			throw new InvalidDataException( "AudioSource curve exceeds its serialized object." );
		var keys = new AttenuationKey[count];
		for ( var i = 0; i < keys.Length; i++ )
		{
			keys[i] = new( reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle() );
			reader.Skip( 12 ); // Mode and tangent weights
		}
		reader.Skip( 12 ); // Extrapolation and rotation order
		return keys;
	}

	// These AudioSources often have no clip until their LightSource powers up.
	internal static ObjectRef FixtureClip( byte[] data )
	{
		if ( data.Length < 96 ) return default;
		using var reader = Payload( data );
		reader.Skip( 84 );
		return reader.Reference();
	}

	internal static Switch ReadSwitch( UnityReader reader ) =>
		new( reader.References(), reader.References(), reader.References() );

	internal static IEnumerable<(int Start, int End, string Kind)> PlayerActionRanges( UnityScene.Behaviour effect )
	{
		var data = effect.Data;
		if ( effect.Type != "InteractEffects2" )
		{
			yield return (0, data.Length, "");
			yield break;
		}

		using var reader = effect.Open();
		var start = -1;
		var kind = "";
		var found = false;
		for ( var offset = 64; offset <= data.Length - 44; offset += 4 )
		{
			// Each managed reference has a type, namespace and assembly before
			// its inherited ghostAction, playerAction and fuseboxAction flags.
			if ( !data.AsSpan( offset + 4 ).StartsWith( "InteractEffects2/"u8 ) ) continue;
			var length = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( offset ) );
			if ( length < 18 || length > 96 || offset + (length + 3) / 4 * 4 + 40 > data.Length ) continue;
			reader.BaseStream.Position = offset;
			var action = reader.Text();
			if ( reader.ReadInt32() != 0 || reader.ReadInt32() != 15 ||
				!data.AsSpan( (int)reader.BaseStream.Position ).StartsWith( "Assembly-CSharp"u8 ) ) continue;
			reader.Skip( 16 ); // Assembly name and alignment

			if ( start >= 0 ) yield return (start, offset - 8, kind); // Next record's reference ID
			reader.Skip( 4 ); // Ghost action
			var player = reader.ReadInt32() == 1;
			reader.Skip( 4 ); // Fuse box action
			kind = action;
			start = player ? (int)reader.BaseStream.Position : -1;
			found = true;
		}
		if ( start >= 0 ) yield return (start, data.Length, kind);
		else if ( !found ) yield return (0, data.Length, "");
	}

	internal readonly record struct ActionBanks( ObjectRef Target, ObjectRef[] On, ObjectRef[] Off );

	// Managed action records end in a flag. Activation callbacks put their
	// Noise reference after the arrays instead. Reject unknown layouts intact.
	internal static ActionBanks? ReadBanks( UnityScene.Behaviour input, int start, int end, bool loop = false )
	{
		var activation = input.Type == "PlayOnEnableOnDisable";
		if ( end - start < (activation ? 36 : loop ? 20 : 24) ) return null;
		using var reader = input.Open();
		reader.Skip( start );
		ObjectRef target = default;
		if ( activation ) reader.Skip( 16 );
		else target = reader.Reference();
		var on = ReadClipArray( reader, end );
		var off = loop ? [] : ReadClipArray( reader, end );
		if ( on is null || off is null || end - reader.BaseStream.Position != (activation ? 12 : 4) ) return null;
		if ( activation ) target = reader.Reference();
		else if ( reader.ReadInt32() is not (0 or 1) ) return null;
		return new( target, on, off );
	}

	internal static Door ReadDoor( UnityScene.Behaviour input )
	{
		if ( input.Type != "Drawer" ) return ReadDoor( input.Data );
		using var reader = input.Open();
		reader.Skip( 16 );
		return new( reader.References(), [], 0.4f, reader.Reference() );
	}

	internal static Door ReadDoor( byte[] data )
	{
		using var reader = Payload( data );
		reader.Skip( 8 ); // Door flags
		reader.SkipArray( 12 ); // Lock clips
		reader.SkipArray( 12 ); // Unlock clips
		var close = reader.References();
		var open = reader.References();
		for ( var i = 0; i < 3; i++ ) reader.SkipArray( 12 );
		var volume = reader.ReadSingle();
		reader.Skip( 4 ); // Unlock volume
		var movement = reader.Reference();
		// Hinge, sliding and cloth panels have a separate emitter after
		// the movement and joint settings for their transient sounds.
		ObjectRef noise = default;
		if ( data.Length - reader.BaseStream.Position >= 112 )
		{
			reader.Skip( 100 );
			noise = reader.Reference();
		}
		return new( close, open, float.IsFinite( volume ) ? Math.Clamp( volume, 0, 1 ) : 0.4f, movement, noise );
	}

	internal readonly record struct AmbientSpot( Source Source, ObjectRef[] Clips, int MinInterval, int MaxInterval );

	internal static long NoiseSource( UnityScene scene, ObjectRef target )
	{
		if ( target.File != 0 || !scene.Behaviours.TryGetValue( target.Id, out var noise ) ||
			noise.Type != "Noise" || noise.Data.Length < 12 ) return 0;
		using var settings = noise.Open();
		var audio = settings.Reference();
		return audio.File == 0 && scene.AudioSources.ContainsKey( audio.Id ) ? audio.Id : 0;
	}

	internal static AmbientSpot? ReadSpot( UnityScene scene, byte[] data )
	{
		using var reader = Payload( data );
		var clips = reader.References();
		var minimum = reader.ReadInt32();
		var maximum = reader.ReadInt32();
		var target = reader.Reference();
		if ( clips.Length == 0 || minimum <= 0 || maximum < minimum || target.File != 0 ||
			!scene.Behaviours.TryGetValue( target.Id, out var noise ) || noise.Type != "Noise" ) return null;
		using var settings = noise.Open();
		var audio = settings.Reference();
		if ( audio.File != 0 || !scene.AudioSources.TryGetValue( audio.Id, out var source ) ) return null;
		// The Noise component supplies the one-shot level over the idle AudioSource.
		if ( noise.Data.Length >= 32 )
		{
			settings.Skip( 16 );
			var volume = settings.ReadSingle();
			if ( float.IsFinite( volume ) && volume is > 0 and <= 1 ) source = source with { Volume = volume };
		}
		return new( source, clips, minimum, maximum );
	}

	internal static Region? ReadRegion( byte[] data )
	{
		using var reader = Payload( data );
		var box = reader.Reference();
		reader.Skip( 12 ); // Optional room
		var clips = reader.References();
		var enabled = reader.ReadBoolean();
		reader.Align();
		var randomHeight = reader.ReadBoolean();
		reader.Align();
		var minimum = reader.ReadSingle();
		var maximum = reader.ReadSingle();
		if ( !enabled || clips.Length == 0 || box.File != 0 || !float.IsFinite( minimum ) || !float.IsFinite( maximum ) ||
			minimum <= 0 || maximum < minimum ) return null;
		return new( box, clips, randomHeight, minimum, maximum );
	}

	internal static UnityReader Payload( byte[] data ) => new( new MemoryStream( data, writable: false ) );
}
