using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace BeamNG;

internal sealed class LevelProps( LevelArchives archives, LevelMaterials materials, string resourcePath, List<Model> keepAlive, Dictionary<string, PropStreaming.Variants> streaming, FoliageDrag.Grid plants )
{
	public FoliageDrag.Grid Plants => plants;
	public RoadSurfaces RoadSurfaces { get; } = new();
	public enum CollisionMode { None, Authored, Visible, Bounds }
	readonly Dictionary<string, ZipArchiveEntry> paths = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<ZipArchiveEntry, ColladaShape> shapes = [];
	readonly Dictionary<(ZipArchiveEntry Entry, CollisionMode Collision, bool Mirrored, bool Distant), Model> models = [];
	readonly Dictionary<(ZipArchiveEntry, bool), PropStreaming.Variants> variants = [];
	readonly Dictionary<string, JsonElement[]> prefabs = new( StringComparer.OrdinalIgnoreCase );

	public bool FindShape( string path, out ZipArchiveEntry entry, out ColladaShape shape )
	{
		shape = null;
		entry = null;
		if ( string.IsNullOrWhiteSpace( path ) ) return false;
		if ( !paths.TryGetValue( path, out entry ) )
		{
			try { entry = archives.Find( path ); }
			catch ( Exception e ) when ( e is IOException or InvalidDataException or JsonException )
			{
				BeamNGMount.Logger.Warning( $"Could not resolve {path}. {e.Message}" );
			}
			paths.Add( path, entry );
			if ( entry is null ) BeamNGMount.Logger.Warning( $"Shape {path} was not found." );
		}
		if ( entry is null ) return false;
		if ( shapes.TryGetValue( entry, out shape ) ) return shape is not null;
		try
		{
			using var stream = entry.Open();
			shape = ColladaShape.Read( stream, materials.UsesWeatherUv );
		}
		catch ( Exception e ) when ( e is IOException or InvalidDataException or FormatException or ArgumentException )
		{
			BeamNGMount.Logger.Warning( $"Could not load shape {entry.FullName}. {e.Message}" );
		}
		shapes.Add( entry, shape );
		return shape is not null;
	}

	public Model ModelFor( ZipArchiveEntry entry, ColladaShape shape, CollisionMode collision, bool mirrored = false, bool distant = false )
	{
		var key = (entry, collision, mirrored, distant);
		if ( models.TryGetValue( key, out var model ) ) return model;
		try
		{
			model = shape.Build( $"{resourcePath}/props/{models.Count}.vmdl", (symbol, vertexColors) => vertexColors
				? materials.VertexColor() : materials.Shape( symbol, entry.FullName ), collision, mirrored,
				entry.FullName.Contains( "/buildings/", StringComparison.OrdinalIgnoreCase ), distant, materials, entry.FullName );
			keepAlive.Add( model );
		}
		catch ( Exception e ) when ( e is InvalidDataException or ArgumentException )
		{
			BeamNGMount.Logger.Warning( $"Could not build shape {entry.FullName}. {e.Message}" );
		}
		models.Add( key, model );
		return model;
	}

