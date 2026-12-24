using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityMount.Formats;

namespace UnityMount.Phasmophobia;

// Keep resolved assets until scene construction, so the runtime controls and
// mount registry agree about which sounds need a looping resource.
internal sealed record PhasmophobiaEffect( string Action, Asset[] On, Asset[] Off, Asset[] Loops, long[] Visuals, bool Breaker )
{
	public bool Sequential { get; init; }
	public Asset[] Accent { get; init; } = [];
	public Asset[] AccentOff { get; init; } = [];
	public long AccentSource { get; init; }
	public bool ExplicitBanks { get; init; }
	public float Duration { get; init; }
	public float StartDelay { get; init; }
	public float StopDelay { get; init; }
	public bool FinitePlayback { get; init; }
	public long Animator { get; init; }
	public bool TriggerAnimation { get; init; }
	public long GarageTarget { get; init; }
	public long Tracker { get; init; }
	public long AmplifierTarget { get; init; }
	public long PedalTarget { get; init; }
	public sealed record Output( Asset[] Clips, long Source, UnityAudio.Source? Activated = null, float? Volume = null );
	public float? SampleVolume { get; init; }
	public Output Completion { get; init; }
	public Output Amplified { get; init; }
	public Output Processed { get; init; }
	public long SampleSource { get; init; }
	public long LoopSource { get; init; }
	public long ShakeObject { get; init; }

	static bool HasPlayerInteraction( Workspace content, UnityScene scene, UnityScene.Behaviour effect, UnityReader reader )
	{
		if ( effect.Data.Length < 12 ) return true;
		using var input = effect.Open();
		var reference = input.Reference();
		if ( reference.File != 0 || !scene.File.Objects.TryGetValue( reference.Id, out var entry ) ||
			entry.Class != UnityClass.MonoBehaviour ) return true;

		reader.At( entry );
		reader.Skip( 16 ); // Owning object, enabled flag and padding
		if ( content.ScriptName( scene.File, reader.Reference() ) != "PhotonObjectInteract" ) return true;
		reader.SkipBlob(); // Component name
		if ( entry.Offset + entry.Size - reader.BaseStream.Position < 56 ) return true;
		reader.Skip( 52 ); // Object references followed by interaction flags, including ghost use
		return reader.ReadInt32() != 0;
	}

	// UnityEvent persistent calls store the target PPtr, assembly-qualified type
	// and method name. Keep the player bank separate from ghost-only events.
	static string PlayerMethod( UnityScene.Behaviour target, UnityScene.Behaviour effect, int offset )
	{
		try
		{
			using var call = effect.Open();
			call.Skip( offset + 12 );
			if ( !call.Text().StartsWith( target.Type + ",", StringComparison.Ordinal ) ) return null;
			var method = call.Text();
			if ( call.ReadInt32() != 1 ) return null; // Parameterless persistent call
			call.Skip( 12 );
			call.SkipBlob(); // Object argument type
			call.Skip( 8 );
			call.SkipBlob(); // String argument
			call.Skip( 4 );
			return call.ReadInt32() is 1 or 2 ? method : null;
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			return null;
		}
	}

	// A delayed self-toggle can have an inactive, play-on-awake
	// child bank. Require a direct source and matching default clip.
	static Output CompletionBank( Workspace content, UnityScene scene, long owner, UnityReader reader )
	{
		foreach ( var child in scene.Behaviours.Values )
		{
			if ( child.Type != "RandomAudioClip" || scene.Parent( child.Object ) != owner || child.Data.Length < 52 ) continue;
			using var bank = child.Open();
			bank.Skip( 12 );
			var direct = bank.Reference();
			if ( direct.File != 0 || !scene.File.Objects.TryGetValue( direct.Id, out var entry ) || entry.Class != UnityClass.AudioSource ) continue;
			reader.At( entry );
			if ( UnityAudio.ReadSource( reader, entry, activated: true ) is not { Autoplay: true, Loop: false } audio ||
				audio.Object != child.Object || (scene.World( child.Object ).Active && scene.AudioSources.ContainsKey( direct.Id )) ) continue;
			bank.Skip( 12 );
			var clips = bank.References();
			if ( !clips.Contains( audio.Clip ) ) continue;
			var samples = Resolve( content, scene, clips );
			if ( samples.Length == 0 ) continue;
			return new( samples, direct.Id, audio );
		}
		return null;
	}

