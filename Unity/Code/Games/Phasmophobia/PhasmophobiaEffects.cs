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
	public float StartDelay { get; init; }
	public float StopDelay { get; init; }
	public bool FinitePlayback { get; init; }
	public long Animator { get; init; }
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

	static IEnumerable<(int Start, int End, string Kind)> PlayerActionRanges( UnityScene.Behaviour effect )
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

	// UnityEvent persistent calls store the target PPtr, assembly-qualified type
	// and method name. Keep the player bank separate from ghost-only events.
	static (Asset[] Clips, bool Ordered) PlayerBank( Workspace content, UnityScene scene, UnityScene.Behaviour target,
		UnityScene.Behaviour effect, int offset )
	{
		try
		{
			using var bank = target.Open();
			var ordered = false;
			if ( target.Type == "RandomAudioClip" )
			{
				using var call = effect.Open();
				call.Skip( offset + 12 );
				if ( !call.Text().StartsWith( "RandomAudioClip,", StringComparison.Ordinal ) ) return ([], false);
				var method = call.Text();
				if ( method is not ("PlayNextClip" or "PlayRandomClip" or "PlayRandomClipNetworked") ) return ([], false);
				ordered = method == "PlayNextClip";
				bank.Skip( 36 ); // PhotonView, AudioSource and Noise component
			}
			else if ( target.Type != "InteractEffectsAudioController" || target.Object != effect.Object )
				return ([], false);

			// Electric guitars keep the unplugged player bank first.
			var samples = new List<Asset>();
			foreach ( var reference in bank.References() )
			{
				if ( content.Resolve( scene.File, reference, UnityClass.AudioClip ) is not { } clip ) continue;
				using var audio = clip.Open();
				var name = audio.Text().ToLowerInvariant();
				if ( name.Contains( "ghost" ) || name.Contains( "_gst_" ) || name.Contains( "scare" ) ) continue;
				samples.Add( clip );
			}
			return (samples.ToArray(), ordered);
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			return ([], false);
		}
	}

	public static Dictionary<long, PhasmophobiaEffect> Read( Workspace content, UnityScene scene )
	{
		var result = new Dictionary<long, PhasmophobiaEffect>();
		var objects = new PhasmophobiaObjects( scene );
		using var reader = scene.File.Open();
		foreach ( var input in scene.Behaviours.Values )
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
					ShakeObject = box.ShakeObject
				};
				continue;
			}
			var clips = new List<(Asset Asset, string Name)>();
			var visuals = new HashSet<long>();
			var data = input.Data;
			Asset[] bank = [];
			var ordered = false;
			var sources = new List<long>();
			var loopClips = new HashSet<Asset>();
			long animator = 0;
			long loopSource = 0;
			// Only accept references whose file and class match. The newer
			// behaviour keeps player and ghost effects in separate actions.
			float startDelay = 0, stopDelay = 0;
			var actions = PlayerActionRanges( input ).ToArray();
			foreach ( var (start, end, kind) in actions )
			{
				if ( kind != "InteractEffects2/ToggleDelayAction" || end - start < 8 ) continue;
				var onTime = BinaryPrimitives.ReadSingleLittleEndian( data.AsSpan( start ) );
				var offTime = BinaryPrimitives.ReadSingleLittleEndian( data.AsSpan( start + 4 ) );
				if ( onTime is >= 0 and < 60 && offTime is >= 0 and < 60 )
					(startDelay, stopDelay) = (onTime, offTime);
			}
			foreach ( var (start, end, kind) in actions )
			for ( var i = start; i <= end - 12; i += 4 )
			{
				var file = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( i ) );
				var key = BinaryPrimitives.ReadInt64LittleEndian( data.AsSpan( i + 4 ) );
				if ( key <= 0 || key > int.MaxValue ) continue;
				var reference = new ObjectRef( file, key );
				if ( file == 0 )
				{
					if ( !scene.File.Objects.TryGetValue( key, out var entry ) ) continue;
					if ( input.Type is "InteractEffects" or "InteractEffects2" )
					{
						if ( entry.Class == UnityClass.Animator )
						{
							reader.At( entry );
							animator = reader.Reference().Id;
						}
						if ( scene.Behaviours.TryGetValue( key, out var target ) )
						{
							if ( bank.Length == 0 && target.Type is ("RandomAudioClip" or "InteractEffectsAudioController") )
								(bank, ordered) = PlayerBank( content, scene, target, input, i );
							if ( target.Type == "Noise" && target.Data.Length >= 12 )
							{
								using var noise = target.Open();
								var sound = noise.Reference();
								if ( sound.File == 0 && scene.AudioSources.ContainsKey( sound.Id ) )
								{
									sources.Add( sound.Id );
									if ( kind == "InteractEffects2/LoopSound" ) loopSource = sound.Id;
								}
							}
						}
						else if ( entry.Class == UnityClass.AudioSource && scene.AudioSources.ContainsKey( key ) )
							sources.Insert( 0, key );
					}
					if ( entry.Class == UnityClass.ParticleSystem && !breaker )
					{
						reader.At( entry );
						visuals.Add( reader.Reference().Id );
					}
					if ( entry.Class == UnityClass.GameObject && scene.Nodes.TryGetValue( key, out var node ) &&
						(node.Name is "CampingStove Fire" or "Point Light" or "Point Light.1") )
						visuals.Add( key );
					if ( input.Type != "Toilet" || !scene.AudioSources.TryGetValue( key, out var source ) ) continue;
					reference = source.Clip;
				}
				if ( content.Resolve( scene.File, reference, UnityClass.AudioClip ) is not { } asset ) continue;
				using var clip = asset.Open();
				var label = clip.Text().ToLowerInvariant();
				// Player music can have "ghost" in the song title.
				var loop = kind == "InteractEffects2/LoopSound";
				if ( label.Contains( "servostruggle" ) || (!loop && label.Contains( "ghost" )) || label.Contains( "creepy" ) || label.Contains( "_gst_" ) ||
					label.StartsWith( "impact_" ) || label.Contains( "neon_click" ) ) continue;
				if ( loop ) loopClips.Add( asset );
				clips.Add( (asset, label) );
				i += 8;
			}

			var swings = name == "Hanging Plant" || name.Contains( "Rocking" );
			var cross = name.StartsWith( "Wall Crucifix", StringComparison.Ordinal );
			var picture = name.Contains( "Frame" ) || name.Contains( "WallPicture" ) || name.Contains( "Wall Picture" ) ||
				name.Contains( "Poster" ) || name.StartsWith( "Picture_", StringComparison.Ordinal );
			if ( clips.Count == 0 && bank.Length == 0 && visuals.Count == 0 && !picture && !swings && !breaker ) continue;
			var on = new HashSet<Asset>();
			var off = new HashSet<Asset>();
			var loops = new HashSet<Asset>();
			var accent = new List<Asset>();
			var train = name.StartsWith( "Model Train Controller", StringComparison.Ordinal );
			foreach ( var (asset, label) in clips )
			{
				// Some looping tracks (including the vinyl song) have no naming
				// convention. Match the actual AudioSource clip and loop flag.
				var source = sources.FirstOrDefault( id => scene.AudioSources[id].Loop &&
					content.Resolve( scene.File, scene.AudioSources[id].Clip, UnityClass.AudioClip ) == asset );
				if ( loopClips.Contains( asset ) ) loops.Add( asset );
				else if ( source != 0 )
				{
					loops.Add( asset );
					loopSource = source;
				}
				else if ( train && (label.Contains( "whistle" ) || label is "tan_train_bell" or "tan_train_steam") )
					accent.Add( asset );
				else if ( label.Contains( "loop" ) || label.EndsWith( "_lp" ) || label.Contains( "radio_music" ) ||
					label.Contains( "radioalarm_ring_player" ) || label is "radio static noise" or "electric fan spin" or "metronome 60bpm" or "radio alarm buzzer" )
					loops.Add( asset );
				else if ( label.Contains( "_off" ) || label.EndsWith( " off" ) || label.Contains( "turnoff_" ) ||
					label.Contains( "blinds_aggressive_release" ) || label.Contains( "slamclose" ) || label.Contains( "register_close" ) || label.Contains( "_end_" ) || label.EndsWith( "_lock" ) || label == "beartrap open" )
					off.Add( asset );
				else on.Add( asset );
			}
			if ( loops.Count > 0 && loopSource == 0 )
				loopSource = sources.FirstOrDefault( id => scene.AudioSources[id].Loop &&
					!scene.Nodes[scene.AudioSources[id].Object].Name.Contains( "Ghost", StringComparison.OrdinalIgnoreCase ) );
			if ( on.Count == 0 && loops.Count == 0 ) { on.UnionWith( off ); off.Clear(); }
			var action = swings ? "Swing" : name.StartsWith( "Window Blind", StringComparison.Ordinal ) ? "Blind" :
				cross ? "Turn" : picture ? "Tilt" : input.Type == "Toilet" ? "Flush" : name switch
			{
				"Piano Interact Effects" or "Guitar Interact Effects" or "Zither" or "EDG_Guitar_A" or "Electric Guitar B EDG" or "Electric Guitar C EDG" => "Play",
				_ when train => loops.Count > 0 ? "Train" : accent.Count > 1 ? "Whistle" : "Steam",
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
				_ when clips.Any( c => c.Name.Contains( "_horn_" ) ) => "Honk",
				"Laptop" or "Laptop WIL" => "Laptop",
				_ => breaker ? "Power" : "Use"
			};
			// Preserve repeats in ordered melodies. The typewriter's slide samples
			// occupy the direct array, while player keystrokes use the event bank.
			result[id] = new( action, bank.Length > 0 ? bank : on.ToArray(), off.ToArray(), loops.ToArray(), visuals.ToArray(), breaker )
			{
				StartDelay = startDelay,
				StopDelay = stopDelay,
				// Some actions use LoopSound as a transport for a single clip.
				// A lone non-looping source returns to idle when playback ends.
				FinitePlayback = actions.Length == 1 && actions[0].Kind == "InteractEffects2/LoopSound" &&
					loops.Count > 0 && scene.AudioSources.TryGetValue( loopSource, out var audio ) && !audio.Loop,
				Animator = animator,
				Sequential = ordered,
				Accent = accent.ToArray(),
				LoopSource = loopSource
			};
		}
		return result;
	}
}
