using Sandbox;
using System;
using System.Collections.Generic;

namespace BeamNG;

// Temporary XY index for DecalRoads that can land on mesh decks instead of terrain.
internal sealed class RoadSurfaces
{
	const float Cell = 8 * LevelData.UnitsPerMeter;
	readonly record struct Triangle( Vector3 A, Vector3 AB, Vector3 AC, Vector3 Normal, float InverseArea );
	readonly Dictionary<(int, int), List<Triangle>> cells = [];

	static int Index( float value ) => (int)MathF.Floor( value / Cell );

	public void Add( Vector3 a, Vector3 b, Vector3 c )
	{
		var ab = b - a;
		var ac = c - a;
		var cross = ab.Cross( ac );
		if ( MathF.Abs( cross.z ) < 0.001f ) return;
		var normal = cross.Normal;
		if ( normal.z < 0.65f ) return;
		var triangle = new Triangle( a, ab, ac, normal, 1f / cross.z );
		var x0 = Index( MathF.Min( a.x, MathF.Min( b.x, c.x ) ) );
		var y0 = Index( MathF.Min( a.y, MathF.Min( b.y, c.y ) ) );
		var x1 = Index( MathF.Max( a.x, MathF.Max( b.x, c.x ) ) );
		var y1 = Index( MathF.Max( a.y, MathF.Max( b.y, c.y ) ) );
		if ( (long)x1 - x0 > 256 || (long)y1 - y0 > 256 ) return;
		for ( int y = y0; y <= y1; y++ )
		for ( int x = x0; x <= x1; x++ )
		{
			if ( !cells.TryGetValue( (x, y), out var list ) ) cells.Add( (x, y), list = [] );
			list.Add( triangle );
		}
	}

	public bool Project( Vector3 point, out Vector3 result, out Vector3 normal )
	{
		result = point;
		normal = Vector3.Up;
		if ( !cells.TryGetValue( (Index( point.x ), Index( point.y )), out var faces ) ) return false;

		// At stacked interchanges choose the surface nearest the authored elevation,
		// not the highest hit or the terrain on the other side of a bridge.
		var closest = 1.5f * LevelData.UnitsPerMeter;
		bool found = false;
		foreach ( var face in faces )
		{
			var d = point - face.A;
			var u = (d.x * face.AC.y - d.y * face.AC.x) * face.InverseArea;
			var v = (face.AB.x * d.y - face.AB.y * d.x) * face.InverseArea;
			if ( u < -0.00001f || v < -0.00001f || u + v > 1.00001f ) continue;
			var z = face.A.z + u * face.AB.z + v * face.AC.z;
			var distance = MathF.Abs( z - point.z );
			if ( distance >= closest ) continue;
			closest = distance;
			result.z = z;
			normal = face.Normal;
			found = true;
		}
		return found;
	}
}