	static Asset[] Resolve( Workspace content, UnityScene scene, ObjectRef[] refs ) =>
		refs.Select( r => content.Resolve( scene.File, r, UnityClass.AudioClip ) ).OfType<Asset>().ToArray();

	static (Output Primary, Output Amplified, Output Processed) PlayerBank( Workspace content, UnityScene scene,
		UnityScene.Behaviour target, string method )
	{
		try
		{
			using var bank = target.Open();
			if ( target.Type == "RandomAudioClip" && method is ("PlayNextClip" or "PlayRandomClip" or "PlayRandomClipNetworked") )
			{
				bank.Skip( 12 ); // PhotonView
				var direct = bank.Reference();
				var source = UnityAudio.NoiseSource( scene, bank.Reference() );
				if ( source == 0 && direct.File == 0 && scene.AudioSources.ContainsKey( direct.Id ) ) source = direct.Id;
				var samples = new List<Asset>();
				foreach ( var clip in Resolve( content, scene, bank.References() ) )
				{
					using var audio = clip.Open();
					var name = audio.Text().ToLowerInvariant();
					if ( name.Contains( "ghost" ) || name.Contains( "_gst_" ) || name.Contains( "scare" ) ) continue;
					samples.Add( clip );
				}
				return (new( samples.ToArray(), source ), null, null);
			}

			if ( target.Type != "InteractEffectsAudioController" || method != "PlayIdenticalSoundOnBothSources" ) return default;
			// The three player banks are indexed together. The fourth bank
			// belongs to a separate ghost event and is never registered here.
			var dry = bank.References();
			var amp = bank.References();
			var pedal = bank.References();
			bank.SkipArray( 12 );
			Output Read( ObjectRef[] refs )
			{
				var source = UnityAudio.NoiseSource( scene, bank.Reference() );
				var clips = Resolve( content, scene, refs );
				return refs.Length == dry.Length && clips.Length == refs.Length ? new( clips, source ) : null;
			}
			var primary = Read( dry );
			var secondary = Read( amp );
			var tertiary = Read( pedal );
			// InteractEffectsAudioController stores the volume fields in reverse
			// output order, after ghostSoundSource and secondarySourceOn.
			if ( bank.BaseStream.Length - bank.BaseStream.Position == 40 )
			{
				bank.Skip( 16 );
				var effectsVolume = bank.ReadSingle();
				var ampVolume = bank.ReadSingle();
				var dryVolume = bank.ReadSingle();
				if ( primary is not null && dryVolume is >= 0 and <= 1 ) primary = primary with { Volume = dryVolume };
				if ( secondary is not null && ampVolume is >= 0 and <= 1 ) secondary = secondary with { Volume = ampVolume };
				if ( tertiary is not null && effectsVolume is >= 0 and <= 1 ) tertiary = tertiary with { Volume = effectsVolume };
			}
			return (primary, secondary, tertiary);
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			return default;
		}
	}

	sealed record SoundBanks( long Source, Asset[] On, Asset[] Off );

