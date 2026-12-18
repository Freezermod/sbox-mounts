using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace BeamNG;

// Older Torque prefabs are object declarations. Read only the literal fields
// used by Place and PlacePrefab, leaving scripts and unrelated objects alone.
internal static class LegacyPrefab
{
	public static IEnumerable<JsonElement> Read( ZipArchiveEntry entry )
	{
		using var reader = new StreamReader( entry.Open() );
		Dictionary<string, object> fields = null;
		while ( reader.ReadLine() is { } raw )
		{
			var line = raw.Trim();
			if ( line.StartsWith( "new ", StringComparison.Ordinal ) )
			{
				fields = null;
				var open = line.IndexOf( '(' );
				var close = line.IndexOf( ')' );
				if ( open < 5 || close < open ) continue;
				var type = line[4..open].Trim();
				if ( type is not ("TSStatic" or "Prefab") ) continue;
				fields = new() { ["class"] = type };
				var name = line[(open + 1)..close].Trim();
				if ( name.Length > 0 ) fields["name"] = name;
				continue;
			}
			if ( fields is null ) continue;
			if ( line.StartsWith( '}' ) )
			{
				if ( fields.ContainsKey( "shapeName" ) || fields.ContainsKey( "filename" ) )
					yield return JsonSerializer.SerializeToElement( fields );
				fields = null;
				continue;
			}
			var equals = line.IndexOf( '=' );
			if ( equals < 1 ) continue;
			var key = line[..equals].Trim();
			var first = line.IndexOf( '"', equals );
			var last = line.LastIndexOf( '"' );
			if ( first < 0 || last <= first ) continue;
			var value = line[(first + 1)..last];
			if ( key is "shapeName" or "filename" or "position" or "scale" or "collisionType" or "decalType" )
				fields[key] = value;
			else if ( key == "rotationMatrix" )
			{
				var parts = value.Split( (char[])null, StringSplitOptions.RemoveEmptyEntries );
				if ( parts.Length != 9 ) continue;
				var matrix = new float[9];
				int i = 0;
				while ( i < 9 && LevelData.TryFloat( parts[i], out matrix[i] ) ) i++;
				if ( i == 9 ) fields[key] = matrix;
			}
		}
	}
}
