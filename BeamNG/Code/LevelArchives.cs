using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace BeamNG;

internal sealed class LevelArchives : IDisposable
{
	readonly BaseFileSystem files;
	readonly List<ZipArchive> archives = [];
	readonly Dictionary<string, ZipArchiveEntry> entries = new( StringComparer.OrdinalIgnoreCase );
	readonly string[] materialArchives;
	readonly Dictionary<string, string> levelArchives;
	readonly HashSet<string> opened = new( StringComparer.OrdinalIgnoreCase );

	public IReadOnlyCollection<ZipArchiveEntry> LevelEntries { get; }

	public LevelArchives( BaseFileSystem files, string archive )
	{
		this.files = files;
		const string materials = "content/assets/materials";
		materialArchives = files.DirectoryExists( materials )
			? files.FindFile( materials, "*.zip", false ).Select( name => $"{materials}/{name}" ).ToArray()
			: [];
		levelArchives = files.FindFile( "content/levels", "*.zip", false )
			.ToDictionary( Path.GetFileNameWithoutExtension, name => $"content/levels/{name}", StringComparer.OrdinalIgnoreCase );
		try
		{
			opened.Add( archive );
			LevelEntries = AddArchive( archive ).Entries;
			AddOptionalArchive( "content/art_shapes.zip" );
			AddOptionalArchive( "content/assets/meshes.zip" );
			AddOptionalArchive( "content/assets/textures.zip" );
			AddOptionalArchive( "content/assets/prefabs.zip" );
			AddOptionalArchive( "content/assets/decal_roads.zip" );
		}
		catch
		{
			Dispose();
			throw;
		}
	}

	public ZipArchiveEntry[] MaterialFiles()
	{
		// Shared materials live in subfolders unrelated to the referencing DAE.
		AddOptionalArchive( "gameengine.zip" );
		foreach ( var archive in materialArchives ) AddOptionalArchive( archive );
		return entries.Values.Where( e => e.Name.EndsWith( ".materials.json", StringComparison.OrdinalIgnoreCase ) ).ToArray();
	}

	public ZipArchiveEntry Find( string path, bool texture = false )
	{
		if ( string.IsNullOrWhiteSpace( path ) ) return null;
		var visited = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		while ( visited.Add( path = Normalize( path ) ) )
		{
			if ( path.StartsWith( "assets/materials/", StringComparison.OrdinalIgnoreCase ) )
			{
				var parts = path.Split( '/', 4 );
				if ( parts.Length == 4 )
				{
					var name = $"{parts[2]}.zip";
					if ( materialArchives.FirstOrDefault( p => Path.GetFileName( p ).Equals( name, StringComparison.OrdinalIgnoreCase ) ) is { } archive )
						AddOptionalArchive( archive );
				}
			}
			if ( entries.TryGetValue( path, out var entry ) ) return entry;
			if ( path.StartsWith( "levels/", StringComparison.OrdinalIgnoreCase ) )
			{
				var parts = path.Split( '/', 3 );
				if ( parts.Length == 3 && levelArchives.TryGetValue( parts[1], out var archive ) ) AddOptionalArchive( archive );
				if ( entries.TryGetValue( path, out entry ) ) return entry;
			}
			if ( !entries.TryGetValue( path + ".link", out var link ) )
			{
				// Links can redirect a source PNG to another source PNG. Resolve the
				// cooked DDS at the final destination, in its own archive.
				if ( !texture || Path.GetExtension( path ).ToLowerInvariant() is not (".png" or ".jpg") ) return null;
				path = Path.ChangeExtension( path, ".dds" );
				continue;
			}
			using var document = ReadJson( link );
			if ( !document.RootElement.TryGetProperty( "path", out var target ) || string.IsNullOrWhiteSpace( path = target.GetString() ) )
				return null;
		}
		return null;
	}

	public static JsonDocument ReadJson( ZipArchiveEntry entry )
	{
		using var stream = entry.Open();
		return JsonDocument.Parse( stream, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip } );
	}

	public static string Normalize( string path )
	{
		path = path.Replace( '\\', '/' ).TrimStart( '/' );
		// Some legacy prefabs refer to levels//<name>/art/... .
		while ( path.Contains( "//", StringComparison.Ordinal ) ) path = path.Replace( "//", "/" );
		return path;
	}

	void AddOptionalArchive( string path )
	{
		if ( !opened.Add( path ) || !files.FileExists( path ) ) return;
		try { AddArchive( path ); }
		catch ( Exception e ) when ( e is IOException or InvalidDataException )
		{
			BeamNGMount.Logger.Warning( $"Could not read {path}. {e.Message}" );
		}
	}

	ZipArchive AddArchive( string path )
	{
		var stream = files.OpenRead( path );
		ZipArchive archive;
		try { archive = new ZipArchive( stream, ZipArchiveMode.Read ); }
		catch
		{
			stream.Dispose();
			throw;
		}
		archives.Add( archive );
		foreach ( var entry in archive.Entries )
			if ( entry.Name.Length != 0 ) entries.TryAdd( Normalize( entry.FullName ), entry );
		return archive;
	}

	public void Dispose()
	{
		foreach ( var archive in archives ) archive.Dispose();
	}
}
