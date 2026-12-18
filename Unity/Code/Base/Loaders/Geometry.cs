using System.Numerics;
using System.Runtime.InteropServices;

namespace Unity;

[StructLayout( LayoutKind.Sequential )]
internal struct Vertex
{
	[VertexLayout.Position] public Vector3 Position;
	[VertexLayout.Normal] public Vector3 Normal;
	[VertexLayout.Tangent] public Vector4 Tangent;
	[VertexLayout.TexCoord] public Vector2 TexCoord;
	[VertexLayout.Color] public Color32 Color;
}

[StructLayout( LayoutKind.Sequential )]
internal struct SkinnedVertex
{
	[VertexLayout.Position] public Vector3 Position;
	[VertexLayout.Normal] public Vector3 Normal;
	[VertexLayout.Tangent] public Vector4 Tangent;
	[VertexLayout.TexCoord] public Vector2 TexCoord;
	[VertexLayout.Color] public Color32 Color;
	[VertexLayout.BlendIndices] public Color32 BlendIndices;
	[VertexLayout.BlendWeight] public Color32 BlendWeights;
}

/// <summary>Converts Unity meshes and collision shapes, placed with a matrix that is already in s&amp;box space.</summary>
internal static class Geometry
{
	public static Vertex[] Vertices( MeshData mesh, MeshData.SubMesh part, Matrix4x4 matrix )
	{
		var normals = NormalMatrix( matrix );
		var vertices = new Vertex[part.VertexCount];
		for ( int i = 0; i < vertices.Length; i++ )
		{
			int source = part.FirstVertex + i;
			vertices[i] = Vertex( mesh, source );
			vertices[i].Position = matrix.Transform( vertices[i].Position );
			vertices[i].Normal = Direction( normals, vertices[i].Normal );
			var tangent = Direction( matrix, (Vector3)vertices[i].Tangent );
			vertices[i].Tangent = new( tangent.x, tangent.y, tangent.z, vertices[i].Tangent.w );
		}
		return vertices;
	}

	/// <summary>A vertex in s&amp;box space, with defaults for what the mesh doesn't have.</summary>
	public static Vertex Vertex( MeshData mesh, int i )
	{
		var tangent = mesh.Tangents is null ? new Vector4( 1, 0, 0, 1 ) : mesh.Tangents[i];
		var direction = Space.Direction( new( tangent.x, tangent.y, tangent.z ) );
		var uv = mesh.TexCoords is null ? default : mesh.TexCoords[i];
		return new()
		{
			Position = Space.Position( mesh.Positions[i] ),
			Normal = mesh.Normals is null ? Vector3.Up : Space.Direction( mesh.Normals[i] ),
			Tangent = new( direction.x, direction.y, direction.z, -tangent.w ),
			TexCoord = float.IsFinite( uv.x ) && float.IsFinite( uv.y ) ? uv : default,
			Color = mesh.Colors is null ? Color32.White : mesh.Colors[i]
		};
	}

	/// <summary>A submesh's triangles, counted from its own first vertex.</summary>
	public static int[] Indices( MeshData mesh, MeshData.SubMesh part, Matrix4x4 matrix )
	{
		var indices = new int[part.IndexCount];
		for ( int i = 0; i < indices.Length; i++ ) indices[i] = mesh.Indices[part.FirstIndex + i] - part.FirstVertex;
		// Unity's axes are left-handed, so its triangles turn around unless the object is also mirrored.
		if ( matrix.GetDeterminant() >= 0 ) Flip( indices );
		return indices;
	}

