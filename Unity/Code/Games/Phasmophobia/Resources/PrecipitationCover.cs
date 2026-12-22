using Sandbox;
using System;
using UnityMount.Formats;

namespace UnityMount.Resources;

// Thin roofs can disappear entirely between samples of the baked distance field.
// Project static opaque triangles once while the scene's mesh data is available.
internal sealed class PrecipitationCover
{
	readonly float[] heights;
	readonly int width, depth;
	readonly float scale, ceiling;
	readonly Vector3 origin;

	public PrecipitationCover( UnityPrecipitation.Layer layer )
	{
		var size = UnityCoordinates.Size( layer.Size );
		origin = UnityCoordinates.Position( layer.Center ) - size * 0.5f;
		ceiling = origin.z + size.z;
		// Aim for 10 cm samples, capping the largest maps at 4 MiB.
		scale = Math.Min( 10 / UnityCoordinates.UnitsPerMeter, 1024 / Math.Max( size.x, size.y ) );
		width = Math.Clamp( (int)MathF.Ceiling( size.x * scale ), 1, 1024 );
		depth = Math.Clamp( (int)MathF.Ceiling( size.y * scale ), 1, 1024 );
		heights = new float[width * depth];
		Array.Fill( heights, float.NegativeInfinity );
	}

	public float Height( Vector3 p )
	{
		var x = (int)MathF.Floor( (p.x - origin.x) * scale );
		var y = (int)MathF.Floor( (p.y - origin.y) * scale );
		return x >= 0 && x < width && y >= 0 && y < depth ? heights[y * width + x] : float.NegativeInfinity;
	}

	public void Add( Vector3 a, Vector3 b, Vector3 c )
	{
		var u = b - a;
		var v = c - a;
		var det = u.x * v.y - u.y * v.x;
		if ( Math.Abs( det ) < 0.001f ) return;
		var min = (Vector3.Min( a, Vector3.Min( b, c ) ) - origin) * scale;
		var max = (Vector3.Max( a, Vector3.Max( b, c ) ) - origin) * scale;
		int x0 = Math.Max( 0, (int)MathF.Ceiling( min.x - 0.5f ) );
		int x1 = Math.Min( width - 1, (int)MathF.Floor( max.x - 0.5f ) );
		int y0 = Math.Max( 0, (int)MathF.Ceiling( min.y - 0.5f ) );
		int y1 = Math.Min( depth - 1, (int)MathF.Floor( max.y - 0.5f ) );
		if ( x0 > x1 || y0 > y1 ) return;
		for ( int y = y0; y <= y1; y++ )
		for ( int x = x0; x <= x1; x++ )
		{
			var dx = origin.x + (x + 0.5f) / scale - a.x;
			var dy = origin.y + (y + 0.5f) / scale - a.y;
			var s = (dx * v.y - dy * v.x) / det;
			var t = (dy * u.x - dx * u.y) / det;
			if ( s < -0.0001f || t < -0.0001f || s + t > 1.0001f ) continue;
			var z = a.z + s * u.z + t * v.z;
			var index = y * width + x;
			if ( z < ceiling && z > heights[index] ) heights[index] = z;
		}
	}

	// Extend by one sample for seams and sprites straddling a sloped edge.
	public void Seal()
	{
		var source = new float[heights.Length];
		Array.Copy( heights, source, heights.Length );
		for ( int y = 1; y < depth - 1; y++ )
		for ( int x = 1; x < width - 1; x++ )
		{
			int i = y * width + x;
			heights[i] = Math.Max( source[i], Math.Max( Math.Max( source[i - 1], source[i + 1] ),
				Math.Max( source[i - width], source[i + width] ) ) );
		}
	}
}
