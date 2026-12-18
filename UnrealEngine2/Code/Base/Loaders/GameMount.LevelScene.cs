using Sandbox;
using Sandbox.Mounting;
using System;
using System.Collections.Generic;
using System.Linq;
using UnrealEngine2.Formats;

namespace UnrealEngine2.Base;

public abstract partial class GameMount
{
	private protected Dictionary<string, (string Mesh, float Scale)> PhysicsActorClasses { get; set; }

	private protected virtual UnrealPlacedActor ReadLevelScenery( System.IO.Stream stream, UnrealPackage package, UnrealPackage.Export actor, string type, out string defaultMesh )
	{
		defaultMesh = null;
		return null;
	}

	private protected virtual void AddLevelGameplay( System.IO.Stream stream, UnrealPackage package, UnrealLevel level, string owner ) { }

	private protected Model AddPlacedMesh( GameObject obj, UnrealPackage package, string owner, UnrealPlacedActor placed, string defaultMesh = null )
	{
		string path = placed.StaticMesh == 0 ? defaultMesh : package.ObjectPath( placed.StaticMesh, owner );
		var uri = AssetUri( package, "models", path, "vmdl" );
		var model = Model.Load( uri );
		if ( !placed.Hidden )
		{
			var renderer = obj.AddComponent<ModelRenderer>();
			renderer.Model = model;
			if ( placed.Skins.Length > 0 && GetByPath( uri ) is StaticModel source )
				source.ApplySkins( renderer, package, owner, placed.Skins );
		}
		return model;
	}

	sealed partial class LevelScene( string file, UnrealPackage package, UnrealPackage.Export export, bool sky = false, PlacedLightmap lighting = null ) : SceneLoader<GameMount>
	{
		Model worldModel;

		struct WorldVertex
		{
			[VertexLayout.Position] public Vector3 Position;
			[VertexLayout.Normal] public Vector3 Normal;
			[VertexLayout.TexCoord] public Vector2 UV;
			[VertexLayout.TexCoord( 1 )] public Vector2 LightmapUV;
		}

		bool IsOpaqueBitmap( UnrealBsp.Section section, Material material ) =>
			section.Material != 0 && package.ClassName( section.Material ) == "Texture" && material.ShaderName == WhiteSurface.ShaderName
			&& material.GetFeature( "F_TRANSLUCENT" ) == 0 && material.GetFeature( "F_RENDER_BACKFACES" ) == 0;