	// The original InteractEffects stores optional visuals, two Noise
	// references and three banks before its event callbacks. A clip labelled
	// "loop" can be a single strike, and "_On" clips can also be stop sounds.
	static void ReadLegacyBanks( Workspace content, UnityScene scene, UnityScene.Behaviour input,
		List<SoundBanks> toggles, out SoundBanks playback )
	{
		playback = null;
		if ( input.Type != "InteractEffects" || input.Data.Length < 52 ) return;
		using var reader = input.Open();
		reader.Skip( 12 );
		var end = input.Data.Length;
		if ( UnityAudio.ReadClipArray( reader, end ) is null || end - reader.BaseStream.Position < 36 ) return;
		var sample = reader.Reference();
		var loop = reader.Reference();
		bool Valid( ObjectRef target ) => target.File == 0 && (target.Id == 0 ||
			(scene.Behaviours.TryGetValue( target.Id, out var component ) && component.Type == "Noise"));
		if ( !Valid( sample ) || !Valid( loop ) ) return;
		var on = UnityAudio.ReadClipArray( reader, end );
		var off = UnityAudio.ReadClipArray( reader, end );
		var loops = UnityAudio.ReadClipArray( reader, end );
		if ( on is null || off is null || loops is null ) return;
		var start = Resolve( content, scene, on );
		var stop = Resolve( content, scene, off );
		var continuous = Resolve( content, scene, loops );
		if ( start.Length != on.Length || stop.Length != off.Length || continuous.Length != loops.Length ) return;
		if ( start.Length + stop.Length > 0 ) toggles.Add( new( UnityAudio.NoiseSource( scene, sample ), start, stop ) );
		if ( continuous.Length > 0 ) playback = new( UnityAudio.NoiseSource( scene, loop ), continuous, [] );
	}

	static SoundBanks ResolveBanks( Workspace content, UnityScene scene, UnityAudio.ActionBanks banks )
	{
		return new( UnityAudio.NoiseSource( scene, banks.Target ), Resolve( content, scene, banks.On ), Resolve( content, scene, banks.Off ) );
	}

	static PhasmophobiaEffect Garage( Workspace content, UnityScene scene, UnityScene.Behaviour input )
	{
		// Two emitters precede the movement and slam arrays. The final
		// single reference is the obstructed motor, not a normal close.
		if ( input.Data.Length < 172 ) return null;
		using var reader = input.Open();
		reader.Skip( 92 );
		var animator = reader.Reference();
		reader.Skip( 12 );
		var tracker = scene.TransformOwner( reader.Reference() );
		var movement = UnityAudio.NoiseSource( scene, reader.Reference() );
		reader.Skip( 12 );
		var move = UnityAudio.ReadClipArray( reader, input.Data.Length );
		var close = UnityAudio.ReadClipArray( reader, input.Data.Length );
		if ( move is null || close is null || input.Data.Length - reader.BaseStream.Position != 12 ) return null;
		if ( tracker == 0 || animator.File != 0 || !scene.File.Objects.TryGetValue( animator.Id, out var entry ) ||
			entry.Class != UnityClass.Animator ) return null;
		using var component = scene.File.Open();
		component.At( entry );
		return new( "Garage", Resolve( content, scene, move ), Resolve( content, scene, close ), [], [], false )
		{
			Tracker = tracker,
			Animator = component.Reference().Id,
			SampleSource = movement
		};
	}

