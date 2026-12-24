using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UnityMount.Formats;

// Read the runtime AudioMixerConstant, including its indexed snapshot values.
// Only use the individual output buses. Master, radio and gameplay effects
// belong to the original game and must never change the host's master mixer.
internal sealed class UnityMixer
{
	public sealed record Channel( string Name, float[] Gain, float[] Cutoff );
	public readonly Dictionary<ObjectRef, Channel> Channels = [];
	public readonly Dictionary<int, Channel> Floors = [];
	public readonly Dictionary<long, int> Rooms = [];
	public readonly List<(UnityScene.Collider Box, int Snapshot, bool Override)> Zones = [];
	public readonly List<(UnityScene.Collider Box, int Snapshot, float Duration)> Transitions = [];
	public string[] Snapshots { get; private set; }
	public int Outside => Array.IndexOf( Snapshots, "Exterior" );

	public static UnityMixer Read( Workspace workspace, UnityScene scene )
	{
		var result = new UnityMixer();
		var groups = new Dictionary<ObjectRef, string>();
		Asset? level = null;
		foreach ( var reference in scene.AudioSources.Values.Concat( scene.WeatherEvents.Loops.Values )
			.Select( x => x.Mixer ).Concat( scene.Behaviours.Values.Where( x => x.Type == "AudioGroupOverride" && x.Data.Length == 28 )
				.Select( x => Override( x ).Group ) ).Distinct() )
		{
			if ( workspace.Resolve( scene.File, reference, UnityClass.AudioMixerGroup ) is not { } asset ) continue;
			using var reader = asset.Open();
			var name = reader.Text();
			if ( workspace.Resolve( asset.File, reader.Reference(), UnityClass.AudioMixer ) is not { } mixer ) continue;
			if ( level is null )
			{
				using var data = mixer.Open();
				if ( data.Text() != "LevelMix" ) continue;
				level = mixer;
			}
			if ( level == mixer ) groups[reference] = name;
		}
		if ( level is not { } source ) return null;
		result.ReadSnapshots( source, groups );
		if ( result.Outside < 0 ) return null;
		var triggers = scene.Colliders.Where( c => c.Trigger && c.Kind == UnityClass.BoxCollider ).ToLookup( c => c.Object );
		foreach ( var b in scene.Behaviours.Values )
		{
			if ( b.Type == "ChangeMixer" && b.Data.Length == 44 )
			{
				using var change = b.Open();
				if ( workspace.Resolve( scene.File, change.Reference(), UnityClass.AudioMixerSnapshot ) is not { } asset ) continue;
				using var data = asset.Open();
				var snapshot = Array.IndexOf( result.Snapshots, data.Text() );
				change.Skip( 28 );
				var duration = change.ReadSingle();
				if ( snapshot >= 0 && float.IsFinite( duration ) && duration >= 0 )
					foreach ( var box in triggers[b.Object] ) result.Transitions.Add( (box, snapshot, duration) );
				continue;
			}
			if ( b.Type is not ("AudioGroupOverride" or "LevelRoom") || !scene.World( b.Object ).Active ) continue;
			if ( b.Type == "AudioGroupOverride" && b.Data.Length == 28 )
			{
				var (box, group, floor) = Override( b );
				var snapshot = groups.GetValueOrDefault( group ) switch
				{
					"ExteriorSFX" => result.Outside,
					"Truck SFX" => Array.IndexOf( result.Snapshots, "Truck" ),
					_ => result.Floor( floor )
				};
				result.AddBox( scene, box, snapshot, true );
			}
			else if ( b.Type == "LevelRoom" )
			{
				using var room = b.Open();
				room.SkipArray( 12 );
				room.SkipArray( 12 );
				var boxes = room.References();
				room.SkipArray( 12 );
				room.Skip( 24 );
				room.SkipArray( 12 );
				room.SkipArray( 12 );
				room.SkipArray( 12 );
				room.SkipArray( 12 );
				var kind = room.ReadInt32();
				room.Skip( 12 );
				var floor = room.ReadInt32();
				if ( kind != 0 && !(kind == 3 && floor > 0) ) continue;
				var snapshot = result.Floor( floor );
				if ( snapshot >= 0 ) result.Rooms[b.Object] = snapshot;
				foreach ( var box in boxes ) result.AddBox( scene, box, snapshot, false );
			}
		}
		return result.Zones.Count > 0 ? result : null;
	}