		protected override void BuildScene()
		{
			using var stream = Host.files.OpenRead( file );
			var level = UnrealLevel.Read( stream, package, export );
			var bsp = new UnrealBsp( stream, package, level.WorldModel );
			var skyCamera = FindSkyCamera( stream, level );
			byte skyZone = skyCamera?.Zone ?? 0;
			var atlases = new Texture[bsp.Lightmaps.Length];
			string owner = System.IO.Path.GetFileNameWithoutExtension( file );
			var builder = Model.Builder.WithName( $"{Host.Ident}/{RelativePath}/world" );
			var collision = new List<int>();
			var positions = sky ? null : Array.ConvertAll( bsp.Points, p => ToEngine( p ) * Host.UnitsToInches );
			var nodes = bsp.Nodes.Where( n => n.VertexCount >= 3
				&& (skyZone != 0 && (n.FrontZone == skyZone || n.BackZone == skyZone)) == sky );
			foreach ( var group in nodes.GroupBy( n => (n.Section, Unlit: (bsp.Surfaces[n.Surface].Flags & 0x400000) != 0) ) )
			{
				var section = bsp.Sections[group.Key.Section];
				var indices = new List<int>();
				foreach ( var node in group )
				{
					var surface = bsp.Surfaces[node.Surface];
					int first = node.FirstVertex;
					for ( int i = 1; i < node.VertexCount - 1; i++ )
					{
						if ( (surface.Flags & 0x1) == 0 && (skyZone == 0 || (surface.Flags & 0x80) == 0) ) // Invisible or fake backdrop.
						{
							indices.Add( node.FirstRenderVertex );
							indices.Add( node.FirstRenderVertex + i + 1 );
							indices.Add( node.FirstRenderVertex + i );
						}
						if ( !sky && (surface.Flags & 0x8) == 0 ) // PF_NotSolid
						{
							collision.Add( bsp.Vertices[first] );
							collision.Add( bsp.Vertices[first + i + 1] );
							collision.Add( bsp.Vertices[first + i] );
						}
					}
				}
				if ( indices.Count == 0 ) continue;
				var vertices = Array.ConvertAll( section.Vertices, v => new WorldVertex
				{
					Position = ToEngine( v.Position ) * Host.UnitsToInches,
					Normal = ToEngine( v.Normal ),
					UV = v.UV,
					LightmapUV = v.LightmapUV
				} );
				var material = Host.LoadMaterial( package, section.Material, owner );
				int page = section.LightmapTexture;
				if ( group.Key.Unlit && !material.IsError )
				{
					material = CopySurfaceMaterial( material );
					material.Set( "g_flIlluminationMode", 1f );
				}
				else if ( (uint)page < atlases.Length && bsp.Lightmaps[page] is { } atlas && !material.IsError
					&& (IsSurface( material ) && !IsTextureEnvironment( material ) || material.ShaderName == WhiteSurface.ShaderName) )
				{
					atlases[page] ??= Texture.Create( atlas.Width, atlas.Height, atlas.Generated is null ? ImageFormat.DXT1 : ImageFormat.RGBA8888 ).WithMips( atlas.Generated is null ? 2 : 1 )
						.WithData( atlas.ReadPixels( stream ) ).WithStaticUsage().Finish();
					if ( IsOpaqueBitmap( section, material ) )
					{
						var color = material.GetTexture( "g_tColor" );
						material = CreateSurface( $"{RelativePath}/bsp/{group.Key.Section}" );
						material.Set( "g_tColor", color );
					}
					else material = CopySurfaceMaterial( material );
					material.Set( "UseBspLightmap", true );
					material.Set( "g_tBspLightmap", atlases[page] );
				}
				var mesh = new Mesh( material );
				mesh.CreateVertexBuffer<WorldVertex>( vertices.Length, vertices );
				mesh.CreateIndexBuffer( indices.Count, indices.ToArray() );
				var bounds = BBox.FromPositionAndSize( vertices[0].Position, 0 );
				foreach ( var vertex in vertices ) bounds = bounds.AddPoint( vertex.Position );
				mesh.Bounds = bounds;
				builder.AddMesh( mesh );
			}
			if ( collision.Count > 0 ) builder.AddCollisionMesh( positions, collision.ToArray() );
			var world = new GameObject( true, owner ) { IsStatic = true };
			bool hasTerrain = AddTerrains( stream, level, builder, owner, world, skyZone );
			worldModel = builder.Create();
			world.AddComponent<ModelRenderer>().Model = worldModel;
			if ( !sky && (hasTerrain || collision.Count > 0) )
			{
				world.AddComponent<ModelCollider>().Model = worldModel;
				world.Scene.NavMesh.IsEnabled = true;
			}
			AddActors( stream, level, bsp, world, owner, skyZone );
			if ( !sky ) Host.AddLevelGameplay( stream, package, level, owner );
			if ( !sky && skyCamera is not null )
			{
				var background = new GameObject( true, "Sky" );
				var camera = background.AddComponent<SkyZoneCamera>();
				camera.Origin = ToEngine( skyCamera.Location ) * Host.UnitsToInches;
				background.WorldPosition = -camera.Origin;
				background.AddComponent<Skybox3D>().SkyboxScene = SceneFile.Load( System.IO.Path.ChangeExtension( Path, null ) + "_sky.scene" );
			}
		}

		bool AddTerrains( System.IO.Stream stream, UnrealLevel level, ModelBuilder builder, string owner, GameObject world, byte skyZone )
		{
			bool added = false;
			foreach ( int id in level.Actors )
			{
				if ( id == 0 ) continue;
				var actor = package.Exports[id - 1];
				if ( package.ClassName( actor ) != "TerrainInfo" ) continue;
				if ( (skyZone != 0 && new UnrealPlacedActor( stream, package, actor ).Zone == skyZone) != sky ) continue;
				var terrain = new UnrealTerrain( stream, package, actor );
				var triangles = terrain.Triangles( out var gridIndices );
				if ( triangles.Length == 0 ) continue;
				var points = new Vector3[gridIndices?.Length ?? terrain.Points.Length];
				for ( int i = 0; i < points.Length; i++ )
					points[i] = ToEngine( terrain.Points[gridIndices?[i] ?? i] ) * Host.UnitsToInches;
				if ( !sky ) builder.AddCollisionMesh( points, triangles );
				AddTerrainSurface( builder, terrain, points, triangles, gridIndices, owner, id );
				AddDecorations( world, terrain, owner );
				added = true;
			}
			return added;
		}

		UnrealPlacedActor FindSkyCamera( System.IO.Stream stream, UnrealLevel level )
		{
			foreach ( int id in level.Actors )
			{
				if ( id == 0 ) continue;
				var actor = package.Exports[id - 1];
				if ( package.ClassName( actor ) != "SkyZoneInfo" ) continue;
				var camera = new UnrealPlacedActor( stream, package, actor );
				if ( camera.Zone != 0 ) return camera;
			}
			return null;
		}

