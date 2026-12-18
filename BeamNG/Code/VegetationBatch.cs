using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BeamNG;

// Keep near and far GPU batches per species. Only rebuild it when a cell enters or leaves
// the streaming radius, so crossing a boundary doesn't upload the whole forest.
[Hide]
public sealed class VegetationBatch : Component
{
	const float Meter = LevelData.UnitsPerMeter;
	const float CellSize = 128 * Meter;
	sealed record Cell( BBox Bounds, Transform[] Instances, float Range );
	static readonly Dictionary<string, List<Cell[]>> catalogs = [];
	internal static void Begin( string id ) => catalogs[id] = [];
	internal static void RemoveCatalog( string id ) => catalogs.Remove( id );

	[Property] public string CatalogId { get; set; }
	[Property] public int Index { get; set; }
	[Property] public Model Model { get; set; }

	[Property] public Model Distant { get; set; }

	internal void Setup( string id, Model model, Model distant, List<Transform> instances )
	{
		CatalogId = id;
		Model = model;
		Distant = distant is { IsError: false } ? distant : null;
		var catalog = catalogs[id];
		Index = catalog.Count;
		var size = model.Bounds.Size.Length * PropStreaming.DrawScale;
		catalog.Add( instances.GroupBy( t => (MathF.Floor( t.Position.x / CellSize ), MathF.Floor( t.Position.y / CellSize )) )
			.Select( group =>
			{
				var bounds = BBox.FromPoints( group.Select( t => t.Position ) );
				// Preserve the skyline much farther out than small rocks and scrub.
				var range = Math.Clamp( size * group.Max( t => t.Scale.x ) * 80, 240 * Meter, 2000 * Meter );
				return new Cell( bounds, group.ToArray(), range );
			} ).ToArray() );
	}

	enum Detail : byte { Hidden, Near, Far }
	Detail[] visible;
	SceneModelInstances near, far;
	Transform[] buffer = [];
	Vector3? lastView;

	protected override void OnPreRender()
	{
		if ( !Graphics.IsAvailable || Scene.Camera is not { } camera || !Scene.SceneWorld.IsValid() ||
			!Model.IsValid() || CatalogId is null || !catalogs.TryGetValue( CatalogId, out var catalog ) || Index >= catalog.Count ) return;
		if ( near.IsValid() && near.Transform != WorldTransform ) near.Transform = WorldTransform;
		if ( far.IsValid() && far.Transform != WorldTransform ) far.Transform = WorldTransform;
		var view = WorldTransform.PointToLocal( camera.WorldPosition );
		if ( lastView is { } previous && (view - previous).WithZ( 0 ).LengthSquared < 24 * 24 * Meter * Meter ) return;
		lastView = view;
		var cells = catalog[Index];
		visible ??= new Detail[cells.Length];
		int nearCount = 0, farCount = 0;
		bool nearChanged = false, farChanged = false;
		for ( int i = 0; i < cells.Length; i++ )
		{
			var cell = cells[i];
			var old = visible[i];
			var range = cell.Range + (old == Detail.Hidden ? 0 : 64 * Meter);
			var distance = (cell.Bounds.ClosestPoint( view ) - view).WithZ( 0 ).Length;
			var next = distance > range ? Detail.Hidden :
				Distant is not null && distance > (old == Detail.Near ? 384 : 320) * Meter ? Detail.Far : Detail.Near;
			if ( next == Detail.Near ) nearCount += cell.Instances.Length;
			if ( next == Detail.Far ) farCount += cell.Instances.Length;
			if ( next == old ) continue;
			nearChanged |= old == Detail.Near || next == Detail.Near;
			farChanged |= old == Detail.Far || next == Detail.Far;
			visible[i] = next;
		}
		if ( nearChanged ) UpdateBatch( ref near, Model, cells, Detail.Near, nearCount );
		if ( farChanged ) UpdateBatch( ref far, Distant, cells, Detail.Far, farCount );
	}

	void UpdateBatch( ref SceneModelInstances batch, Model model, Cell[] cells, Detail level, int count )
	{
		if ( count == 0 )
		{
			batch?.Delete();
			batch = null;
			return;
		}
		if ( buffer.Length < count ) buffer = new Transform[count + count / 4];
		int offset = 0;
		for ( int i = 0; i < cells.Length; i++ )
		{
			if ( visible[i] != level ) continue;
			cells[i].Instances.CopyTo( buffer, offset );
			offset += cells[i].Instances.Length;
		}
		batch ??= new SceneModelInstances( Scene.SceneWorld, model ) { Transform = WorldTransform };
		batch.Flags.CastShadows = level == Detail.Near && LevelVegetation.FoliageShadows;
		batch.SetInstances( buffer.AsSpan( 0, count ) );
	}

	protected override void OnDisabled()
	{
		near?.Delete();
		far?.Delete();
		near = far = null;
		visible = null;
		buffer = [];
		lastView = null;
	}
}
