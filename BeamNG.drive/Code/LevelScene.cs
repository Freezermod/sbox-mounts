using Sandbox;
using Sandbox.Mounting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace BeamNG;

internal sealed class LevelScene( BaseFileSystem files, string archive, string levelRoot, string level, string title ) : SceneLoader<BeamNGMount>
{
	readonly List<Model> models = [];
	readonly List<Material> bindings = [];
	string ResourcePath => $"beamng/{level}";
	public override string Title => title;

	protected override void BuildScene()
	{
		using var content = new LevelArchives( files, archive );
		var items = LevelData.Objects( content, levelRoot ).ToLookup( item => item.Text( "class" ) );
		var materials = new LevelMaterials( content, ResourcePath );
		var root = new GameObject( true, Title );
		// These driving levels have no navigation agents. Building navigation over
		// the full terrain and forest collision can stall Scene.FinishLoading.
		root.Scene.NavMesh.IsEnabled = false;
		var streaming = PropStreaming.CreateCatalog( ResourcePath );
		var terrains = BuildTerrain( root, content, materials, items["TerrainBlock"], streaming );
		if ( terrains.Count == 0 ) BuildGroundPlanes( root, materials, items["GroundPlane"] );
		BuildSpawn( root, content, levelRoot, items["SpawnSphere"] );
		var propsView = root.AddComponent<PropStreaming>();
		propsView.CatalogId = ResourcePath;
		var extent = terrains.Select( t => t.Data.Size * t.Spacing ).DefaultIfEmpty( 2048 ).Max();
		var info = items["LevelInfo"].FirstOrDefault();
		var horizon = Math.Max( info.Number( "visibleDistance", 0 ), Math.Max( 1500, extent * 1.5f ) );
		propsView.ViewDistance = Math.Min( horizon, 50000 ) * LevelData.UnitsPerMeter;
		var plants = FoliageDrag.CreateCatalog( ResourcePath );
		root.AddComponent<FoliageDrag>().CatalogId = ResourcePath;
		var props = new LevelProps( content, materials, ResourcePath, models, streaming, plants );
		var statics = new GameObject( root, true, "Static props" ) { IsStatic = true };
		foreach ( var item in items["TSStatic"] ) props.Place( statics, item );
		var prefabs = new GameObject( root, true, "Prefabs" ) { IsStatic = true };
		var ancestors = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var item in items["Prefab"] ) props.PlacePrefab( prefabs, item, ancestors );
		var vegetation = new LevelVegetation( content, props, materials, ResourcePath, models );
		if ( items.Contains( "Forest" ) ) vegetation.BuildForest( root, levelRoot );
		vegetation.BuildGroundCover( root, materials, levelRoot, items["GroundCover"], terrains );
		var decals = new LevelDecals( content, materials, ResourcePath );
		var roads = items["DecalRoad"];
		if ( roads.Any() )
			decals.BuildRoads( root, levelRoot, roads, terrains, props.RoadSurfaces, roads.Count() >= 1000 ? 1.5f : 0.65f );
		decals.BuildStamps( root, levelRoot, terrains, props.RoadSurfaces );
		bindings.AddRange( materials.RuntimeMaterials );
		materials.Report();
		BuildEnvironment( root, items["ScatterSky"].FirstOrDefault(), items["WaterPlane"] );
	}

	protected override void OnSceneUnloaded()
	{
		PropStreaming.RemoveCatalog( ResourcePath );
		VegetationBatch.RemoveCatalog( ResourcePath );
		FoliageDrag.RemoveCatalog( ResourcePath );
		GroundCoverStreaming.RemoveCatalog( ResourcePath );
		RoadStreaming.RemoveCatalog( ResourcePath );
		bindings.Clear();
		models.Clear();
	}

	List<TerrainSurface> BuildTerrain( GameObject root, LevelArchives archives, LevelMaterials materials, IEnumerable<JsonElement> terrainBlocks,
		Dictionary<string, PropStreaming.Variants> streaming )
	{
		var surfaces = new List<TerrainSurface>();
		var index = 0;
		foreach ( var item in terrainBlocks )
		{
			var file = item.Text( "terrainFile" );
			TerrainData source;
			try
			{
				var entry = archives.Find( file ) ?? throw new FileNotFoundException( $"BeamNG.drive terrain {file} was not found." );
				source = TerrainData.Read( entry );
			}
			catch ( Exception e ) when ( e is IOException or InvalidDataException )
			{
				Log.Warning( $"Could not load terrain for {Title}. {e.Message}" );
				continue;
			}
			var block = new GameObject( root, true, item.Text( "name" ) ?? "Terrain" )
			{
				LocalPosition = item.Vector( "position" ) * LevelData.UnitsPerMeter,
				LocalRotation = item.Orientation(),
				IsStatic = true
			};
			var spacing = item.Number( "squareSize", 1 );
			var terrain = source.Reduce( 2048 );
			var surface = new TerrainSurface( terrain, block.LocalTransform, spacing * (source.Size / terrain.Size), item.Number( "maxHeight", 2048 ) );
			surfaces.Add( surface );
			var material = materials.Terrain( source, spacing, index );
			foreach ( var (offset, model) in terrain.Build( $"{ResourcePath}/terrain/{index++}", material, materials.TerrainSurfaces( terrain ), surface.Spacing, surface.MaxHeight, streaming ) )
			{
				models.Add( model );
				var patch = new GameObject( block, false, "Terrain patch" ) { LocalPosition = offset, IsStatic = true };
				patch.Tags.Add( "world" );
				LevelProps.Attach( patch, model );
			}
		}
		return surfaces;
	}

	void BuildGroundPlanes( GameObject root, LevelMaterials materials, IEnumerable<JsonElement> planes )
	{
		const float HalfWidth = 2048f * LevelData.UnitsPerMeter;
		Vector3[] positions = [new( -HalfWidth, -HalfWidth, 0 ), new( HalfWidth, -HalfWidth, 0 ), new( -HalfWidth, HalfWidth, 0 ), new( HalfWidth, HalfWidth, 0 )];
		int[] triangles = [0, 1, 2, 1, 3, 2];
		var bounds = BBox.FromPoints( positions );
		var index = 0;
		foreach ( var plane in planes.Where( p => !p.Flag( "hidden" ) ) )
		{
			var square = Math.Max( 1, plane.Number( "squareSize", 100 ) );
			var u = HalfWidth * plane.Number( "scaleU", 1 ) / (square * LevelData.UnitsPerMeter);
			var v = HalfWidth * plane.Number( "scaleV", 1 ) / (square * LevelData.UnitsPerMeter);
			var material = materials.Shape( plane.Text( "material" ) ?? "", $"{levelRoot}/art/ground.dae" );
			var mesh = new Mesh( material ) { Bounds = bounds };
			Vertex[] vertices =
			[
				new( positions[0], Vector3.Up, Vector3.Forward, new Vector4( -u, v, 0, 0 ) ),
				new( positions[1], Vector3.Up, Vector3.Forward, new Vector4( u, v, 0, 0 ) ),
				new( positions[2], Vector3.Up, Vector3.Forward, new Vector4( -u, -v, 0, 0 ) ),
				new( positions[3], Vector3.Up, Vector3.Forward, new Vector4( u, -v, 0, 0 ) )
			];
			mesh.CreateVertexBuffer( vertices.Length, vertices );
			mesh.CreateIndexBuffer( triangles.Length, triangles );
			var builder = Model.Builder.WithName( $"{ResourcePath}/ground/{index++}.vmdl" ).WithViewBounds( bounds ).AddMesh( mesh );
			builder.AddSurface( materials.SurfaceAt( materials.SurfaceId( plane.Text( "material" ) ?? "", $"{levelRoot}/art/ground.dae" ) ) );
			builder.AddCollisionMesh( positions, triangles );
			var model = builder.Create();
			models.Add( model );
			var obj = new GameObject( root, false, plane.Text( "name" ) ?? "Ground plane" ) { LocalTransform = plane.Pose(), IsStatic = true };
			obj.Tags.Add( "world" );
			LevelProps.Attach( obj, model );
		}
	}

	static void BuildSpawn( GameObject root, LevelArchives archives, string levelRoot, IEnumerable<JsonElement> spawns )
	{
		string preferred = null;
		if ( archives.Find( $"{levelRoot}/info.json" ) is { } info )
		{
			try
			{
				using var document = LevelArchives.ReadJson( info );
				preferred = document.RootElement.Text( "defaultSpawnPointName" );
			}
			catch ( JsonException e ) { Log.Warning( $"BeamNG.drive could not read {info.FullName}. {e.Message}" ); }
		}
		var spawn = spawns.FirstOrDefault( s => preferred is not null && s.Text( "name" ) == preferred );
		if ( spawn.ValueKind == JsonValueKind.Undefined ) spawn = spawns.FirstOrDefault();
		if ( spawn.ValueKind == JsonValueKind.Undefined ) return;
		// BeamNG's vehicle forward is -Y. A Sandbox spawn faces +X in its local space.
		var forward = spawn.Orientation() * new Vector3( 0, -1, 0 );
		var obj = new GameObject( root, true, spawn.Text( "name" ) ?? "Spawn" )
		{
			LocalPosition = spawn.Vector( "position" ) * LevelData.UnitsPerMeter,
			LocalRotation = Rotation.LookAt( forward )
		};
		obj.AddComponent<SpawnPoint>();
	}

	static void BuildEnvironment( GameObject root, JsonElement sky, IEnumerable<JsonElement> waterPlanes )
	{
		var azimuth = sky.Number( "azimuth", 135 ) * MathF.PI / 180f;
		var elevation = sky.Number( "elevation", 45 ) * MathF.PI / 180f;
		var sunDirection = new Vector3( MathF.Sin( azimuth ) * MathF.Cos( elevation ), MathF.Cos( azimuth ) * MathF.Cos( elevation ), MathF.Sin( elevation ) );
		var lighting = new GameObject( root, true, "Daylight" ) { LocalRotation = Rotation.LookAt( -sunDirection ) };
		var sun = lighting.AddComponent<DirectionalLight>();
		sun.SkyColor = new Color( 0.67f, 0.77f, 1f ) * 0.45f;
		sun.Shadows = true;
		var skybox = new GameObject( root, true, "Sky" ).AddComponent<SkyBox2D>();
		skybox.SkyMaterial = Material.Load( "materials/skybox/skybox_day_01.vmat" );

		// Keep nearby roads clear and soften the skyline without volumetric fog.
		var fog = new GameObject( root, true, "Distance haze" ).AddComponent<Fog>();
		fog.Mode = Sandbox.Rendering.FogMode.Distance;
		fog.DistanceMetric = Sandbox.Rendering.FogDistanceMetric.Radial;
		fog.DistanceRange = new Vector2( 180, 2300 ) * LevelData.UnitsPerMeter;
		fog.MaximumOpacity = 0.09f;
		fog.HeightEnabled = false;
		fog.ColorSource = FogColorSource.Constant;
		fog.Color = new Color( 0.68f, 0.77f, 0.87f );

		foreach ( var item in waterPlanes )
		{
			var obj = new GameObject( root, false, item.Text( "name" ) ?? "Water" )
			{
				LocalPosition = item.Vector( "position" ) * LevelData.UnitsPerMeter
			};
			var water = obj.AddComponent<WaterBody>();
			water.Ocean = true;
			water.Depth = 2048;
			obj.Enabled = true;
		}
	}

}
