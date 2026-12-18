using Sandbox;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using NMatrix = System.Numerics.Matrix4x4;
using NQuaternion = System.Numerics.Quaternion;

namespace BeamNG;

internal static class LevelData
{
	public const float UnitsPerMeter = 39.37008f;

	public static IEnumerable<JsonElement> Objects( LevelArchives archives, string levelRoot )
	{
		foreach ( var entry in archives.LevelEntries.Where( e => e.FullName.StartsWith( levelRoot + "/main/", StringComparison.OrdinalIgnoreCase ) &&
			e.Name.Equals( "items.level.json", StringComparison.OrdinalIgnoreCase ) ) )
		foreach ( var item in ReadLines( entry ) )
			if ( item.Text( "class" ) is "LevelInfo" or "TerrainBlock" or "GroundPlane" or "SpawnSphere" or "TSStatic" or "ScatterSky" or "WaterPlane" or
				"Prefab" or "Forest" or "GroundCover" or "DecalRoad" or "PointLight" or "SpotLight" ) yield return item;
	}

	public static IEnumerable<JsonElement> ReadLines( ZipArchiveEntry entry, int stride = 1 )
	{
		using var reader = new StreamReader( entry.Open() );
		int lineNumber = 0;
		while ( reader.ReadLine() is { } line )
		{
			if ( lineNumber++ % stride != 0 || string.IsNullOrWhiteSpace( line ) ) continue;
			JsonDocument document;
			try { document = JsonDocument.Parse( line, new JsonDocumentOptions { AllowTrailingCommas = true } ); }
			catch ( JsonException e )
			{
				BeamNGMount.Logger.Warning( $"Could not read {entry.FullName} line {lineNumber}. {e.Message}" );
				continue;
			}
			using ( document ) yield return document.RootElement.Clone();
		}
	}

	public static string Text( this JsonElement obj, string key ) => obj.ValueKind == JsonValueKind.Object &&
		obj.TryGetProperty( key, out var value ) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	public static float Number( this JsonElement obj, string key, float fallback ) => obj.ValueKind == JsonValueKind.Object &&
		obj.TryGetProperty( key, out var value ) ? value.Scalar( fallback ) : fallback;

	public static float Scalar( this JsonElement value, float fallback = 0 ) => value.ValueKind switch
	{
		JsonValueKind.Number when value.TryGetSingle( out var number ) && float.IsFinite( number ) => number,
		JsonValueKind.String when TryFloat( value.GetString(), out var number ) => number,
		_ => fallback
	};

	public static IEnumerable<JsonElement> Array( this JsonElement obj, string key ) => obj.ValueKind == JsonValueKind.Object &&
		obj.TryGetProperty( key, out var value ) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [];

	public static bool Flag( this JsonElement obj, string key, bool fallback = false )
	{
		if ( obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty( key, out var value ) ) return fallback;
		return value.ValueKind switch
		{
			JsonValueKind.True => true,
			JsonValueKind.False => false,
			JsonValueKind.String when bool.TryParse( value.GetString(), out var flag ) => flag,
			_ => value.Scalar( fallback ? 1 : 0 ) != 0
		};
	}

	public static Transform Pose( this JsonElement obj ) => new( obj.Vector( "position" ) * UnitsPerMeter, obj.Orientation(), obj.Vector( "scale", Vector3.One ) );

	public static Vector3 Vector( this JsonElement obj, string key, Vector3 fallback = default )
	{
		if ( obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty( key, out var value ) ) return fallback;
		if ( value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 3 && value.EnumerateArray().All( v => v.ValueKind == JsonValueKind.Number ) &&
			value[0].TryGetSingle( out var x ) && value[1].TryGetSingle( out var y ) && value[2].TryGetSingle( out var z ) &&
			float.IsFinite( x ) && float.IsFinite( y ) && float.IsFinite( z ) ) return new( x, y, z );
		if ( value.ValueKind != JsonValueKind.String ) return fallback;
		var parts = value.GetString().Split( (char[])null, StringSplitOptions.RemoveEmptyEntries );
		return parts.Length == 3 && TryFloat( parts[0], out x ) && TryFloat( parts[1], out y ) && TryFloat( parts[2], out z )
			? new( x, y, z ) : fallback;
	}

	public static Rotation Orientation( this JsonElement obj )
	{
		if ( !obj.TryGetProperty( "rotationMatrix", out var value ) || value.ValueKind != JsonValueKind.Array ||
			value.GetArrayLength() != 9 ) return Rotation.Identity;
		Span<float> m = stackalloc float[9];
		for ( int i = 0; i < m.Length; i++ )
			if ( value[i].ValueKind != JsonValueKind.Number || !value[i].TryGetSingle( out m[i] ) || !float.IsFinite( m[i] ) )
				return Rotation.Identity;
		// BeamNG serializes the local X, Y and Z axes consecutively, just like Numerics rows.
		var matrix = new NMatrix( m[0], m[1], m[2], 0, m[3], m[4], m[5], 0, m[6], m[7], m[8], 0, 0, 0, 0, 1 );
		var rotation = NQuaternion.Normalize( NQuaternion.CreateFromRotationMatrix( matrix ) );
		return new Rotation( rotation.X, rotation.Y, rotation.Z, rotation.W );
	}

	public static bool TryFloat( string text, out float value ) =>
		float.TryParse( text, NumberStyles.Float, CultureInfo.InvariantCulture, out value ) && float.IsFinite( value );
}
