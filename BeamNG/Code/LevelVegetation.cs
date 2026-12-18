using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace BeamNG;

internal sealed partial class LevelVegetation( LevelArchives archives, LevelProps props, LevelMaterials materials, string resourcePath, List<Model> keepAlive )
{
	internal static bool FoliageShadows
	{
		get
		{
			var setting = ConsoleSystem.GetValue( "r.shadows.foliage", "1" );
			return setting != "0" && !string.Equals( setting, "false", StringComparison.OrdinalIgnoreCase );
		}
	}

	const float CollisionCell = 128 * LevelData.UnitsPerMeter;
	const long DenseForestFileBytes = 8 * 1024 * 1024;
	sealed class CollisionCellMesh
	{
		public readonly List<Vector3> Positions = [];
		public readonly List<int> Indices = [];
		public readonly List<byte> Surfaces = [];
	}

	public void BuildForest( GameObject root, string levelRoot )
	{
		var definitions = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var path in new[] { "art/forest/managedItemData.json", $"{levelRoot}/art/forest/managedItemData.json" } )
		{
			if ( archives.Find( path ) is not { } entry ) continue;
			try
			{
				using var document = LevelArchives.ReadJson( entry );
				foreach ( var item in document.RootElement.EnumerateObject() )
					if ( item.Value.Text( "shapeFile" ) is { } shape ) definitions[item.Value.Text( "internalName" ) ?? item.Name] = shape;
			}
			catch ( Exception e ) when ( e is IOException or JsonException or InvalidOperationException )
			{
				BeamNGMount.Logger.Warning( $"Could not read forest definitions {entry.FullName}. {e.Message}" );
			}
		}
		var instances = new Dictionary<(string Path, bool Collides), List<Transform>>();
		foreach ( var entry in archives.LevelEntries.Where( e => e.FullName.StartsWith( levelRoot + "/forest/", StringComparison.OrdinalIgnoreCase ) &&
			e.Name.EndsWith( ".forest4.json", StringComparison.OrdinalIgnoreCase ) ) )
		foreach ( var item in LevelData.ReadLines( entry, (int)(entry.Length / DenseForestFileBytes) + 1 ) )
		{
			if ( item.Text( "type" ) is not { } type || !definitions.TryGetValue( type, out var shape ) ) continue;
			var scale = item.Number( "scale", 1 );
			if ( scale <= 0 ) continue;
			var key = (shape, !IsPlant( type ) && !IsPlant( Path.GetFileNameWithoutExtension( shape ) ));
			if ( !instances.TryGetValue( key, out var batch ) ) instances.Add( key, batch = [] );
			batch.Add( new Transform( item.Vector( "pos" ) * LevelData.UnitsPerMeter, item.Orientation(), Vector3.One * scale ) );
		}
		if ( instances.Count == 0 ) return;

		VegetationBatch.Begin( resourcePath );
		var forest = new GameObject( root, true, "Forest" ) { IsStatic = true };
		var collision = new Dictionary<(int X, int Y), CollisionCellMesh>();
		foreach ( var ((path, collides), transforms) in instances )
		{
			if ( !props.FindShape( path, out var entry, out var shape ) ||
				props.ModelFor( entry, shape, LevelProps.CollisionMode.None ) is not { IsError: false } model ) continue;
			var group = new GameObject( forest, false, Path.GetFileNameWithoutExtension( path ) ) { IsStatic = true };
			var distant = shape.HasDistantMesh && transforms.Count > 32 && model.Bounds.Size.Length > 4 * LevelData.UnitsPerMeter
				? props.ModelFor( entry, shape, LevelProps.CollisionMode.None, distant: true ) : null;
			group.AddComponent<VegetationBatch>().Setup( resourcePath, model, distant, transforms );
			group.Enabled = true;
			foreach ( var transform in transforms )
				shape.AddFoliage( materials, entry.FullName, props.Plants, transform, !collides, model.Bounds );
			if ( !collides || shape.Collision( materials, entry.FullName ) is not { } mesh ) continue;
			foreach ( var transform in transforms )
			{
				var key = ((int)MathF.Floor( transform.Position.x / CollisionCell ), (int)MathF.Floor( transform.Position.y / CollisionCell ));
				if ( !collision.TryGetValue( key, out var cell ) ) collision.Add( key, cell = new() );
				var first = cell.Positions.Count;
				var offset = new Vector3( key.Item1 * CollisionCell, key.Item2 * CollisionCell, 0 );
				foreach ( var point in mesh.Positions ) cell.Positions.Add( transform.PointToWorld( point ) - offset );
				foreach ( var index in mesh.Indices ) cell.Indices.Add( first + index );
				cell.Surfaces.AddRange( mesh.Surfaces );
			}
		}
		foreach ( var ((x, y), cell) in collision )
		{
			var builder = Model.Builder.WithName( $"{resourcePath}/forest/collision_{x}_{y}.vmdl" );
			materials.RegisterSurfaces( builder );
			builder.AddCollisionMesh( cell.Positions, cell.Indices, cell.Surfaces );
			var model = builder.Create();
			keepAlive.Add( model );
			var obj = new GameObject( forest, false, "Forest collision" )
			{
				LocalPosition = new( x * CollisionCell, y * CollisionCell, 0 ),
				IsStatic = true
			};
			obj.Tags.Add( "world" );
			LevelProps.Attach( obj, model, false );
		}
	}

	internal static bool IsPlant( string name ) => name is not null &&
		(name.Contains( "bush", StringComparison.OrdinalIgnoreCase ) || name.Contains( "shrub", StringComparison.OrdinalIgnoreCase ) ||
		 name.Contains( "scrub", StringComparison.OrdinalIgnoreCase ) || name.Contains( "hedge", StringComparison.OrdinalIgnoreCase ) ||
		 name.Contains( "fern", StringComparison.OrdinalIgnoreCase ) || name.Contains( "grassclump", StringComparison.OrdinalIgnoreCase ) ||
		 name.Contains( "grape_vine", StringComparison.OrdinalIgnoreCase ) || name.StartsWith( "plant_", StringComparison.OrdinalIgnoreCase ) ||
		 name.Contains( "_plant_", StringComparison.OrdinalIgnoreCase ) || name.Equals( "tall_plant", StringComparison.OrdinalIgnoreCase ));
}
