using Sandbox;
using Sandbox.Rendering;
using System;
using System.Collections.Generic;

namespace BeamNG;

// Keep the generated strips in CPU memory. Upload the painted layers of a
// tile together before reaching the outer edge of its longest distance fade.
[Hide]
public sealed class RoadStreaming : Component
{
	const float Meter = LevelData.UnitsPerMeter;
	internal sealed record Layer( float Priority, int Order, float Range, Model Model );
	internal sealed record Tile( int Index, BBox Bounds, float Range, Func<Layer[]> Build );
	static readonly Dictionary<string, List<Tile>> catalogs = [];
	internal static List<Tile> CreateCatalog( string id ) => catalogs[id] = [];
	internal static void RemoveCatalog( string id ) => catalogs.Remove( id );

	[Property] public string CatalogId { get; set; }
	readonly Dictionary<Tile, Layer[]> active = [];
	readonly List<(Tile Tile, Layer Layer)> draws = [];
	CommandList commands;
	CameraComponent attached;
	bool dirty;
	readonly List<(Tile Tile, float Distance)> pending = [];
	Vector3? lastView;
	int cursor;

	protected override void OnPreRender()
	{
		if ( !Graphics.IsAvailable ) return;
		var camera = Scene.Camera;
		if ( camera != attached )
		{
			Detach();
			if ( camera.IsValid() )
			{
				commands = new( "BeamNG.drive road decals" );
				camera.AddCommandList( commands, Stage.AfterOpaque, 0 );
				attached = camera;
			}
		}
		if ( !camera.IsValid() ) return;
		UpdateView( camera.WorldPosition );
		Record( camera );
	}

	void Record( CameraComponent camera )
	{
		var eye = camera.WorldPosition;

		// Blend against the solid depth buffer before transparent props and tool
		// previews. A translucent scene object would sort the whole map as one unit.
		commands.Reset();
		var frustum = camera.GetFrustum();
		var placement = WorldTransform;
		foreach ( var (tile, layer) in draws )
		{
			var transform = placement.ToWorld( new Transform( tile.Bounds.Center ) );
			var bounds = layer.Model.Bounds.Transform( transform );
			if ( !frustum.IsInside( bounds, partially: true ) ) continue;
			if ( bounds.ClosestPoint( eye ).DistanceSquared( eye ) > layer.Range * layer.Range ) continue;
			commands.DrawModel( layer.Model, transform );
		}
	}

	void Detach()
	{
		if ( attached.IsValid() ) attached.RemoveCommandList( commands );
		commands = null;
		attached = null;
	}

	protected override void OnDisabled()
	{
		Detach();
		active.Clear();
		draws.Clear();
		pending.Clear();
		lastView = null;
	}

	void UpdateView( Vector3 eye )
	{
		if ( CatalogId is null || !catalogs.TryGetValue( CatalogId, out var tiles ) ) return;
		var view = WorldTransform.PointToLocal( eye );
		if ( lastView is null || (view - lastView.Value).Length > 12 * Meter )
		{
			lastView = view;
			cursor = 0;
			pending.Clear();
			foreach ( var tile in tiles )
			{
				var distance = (tile.Bounds.ClosestPoint( view ) - view).Length;
				if ( active.ContainsKey( tile ) )
				{
					if ( distance <= tile.Range + 120 * Meter ) continue;
					dirty = true;
					active.Remove( tile );
				}
				else if ( distance < tile.Range + 60 * Meter ) pending.Add( (tile, distance) );
			}
			pending.Sort( (a, b) => a.Distance.CompareTo( b.Distance ) );
		}

		for ( int i = 0; i < 2 && cursor < pending.Count; i++ )
		{
			var tile = pending[cursor++].Tile;
			active.Add( tile, tile.Build() );
			dirty = true;
		}
		if ( !dirty ) return;
		dirty = false;
		draws.Clear();
		foreach ( var (tile, layers) in active )
			foreach ( var layer in layers ) draws.Add( (tile, layer) );
		draws.Sort( (a, b) =>
		{
			var order = b.Layer.Priority.CompareTo( a.Layer.Priority );
			if ( order != 0 ) return order;
			order = a.Layer.Order.CompareTo( b.Layer.Order );
			return order != 0 ? order : a.Tile.Index.CompareTo( b.Tile.Index );
		} );
	}
}
