using System;
using System.Collections.Generic;
using System.Numerics;
using NVector3 = System.Numerics.Vector3;

namespace UnityMount.Formats;

internal static class UnityTapOutlet
{
	// Project a vertical ray into the basin. SinkWater is often the fill plane,
	// several centimetres above the empty bowl.
	public static float BasinDrop( UnityMesh mesh, int firstPart, int partCount, Matrix4x4 matrix, NVector3 outlet )
	{
		var nearest = float.PositiveInfinity;
		for ( var part = firstPart; part < Math.Min( firstPart + partCount, mesh.Parts.Length ); part++ )
		{
			var triangles = mesh.Triangles( mesh.Parts[part] );
			for ( var i = 0; i < triangles.Length; i += 3 )
			{
				var a = NVector3.Transform( mesh.Positions[triangles[i]], matrix ) - outlet;
				var b = NVector3.Transform( mesh.Positions[triangles[i + 1]], matrix ) - outlet;
				var c = NVector3.Transform( mesh.Positions[triangles[i + 2]], matrix ) - outlet;
				var wa = b.X * c.Z - b.Z * c.X;
				var wb = c.X * a.Z - c.Z * a.X;
				var wc = a.X * b.Z - a.Z * b.X;
				var area = wa + wb + wc;
				if ( Math.Abs( area ) < 1e-10f || wa * area < 0 || wb * area < 0 || wc * area < 0 ) continue;
				var depth = -(wa * a.Y + wb * b.Y + wc * c.Y) / area;
				if ( depth is > 0.06f and < 0.6f ) nearest = Math.Min( nearest, depth );
			}
		}
		return nearest;
	}

	public static NVector3? Find( UnityMesh mesh, int firstPart, int partCount, Matrix4x4 matrix, NVector3 emitter )
	{
		// The spout's rim or cap is a small connected group of nearly horizontal,
		// down-facing triangles. Weld positions because Unity splits vertices at UV seams.
		var vertices = new List<NVector3>();
		var roots = new List<int>();
		var weld = new Dictionary<(int X, int Y, int Z), int>();
		var reflected = matrix.GetDeterminant() < 0;
		for ( var part = firstPart; part < Math.Min( firstPart + partCount, mesh.Parts.Length ); part++ )
		{
			var triangles = mesh.Triangles( mesh.Parts[part] );
			for ( var i = 0; i < triangles.Length; i += 3 )
			{
				var a = NVector3.Transform( mesh.Positions[triangles[i]], matrix ) - emitter;
				var b = NVector3.Transform( mesh.Positions[triangles[i + 1]], matrix ) - emitter;
				var c = NVector3.Transform( mesh.Positions[triangles[i + 2]], matrix ) - emitter;
				const float searchRadius = 0.14f;
				if ( a.LengthSquared() > searchRadius * searchRadius || b.LengthSquared() > searchRadius * searchRadius ||
					c.LengthSquared() > searchRadius * searchRadius ) continue;
				var normal = NVector3.Cross( b - a, c - a );
				if ( reflected ) normal = -normal;
				if ( normal.Y >= -normal.Length() * 0.65f ) continue;
				var root = Root( Vertex( a ) );
				roots[Root( Vertex( b ) )] = root;
				roots[Root( Vertex( c ) )] = root;
			}
		}

		var groups = new Dictionary<int, (NVector3 Min, NVector3 Max, int Count)>();
		for ( var i = 0; i < vertices.Count; i++ )
		{
			var root = Root( i );
			var point = vertices[i];
			groups[root] = groups.TryGetValue( root, out var bounds )
				? (NVector3.Min( bounds.Min, point ), NVector3.Max( bounds.Max, point ), bounds.Count + 1)
				: (point, point, 1);
		}

		NVector3? outlet = null;
		var distanceSquared = 0.075f * 0.075f;
		foreach ( var bounds in groups.Values )
		{
			var size = bounds.Max - bounds.Min;
			var width = Math.Min( size.X, size.Z );
			var length = Math.Max( size.X, size.Z );
			if ( bounds.Count < 6 || width < 0.007f || length > 0.04f || width < length * 0.48f || size.Y > width * 0.5f )
				continue;
			var center = (bounds.Min + bounds.Max) * 0.5f;
			if ( center.LengthSquared() >= distanceSquared ) continue;
			distanceSquared = center.LengthSquared();
			outlet = emitter + center;
		}
		return outlet;

		int Vertex( NVector3 point )
		{
			var key = ((int)MathF.Round( point.X * 100000 ), (int)MathF.Round( point.Y * 100000 ), (int)MathF.Round( point.Z * 100000 ));
			if ( weld.TryGetValue( key, out var index ) ) return index;
			index = vertices.Count;
			vertices.Add( point );
			roots.Add( index );
			return weld[key] = index;
		}

		int Root( int index )
		{
			while ( roots[index] != index )
			{
				roots[index] = roots[roots[index]];
				index = roots[index];
			}
			return index;
		}
	}
}
