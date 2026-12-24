using Sandbox;
using Sandbox.Mounting;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityMount.Formats;
using UnityMount.Resources;

namespace UnityMount.Phasmophobia;

public sealed partial class PhasmophobiaMount : BaseGameMount
{
	[ConVar( "phasmophobia_restricted", Help = "Live barrier layout. 0 full map, 1–5 authored small map number. Unsupported numbers use the full map." )]
	public static int Restricted { get; set; }

	[ConVar( "phasmophobia_texture_resolution", Help = "Maximum imported texture dimension in pixels (0 follows s&box, 128–8192). Updates streamed surfaces gradually. The renderer controls residency." )]
	public static int TextureResolution { get; set; }

	[ConVar( "phasmophobia_texture_streaming", Help = "Stream compressed Unity surface textures on demand. Disable for static, budgeted uploads on next load." )]
	public static bool StreamTextures { get; set; } = true;

	[ConVar( "phasmophobia_normal_budget_mb", Help = "Static mode only. Extra compressed normal map budget per map in MiB (0–512, applied on next map load)." )]
	public static int NormalBudgetMb { get; set; } = 128;

	[ConVar( "phasmophobia_surface_budget_mb", Help = "Static mode only. Extra compressed colour and gloss texture budget per map in MiB (0–512, applied on next map load)." )]
	public static int SurfaceBudgetMb { get; set; } = 192;

	[ConVar( "phasmophobia_probe_lighting", Help = "Baked Unity diffuse irradiance on lit surfaces (0 off, 1 authored, 2 maximum)." )]
	public static float ProbeLighting { get; set; } = 1;

	[ConVar( "phasmophobia_probe_directional", Help = "Evaluate directional baked lighting against the surface normal." )]
	public static bool ProbeDirectional { get; set; } = true;

	[ConVar( "phasmophobia_probe_validity", Help = "Probe validity filtering (-1 automatic for explicit layers, 0 off, 1 all)." )]
	public static int ProbeValidity { get; set; } = -1;

	[ConVar( "phasmophobia_probe_bias", Help = "Multiplier for Unity normal and view sampling offsets with probe validity enabled (0–2)." )]
	public static float ProbeBias { get; set; } = 1;

	internal static Vector4 ProbeOptions( Vector2 bias )
	{
		var scale = MountedPostProcessing.Limit( ProbeBias ) * UnityCoordinates.UnitsPerMeter;
		return new( ProbeDirectional ? 1 : 0, Math.Clamp( ProbeValidity, -1, 1 ), bias.x * scale, bias.y * scale );
	}

	internal ProbeVolume ReadProbes( int level ) => ProbeVolume.Read( Content, level,
		path => files.OpenRead( $"{DataFolder}/StreamingAssets/{path}" ) );

	const int AppId = 739630;
	const string DataFolder = "Phasmophobia_Data";
	BaseFileSystem files;
	readonly ConcurrentDictionary<int, Lazy<Dictionary<Asset, Asset?[]>>> propMaterials = new();
	readonly HashSet<string> registeredCookies = [];
	readonly HashSet<Asset> registeredSinkMaterials = [];
	readonly Dictionary<int, PhasmophobiaProps> movableProps = [];
	internal readonly Dictionary<int, UnitySurfaces> PropSurfaces = [];

	public override string Ident => "phasmophobia";
	public override string Title => "Phasmophobia";
	public override long? SteamAppId => AppId;
	internal Workspace Content { get; private set; }
	internal CameraProfile DesktopProfile { get; private set; }

	protected override void Initialize( InitializeContext context )
	{
		if ( !context.IsAppInstalled( AppId ) ) return;
		files = context.GetFileSystem( AppId );
		IsInstalled = files?.FileExists( $"{DataFolder}/globalgamemanagers" ) == true;
	}

