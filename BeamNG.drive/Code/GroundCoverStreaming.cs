using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BeamNG;

// Ground cover has no collision. Keep its scattered transforms in the loader
// instead of serializing thousands of distant batches into the scene.
[Hide]
public sealed class GroundCoverStreaming : Component
{
	const float Meter = LevelData.UnitsPerMeter;
	internal sealed class Patch( Model model, Transform[] instances, float range, bool shadows )
	{
		public readonly BBox Bounds = BBox.FromPoints( instances.Select( t => t.Position ) );
		public readonly float Range = range;

		public SceneModelInstances Create( SceneWorld world, Transform transform )
		{
			var batch = new SceneModelInstances( world, model ) { Transform = transform };
			batch.Flags.CastShadows = shadows && LevelVegetation.FoliageShadows;
			batch.SetInstances( instances );
			return batch;
		}
	}

	internal sealed class Catalog
	{
		public readonly List<Patch> Patches = [];
		public readonly List<LevelVegetation.GrassField> Fields = [];
	}
	internal readonly record struct Blade( Model Model, Transform Pose, float Range );
	static readonly Dictionary<string, Catalog> catalogs = [];
	internal static Catalog CreateCatalog( string id ) => catalogs[id] = new();
	internal static void RemoveCatalog( string id ) => catalogs.Remove( id );

	[Property] public string CatalogId { get; set; }
	readonly Dictionary<Patch, SceneModelInstances> active = [];
	Vector3? lastView;
	Transform placement;

	protected override void OnPreRender()
	{
		if ( !Graphics.IsAvailable || Scene.Camera is not { } camera || !Scene.SceneWorld.IsValid() ) return;
		if ( CatalogId is null || !catalogs.TryGetValue( CatalogId, out var catalog ) ) return;
		var view = WorldTransform.PointToLocal( camera.WorldPosition );
		if ( lastView is not null && placement == WorldTransform &&
			(view - lastView.Value).LengthSquared < 36 * Meter * Meter ) return;
		lastView = view;
		placement = WorldTransform;
		if ( catalog.Fields.Count > 0 ) UpdateGrass( catalog, view );
		foreach ( var patch in catalog.Patches )
		{
			var distance = (patch.Bounds.ClosestPoint( view ) - view).WithZ( 0 ).Length;
			if ( active.TryGetValue( patch, out var batch ) )
			{
				if ( distance <= patch.Range + 16 * Meter )
				{
					if ( batch.Transform != placement ) batch.Transform = placement;
					continue;
				}
				batch.Delete();
				active.Remove( patch );
			}
			else if ( distance <= patch.Range + 4 * Meter )
				active.Add( patch, patch.Create( Scene.SceneWorld, placement ) );
		}
	}

	readonly Dictionary<(int X, int Y), List<Blade>> cells = [];
	readonly Dictionary<Model, List<Transform>> visible = [];
	readonly Dictionary<Model, SceneModelInstances> grass = [];

	Transform[] upload = [];

	void UpdateGrass( Catalog catalog, Vector3 view )
	{
		const int reach = LevelVegetation.GrassField.Reach;
		const float cell = LevelVegetation.GrassField.Cell * Meter;
		int cx = (int)MathF.Floor( view.x / cell ), cy = (int)MathF.Floor( view.y / cell );
		foreach ( var key in cells.Keys.Where( k => Math.Abs( k.X - cx ) > reach || Math.Abs( k.Y - cy ) > reach ).ToArray() )
			cells.Remove( key );
		foreach ( var list in visible.Values ) list.Clear();
		for ( int x = cx - reach; x <= cx + reach; x++ )
		for ( int y = cy - reach; y <= cy + reach; y++ )
		{
			if ( !cells.TryGetValue( (x, y), out var plants ) )
			{
				cells.Add( (x, y), plants = [] );
				foreach ( var field in catalog.Fields ) field.Generate( x, y, plants );
			}
			foreach ( var plant in plants )
			{
				if ( (plant.Pose.Position - view).LengthSquared > plant.Range * plant.Range ) continue;
				if ( !visible.TryGetValue( plant.Model, out var list ) ) visible.Add( plant.Model, list = [] );
				list.Add( plant.Pose );
			}
		}

		// Batch by model across cells. A moving camera only regenerates the
		// new edge of the grid, and distant clumps thin out progressively.
		foreach ( var (model, instances) in visible )
		{
			if ( instances.Count == 0 )
			{
				if ( grass.Remove( model, out var old ) ) old.Delete();
				continue;
			}
			if ( !grass.TryGetValue( model, out var batch ) )
			{
				grass.Add( model, batch = new SceneModelInstances( Scene.SceneWorld, model ) );
				batch.Flags.CastShadows = false;
			}
			batch.Transform = placement;
			if ( upload.Length < instances.Count ) upload = new Transform[instances.Count * 5 / 4];
			instances.CopyTo( upload );
			batch.SetInstances( upload.AsSpan( 0, instances.Count ) );
		}
	}

	protected override void OnDisabled()
	{
		foreach ( var batch in grass.Values ) batch.Delete();
		grass.Clear();
		upload = [];
		visible.Clear();
		cells.Clear();
		foreach ( var batch in active.Values ) batch.Delete();
		active.Clear();
		lastView = null;
	}
}
