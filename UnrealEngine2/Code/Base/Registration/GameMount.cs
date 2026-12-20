using Sandbox;
using Sandbox.Mounting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnrealEngine2.Formats;

namespace UnrealEngine2.Base;

public abstract partial class GameMount : BaseGameMount
{
	BaseFileSystem files;
	private protected BaseFileSystem GameFiles => files;
	readonly Dictionary<UnrealPackage, string> packageRoots = new();
	readonly Dictionary<string, AnimationSet> animations = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<string, NotifySource> notifies = new( StringComparer.OrdinalIgnoreCase );

	readonly Dictionary<string, (string File, UnrealPackage Package, UnrealPackage.Export Export)> palettes = new( StringComparer.OrdinalIgnoreCase );

	bool TryResolve<T>( Dictionary<string, T> assets, UnrealPackage package, string name, out T asset ) =>
		(packageRoots.TryGetValue( package, out var root ) && assets.TryGetValue( $"{root}/{name}", out asset ))
		|| assets.TryGetValue( name, out asset );

	protected override void Shutdown()
	{
		packageRoots.Clear();
		animations.Clear();
		notifies.Clear();
		palettes.Clear();
	}

	protected override void Initialize( InitializeContext context )
	{
		if ( context.IsAppInstalled( SteamAppId.Value ) ) files = context.GetFileSystem( SteamAppId.Value );
		IsInstalled = files is not null;
	}

	IEnumerable<(string Root, string Path)> FindContent( string folder, string pattern, string[] roots ) =>
		roots.Prepend( "" ).SelectMany( root =>
		{
			var directory = root.Length == 0 ? folder : $"{root}/{folder}";
			return files.FindFile( directory, pattern ).Select( name => (root, $"{directory}/{name}") );
		} );

