using Sandbox;
using System;
using System.Collections.Generic;

namespace BeamNG;

// Index soft collision volumes once. No trigger or physics body per plant.
[Hide]
public sealed class FoliageDrag : Component
{
	const float CellSize = 8 * LevelData.UnitsPerMeter;
	internal sealed class Grid
	{
		readonly Dictionary<(int, int), List<(BBox Bounds, float Rate)>> cells = [];
		static int Cell( float value ) => (int)MathF.Floor( value / CellSize );

		public void Add( BBox bounds, float rate )
		{
			if ( bounds.Size.Length > 8 * CellSize ) return;
			for ( int x = Cell( bounds.Mins.x ); x <= Cell( bounds.Maxs.x ); x++ )
			for ( int y = Cell( bounds.Mins.y ); y <= Cell( bounds.Maxs.y ); y++ )
			{
				if ( !cells.TryGetValue( (x, y), out var list ) ) cells.Add( (x, y), list = [] );
				list.Add( (bounds, rate) );
			}
		}

		public float Resistance( BBox body )
		{
			if ( body.Size.Length > 8 * CellSize ) return 0;
			float rate = 0;
			for ( int x = Cell( body.Mins.x ); x <= Cell( body.Maxs.x ); x++ )
			for ( int y = Cell( body.Mins.y ); y <= Cell( body.Maxs.y ); y++ )
			{
				if ( !cells.TryGetValue( (x, y), out var list ) ) continue;
				foreach ( var plant in list )
					if ( plant.Rate > rate && plant.Bounds.Overlaps( body ) ) rate = plant.Rate;
			}
			return rate;
		}
	}

	static readonly Dictionary<string, Grid> catalogs = [];
	[Property] public string CatalogId { get; set; }
	internal static Grid CreateCatalog( string id ) => catalogs[id] = new();
	internal static void RemoveCatalog( string id ) => catalogs.Remove( id );

	protected override void OnFixedUpdate()
	{
		if ( CatalogId == null || !catalogs.TryGetValue( CatalogId, out var grid ) ) return;
		foreach ( var body in Scene.GetAllComponents<Rigidbody>() )
		{
			if ( body.IsProxy || !body.Active || !body.MotionEnabled || body.Sleeping || !body.PhysicsBody.IsValid() ) continue;
			var velocity = body.Velocity.WithZ( 0 );
			if ( velocity.LengthSquared < 1 ) continue;
			var rate = grid.Resistance( body.PhysicsBody.GetBounds() );
			if ( rate > 0 ) body.ApplyForce( velocity * (-body.Mass * rate) );
		}
	}
}
