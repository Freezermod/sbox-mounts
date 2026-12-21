using System;
using System.Collections.Generic;
using System.Numerics;
using NVector2 = System.Numerics.Vector2;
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

	// The prefab's fill mesh bounds the water. Intersect the surrounding
	// porcelain at each fill height to follow stepped and tapered bowls.
	public static NVector3[][] BasinRims( UnityMesh plane, Matrix4x4 world, float start, float full,
		List<(UnityMesh Mesh, int First, int Count, Matrix4x4 Transform)> nearby )
	{
		var center = world.Translation;
		var origin = new NVector3( center.X, 0, center.Z );
		var footprint = new List<(NVector2 Start, NVector2 End)>();
		foreach ( var part in plane.Parts )
		{
			var triangles = plane.Triangles( part );
			for ( var i = 0; i < triangles.Length; i += 3 )
			{
				var a = Project( NVector3.Transform( plane.Positions[triangles[i]], world ) - origin );
				var b = Project( NVector3.Transform( plane.Positions[triangles[i + 1]], world ) - origin );
				var c = Project( NVector3.Transform( plane.Positions[triangles[i + 2]], world ) - origin );
				footprint.Add( (a, b) );
				footprint.Add( (b, c) );
				footprint.Add( (c, a) );
			}
		}
		var trianglesInBowl = new List<(NVector3 A, NVector3 B, NVector3 C)>();
		foreach ( var (mesh, first, count, transform) in nearby )
		for ( var part = first; part < Math.Min( first + count, mesh.Parts.Length ); part++ )
		{
			var indices = mesh.Triangles( mesh.Parts[part] );
			NVector3 Point( int index ) => NVector3.Transform( mesh.Positions[indices[index]], transform ) - origin;
			for ( var i = 0; i < indices.Length; i += 3 )
			{
				var a = Point( i );
				var b = Point( i + 1 );
				var c = Point( i + 2 );
				if ( Math.Min( a.Y, Math.Min( b.Y, c.Y ) ) > full || Math.Max( a.Y, Math.Max( b.Y, c.Y ) ) < start ) continue;
				trianglesInBowl.Add( (a, b, c) );
			}
		}

		var rays = new NVector2[64];
		for ( var i = 0; i < rays.Length; i++ )
		{
			var (sin, cos) = MathF.SinCos( MathF.Tau * i / rays.Length );
			var direction = new NVector2( cos, sin );
			var extent = 0f;
			foreach ( var (a, b) in footprint ) extent = Math.Max( extent, Intersect( direction, a, b ) );
			rays[i] = direction * extent;
		}

		var rims = new NVector3[9][];
		for ( var level = 0; level < rims.Length; level++ )
		{
			var height = start + (full - start) * level / (rims.Length - 1);
			var cut = height - 0.001f;
			var edges = new List<(NVector2 Start, NVector2 End)>();
			foreach ( var (a, b, c) in trianglesInBowl )
			{
				var first = a;
				var second = b;
				var third = c;
				if ( (a.Y < cut) == (b.Y < cut) && (a.Y < cut) == (c.Y < cut) ) continue;
				if ( (a.Y < cut) == (b.Y < cut) ) (first, third) = (third, first);
				else if ( (a.Y < cut) == (c.Y < cut) ) (first, second) = (second, first);
				edges.Add( (Slice( first, second, cut ), Slice( first, third, cut )) );
			}
			var rim = rims[level] = new NVector3[rays.Length];
			for ( var i = 0; i < rim.Length; i++ )
			{
				var ray = rays[i];
				var reach = 1f;
				foreach ( var (a, b) in edges )
				{
					var distance = Intersect( ray, a, b );
					if ( distance > 0.08f && distance < reach ) reach = distance;
				}
				var offset = ray * reach * 0.995f;
				rim[i] = new( offset.X, 0, offset.Y );
			}
		}
		return rims;

		static float Cross( NVector2 a, NVector2 b ) => a.X * b.Y - a.Y * b.X;
		static NVector2 Project( NVector3 p ) => new( p.X, p.Z );
		static NVector2 Slice( NVector3 a, NVector3 b, float height ) => Project( NVector3.Lerp( a, b, (height - a.Y) / (b.Y - a.Y) ) );
		static float Intersect( NVector2 ray, NVector2 a, NVector2 b )
		{
			var line = b - a;
			var denominator = Cross( ray, line );
			if ( Math.Abs( denominator ) < 1e-9f ) return 0;
			var along = Cross( a, ray ) / denominator;
			return along is >= 0 and <= 1 ? Cross( a, line ) / denominator : 0;
		}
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