	public void Place( GameObject group, JsonElement item )
	{
		var path = item.Text( "shapeName" );
		if ( !FindShape( path, out var entry, out var shape ) ) return;
		var collision = item.Text( "collisionType" ) switch
		{
			"None" => CollisionMode.None,
			"Bounds" => CollisionMode.Bounds,
			"Visible Mesh" or "Visible Mesh Final" => CollisionMode.Visible,
			_ => CollisionMode.Authored
		};
		var plant = LevelVegetation.IsPlant( Path.GetFileNameWithoutExtension( path ) ) || LevelVegetation.IsPlant( item.Text( "name" ) );
		var hasCollision = collision != CollisionMode.None;
		if ( plant ) collision = CollisionMode.None;
		var pose = item.Pose();
		var scale = pose.Scale;
		if ( scale.x == 0 || scale.y == 0 || scale.z == 0 ) return;
		var mirrored = scale.x * scale.y * scale.z < 0;
		PropStreaming.Variants detail = null;
		if ( !variants.TryGetValue( (entry, mirrored), out detail ) )
		{
			detail = shape.PrepareStreaming( $"{resourcePath}/detail/{variants.Count}", (symbol, paint) => paint
				? materials.VertexColor() : materials.Shape( symbol, entry.FullName ), mirrored,
				entry.FullName.Contains( "/buildings/", StringComparison.OrdinalIgnoreCase ),
				entry.Name.Contains( "lamp", StringComparison.OrdinalIgnoreCase ) ||
				entry.Name.Contains( "lightpole", StringComparison.OrdinalIgnoreCase ) ||
				entry.Name.Contains( "sign", StringComparison.OrdinalIgnoreCase ) );
			variants.Add( (entry, mirrored), detail );
		}
		var model = ModelFor( entry, shape, collision, mirrored, detail is not null );
		if ( !model.IsValid() || model.IsError ) return;
		if ( mirrored ) scale.x *= -1;
		// After reflecting the model, any remaining negative signs form a half turn.
		if ( scale.x < 0 || scale.y < 0 || scale.z < 0 )
			pose.Rotation *= new Rotation( scale.x > 0 ? 1 : 0, scale.y > 0 ? 1 : 0, scale.z > 0 ? 1 : 0, 0 );
		pose.Scale = new Vector3( MathF.Abs( scale.x ), MathF.Abs( scale.y ), MathF.Abs( scale.z ) );
		var obj = new GameObject( group, false, item.Text( "name" ) ?? Path.GetFileNameWithoutExtension( path ) )
		{
			LocalTransform = pose,
			IsStatic = true
		};
		obj.Tags.Add( "world" );
		Attach( obj, model );
		if ( hasCollision )
		{
			var world = obj.WorldTransform;
			var bounds = model.Bounds;
			if ( mirrored )
			{
				world.Scale = world.Scale.WithX( -world.Scale.x );
				bounds = new BBox( bounds.Mins.WithX( -bounds.Maxs.x ), bounds.Maxs.WithX( -bounds.Mins.x ) );
			}
			shape.AddFoliage( materials, entry.FullName, plants, world, plant, bounds );
		}
		// Decks also live in building and prefab directories. Use the authored
		// receiver flag and include large floor meshes even without an override.
		var receiver = item.Text( "decalType" );
		var span = model.Bounds.Size * pose.Scale;
		if ( receiver != "None" && !plant && (receiver != null ||
			MathF.Max( span.x, span.y ) >= 8 * LevelData.UnitsPerMeter ||
			entry.FullName.Contains( "/roads/", StringComparison.OrdinalIgnoreCase )) )
			shape.AddRoadSurfaces( RoadSurfaces, obj.WorldTransform, mirrored );
		if ( detail is not null ) streaming.TryAdd( model.Name, detail );
	}

	public void PlacePrefab( GameObject group, JsonElement item, HashSet<string> ancestors )
	{
		var path = item.Text( "filename" );
		if ( string.IsNullOrWhiteSpace( path ) || !ancestors.Add( LevelArchives.Normalize( path ) ) ) return;
		try
		{
			if ( !prefabs.TryGetValue( path, out var children ) )
			{
				var entry = archives.Find( path ) ?? archives.Find( path + ".json" );
				if ( entry is null )
				{
					BeamNGMount.Logger.Warning( $"No prefab found for {path}." );
					prefabs.Add( path, [] );
					return;
				}
				children = entry.Name.EndsWith( ".prefab", StringComparison.OrdinalIgnoreCase )
					? LegacyPrefab.Read( entry ).ToArray()
					: LevelData.ReadLines( entry ).Where( child => child.Text( "class" ) is "TSStatic" or "Prefab" ).ToArray();
				prefabs.Add( path, children );
			}
			if ( children.Length == 0 ) return;
			var prefab = new GameObject( group, true, item.Text( "name" ) ?? Path.GetFileNameWithoutExtension( path ) )
			{
				LocalTransform = item.Pose(),
				IsStatic = true
			};
			foreach ( var child in children )
			{
				if ( child.Text( "class" ) is "Prefab" ) PlacePrefab( prefab, child, ancestors );
				else Place( prefab, child );
			}
		}
		catch ( Exception e ) when ( e is IOException or InvalidDataException or JsonException )
		{
			BeamNGMount.Logger.Warning( $"Could not read prefab {path}. {e.Message}" );
		}
		finally { ancestors.Remove( LevelArchives.Normalize( path ) ); }
	}

	public static void Attach( GameObject obj, Model model, bool render = true )
	{
		if ( render ) obj.AddComponent<ModelRenderer>().Model = model;
		if ( model.Physics is { Parts.Count: > 0 } )
		{
			var collider = obj.AddComponent<ModelCollider>();
			collider.Model = model;
			collider.Static = true;
		}
		obj.Enabled = true;
	}
}