	protected override Task Mount( MountContext context )
	{
		if ( files is null ) return Task.CompletedTask;
		var paths = files.FindFile( DataFolder, "*", false )
			.Concat( files.FindFile( $"{DataFolder}/Resources", "*", false ).Select( name => $"Resources/{name}" ) );
		var sourceFiles = files;
		var content = new Workspace( paths, name => sourceFiles.OpenRead( $"{DataFolder}/{name}" ) );
		var maps = new List<(int Index, string Name, string Path, string ScenePath)>();
		try
		{
			var found = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
			foreach ( var (index, scenePath) in content.Scenes() )
			{
				var name = Path.GetFileNameWithoutExtension( scenePath );
				// Base scenes carry the location. Seasonal and default additive scenes have a suffix.
				if ( !scenePath.StartsWith( "Assets/Scenes/", StringComparison.OrdinalIgnoreCase ) || name.Contains( ' ' ) ||
					name.StartsWith( "SplashScreen_", StringComparison.OrdinalIgnoreCase ) ||
					name == "Test_Level" || !found.Add( name ) )
					continue;

				maps.Add( (index, name, ResourceName( name ), scenePath) );
			}
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			Log.Warning( $"Could not index the Phasmophobia installation. {error.Message}" );
			return Task.CompletedTask;
		}

		propMaterials.Clear();
		movableProps.Clear();
		PropSurfaces.Clear();
		registeredAudio.Clear();
		ResetPhysicsAudio();
		registeredVfxTextures.Clear();
		registeredSinkMaterials.Clear();
		registeredCookies.Clear();
		equipment.Clear();
		registeredSkyTextures.Clear();
		skies.Clear();
		mapParticles.Clear();
		precipitation.Clear();
		controls.Clear();
		Content = content;
		try { DesktopProfile = CameraProfile.Read( content ); }
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			DesktopProfile = null;
			Log.Warning( $"Could not read desktop volume. {error.Message}" );
		}
		Dictionary<string, Asset> photos;
		try
		{
			photos = UnityMapPhotos.Read( content, message => Log.Warning( message ) );
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			Log.Warning( $"Could not read map photos. {error.Message}" );
			photos = [];
		}
		foreach ( var map in maps )
		{
			context.Add( ResourceType.Scene, $"maps/{map.Path}", new PhasmophobiaScene(
				map.Index, map.Name.Replace( '_', ' ' ), photos.TryGetValue( map.ScenePath, out var photo ) ? photo : null ) );
			RegisterProps( context, map.Index, map.Path );
			RegisterSceneAssets( context, map.Index, map.Path );
		}
		IsMounted = maps.Count != 0;
		return Task.CompletedTask;
	}

	protected override void Shutdown()
	{
		propMaterials.Clear();
		movableProps.Clear();
		PropSurfaces.Clear();
		registeredAudio.Clear();
		ResetPhysicsAudio();
		registeredVfxTextures.Clear();
		registeredSinkMaterials.Clear();
		registeredCookies.Clear();
		equipment.Clear();
		registeredSkyTextures.Clear();
		skies.Clear();
		mapParticles.Clear();
		precipitation.Clear();
		controls.Clear();
		Content = null;
		DesktopProfile = null;
	}

	void RegisterSceneAssets( MountContext context, int index, string map )
	{
		try
		{
			var scene = new UnityScene( Content, Content.GetFile( $"level{index}" ) );
			RegisterAudio( context, scene );
			RegisterFootsteps( context, index, scene );
			RegisterControls( context, index, scene );
			RegisterVisualEffects( context, index, scene );
			RegisterSky( context, index, scene );
			RegisterEquipment( context, scene );
			var objects = new PhasmophobiaObjects( scene );
			foreach ( var light in scene.Lights.Values )
			{
				if ( light.Cookie.Id != 0 && objects.Role( light.Object ) == ObjectRole.World )
					RegisterCookie( context, scene, light );
			}
			foreach ( var (_, _, renderer, _) in scene.SinkPlanes() )
			{
				if ( renderer.Materials.Length > 0 && Content.Resolve( scene.File, renderer.Materials[0], UnityClass.Material ) is { } water &&
					registeredSinkMaterials.Add( water ) )
					context.Add( ResourceType.Material, SinkWaterLoader.ResourcePath( water ), new SinkWaterLoader( water ) );
			}
			var props = PhasmophobiaProps.Read( Content, scene, map );
			var surfaces = new UnitySurfaces( Content, $"phasmophobia/{map}/movable", message => Log.Warning( message ) );
			PropSurfaces[index] = surfaces;
			foreach ( var model in props.Models )
				context.Add( ResourceType.Model, model.Path, new MovablePropLoader( model, surfaces, RegisterPropImpact( context, model ) ) );
			movableProps[index] = props;
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException or ArgumentOutOfRangeException )
		{
			Log.Warning( $"Could not index scene assets for {map}. {error.Message}" );
		}
	}

	internal PhasmophobiaProps MovableProps( int level ) => movableProps.GetValueOrDefault( level );

	void RegisterProps( MountContext context, int index, string map )
	{
		try
		{
			var file = Content.GetFile( $"sharedassets{index}.assets" );
			if ( file is null ) return;

			using var reader = file.Open();
			var paths = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
			foreach ( var (id, entry) in file.Objects )
			{
				if ( entry.Class != UnityClass.Mesh ) continue;
				reader.At( entry );
				var name = reader.Text();
				if ( name.StartsWith( "Combined Mesh", StringComparison.OrdinalIgnoreCase ) ||
					name.Contains( "collider", StringComparison.OrdinalIgnoreCase ) ||
					name.EndsWith( "_lod1", StringComparison.OrdinalIgnoreCase ) ||
					name.EndsWith( "_lod2", StringComparison.OrdinalIgnoreCase ) ||
					name.EndsWith( "_lod3", StringComparison.OrdinalIgnoreCase ) )
					continue;

				var path = ResourceName( name );
				if ( path.Length == 0 || !paths.Add( path ) ) continue;
				context.Add( ResourceType.Model, $"models/{map}/{path}", new PropLoader( index, new Asset( file, id ) ) );
			}
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			Log.Warning( $"Could not index Phasmophobia props for {map}. {error.Message}" );
		}
	}

	internal Dictionary<Asset, Asset?[]> PropMaterials( int index ) => propMaterials.GetOrAdd( index, level =>
		new Lazy<Dictionary<Asset, Asset?[]>>( () =>
		{
			var source = Content.GetFile( $"level{level}" );
			var scene = new UnityScene( Content, source );
			var result = new Dictionary<Asset, Asset?[]>();
			foreach ( var (renderer, mesh) in scene.Renderers() )
			{
				if ( Content.Resolve( source, mesh, UnityClass.Mesh ) is not { } target ||
					renderer.PartCount > 0 || renderer.Materials.Length == 0 || result.ContainsKey( target ) )
					continue;
				result[target] = renderer.Materials.Select( material => Content.Resolve( source, material, UnityClass.Material ) ).ToArray();
			}
			return result;
		} ) ).Value;

	internal static string ResourceName( string name ) => string.Concat( name.ToLowerInvariant()
		.Select( character => char.IsAsciiLetterOrDigit( character ) ? character : '_' ) ).Trim( '_' );
}