	public static void Flip( Span<int> indices )
	{
		for ( int i = 0; i + 2 < indices.Length; i += 3 ) (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
	}

	public static Matrix4x4 NormalMatrix( Matrix4x4 matrix )
	{
		matrix.Translation = default;
		return Matrix4x4.Invert( matrix, out var inverse ) ? Matrix4x4.Transpose( inverse ) : matrix;
	}

	public static Vector3 Direction( Matrix4x4 matrix, Vector3 v )
	{
		var result = System.Numerics.Vector3.TransformNormal( new( v.x, v.y, v.z ), matrix );
		return new Vector3( result.X, result.Y, result.Z ).Normal;
	}

	public static void AddShape( PhysicsBodyBuilder body, MeshData mesh, ColliderData shape, Matrix4x4 matrix, bool isDynamic )
	{
		Vector3 Place( Vector3 v ) => matrix.Transform( Space.Position( v ) );
		float Scale( Vector3 axis )
		{
			var v = Space.Direction( axis );
			return System.Numerics.Vector3.TransformNormal( new( v.x, v.y, v.z ), matrix ).Length();
		}

		switch ( shape.Type )
		{
			case ClassId.BoxCollider:
				if ( matrix.TryDecompose( out var box ) )
				{
					var extents = Space.Size( shape.Size ) * box.Scale.Abs() * (Space.Scale * 0.5f);
					if ( extents.x > 0 && extents.y > 0 && extents.z > 0 )
						body.AddBox( extents, new Transform( Place( shape.Center ), box.Rotation ) );
					break;
				}
				// A sheared box needs the original transformed corners.
				var corners = new Vector3[8];
				for ( int i = 0; i < 8; i++ )
					corners[i] = Place( shape.Center + shape.Size * new Vector3( (i & 1) - 0.5f, (i >> 1 & 1) - 0.5f, (i >> 2) - 0.5f ) );
				AddHull( body, corners );
				break;

			case ClassId.SphereCollider:
				float largest = Math.Max( Scale( new( 1, 0, 0 ) ), Math.Max( Scale( new( 0, 1, 0 ) ), Scale( new( 0, 0, 1 ) ) ) );
				if ( shape.Radius * largest > 0.001f )
					body.AddSphere( new( Place( shape.Center ), shape.Radius * largest * Space.Scale ) );
				break;

			case ClassId.CapsuleCollider:
				var axes = new Vector3[] { new( 1, 0, 0 ), new( 0, 1, 0 ), new( 0, 0, 1 ) };
				var axis = axes[shape.Axis];
				float width = Math.Max( Scale( axes[(shape.Axis + 1) % 3] ), Scale( axes[(shape.Axis + 2) % 3] ) );
				float radius = shape.Radius * width, length = Scale( axis );
				if ( radius <= 0.001f || length <= 0 ) break;
				// The height includes the round ends.
				var end = axis * Math.Max( shape.Height * length / 2 - radius, 0 ) / length;
				Vector3 a = Place( shape.Center - end ), b = Place( shape.Center + end );
				if ( a.AlmostEqual( b, 0.01f ) ) body.AddSphere( new( a, radius * Space.Scale ) );
				else body.AddCapsule( new( a, b, radius * Space.Scale ) );
				break;

			case ClassId.MeshCollider when mesh is { Positions.Length: > 2, Indices.Length: > 2 }:
				var points = Array.ConvertAll( mesh.Positions, Place );
				if ( shape.IsConvex || isDynamic )
				{
					AddHull( body, points );
					break;
				}
				var indices = mesh.Indices.ToArray();
				if ( matrix.GetDeterminant() >= 0 ) Flip( indices );
				body.AddMesh( points, Array.ConvertAll( indices, i => (uint)i ), default );
				break;
		}
	}

	const int DetailedHull = 32;

	/// <summary>Hulls are made around their own centre, because they lose accuracy far from the origin.</summary>
	static void AddHull( PhysicsBodyBuilder body, Vector3[] points )
	{
		var bounds = BBox.FromPoints( points );
		// Flat shapes have no volume.
		if ( Math.Min( bounds.Size.x, Math.Min( bounds.Size.y, bounds.Size.z ) ) < 0.05f )
			points = [.. points.Select( p => p - 0.05f ), .. points.Select( p => p + 0.05f )];
		// Physics leaves out hulls that are too detailed.
		PhysicsBodyBuilder.HullSimplify? simplify = points.Length <= DetailedHull ? null
			: new() { Method = PhysicsBodyBuilder.SimplifyMethod.IVR, AngleTolerance = 5, DistanceTolerance = 0.1f, MaxFaces = 64, MaxEdges = 96, MaxVerts = 48 };
		body.AddHull( Array.ConvertAll( points, p => p - bounds.Center ), new Transform( bounds.Center ), simplify );
	}
}