	public static Dictionary<long, PhasmophobiaEffect> Read( Workspace content, UnityScene scene )
	{
		var result = new Dictionary<long, PhasmophobiaEffect>();
		var objects = new PhasmophobiaObjects( scene );
		var callbacks = scene.Behaviours.Values.Where( b => b.Type == "PlayOnEnableOnDisable" ).ToLookup( b => b.Object );
		using var reader = scene.File.Open();
		foreach ( var (sceneId, input) in scene.Behaviours )
		{
			if ( input.Type is not ("InteractEffects" or "InteractEffects2" or "Toilet" or "FuseBox" or "GarageDoorAnimator") ) continue;
			var id = input.Object;
			if ( !scene.World( id ).Active || objects.Role( id ) != ObjectRole.World ||
				scene.CallBells.ContainsKey( id ) || scene.FlushControls.ContainsKey( id ) || scene.NeonClicks.ContainsKey( id ) ) continue;

			var name = scene.Nodes[id].Name;
			var breaker = input.Type == "FuseBox";
			if ( input.Type is ("InteractEffects" or "InteractEffects2") && !HasPlayerInteraction( content, scene, input, reader ) ) continue;
			if ( breaker && scene.ReadFuseBox( input ) is { } box )
			{
				Asset[] Clips( ObjectRef reference ) => content.Resolve( scene.File, reference, UnityClass.AudioClip ) is { } asset ? [asset] : [];
				var breakerLoops = box.LoopSource.File == 0 && scene.AudioSources.TryGetValue( box.LoopSource.Id, out var source ) ? Clips( source.Clip ) : [];
				result[id] = new( "Power", Clips( box.OnClip ), Clips( box.OffClip ), breakerLoops, [], true )
				{
					LoopSource = breakerLoops.Length > 0 ? box.LoopSource.Id : 0,
					SampleSource = UnityAudio.NoiseSource( scene, box.Noise ),
					ShakeObject = box.ShakeObject
				};
				continue;
			}
			if ( input.Type == "GarageDoorAnimator" )
			{
				if ( Garage( content, scene, input ) is { } panel ) result[id] = panel;
				continue;
			}
			if ( input.Type == "Toilet" )
			{
				if ( input.Data.Length != 24 ) continue;
				using var settings = input.Open();
				settings.Skip( 12 );
				var target = settings.Reference();
				if ( target.File == 0 && scene.AudioSources.TryGetValue( target.Id, out var emitter ) &&
					content.Resolve( scene.File, emitter.Clip, UnityClass.AudioClip ) is { } flush )
					result[id] = new( "Flush", [flush], [], [], [], false ) { SampleSource = target.Id };
				continue;
			}
			if ( breaker ) continue;
			var visuals = new HashSet<long>();
			var data = input.Data;
			Asset[] bank = [];
			long bankSource = 0;
			float? sampleVolume = null;
			long amplifierTarget = 0, pedalTarget = 0, garageTarget = 0;
			Output amplified = null, processed = null;
			var ordered = false;
			long animator = 0;
			var toggles = new List<SoundBanks>();
			ReadLegacyBanks( content, scene, input, toggles, out var playback );
			float duration = 0;
			// Only accept references whose file and class match. The newer
			// behaviour keeps player and ghost effects in separate actions.
			float startDelay = 0, stopDelay = 0;
			var actions = UnityAudio.PlayerActionRanges( input ).ToArray();
			foreach ( var (start, end, kind) in actions )
			{
				if ( kind == "InteractEffects2/DelayAction" && end - start == 4 &&
					actions.Any( a => a.Kind == "InteractEffects2/ToggleItemWithoutAction" && a.End - a.Start == 16 &&
						BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( a.Start + 4 ) ) == 0 &&
						BinaryPrimitives.ReadInt64LittleEndian( data.AsSpan( a.Start + 8 ) ) == sceneId ) )
				{
					var seconds = BinaryPrimitives.ReadSingleLittleEndian( data.AsSpan( start ) );
					if ( float.IsFinite( seconds ) && seconds > 0 ) duration = seconds;
				}
				if ( kind != "InteractEffects2/ToggleDelayAction" || end - start < 8 ) continue;
				var onTime = BinaryPrimitives.ReadSingleLittleEndian( data.AsSpan( start ) );
				var offTime = BinaryPrimitives.ReadSingleLittleEndian( data.AsSpan( start + 4 ) );
				if ( onTime is >= 0 and < 60 && offTime is >= 0 and < 60 )
					(startDelay, stopDelay) = (onTime, offTime);
			}
			foreach ( var (start, end, kind) in actions )
			{
				var isLoop = kind == "InteractEffects2/LoopSound";
				if ( (isLoop || kind == "InteractEffects2/ToggleSound") &&
					UnityAudio.ReadBanks( input, start, end, isLoop ) is { } parsed )
				{
					var soundBanks = ResolveBanks( content, scene, parsed );
					if ( isLoop ) playback = soundBanks.On.Length == 0 ? null : soundBanks;
					else toggles.Add( soundBanks );
					continue;
				}
				if ( kind == "InteractEffects2/SetObjectsActiveAction" && callbacks.Count > 0 )
				{
					using var actionReader = input.Open();
					actionReader.Skip( start );
					if ( UnityAudio.ReadClipArray( actionReader, end ) is { } targets && actionReader.BaseStream.Position == end )
						foreach ( var target in targets.Where( t => t.File == 0 ) )
							foreach ( var child in callbacks[target.Id] )
								if ( UnityAudio.ReadBanks( child, 0, child.Data.Length ) is { } activated )
									toggles.Add( ResolveBanks( content, scene, activated ) );
				}
				for ( var i = start; i <= end - 12; i += 4 )
				{
					var file = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( i ) );
					var key = BinaryPrimitives.ReadInt64LittleEndian( data.AsSpan( i + 4 ) );
					if ( file != 0 || key <= 0 || !scene.File.Objects.TryGetValue( key, out var entry ) ) continue;
					if ( entry.Class == UnityClass.Animator )
					{
						reader.At( entry );
						animator = reader.Reference().Id;
					}
					if ( entry.Class == UnityClass.ParticleSystem )
					{
						reader.At( entry );
						visuals.Add( reader.Reference().Id );
					}
					if ( entry.Class == UnityClass.GameObject && scene.Nodes.TryGetValue( key, out var node ) &&
						(node.Name is "CampingStove Fire" or "Point Light" or "Point Light.1") )
						visuals.Add( key );

					if ( !scene.Behaviours.TryGetValue( key, out var target ) ||
						target.Type is not ("RandomAudioClip" or "InteractEffectsAudioController" or "GarageDoorAnimator") ) continue;
					var method = PlayerMethod( target, input, i );
					if ( method is null ) continue;
					if ( method == "ToggleGarageDoor" && target.Type == "GarageDoorAnimator" ) garageTarget = target.Object;
					else if ( method == "ToggleSecondarySource" ) amplifierTarget = target.Object;
					else if ( method == "ToggleSecondarySourceEffects" ) pedalTarget = target.Object;
					else if ( bank.Length == 0 && (target.Type == "RandomAudioClip" || target.Object == id) )
					{
						var output = PlayerBank( content, scene, target, method );
						if ( output.Primary is not { Clips.Length: > 0 } primaryBank ) continue;
						bank = primaryBank.Clips;
						bankSource = primaryBank.Source;
						sampleVolume = primaryBank.Volume;
						ordered = method == "PlayNextClip";
						amplified = output.Amplified;
						processed = output.Processed;
					}
				}
			}

