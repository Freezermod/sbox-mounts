using Kind = Unity.ResourceIndex.Kind;

namespace Unity;

public abstract class GameMount : BaseGameMount
{
	protected abstract string DataFolder { get; }

	BaseFileSystem files;
	internal UnityData Data { get; private set; }
	readonly Dictionary<ObjectRef, ResourceLoader> resources = [];
	internal readonly HashSet<ObjectRef> Markers = [];
	Lazy<Dictionary<ObjectRef, string>> shaders;

	protected override void Initialize( InitializeContext context )
	{
		files = SteamAppId is long id ? context.GetFileSystem( id ) : null;
		IsInstalled = files?.FileExists( $"{DataFolder}/globalgamemanagers" ) == true;
	}

	protected override void Shutdown()
	{
		Data?.Dispose();
		Data = null;
		shaders = null;
		resources.Clear();
		Markers.Clear();
	}

	protected override Task Mount( MountContext context )
	{
		Data = new( files.CreateSubSystem( DataFolder ) );
		shaders = new( ReadShaders );
		var index = ResourceIndex.Get( this, BundleFiles( files ).ToArray() );
		ObjectRef Asset( ResourceIndex.Entry item ) => new( Data.File( item.File ), item.Id );

		var used = new HashSet<string>( index.Count, StringComparer.OrdinalIgnoreCase );
		resources.EnsureCapacity( index.Count );
		foreach ( var entry in index )
		{
			var asset = Asset( entry );
			if ( entry.Alias >= 0 )
			{
				var original = ModelFor( Asset( index[entry.Alias] ) );
				resources[asset] = original;
				OnModel( context, asset, entry.Name, entry.Parent, original );
				continue;
			}

			var name = entry.Name;
			(ResourceType type, string folder, ResourceLoader loader) = entry.Kind switch
			{
				Kind.Texture => (ResourceType.Texture, "textures", (ResourceLoader)new TextureLoader( asset, TextureStreamLimit )),
				Kind.Material => (ResourceType.Material, "materials", new MaterialLoader( asset )),
				Kind.Sound => (ResourceType.Sound, "sounds", new SoundLoader( asset )),
				Kind.Scene => (ResourceType.Scene, "maps", new MapLoader( asset.File, MapTitle( name ) )),
				_ => (ResourceType.Model, entry.Kind is Kind.Character or Kind.Rig ? "characters" : "models", new ModelLoader( asset, entry.Kind, entry.Rig < 0 ? default : Asset( index[entry.Rig] ) ))
			};

			string path = $"{folder}/{SafeName( name )}";
			if ( !used.Add( path ) )
			{
				var suffix = $"{path}_{asset.Id}";
				path = suffix;
				for ( int n = 2; !used.Add( path ); n++ ) path = $"{suffix}_{n}";
			}
			context.Add( type, path, loader );
			if ( type == ResourceType.Material && IsMarker( name ) ) Markers.Add( asset );
			resources[asset] = loader;
			if ( loader is ModelLoader model ) OnModel( context, asset, name, entry.Parent, model );
		}

		IsMounted = true;
		return Task.CompletedTask;
	}

	static string SafeName( string name )
	{
		name = name.Trim();
		if ( name.EndsWith( ".prefab", StringComparison.OrdinalIgnoreCase ) ) name = Path.GetFileNameWithoutExtension( name );
		if ( name.Length == 0 ) return "unnamed";
		char[] chars = null;
		for ( int i = 0; i < name.Length; i++ )
			if ( !char.IsLetterOrDigit( name[i] ) && !" _-.()+".Contains( name[i] ) )
				(chars ??= name.ToCharArray())[i] = '_';
		return chars is null ? name : new( chars );
	}

	Dictionary<ObjectRef, string> ReadShaders()
	{
		var result = new Dictionary<ObjectRef, string>();
		var mapper = Data.File( "globalgamemanagers" ).All( ClassId.ScriptMapper ).FirstOrDefault();
		if ( mapper.IsNull ) return result;
		var reader = mapper.Open();
		for ( int i = reader.Count( 16 ); i > 0; i-- )
		{
			var shader = reader.Reference();
			var name = reader.String();
			if ( !shader.IsNull ) result[shader] = name;
		}
		return result;
	}

	internal string PathOf( ObjectRef asset ) => resources.GetValueOrDefault( asset )?.Path;
	internal ModelLoader ModelFor( ObjectRef obj ) => resources.GetValueOrDefault( obj ) as ModelLoader;
	internal string ShaderName( ObjectRef shader ) => shaders.Value.GetValueOrDefault( shader, "" );
	internal Texture LoadTexture( ObjectRef texture ) => PathOf( texture ) is { } path ? Texture.Load( path ) : null;
	internal Material LoadMaterial( ObjectRef material ) => PathOf( material ) is { } path ? Material.Load( path ) : null;
	internal virtual IEnumerable<string> BundleFiles( BaseFileSystem files ) => [];
	internal virtual bool IsModel( string name ) => true;
	internal virtual bool IsMap( string scene ) => true;
	internal virtual string MapTitle( string scene ) => scene;
	internal virtual void OnModel( MountContext context, ObjectRef obj, string name, string parent, ModelLoader loader ) { }
	internal virtual IEnumerable<AnimationData> MoreClips( SceneNode character ) => [];
	internal virtual ObjectRef PiecesOf( SceneNode node ) => default;
	internal virtual bool IsPlayerStart( SceneNode node ) => false;
	internal virtual bool IsHidden( int layer ) => false;
	internal virtual bool IsMarker( string material ) => false;
	internal virtual bool GenerateRagdolls => false;
	internal virtual void ConfigureBodies( ModelSource physics, List<PhysicsBodyBuilder> bodies ) { }
	internal virtual bool IsPassable( SceneNode node ) => false;
	/// <summary>Largest streamed mip dimension. Zero keeps static texture uploads.</summary>
	internal virtual int TextureStreamLimit => 0;
	internal virtual bool SkipPlacement( string model ) => false;
	internal virtual void ConfigureSky( GameObject sky, RenderSettingsData settings ) { }
	internal virtual string SurfaceName( string material ) => "default";
	internal virtual Material CreateMaterial( string path, MaterialData data ) => StandardMaterial.Create( this, path, data );
}
