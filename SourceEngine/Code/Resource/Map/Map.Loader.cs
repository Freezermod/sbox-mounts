namespace Source1;

internal sealed partial class MapLoader : SceneLoader<SourceGameMount>
{
	internal string FullPath { get; }
	private bool skybox;

	private string ContentRoot => SourceGameMount.GetMapPakRoot( FullPath );
	private string ResourcePrefix => $"source1/{Host.Ident}/{FullPath}{(skybox ? "_skybox" : "")}";

	private readonly List<Model> _worldModels = [];
	private readonly List<PhysicsGroupDescription> _worldPhysics = [];
	private readonly Dictionary<(Material Material, int Page, bool NoDecals), Material> _worldMaterials = [];
	private readonly Dictionary<Material, Material> _vertexLitMaterials = [];
	private FaceSurface[] _faceSurfaces;
	private SourceMaterialOverrides _bakedShadowBindings;
	private BspLightingContext _lighting;

	protected override Texture GetThumbnail()
	{
		var name = System.IO.Path.GetFileNameWithoutExtension( FullPath );
		var image = Host.GetContentPath( $"maps/thumb/{name}.png" )
			?? Host.GetContentPath( $"maps/{name}.png" );
		return image is null ? null : Texture.Load( $"{image}.vtex", false );
	}

	public MapLoader( string fileName, bool skybox = false )
	{
		FullPath = fileName;
		this.skybox = skybox;

		// hide skyboxes
		Flags = Flags.WithFlag( ResourceFlags.DeveloperOnly, skybox );
	}

	protected override void BuildScene()
	{
		OnSceneUnloaded();
		using var import = Host.BeginMapImport( FullPath );
		var bsp = import.Data;
		if ( skybox && bsp.SkyCamera is null )
			return;
		_lighting = new BspLightingContext();
		var lightingBuilder = new MapLightingBuilder( bsp, this );
		// World construction can overlap sampling. The nested skybox has less work before it needs the samples.
		var probes = skybox ? null : lightingBuilder.PrepareMainLightProbesAsync();
		try
		{
			BuildMapScene( bsp, lightingBuilder, probes );
		}
		catch
		{
			_ = probes?.ContinueWith( static task => Log.Trace( task.Exception.ToString() ),
				System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted );
			throw;
		}
		finally
		{
			_lighting = null;
		}
	}

	protected override void OnSceneUnloaded()
	{
		// A live scene still renders the probes through these exact wrappers, so leave those to the GC
		if ( _probeTextures is not null && !LiveScenes.Any( scene => scene.GetComponentsInChildren<LightProbeVolume>( true ).Any( UsesProbeTextures ) ) )
			_probeTextures.Dispose();
		_probeTextures = null;
		_worldModels.Clear();
		_propModels.Clear();
		_waterModels.Clear();
		_worldPhysics.Clear();
		_worldMaterials.Clear();
		_vertexLitMaterials.Clear();
		_lightmapPages.Clear();
		_faceSurfaces = null;
	}

	private bool UsesProbeTextures( LightProbeVolume volume ) =>
		_probeTextures.Contains( volume.Texture ) || _probeTextures.Contains( volume.IndicesTexture ) || _probeTextures.Contains( volume.ScalarsTexture );

	private void BuildMapScene( BspFile bsp, MapLightingBuilder lightingBuilder, Task<MapLightingBuilder.PreparedProbes> probes )
	{
		_bakedShadowBindings = lightingBuilder.CreateBakedShadowBindings( skybox );
		_faceSurfaces = BuildLightmaps( bsp, skybox );
		if ( skybox )
		{
			BuildSkyboxScene( bsp, lightingBuilder );
			return;
		}

		var model = BuildWorldModel( bsp );
		var world = new GameObject( true, "worldspawn" );
		world.AddComponent<MapClipRules>();
		var geometry = new GameObject( true, "world" )
		{
			Parent = world,
			IsStatic = true
		};
		geometry.Tags.Add( "world" );
		model.AddRenderers( geometry, Color.White );
		foreach ( var aggregate in model.Aggregates )
		{
			var child = new GameObject( true, aggregate.Model.ResourceName );
			child.Parent = geometry;
			child.IsStatic = true;
			child.Tags.Add( "world" );
			var renderer = child.AddComponent<AggregateRenderer>( false );
			renderer.Fragments = aggregate.Fragments;
			if ( aggregate.ShadowTwoSided ) renderer.RenderType = ModelRenderer.ShadowRenderType.TwoSided;
			renderer.Model = aggregate.Model;
			renderer.Enabled = true;
		}

		var atmosphere = BuildFog( bsp, world );
		BuildWater( bsp, geometry, atmosphere );
		// Clips are siblings of the geometry so they don't inherit its world tag.
		BuildWorldPhysics( bsp, geometry, clipParent: world );
		var worldBrushes = GetModelBrushes( bsp, 0 );
		BuildBrushLadders( bsp, world, worldBrushes );
		AddShadowBlocker( BuildHiddenShadowModels( bsp, 0, worldBrushes ), geometry );
		BuildEntities( bsp, world );
		BuildLightProbes( world, lightingBuilder, probes );
		BuildCubemaps( bsp, world );
		BuildSkybox3D( bsp, world );
	}
}