	protected void AddPackages( MountContext context, string folder, string pattern, params string[] roots )
	{
		var ignoredClasses = new HashSet<string>();
		foreach ( var group in FindContent( folder, pattern, roots ).GroupBy( entry => System.IO.Path.GetFileName( entry.Path ), StringComparer.OrdinalIgnoreCase ) )
		{
			var names = group.Count() > 1 ? new HashSet<string>( StringComparer.OrdinalIgnoreCase ) : null;
			bool first = true;
			foreach ( var (root, path) in group )
			{
				Register( context, root, path, names, first );
				first = false;
			}
		}

		void Register( MountContext context, string root, string path, HashSet<string> names, bool first )
		{
			using var stream = files.OpenRead( path );
			var package = new UnrealPackage( stream );
			bool hasAssets = false;
			string name = System.IO.Path.GetFileNameWithoutExtension( path );
			string editionOwner = root.Length == 0 ? name : $"{root}/{name}";
			string sounds = null, editionSounds = null, models = null, editionModels = null, textures = null;
			if ( first && pattern == "*.u" && name.Equals( "Engine", StringComparison.OrdinalIgnoreCase ) ) ReadAmbientDefaults( stream, package );
			if ( first && pattern == "*.u" ) RegisterScriptPackage( context, name, path, stream, package );
			Dictionary<int, UnrealPackage.Export> meshPhysics = null;
			for ( int i = 0; i < package.Exports.Length; i++ )
			{
				var export = package.Exports[i];
				if ( export.Size == 0 ) continue;
				var type = package.ClassName( export );
				// Some movie textures contain only an external movie reference and have no still to mount.
				if ( type == "MovieTexture" && !UnrealTexture.HasStoredImage( stream, package, export ) ) continue;
				// Script metadata can outnumber the assets in overlapping packages.
				if ( names is not null && ignoredClasses.Contains( type ) ) continue;
				bool duplicate = names is not null && !names.Add( package.ObjectPath( export.Object, type ) );
				if ( duplicate && first ) continue;
				string owner = duplicate ? editionOwner : name;
				switch ( type )
				{
					case "Level" when export.Object.Outer == 0:
						var lighting = new PlacedLightmap( path, package ) { Flags = ResourceFlags.DeveloperOnly };
						context.Add( ResourceType.Texture, $"maps/{editionOwner}_lighting", lighting );
						context.Add( ResourceType.Scene, $"maps/{editionOwner}", new LevelScene( path, package, export, lighting: lighting ) );
						if ( Array.Exists( package.Exports, e => package.ClassName( e ) == "SkyZoneInfo" ) )
							context.Add( ResourceType.Scene, $"maps/{editionOwner}_sky", new LevelScene( path, package, export, sky: true ) { Flags = ResourceFlags.DeveloperOnly } );
						break;
					case "Sound":
						string prefix = duplicate ? (editionSounds ??= $"sounds/{editionOwner}") : (sounds ??= $"sounds/{name}");
						context.Add( ResourceType.Sound, package.ObjectPath( export.Object, prefix ), new Sample( path, package, export ) );
						break;
					case "Palette":
						palettes.Add( package.ObjectPath( export.Object, owner ), (path, package, export) );
						break;
					case "Texture":
					case "MovieTexture": // The package stores a still image alongside the external movie reference.
					case "ConstantColor":
						var bitmap = package.ObjectPath( export.Object, owner );
						context.Add( ResourceType.Texture, $"textures/{bitmap}", type == "ConstantColor"
							? new ConstantColorTexture( path, package, export ) : new BitmapTexture( path, package, export ) );
						context.Add( ResourceType.Material, MaterialPath( type, bitmap ), new BitmapMaterial( path, package, export, bitmap ) );
						break;
					case "WetTexture":
						var waterPath = package.ObjectPath( export.Object, owner );
						var water = new WetBitmap( path, package, export );
						context.Add( ResourceType.Texture, $"textures/WetTexture/{waterPath}", water );
						context.Add( ResourceType.Material, MaterialPath( type, waterPath ), new WetMaterial( water ) );
						break;
					case "ColorModifier":
						context.Add( ResourceType.Material, MaterialPath( type, package.ObjectPath( export.Object, owner ) ), new ColorModifier( path, package, export ) );
						break;
					case "TexEnvMap":
						context.Add( ResourceType.Material, MaterialPath( type, package.ObjectPath( export.Object, owner ) ), new EnvironmentMaterial( path, package, export ) );
						break;
					case "TexOscillator":
					case "TexRotator":
						context.Add( ResourceType.Material, MaterialPath( type, package.ObjectPath( export.Object, owner ) ), new MovingTextureMaterial( path, package, export, type == "TexOscillator" ) );
						break;
					case "TexPanner":
					case "TexScaler":
					case "TexCoordSource":
						context.Add( ResourceType.Material, MaterialPath( type, package.ObjectPath( export.Object, owner ) ), new TextureTransformMaterial( path, package, export, type == "TexPanner" ) );
						break;
					case "Combiner":
						context.Add( ResourceType.Material, MaterialPath( type, package.ObjectPath( export.Object, owner ) ), new CombinerMaterial( path, package, export ) );
						break;
					case "FinalBlend":
						context.Add( ResourceType.Material, MaterialPath( type, package.ObjectPath( export.Object, owner ) ), new FinalBlendMaterial( path, package, export ) );
						break;
					case "VertexColor":
						context.Add( ResourceType.Material, MaterialPath( type, package.ObjectPath( export.Object, owner ) ), new VertexColorMaterial() );
						break;
					case "MaterialSwitch":
					case "OpacityModifier":
						context.Add( ResourceType.Material, MaterialPath( type, package.ObjectPath( export.Object, owner ) ), new MaterialReference( path, package, export, type == "OpacityModifier" ) );
						break;
					case "Shader":
						context.Add( ResourceType.Material, MaterialPath( type, package.ObjectPath( export.Object, owner ) ), new ShaderMaterial( path, package, export ) );
						break;
					case "Cubemap":
						context.Add( ResourceType.Texture, package.ObjectPath( export.Object, duplicate ? $"textures/{editionOwner}" : (textures ??= $"textures/{name}") ), new BitmapTexture( path, package, export, cube: true ) );
						break;
					case "StaticMesh":
					case "VertMesh":
					case "SkeletalMesh":
						UnrealPackage.Export physics = default;
						if ( type == "StaticMesh" )
						{
							meshPhysics ??= package.Exports.Where( e => e.Size > 0 && package.ClassName( e ) == "KMeshProps" ).ToDictionary( e => e.Object.Outer );
							meshPhysics.TryGetValue( i + 1, out physics );
						}
						string folder = duplicate ? (editionModels ??= $"models/{editionOwner}") : (models ??= $"models/{name}");
						context.Add( ResourceType.Model, package.ObjectPath( export.Object, folder ), type switch
						{
							"StaticMesh" => new StaticModel( path, package, export, physics ),
							"VertMesh" => new VertexModel( path, package, export ),
							_ => new SkeletalModel( path, package, export )
						} );
						break;
					case "MeshAnimation":
						animations.Add( package.ObjectPath( export.Object, owner ), new( path, package, export ) );
						break;
					case "AnimNotify_Effect":
					case "AnimNotify_DestroyEffect":
					case "AnimNotify_Script":
					case "AnimNotify_Trigger":
					case "AnimNotify_Sound":
						notifies.Add( package.ObjectPath( export.Object, owner ), new( path, package, export ) );
						break;
					default:
						ignoredClasses.Add( type );
						continue;
				}
				hasAssets = true;
			}
			if ( hasAssets && root.Length != 0 ) packageRoots.Add( package, root );
		}
	}

	private protected virtual void RegisterScriptPackage( MountContext context, string name, string path, Stream stream, UnrealPackage package ) { }

	protected void AddBitmaps( MountContext context, string folder, params string[] roots )
	{
		foreach ( var (_, file) in FindContent( folder, "*.bmp", roots ) )
			context.Add( ResourceType.Texture, $"textures/{System.IO.Path.ChangeExtension( file, null )}", new BitmapFile( file ) );
	}

	protected void AddMusic( MountContext context, string folder, params string[] roots )
	{
		var names = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var (root, file) in FindContent( folder, "*.ogg", roots ) )
		{
			var name = System.IO.Path.GetFileNameWithoutExtension( file );
			var path = names.Add( name ) ? name : $"{root}/{name}";
			context.Add( ResourceType.Sound, $"music/{path}", new Music( file ) );
		}
	}
}
