using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UnityMount.Formats;

internal readonly record struct Asset( SerializedFile File, long Id )
{
	public ObjectEntry Entry => File.Objects[Id];

	public UnityReader Open()
	{
		var reader = File.Open();
		reader.At( Entry );
		return reader;
	}
}

internal sealed class Workspace
{
	readonly Func<string, Stream> open;
	readonly Dictionary<string, string> files;
	readonly ConcurrentDictionary<string, Lazy<SerializedFile>> serialized = new( StringComparer.OrdinalIgnoreCase );
	readonly Lazy<Dictionary<Asset, string>> shaderNames;
	readonly Lazy<float> shadowTexel;
	public float ShadowTexel => shadowTexel.Value;
	readonly ConcurrentDictionary<Asset, string> scriptNames = new();

	public Workspace( IEnumerable<string> files, Func<string, Stream> open )
	{
		this.open = open;
		shaderNames = new( ReadShaderNames );
		shadowTexel = new( ReadShadowTexel );
		this.files = files.ToDictionary( FileName, name => name, StringComparer.OrdinalIgnoreCase );
	}

	public Stream Open( string path ) => open( files[FileName( path )] );

	public SerializedFile GetFile( string path )
	{
		if ( !files.TryGetValue( path, out var actual ) ) return null;
		return serialized.GetOrAdd( actual, name => new Lazy<SerializedFile>( () => new( this, FileName( name ) ) ) ).Value;
	}

	public Asset? Resolve( SerializedFile origin, ObjectRef reference, UnityClass expected )
	{
		if ( reference.Id == 0 || reference.File < 0 || reference.File > origin.Externals.Length ) return null;
		var file = reference.File == 0 ? origin : GetFile( FileName( origin.Externals[reference.File - 1] ) );
		if ( file is null || !file.Objects.TryGetValue( reference.Id, out var entry ) || entry.Class != expected ) return null;
		return new( file, reference.Id );
	}

	// File indices are local to each serialized file. Resolve both sides before matching.
	public string ShaderName( Asset shader ) => shaderNames.Value.GetValueOrDefault( shader, "" );

	Dictionary<Asset, string> ReadShaderNames()
	{
		var names = new Dictionary<Asset, string>();
		var settings = GetFile( "globalgamemanagers" );
		if ( settings is null ) return names;
		foreach ( var entry in settings.Objects.Values )
		{
			if ( entry.Class != UnityClass.ScriptMapper ) continue;
			using var reader = settings.Open();
			reader.At( entry );
			var count = reader.Count( 16 );
			for ( var i = 0; i < count; i++ )
			{
				var reference = reader.Reference();
				var name = reader.Text();
				if ( Resolve( settings, reference, UnityClass.Shader ) is { } shader )
					names[shader] = name;
			}
		}
		return names;
	}

	public IEnumerable<(int Index, string Path)> Scenes()
	{
		var settings = GetFile( "globalgamemanagers" );
		if ( settings is null ) yield break;
		var entry = settings.Objects.FirstOrDefault( pair => pair.Value.Class == UnityClass.BuildSettings );
		if ( entry.Value.Class != UnityClass.BuildSettings ) yield break;

		using var reader = settings.Open();
		reader.At( entry.Value );
		var count = reader.Count( 4 );
		for ( var i = 0; i < count; i++ )
		{
			var path = reader.Text();
			if ( files.ContainsKey( $"level{i}" ) )
				yield return (i, path);
		}
	}

	// Unity numbers custom tags from 20000 in the order stored in TagManager.
	public string[] GameObjectTags()
	{
		var settings = GetFile( "globalgamemanagers" );
		var tags = settings.Objects.Values.FirstOrDefault( entry => entry.Class == UnityClass.TagManager );
		if ( tags.Class != UnityClass.TagManager ) return [];

		using var reader = settings.Open();
		reader.At( tags );
		var names = new string[reader.Count( 4 )];
		for ( var i = 0; i < names.Length; i++ ) names[i] = reader.Text();
		return names;
	}

	public uint PlayerCollisionMask()
	{
		var settings = GetFile( "globalgamemanagers" );
		var tags = settings.Objects.Values.FirstOrDefault( entry => entry.Class == UnityClass.TagManager );
		var physics = settings.Objects.Values.FirstOrDefault( entry => entry.Class == UnityClass.PhysicsManager );
		if ( tags.Class != UnityClass.TagManager || physics.Class != UnityClass.PhysicsManager ) return uint.MaxValue;

		using var reader = settings.Open();
		reader.At( tags );
		var tagCount = reader.Count( 4 );
		for ( var i = 0; i < tagCount; i++ ) reader.SkipBlob();
		var layerCount = reader.Count( 4 );
		var player = -1;
		for ( var i = 0; i < layerCount; i++ )
			if ( reader.Text() == "AlivePlayer" ) player = i;

		reader.At( physics );
		reader.Skip( 60 ); // Gravity, physics material and simulation settings
		var matrixCount = reader.Count( 4 );
		if ( player < 0 || player >= matrixCount ) return uint.MaxValue;
		reader.Skip( player * 4 );
		return reader.ReadUInt32();
	}

	// URP v12 asset layout in Unity 6000.0. The atlas size provides a lower
	// bound on the angular footprint. Runtime packing and overrides are unknown.
	float ReadShadowTexel()
	{
		if ( GetFile( "globalgamemanagers.assets" ) is not { } file ) return 0;
		using var reader = file.Open();
		float texel = 0;
		foreach ( var entry in file.Objects.Values )
		{
			if ( entry.Class != UnityClass.MonoBehaviour || entry.Size < 32 ) continue;
			reader.At( entry );
			reader.Skip( 16 );
			if ( ScriptName( file, reader.Reference() ) != "UniversalRenderPipelineAsset" ) continue;
			if ( texel != 0 ) return 0; // Ambiguous quality selection
			reader.SkipBlob();
			if ( reader.ReadInt32() != 12 ) return 0;
			reader.Skip( 20 ); // Previous version, renderer type and renderer reference
			reader.SkipArray( 12 ); // Renderer data list
			if ( entry.Offset + entry.Size - reader.BaseStream.Position < 200 ) return 0;
			reader.Skip( 112 ); // Renderer, quality, probes, main light and additional light limits
			if ( reader.ReadInt32() != 1 ) return 0; // Additional light shadows
			var resolution = reader.ReadInt32();
			reader.Skip( 76 ); // Tiers, probes, cascades, bias and soft shadow settings
			if ( reader.ReadInt32() != 3 || resolution <= 0 || !System.Numerics.BitOperations.IsPow2( resolution ) ) return 0;
			texel = 1f / resolution;
		}
		return texel;
	}

	public string ScriptName( SerializedFile origin, ObjectRef reference )
	{
		if ( Resolve( origin, reference, UnityClass.MonoScript ) is not { } script ) return "";
		return scriptNames.GetOrAdd( script, asset =>
		{
			using var reader = asset.Open();
			reader.Text(); // Asset name
			reader.Skip( 20 ); // Execution order and property hash
			return reader.Text(); // Class name
		} );
	}

	public byte[] ReadStream( StreamingData data )
	{
		using var stream = Open( FileName( data.Path ) );
		if ( data.Offset < 0 || data.Size < 0 || data.Offset > stream.Length - data.Size )
			throw new InvalidDataException( $"Invalid streamed data range in {data.Path}." );
		stream.Position = data.Offset;
		var buffer = new byte[data.Size];
		stream.ReadExactly( buffer );
		return buffer;
	}

	static string FileName( string path ) => Path.GetFileName( path.Replace( '\\', '/' ) );
}
