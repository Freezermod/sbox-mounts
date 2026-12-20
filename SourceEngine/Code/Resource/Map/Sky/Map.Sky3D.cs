using System;

namespace Source1;

partial class MapLoader
{
	private void BuildSkybox3D( BspFile bsp, GameObject world )
	{
		var camera = bsp.SkyCamera;
		if ( camera is null )
			return;
		var path = $"mount://{Host.Ident}/{FullPath}_skybox.scene";
		var scene = SceneFile.Load( path ) ?? throw new InvalidOperationException( $"{FullPath}: could not load skybox scene '{path}'." );
		var cameraScale = camera.Integer( "scale" );
		var scale = cameraScale > 0 ? cameraScale : 1;
		var skybox = new GameObject( true, "3d skybox" )
		{
			Parent = world,
			LocalPosition = -camera.Vector( "origin" ) * scale,
			LocalScale = new Vector3( scale )
		};
		var component = skybox.AddComponent<Skybox3D>( false );
		component.FogOverride = CreateFog( skybox, camera, bsp.Hdr, enabled: false );
		component.SkyboxScene = scene;
		component.Enabled = true;
	}

	private void BuildSkyboxScene( BspFile bsp, MapLightingBuilder lightingBuilder )
	{
		if ( bsp.SkyCamera is null )
			return;
		var content = new GameObject( true, "3d skybox content" )
		{
			IsStatic = true
		};
		content.Tags.Add( "skybox" );
		content.Tags.Add( "source1_skybox3d" );
		var model = BuildWorldModel( bsp, skybox: true );
		model.AddRenderers( content, Color.White );
		foreach ( var aggregate in model.Aggregates )
		{
			var child = new GameObject( true, aggregate.Model.ResourceName )
			{
				Parent = content,
				IsStatic = true
			};
			child.Tags.Add( "world" );
			var renderer = child.AddComponent<AggregateRenderer>( false );
			renderer.Fragments = aggregate.Fragments;
			renderer.Model = aggregate.Model;
			renderer.Enabled = true;
		}

		BuildWater( bsp, content, CreateFog( content, bsp.SkyCamera, bsp.Hdr, enabled: false ), skybox: true );
		BuildWorldPhysics( bsp, content, skybox: true );
		BuildEntities( bsp, content, skybox: true );
		BuildLightProbes( content, lightingBuilder, probes: null, skybox: true );
	}
}