		void AddActors( System.IO.Stream stream, UnrealLevel level, UnrealBsp bsp, GameObject world, string owner, byte skyZone )
		{
			var ambient = new Dictionary<int, Vector3>();
			var physicsClasses = new Dictionary<int, (string Mesh, float Scale)>();
			var triggers = sky ? null : ReadMoverTriggers( stream, level );
			foreach ( int id in level.Actors )
			{
				if ( id == 0 ) continue;
				var actor = package.Exports[id - 1];
				var type = package.ClassName( actor );
				if ( type == "AmbientSound" && !sky )
				{
					AddAmbientSound( stream, actor, world, owner, skyZone );
					continue;
				}
				if ( type == "LevelInfo" )
				{
					var zone = new UnrealZone( stream, package, actor );
					AddEnvironment( world, zone );
					if ( !sky ) AddZoneLighting( world, bsp, stream, zone.Ambient, skyZone );
					continue;
				}
				string defaultMesh = null;
				UnrealPlacedActor placed = null;
				float drawScale = 1;
				if ( type is not ("PlayerStart" or "StaticMeshActor" or "KActor" or "Mover") )
				{
					if ( !physicsClasses.TryGetValue( actor.Class, out var defaults ) )
					{
						Host.PhysicsActorClasses?.TryGetValue( package.ObjectPath( actor.Class, owner ), out defaults );
						physicsClasses.Add( actor.Class, defaults );
					}
					if ( defaults.Scale != 0 )
					{
						(defaultMesh, drawScale) = defaults;
						type = "KActor";
					}
					else
					{
						placed = Host.ReadLevelScenery( stream, package, actor, type, out defaultMesh );
						if ( placed is null ) continue;
						type = "StaticMeshActor";
					}
				}
				var keys = type == "Mover" && !sky ? new MoverKeys( package ) : null;
				placed ??= new UnrealPlacedActor( stream, package, actor, drawScale, readExtra: keys is null ? null : keys.Read );
				// An actor moved in the editor can retain an old serialized region.
				if ( (skyZone != 0 && bsp.ZoneAt( placed.Location ) == skyZone) != sky ) continue;
				if ( type == "PlayerStart" ? !placed.Enabled : placed.StaticMesh == 0 && string.IsNullOrEmpty( defaultMesh ) ) continue;
				if ( keys is not null && keys.CanOpen( triggers.Contains( keys.Tag ) ) && (!keys.OpensOnBump || (placed.Collides && placed.BlocksActors)) )
				{
					var mover = keys.Build( Host, placed, package.Names[actor.Object.Name], owner );
					if ( !keys.OpensOnBump )
						foreach ( var trigger in triggers[keys.Tag] ) trigger.Targets.Add( mover );
					continue;
				}
				bool dynamic = type == "KActor" && !sky;
				var obj = new GameObject( true, package.Names[actor.Object.Name] ) { Parent = dynamic ? null : world, IsStatic = !dynamic };
				obj.LocalRotation = placed.Rotation;
				obj.LocalPosition = ToEngine( placed.Location ) * Host.UnitsToInches;
				if ( type == "PlayerStart" )
				{
					obj.AddComponent<SpawnPoint>();
					continue;
				}
				obj.LocalScale = placed.Scale;
				obj.LocalPosition -= placed.Rotation * ToEngine( placed.PrePivot * placed.Scale ) * Host.UnitsToInches;
				var model = Host.AddPlacedMesh( obj, package, owner, placed, defaultMesh );
				if ( !dynamic && !placed.Hidden && placed.StaticMeshInstance > 0 && lighting is not null )
					ApplyLighting( obj, lighting, placed, stream, ambient );
				if ( !sky && placed.Collides && (type != "Mover" || placed.BlocksActors) )
				{
					UnrealKarmaParams karma = null;
					if ( dynamic && placed.KarmaParams > 0 )
					{
						karma = new( stream, package, package.Exports[placed.KarmaParams - 1] );
						obj.NetworkMode = NetworkMode.Object;
						var body = obj.AddComponent<Rigidbody>( false );
						body.MassOverride = karma.Mass;
						body.LinearDamping = karma.LinearDamping;
						body.AngularDamping = karma.AngularDamping;
						body.StartAsleep = !karma.StartEnabled;
						body.Enabled = true;
					}
					var collider = obj.AddComponent<ModelCollider>();
					collider.Model = model;
					collider.Friction = karma?.Friction;
					collider.Elasticity = karma?.Restitution;
				}
			}
			if ( triggers is not null )
				foreach ( var group in triggers )
					foreach ( var trigger in group ) trigger.Build( world, Host.UnitsToInches );
		}

		protected override void OnSceneUnloaded()
		{
			worldModel = null;
			zoneLighting = null;
			foliageModels.Clear();
		}
	}
}
