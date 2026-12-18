using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using UnityMount.Formats;

namespace UnityMount.Phasmophobia;

// Keep resolved assets until scene construction, so the runtime controls and
// mount registry agree about which sounds need a looping resource.
internal sealed record PhasmophobiaEffect( string Action, Asset[] On, Asset[] Off, Asset[] Loops, long[] Visuals, bool Breaker )
{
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
			var clips = new List<(Asset Asset, string Name)>();
			var visuals = new HashSet<long>();
			var data = input.Data;
			// Both versions serialize variable-length UnityEvent lists interleaved
			// with PPtrs. Only accept references whose file and class match.
			for ( var i = 0; i <= data.Length - 12; i += 4 )
			{
				var file = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( i ) );
				var key = BinaryPrimitives.ReadInt64LittleEndian( data.AsSpan( i + 4 ) );
				if ( key <= 0 || key > int.MaxValue ) continue;
				var reference = new ObjectRef( file, key );
				if ( file == 0 )
				{
					if ( !scene.File.Objects.TryGetValue( key, out var entry ) ) continue;
					if ( entry.Class == UnityClass.ParticleSystem && !breaker )
					{
						reader.At( entry );
						visuals.Add( reader.Reference().Id );
					}
					if ( entry.Class == UnityClass.GameObject && scene.Nodes.TryGetValue( key, out var node ) &&
						(node.Name is "CampingStove Fire" or "Point Light" or "Point Light.1") )
						visuals.Add( key );
					if ( (input.Type != "Toilet" && name != "Generator") || !scene.AudioSources.TryGetValue( key, out var source ) ) continue;
					reference = source.Clip;
				}
				if ( content.Resolve( scene.File, reference, UnityClass.AudioClip ) is not { } asset ) continue;
				using var clip = asset.Open();
				var label = clip.Text().ToLowerInvariant();
				if ( label.Contains( "servostruggle" ) || label.Contains( "ghost" ) || label.Contains( "creepy" ) || label.Contains( "_gst_" ) ||
					label.StartsWith( "impact_" ) || label.Contains( "neon_click" ) ) continue;
				clips.Add( (asset, label) );
				i += 8;
			}

			// These instruments select notes via script events rather than a
			// direct clip array. Use the game's non-scare sample banks.
			if ( clips.Count == 0 )
			{
				var bank = name switch
				{
					"Piano Interact Effects" => ("sharedassets5.assets", "BD_Piano_Adrift_Notes_"),
					"Zither" => ("sharedassets9.assets", "BD_Zither_Play_"),
					"Guitar Interact Effects" or "EDG_Guitar_A" or "Electric Guitar B EDG" or "Electric Guitar C EDG"
						=> ("sharedassets6.assets", "SFX_Interactables_ElectricGuitar_MK2_ChordsUnplugged_"),
					_ => default
				};
				if ( bank.Item1 != null && content.GetFile( bank.Item1 ) is { } file )
				{
					using var samples = file.Open();
					foreach ( var (key, entry) in file.Objects )
					{
						if ( entry.Class != UnityClass.AudioClip ) continue;
						samples.At( entry );
						if ( samples.Text().StartsWith( bank.Item2, StringComparison.Ordinal ) )
							clips.Add( (new Asset( file, key ), "note") );
					}
				}
			}
			var swings = name == "Hanging Plant" || name.Contains( "Rocking" );
			var cross = name.StartsWith( "Wall Crucifix", StringComparison.Ordinal );
			var picture = name.Contains( "Frame" ) || name.Contains( "WallPicture" ) || name.Contains( "Wall Picture" ) ||
				name.Contains( "Poster" ) || name.StartsWith( "Picture_", StringComparison.Ordinal );
			if ( clips.Count == 0 && visuals.Count == 0 && !picture && !swings ) continue;
			var on = new HashSet<Asset>();
			var off = new HashSet<Asset>();
			var loops = new HashSet<Asset>();
			foreach ( var (asset, label) in clips )
			{
				if ( label.Contains( "loop" ) || label.EndsWith( "_lp" ) || label.Contains( "radio_music" ) ||
					label.Contains( "radioalarm_ring_player" ) || label is "radio static noise" or "electric fan spin" or "metronome 60bpm" or "radio alarm buzzer" )
					loops.Add( asset );
				else if ( label.Contains( "_off" ) || label.EndsWith( " off" ) || label.Contains( "turnoff_" ) ||
					label.Contains( "blinds_aggressive_release" ) || label.Contains( "slamclose" ) || label.Contains( "register_close" ) || label.EndsWith( "_lock" ) || label == "beartrap open" )
					off.Add( asset );
				else on.Add( asset );
			}
			if ( on.Count == 0 && loops.Count == 0 ) { on.UnionWith( off ); off.Clear(); }
			var action = swings ? "Swing" : name.StartsWith( "Window Blind", StringComparison.Ordinal ) ? "Blind" :
				cross ? "Turn" : picture ? "Tilt" : input.Type == "Toilet" ? "Flush" : name switch
			{
				"Piano Interact Effects" or "Guitar Interact Effects" or "Zither" => "Play",
				"InteractionCube" or "Tap Interaction" => "Tap",
				"Showertap" or "Shower Effect" or "InteractObject" => "Shower",
				"Radio Interacts" => "Radio",
				"Desk_Fan_Base" or "Desk Fan TGL" or "Fan  little" => "Fan",
				"CashRegister" => "Cash register",
				"Laptop" or "Laptop WIL" => "Laptop",
				_ => breaker ? "Power" : "Use"
			};
			result[id] = new( action, on.ToArray(), off.ToArray(), loops.ToArray(), visuals.ToArray(), breaker );
		}
		return result;
	}
}