			var swings = name == "Hanging Plant" || name.Contains( "Rocking" );
			var cross = name.StartsWith( "Wall Crucifix", StringComparison.Ordinal );
			var picture = name.Contains( "Frame" ) || name.Contains( "WallPicture" ) || name.Contains( "Wall Picture" ) ||
				name.Contains( "Poster" ) || name.StartsWith( "Picture_", StringComparison.Ordinal );
			if ( toggles.Count == 0 && playback is null && bank.Length == 0 && visuals.Count == 0 && !picture && !swings ) continue;
			var train = name.StartsWith( "Model Train Controller", StringComparison.Ordinal );
			// Preserve authored order, duplicate weights and genuinely empty banks.
			// A second toggle can fire alongside the switch at a separate emitter.
			// Prefer the switch near the control over an emitter on a remote
			// animated object. Equal distances retain the serialized order.
			if ( toggles.Count == 2 )
			{
				float Distance( SoundBanks sound ) => scene.AudioSources.TryGetValue( sound.Source, out var emitter )
					? (scene.World( emitter.Object ).Matrix.Translation - scene.World( id ).Matrix.Translation).LengthSquared()
					: float.PositiveInfinity;
				if ( Distance( toggles[1] ) < Distance( toggles[0] ) ) toggles.Reverse();
			}
			var primary = toggles.FirstOrDefault();
			var secondary = toggles.ElementAtOrDefault( 1 );
			var accentCount = secondary is null ? 0 : secondary.On.Length + secondary.Off.Length;
			var loopSource = playback?.Source ?? 0;
			var loopBank = playback?.On ?? [];
			var onBank = bank.Length > 0 ? bank : primary?.On ?? [];
			var action = swings ? "Swing" : name.StartsWith( "Window Blind", StringComparison.Ordinal ) ? "Blind" :
				cross ? "Turn" : picture ? "Tilt" : name switch
			{
				"Piano Interact Effects" or "Guitar Interact Effects" or "Zither" or "EDG_Guitar_A" or "Electric Guitar B EDG" or "Electric Guitar C EDG" => "Play",
				_ when train => loopBank.Length > 0 ? "Train" : accentCount > 1 ? "Whistle" : "Steam",
				_ when scene.Sinks.ContainsKey( id ) => "Tap",
				"Showertap" or "Shower Effect" or "InteractObject" => "Shower",
				"Radio Interacts" => "Radio",
				"Phone TGL" or "Office Phone DIN" or "House Phone" => "Dial",
				"Desk_Fan_Base" or "Desk Fan TGL" or "Fan  little" => "Fan",
				"Lighthouse-Outside-Fog-Bell" or "Bell" => "Ring bell",
				"Record Player" => "Record player",
				_ when name.StartsWith( "Lighthouse-Maintenance-Room-Vice", StringComparison.Ordinal ) => "Vise",
				"CashRegister" => "Cash register",
				"Jukebox" => "Jukebox",
				_ when onBank.Any( c => UnityAudio.ReadClip( c ).Name.Contains( "_horn_", StringComparison.OrdinalIgnoreCase ) ) => "Honk",
				"Laptop" or "Laptop WIL" => "Laptop",
				_ => "Use"
			};
			// Preserve repeats in ordered melodies. The typewriter's slide samples
			// occupy the direct array, while player keystrokes use the event bank.
			result[id] = new( action, onBank, primary?.Off ?? [], loopBank, visuals.ToArray(), false )
			{
				GarageTarget = garageTarget,
				AmplifierTarget = amplifierTarget,
				PedalTarget = pedalTarget,
				Amplified = amplified,
				Processed = processed,
				SampleVolume = sampleVolume,
				SampleSource = bank.Length == 0 ? primary?.Source ?? 0 : bankSource,
				ExplicitBanks = primary is not null && bank.Length == 0,
				Duration = duration,
				Completion = duration > 0 ? CompletionBank( content, scene, id, reader ) : null,
				AccentSource = secondary?.Source ?? 0,
				AccentOff = secondary?.Off ?? [],
				StartDelay = startDelay,
				StopDelay = stopDelay,
				// Some actions use LoopSound as a transport for a single clip.
				// A lone non-looping source returns to idle when playback ends.
				FinitePlayback = actions.Length == 1 && actions[0].Kind == "InteractEffects2/LoopSound" &&
					loopBank.Length > 0 && scene.AudioSources.TryGetValue( loopSource, out var audio ) && !audio.Loop,
				Animator = animator,
				TriggerAnimation = actions.Any( a => a.Kind == "InteractEffects2/AnimatorSetTriggerAction" ) &&
					!actions.Any( a => a.Kind == "InteractEffects2/ToggleAnimationAction" ),
				Sequential = ordered,
				Accent = secondary?.On ?? [],
				LoopSource = loopSource
			};
		}
		return result;
	}
}
