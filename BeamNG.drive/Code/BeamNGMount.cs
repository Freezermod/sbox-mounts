using Sandbox;
using Sandbox.Diagnostics;
using Sandbox.Mounting;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace BeamNG;

public sealed class BeamNGMount : BaseGameMount
{
	public override string Ident => "beamng";
	public override string Title => "BeamNG.drive";
	public override long? SteamAppId => AppId;
	const long AppId = 284160;
	const string LevelsFolder = "content/levels";
	const string EnglishTitles = "locales/translations/en-US/main.translation.json";
	internal static readonly Logger Logger = new( "BeamNG.drive" );
	BaseFileSystem files;

	protected override void Initialize( InitializeContext context )
	{
		if ( !context.IsAppInstalled( AppId ) ) return;
		files = context.GetFileSystem( AppId );
		IsInstalled = files?.DirectoryExists( LevelsFolder ) == true && files.FindFile( LevelsFolder, "*.zip", false ).Any();
	}

	protected override Task Mount( MountContext context )
	{
		if ( !IsInstalled ) return Task.CompletedTask;
		using var translations = ReadTitles();
		var registered = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var file in files.FindFile( LevelsFolder, "*.zip", false ).OrderBy( file => file, StringComparer.OrdinalIgnoreCase ) )
		{
			var path = $"{LevelsFolder}/{file}";
			try
			{
				using var stream = files.OpenRead( path );
				using var zip = new ZipArchive( stream, ZipArchiveMode.Read );
				const string suffix = "/main/items.level.json";
				var scene = zip.Entries.FirstOrDefault( entry => entry.FullName.StartsWith( "levels/", StringComparison.OrdinalIgnoreCase ) &&
					entry.FullName.EndsWith( suffix, StringComparison.OrdinalIgnoreCase ) );
				if ( scene is null ) continue;
				var root = scene.FullName[..^suffix.Length];
				var ident = Path.GetFileName( root ).ToLowerInvariant();
				if ( !registered.Add( ident ) ) continue;
				var title = ReadTitle( zip.GetEntry( $"{root}/info.json" ), translations, ident );
				context.Add( ResourceType.Scene, $"maps/{ident}", new LevelScene( files, path, root, ident, title ) );
			}
			catch ( Exception e ) when ( e is IOException or InvalidDataException )
			{
				Logger.Warning( $"Could not index level archive {path}. {e.Message}" );
			}
		}
		IsMounted = registered.Count > 0;
		return Task.CompletedTask;
	}

	JsonDocument ReadTitles()
	{
		if ( !files.FileExists( EnglishTitles ) ) return null;
		try
		{
			using var stream = files.OpenRead( EnglishTitles );
			return JsonDocument.Parse( stream, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip } );
		}
		catch ( Exception e ) when ( e is IOException or JsonException ) { return null; }
	}

	static string ReadTitle( ZipArchiveEntry info, JsonDocument translations, string ident )
	{
		if ( info is not null )
		{
			try
			{
				using var document = LevelArchives.ReadJson( info );
				if ( document.RootElement.Text( "title" ) is { Length: > 0 } title )
				{
					if ( !title.StartsWith( "levels.", StringComparison.OrdinalIgnoreCase ) ) return title;
					if ( translations?.RootElement.Text( title ) is { Length: > 0 } translated ) return translated;
				}
			}
			catch ( Exception e ) when ( e is IOException or JsonException ) { }
		}
		return CultureInfo.InvariantCulture.TextInfo.ToTitleCase( ident.Replace( '_', ' ' ) );
	}
}