	static (ObjectRef Box, ObjectRef Group, int Floor) Override( UnityScene.Behaviour b )
	{
		using var data = b.Open();
		return (data.Reference(), data.Reference(), data.ReadInt32());
	}

	int Floor( int floor ) => floor switch
	{
		0 => Array.IndexOf( Snapshots, "Basement" ),
		1 => Array.IndexOf( Snapshots, "1st Floor Ground" ),
		_ => Array.FindIndex( Snapshots, x => x.StartsWith( floor.ToString(), StringComparison.Ordinal ) && x.EndsWith( " Floor", StringComparison.Ordinal ) )
	};

	void AddBox( UnityScene scene, ObjectRef reference, int snapshot, bool priority )
	{
		if ( snapshot >= 0 && reference.File == 0 && scene.BoxColliders.TryGetValue( reference.Id, out var box ) &&
			scene.World( box.Object ).Active ) Zones.Add( (box, snapshot, priority) );
	}

	void ReadSnapshots( Asset source, Dictionary<ObjectRef, string> groups )
	{
		using var file = source.Open();
		using var reader = new UnityReader( new MemoryStream( file.Bytes( source.Entry.Size ), false ) );
		reader.SkipBlob();
		reader.Skip( 24 ); // Output and master groups
		reader.SkipArray( 12 );
		reader.Skip( 24 ); // Start snapshot and suspension settings
		var volumes = new int[reader.Count( 16 )];
		for ( int i = 0; i < volumes.Length; i++ )
		{
			reader.Skip( 4 );
			volumes[i] = reader.ReadInt32();
			reader.Skip( 8 );
		}
		reader.SkipArray( 16 ); // Group GUIDs
		var lowPass = new Dictionary<int, int>();
		for ( int i = reader.Count( 28 ); i > 0; i-- )
		{
			var effect = reader.ReadInt32();
			var bus = reader.ReadInt32();
			reader.Skip( 16 );
			var count = reader.Count( 4 );
			if ( effect == 3 && count == 2 )
			{
				lowPass[bus] = reader.ReadInt32();
				reader.Skip( 4 );
			}
			else reader.Skip( count * 4L );
		}
		reader.SkipArray( 16 ); // Effect GUIDs
		reader.SkipArray( 4 );
		var rows = new float[reader.Count( 16 )][];
		for ( int i = 0; i < rows.Length; i++ )
		{
			reader.Skip( 4 );
			var values = rows[i] = new float[reader.Count( 4 )];
			for ( int j = 0; j < values.Length; j++ ) values[j] = reader.ReadSingle();
			reader.SkipArray( 4 );
			reader.SkipArray( 4 );
		}
		reader.SkipArray( 16 ); // Snapshot GUIDs
		var buses = reader.Text().Split( '\0', StringSplitOptions.RemoveEmptyEntries );
		Snapshots = reader.Text().Split( '\0', StringSplitOptions.RemoveEmptyEntries );
		if ( buses.Length != volumes.Length || Snapshots.Length != rows.Length ) throw new InvalidDataException( "Unexpected mixer table size." );
		var floors = Snapshots.Select( (name, index) => (Name: name.Replace( " ", "" ) + "SFX", Index: index) )
			.Where( x => x.Index != Outside ).ToDictionary( x => x.Name, x => x.Index );
		var channels = new Dictionary<string, Channel>();
		foreach ( var name in groups.Values.Concat( floors.Keys ).Distinct() )
		{
			var index = Array.IndexOf( buses, name );
			if ( index < 0 || name == "Master" ) continue;
			var gain = volumes[index];
			var cutoff = lowPass.GetValueOrDefault( index, -1 );
			if ( rows.Any( row => (uint)gain >= row.Length || cutoff >= row.Length ||
				!float.IsFinite( row[gain] ) || (cutoff >= 0 && !float.IsFinite( row[cutoff] )) ) ) continue;
			channels[name] = new( name,
				rows.Select( row => row[gain] <= -80 ? 0 : MathF.Pow( 10, Math.Clamp( row[gain], -80, 12 ) / 20 ) ).ToArray(),
				rows.Select( row => cutoff < 0 ? 22000 : Math.Clamp( row[cutoff], 20, 22000 ) ).ToArray() );
			if ( floors.TryGetValue( name, out var floor ) ) Floors[floor] = channels[name];
		}
		foreach ( var (reference, name) in groups )
			if ( channels.TryGetValue( name, out var channel ) ) Channels[reference] = channel;
	}
}
