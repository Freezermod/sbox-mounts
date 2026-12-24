using Sandbox;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityMount.Formats;
using NMatrix = System.Numerics.Matrix4x4;
using NQuaternion = System.Numerics.Quaternion;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;
using NVector4 = System.Numerics.Vector4;

namespace UnityMount.Resources;

internal static class UnityCoordinates
{
	// Give the wider s&box controller a little extra clearance in Unity interiors.
	public const float UnitsPerMeter = 39.37008f * 1.05f;

	public static Vector3 Direction( NVector3 value ) => new( value.Z, -value.X, value.Y );
	public static Vector3 Position( NVector3 value ) => Direction( value ) * UnitsPerMeter;
	public static Rotation Orientation( NQuaternion value ) => new( -value.Z, value.X, -value.Y, value.W );
	public static NQuaternion Euler( NVector3 degrees )
	{
		var radians = degrees * (MathF.PI / 180);
		return NQuaternion.CreateFromAxisAngle( NVector3.UnitY, radians.Y ) *
			NQuaternion.CreateFromAxisAngle( NVector3.UnitX, radians.X ) *
			NQuaternion.CreateFromAxisAngle( NVector3.UnitZ, radians.Z );
	}

	public static Vector3 Size( NVector3 value ) => new Vector3( value.Z, value.X, value.Y ) * UnitsPerMeter;
}

internal sealed class UnityGeometry
{
	[StructLayout( LayoutKind.Sequential )]
	struct MapVertex
	{
		[VertexLayout.Position] public Vector3 Position;
		[VertexLayout.Normal] public Vector3 Normal;
		[VertexLayout.Tangent] public Vector4 Tangent;
		[VertexLayout.TexCoord] public Vector4 TextureUv;
		[VertexLayout.TexCoord] public Vector4 LightmapUv;
		[VertexLayout.Color] public Color32 Color;
	}

	sealed class Surface( Material material )
	{
		public Material Material { get; } = material;
		public List<MapVertex> Vertices { get; } = [];
		public List<int> Indices { get; } = [];
	}

	readonly Dictionary<Material, Surface> surfaces = [];
	readonly List<Vector3> collisionVertices = [];
	readonly List<int> collisionIndices = [];
	readonly List<RoundCollider> roundColliders = [];
	readonly List<(Vector3 HalfSize, Vector3 Center, Rotation Rotation)> boxColliders = [];
	readonly List<byte> triangleSurfaces = [];
	readonly List<string> physicsSurfaces = [];
	string roundSurface;
	string terrainSurface;

	public void AddRibbon( Material material, NVector3[] points, float width, NVector2 scale )
	{
		if ( !surfaces.TryGetValue( material, out var surface ) ) surfaces.Add( material, surface = new( material ) );
		var distance = 0f;
		for ( var i = 0; i < points.Length; i++ )
		{
			if ( i > 0 ) distance += NVector3.Distance( points[i], points[i - 1] );
			var tangent = UnityCoordinates.Direction( points[Math.Min( i + 1, points.Length - 1 )] - points[Math.Max( i - 1, 0 )] ).Normal;
			var normal = Vector3.Cross( tangent, Math.Abs( tangent.z ) < 0.99f ? Vector3.Up : Vector3.Left ).Normal;
			var across = Vector3.Cross( normal, tangent );
			var start = surface.Vertices.Count;
			for ( var side = 0; side < 2; side++ )
				surface.Vertices.Add( new MapVertex
				{
					Position = UnityCoordinates.Position( points[i] ) + across * ((side - 0.5f) * width * UnityCoordinates.UnitsPerMeter),
					Normal = normal, Tangent = new Vector4( tangent, 1 ), Color = Color.White,
					TextureUv = new( distance * scale.X, (1 - side) * scale.Y, 0, 0 )
				} );
			if ( i > 0 ) surface.Indices.AddRange( [start - 2, start, start + 1, start - 2, start + 1, start - 1] );
		}
	}

	public void AddVolume( Material material, Vector3 center, Vector3 half )
	{
		var surface = new Surface( material );
		surfaces.Add( material, surface );
		foreach ( var normal in new[] { Vector3.Forward, Vector3.Backward, Vector3.Left, Vector3.Right, Vector3.Up, Vector3.Down } )
		{
			var tangent = normal.z == 0 ? Vector3.Up : Vector3.Left;
			var bitangent = Vector3.Cross( normal, tangent );
			var i = surface.Vertices.Count;
			foreach ( var corner in new[] { -tangent - bitangent, tangent - bitangent, tangent + bitangent, bitangent - tangent } )
				surface.Vertices.Add( new MapVertex
				{
					Position = center + (normal + corner) * half,
					Normal = normal, Tangent = new Vector4( tangent, 1 ), Color = Color.White
				} );
			surface.Indices.AddRange( [i, i + 1, i + 2, i, i + 2, i + 3] );
		}
	}

	byte SurfaceIndex( string name )
	{
		var index = physicsSurfaces.IndexOf( name );
		if ( index >= 0 ) return (byte)index;
		physicsSurfaces.Add( name );
		return checked((byte)(physicsSurfaces.Count - 1));
	}

	public readonly record struct RoundCollider( Vector3 Start, Vector3 End, float Radius )
	{
		public void AddTo( ModelBuilder builder )
		{
			if ( Start == End ) builder.AddCollisionSphere( Radius, Start );
			else builder.AddCollisionCapsule( Start, End, Radius );
		}
	}

	static readonly int[] boxIndices = [0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5];

	public (float Bottom, float Top) VerticalRange( Rotation rotation )
	{
		float bottom = float.MaxValue, top = float.MinValue;
		foreach ( var surface in surfaces.Values )
		foreach ( var vertex in surface.Vertices )
		{
			var z = (rotation * vertex.Position).z;
			bottom = Math.Min( bottom, z );
			top = Math.Max( top, z );
		}
		return (bottom, top);
	}

	public int ShadowOverlap( Vector3 center, float radius )
	{
		var count = 0;
		foreach ( var surface in surfaces.Values )
		foreach ( var vertex in surface.Vertices )
		{
			var delta = vertex.Position - center;
			if ( Math.Abs( delta.x ) <= radius && Math.Abs( delta.y ) <= radius && Math.Abs( delta.z ) <= radius )
				count++;
		}
		return count;
	}

	public void AddCover( PrecipitationCover cover )
	{
		foreach ( var surface in surfaces.Values )
		{
			if ( surface.Material.GetFeature( "F_ALPHA_TEST" ) != 0 || surface.Material.GetFeature( "F_TRANSLUCENT" ) != 0 ) continue;
			var indices = surface.Indices;
			var vertices = surface.Vertices;
			for ( int i = 0; i + 2 < indices.Count; i += 3 )
				cover.Add( vertices[indices[i]].Position, vertices[indices[i + 1]].Position, vertices[indices[i + 2]].Position );
		}
	}

	internal const float MaxBend = 0.22f * UnityCoordinates.UnitsPerMeter;
	public bool HasWind { get; private set; }

	public bool HasGeometry => surfaces.Count > 0 || collisionIndices.Count > 0 || roundColliders.Count > 0 || boxColliders.Count > 0;

	public void AddVisual( UnityMesh mesh, UnityMesh.Part part, Material material, NMatrix transform, NVector4 lightmapUv, NVector2 offset = default, bool batched = false )
		=> AddVisual( mesh, mesh.Triangles( part ), material, transform, lightmapUv, offset, batched );

	public void AddVisual( UnityMesh mesh, ReadOnlySpan<int> indices, Material material, NMatrix transform, NVector4 lightmapUv, NVector2 offset = default, bool batched = false, float groundProjection = 0 )
	{
		if ( indices.Length == 0 || !NMatrix.Invert( transform, out var inverse ) ) return;
		// Inverse-transpose scales valid normals down on large instances.
		// A magnitude cutoff here can discard only some vertices of a
		// smooth surface as quantized normals straddle the threshold.
		static Vector3 Unit( Vector3 v, Vector3 fallback )
		{
			var length = v.Length;
			return length > 0 && float.IsFinite( length ) ? v / length : fallback;
		}

		var normalMatrix = NMatrix.Transpose( inverse );
		var mirrored = transform.GetDeterminant() < 0;
		if ( !surfaces.TryGetValue( material, out var surface ) ) surfaces.Add( material, surface = new( material ) );

		// Bake a root-to-tip weight before geometry is merged into world cells.
		// The surface shader leaves vertex colour unused except for wind.
		var wind = material.GetFeature( "F_UNITY_WIND" ) != 0;
		float bottom = float.MaxValue, top = float.MinValue;
		if ( wind )
		{
			HasWind = true;
			// Branches and leaves in separate submeshes share the same root.
			// Static batches instead use only the current renderer's triangles.
			var shared = mesh.Parts.Length > 1 && !batched;
			var count = shared ? mesh.Positions.Length : indices.Length;
			for ( var i = 0; i < count; i++ )
			{
				var y = NVector3.Transform( mesh.Positions[shared ? i : indices[i]], transform ).Y;
				bottom = Math.Min( bottom, y );
				top = Math.Max( top, y );
			}
		}
		var height = wind ? Math.Max( top - bottom, 0.001f ) : 1;
		var flexibility = wind ? Math.Min( 1, 0.4f * MathF.Sqrt( height ) ) : 0;
		var uvs = mesh.TextureUvs( (int)material.GetVector4( "g_flUnityUvSet" ).x );
		// A mesh without UV1 uses its primary unwrap for the baked atlas.
		var bakedUvs = mesh.TextureUvs( 1 );
		var remap = new Dictionary<int, int>();
		foreach ( var index in indices )
		{
			if ( !remap.TryGetValue( index, out var next ) )
			{
				remap[index] = next = surface.Vertices.Count;
				var normal = UnityCoordinates.Direction( NVector3.TransformNormal( mesh.Normals[index], normalMatrix ) );
				var tangent = mesh.Tangents[index];
				var tangentDirection = UnityCoordinates.Direction( NVector3.TransformNormal( new( tangent.X, tangent.Y, tangent.Z ), transform ) );
				var uv = uvs[index] + offset;
				var baked = bakedUvs[index];
				var paint = mesh.Paint?[index] ?? NVector4.Zero;
				var position = NVector3.Transform( mesh.Positions[index], transform );
				if ( groundProjection > 0 ) uv = new( position.X * groundProjection, position.Z * groundProjection );
				if ( wind )
				{
					var fraction = (position.Y - bottom) / height;
					paint.X = flexibility * fraction * fraction;
				}
				surface.Vertices.Add( new MapVertex
				{
					Position = UnityCoordinates.Position( position ),
					Normal = Unit( normal, Vector3.Up ),
					Tangent = new( Unit( tangentDirection, Vector3.Forward ),
						(tangent.W < 0 ? 1 : -1) * (mirrored ? -1 : 1) ),
					TextureUv = new( uv.X, uv.Y, 0, 0 ),
					LightmapUv = new( baked.X * lightmapUv.X + lightmapUv.Z, baked.Y * lightmapUv.Y + lightmapUv.W, 0, 0 ),
					Color = new( (byte)MathF.Round( paint.X * 255 ), (byte)MathF.Round( paint.Y * 255 ),
						(byte)MathF.Round( paint.Z * 255 ), (byte)MathF.Round( paint.W * 255 ) )
				} );
			}
			surface.Indices.Add( next );
		}
		if ( !mirrored )
			for ( var i = surface.Indices.Count - indices.Length; i < surface.Indices.Count; i += 3 )
				(surface.Indices[i + 1], surface.Indices[i + 2]) = (surface.Indices[i + 2], surface.Indices[i + 1]);
	}

	public void AddTerrain( UnityTerrain terrain, Material material, NVector3 origin,
		int startX, int startZ, int endX, int endZ, int step, bool solid, string[] layers )
	{
		var remap = new Dictionary<(int X, int Z), int>();

		// TerrainData defines the heightfield in world units, anchored at the Terrain's position.
		Vector3 Position( int x, int z ) => UnityCoordinates.Position(
			origin + new NVector3( x * terrain.Scale.X, terrain.Height( x, z ), z * terrain.Scale.Z ) );

		int Vertex( Surface surface, int x, int z )
		{
			if ( remap.TryGetValue( (x, z), out var index ) ) return index;
			remap[(x, z)] = index = surface.Vertices.Count;
			var left = Math.Max( x - 1, 0 );
			var right = Math.Min( x + 1, terrain.Resolution - 1 );
			var back = Math.Max( z - 1, 0 );
			var front = Math.Min( z + 1, terrain.Resolution - 1 );
			var slopeX = (terrain.Height( left, z ) - terrain.Height( right, z )) / ((right - left) * terrain.Scale.X);
			var slopeZ = (terrain.Height( x, back ) - terrain.Height( x, front )) / ((front - back) * terrain.Scale.Z);
			var normal = UnityCoordinates.Direction( new( slopeX, 1, slopeZ ) ).Normal;
			surface.Vertices.Add( new()
			{
				Position = Position( x, z ),
				Normal = normal,
				// UVs increase along Unity +X and +Z. After the handedness
				// change, cross(normal, tangent) points along increasing V.
				Tangent = new( UnityCoordinates.Direction( new( 1, -slopeX, 0 ) ).Normal, 1 ),
				TextureUv = new( x * terrain.Scale.X, z * terrain.Scale.Z, 0, 0 ),
				LightmapUv = new( x / (float)(terrain.Resolution - 1), z / (float)(terrain.Resolution - 1), 0, 0 ),
				Color = Color32.White
			} );
			return index;
		}

		var collisionOffset = collisionVertices.Count;
		var rowWidth = (endX - startX) / step + 1;
		var layerUse = solid ? new int[layers.Length] : null;
		if ( solid )
			for ( var z = startZ; z <= endZ; z += step )
				for ( var x = startX; x <= endX; x += step )
					collisionVertices.Add( Position( x, z ) );

		for ( var z = startZ; z < endZ; z += step )
		for ( var x = startX; x < endX; x += step )
		{
			if ( !terrain.IsSolid( x, z ) ) continue;
			if ( !surfaces.TryGetValue( material, out var surface ) ) surfaces.Add( material, surface = new( material ) );

			var a = Vertex( surface, x, z );
			var b = Vertex( surface, x + step, z );
			var c = Vertex( surface, x, z + step );
			var d = Vertex( surface, x + step, z + step );
			AddTerrainQuad( surface.Indices, a, b, c, d );
			if ( solid )
			{
				var first = collisionOffset + (z - startZ) / step * rowWidth + (x - startX) / step;
				AddTerrainQuad( collisionIndices, first, first + 1, first + rowWidth, first + rowWidth + 1 );
				var layer = terrain.DominantLayer( x + step * 0.5f, z + step * 0.5f );
				if ( layer < layers.Length ) layerUse[layer]++;
				var index = SurfaceIndex( layer < layers.Length ? layers[layer] : "dirt" );
				triangleSurfaces.Add( index );
				triangleSurfaces.Add( index );
			}
		}
		// Some convex traces report the shape surface even on a painted patch.
		if ( layerUse is { Length: > 0 } )
		{
			var dominant = 0;
			for ( var i = 1; i < layerUse.Length; i++ )
				if ( layerUse[i] > layerUse[dominant] ) dominant = i;
			terrainSurface = layers[dominant];
		}
	}

	static void AddTerrainQuad( List<int> indices, int a, int b, int c, int d )
	{
		indices.Add( a );
		indices.Add( b );
		indices.Add( c );
		indices.Add( b );
		indices.Add( d );
		indices.Add( c );
	}

	public void AddMeshCollision( UnityMesh mesh, NMatrix transform, string surface )
	{
		var first = collisionVertices.Count;
		foreach ( var position in mesh.Positions )
			collisionVertices.Add( UnityCoordinates.Position( NVector3.Transform( position, transform ) ) );

		var flip = transform.GetDeterminant() >= 0;
		foreach ( var part in mesh.Parts )
			AddCollisionTriangles( mesh.Triangles( part ), first, flip, SurfaceIndex( surface ) );
	}

	public void AddBoxCollision( NVector3 center, NVector3 size, NMatrix transform, string surface, bool primitive = false )
	{
		if ( !float.IsFinite( size.LengthSquared() ) || size == NVector3.Zero ) return;
		size = NVector3.Abs( size );
		var x = UnityCoordinates.Position( NVector3.TransformNormal( NVector3.UnitZ, transform ) );
		var y = UnityCoordinates.Position( NVector3.TransformNormal( -NVector3.UnitX, transform ) );
		var z = UnityCoordinates.Position( NVector3.TransformNormal( NVector3.UnitY, transform ) );
		var dimensions = new Vector3( x.Length * size.Z, y.Length * size.X, z.Length * size.Y );
		if ( (primitive || Math.Min( dimensions.x, Math.Min( dimensions.y, dimensions.z ) ) < 3) &&
			x.LengthSquared > 0 && y.LengthSquared > 0 && z.LengthSquared > 0 &&
			Math.Abs( Vector3.Dot( x.Normal, y.Normal ) ) < 0.001f &&
			Math.Abs( Vector3.Dot( x.Normal, z.Normal ) ) < 0.001f &&
			Math.Abs( Vector3.Dot( y.Normal, z.Normal ) ) < 0.001f )
		{
			// Unity ships zero-width boxes on some walls. Preserve them as solid
			// primitives so thin gates and panels also block sweeps from both sides.
			var rotation = Rotation.LookAt( x.Normal, z.Normal );
			boxColliders.Add( (Vector3.Max( dimensions * 0.5f, new Vector3( 0.125f ) ),
				UnityCoordinates.Position( NVector3.Transform( center, transform ) ), rotation) );
			SurfaceIndex( surface );
			return;
		}
		if ( size.X == 0 || size.Y == 0 || size.Z == 0 ) return;
		var first = collisionVertices.Count;
		for ( var i = 0; i < 8; i++ )
			collisionVertices.Add( BoxCorner( center, size, transform, i ) );
		AddCollisionTriangles( boxIndices, first, transform.GetDeterminant() >= 0, SurfaceIndex( surface ) );
	}

	public static Vector3 BoxCorner( NVector3 center, NVector3 size, NMatrix transform, int index )
	{
		var corner = new NVector3( (index & 1) == 0 ? -0.5f : 0.5f, (index & 2) == 0 ? -0.5f : 0.5f, (index & 4) == 0 ? -0.5f : 0.5f );
		return UnityCoordinates.Position( NVector3.Transform( center + size * corner, transform ) );
	}

	public void AddRoundCollision( UnityScene.Collider collider, NMatrix transform, string surface )
	{
		if ( GetRoundCollider( collider, transform ) is not { } round ) return;
		// Analytic primitives share a body surface. Mixed cells use the body's fallback.
		roundSurface = roundSurface == null || roundSurface == surface ? surface : "";
		roundColliders.Add( round );
	}

	public static RoundCollider? GetRoundCollider( UnityScene.Collider collider, NMatrix transform )
	{
		var x = UnityCoordinates.Direction( NVector3.TransformNormal( NVector3.UnitX, transform ) );
		var y = UnityCoordinates.Direction( NVector3.TransformNormal( NVector3.UnitY, transform ) );
		var z = UnityCoordinates.Direction( NVector3.TransformNormal( NVector3.UnitZ, transform ) );
		var center = UnityCoordinates.Position( NVector3.Transform( collider.Center, transform ) );
		var (axis, radialScale) = collider.Kind == UnityClass.SphereCollider
			? (Vector3.Zero, Math.Max( x.Length, Math.Max( y.Length, z.Length ) ))
			: collider.Axis switch
			{
				0 => (x, Math.Max( y.Length, z.Length )),
				2 => (z, Math.Max( x.Length, y.Length )),
				_ => (y, Math.Max( x.Length, z.Length ))
			};
		var radius = collider.Radius * radialScale * UnityCoordinates.UnitsPerMeter;
		if ( !float.IsFinite( radius ) || radius <= 0 ) return null;

		var segment = collider.Height * axis.Length * UnityCoordinates.UnitsPerMeter * 0.5f - radius;
		if ( !(segment > 0.001f) ) return new RoundCollider( center, center, radius );
		var offset = axis.Normal * segment;
		return new RoundCollider( center - offset, center + offset, radius );
	}

	void AddCollisionTriangles( int[] indices, int first, bool flip, byte surface )
	{
		for ( var i = 0; i < indices.Length; i += 3 )
		{
			triangleSurfaces.Add( surface );
			collisionIndices.Add( first + indices[i] );
			collisionIndices.Add( first + indices[i + (flip ? 2 : 1)] );
			collisionIndices.Add( first + indices[i + (flip ? 1 : 2)] );
		}
	}

	public Model Build( string path, bool collisionBox = false, Func<ModelBuilder, bool> buildPhysics = null, string fallbackSurface = null )
	{
		var builder = Model.Builder.WithName( path );
		var useFallback = buildPhysics?.Invoke( builder ) == false;
		BBox? bounds = null;
		foreach ( var (_, surface) in surfaces )
		{
			var vertices = surface.Vertices;
			var limits = new BBox( vertices[0].Position, vertices[0].Position );
			foreach ( var vertex in vertices ) limits = limits.AddPoint( vertex.Position );
			bounds = bounds?.AddBBox( limits ) ?? limits;
			if ( HasWind && surface.Material.GetFeature( "F_UNITY_WIND" ) != 0 )
				limits = limits.Grow( MaxBend * 2.1f );
			var mesh = new Mesh( surface.Material ) { Bounds = limits };
			mesh.CreateVertexBuffer( vertices.Count, vertices );
			mesh.CreateIndexBuffer( surface.Indices.Count, surface.Indices );
			builder.AddMesh( mesh );
		}
		if ( bounds is { } box )
		{
			builder.WithViewBounds( HasWind ? box.Grow( MaxBend * 2.1f ) : box );
			if ( collisionBox ) builder.AddCollisionBox( Vector3.Max( box.Size * 0.5f, Vector3.One ), box.Center );
			else if ( useFallback ) builder.AddCollisionBox( Vector3.Max( box.Size * 0.5f, new Vector3( 0.25f ) ), box.Center );
		}
		if ( collisionIndices.Count > 0 || roundSurface != null || boxColliders.Count > 0 )
		{
			var surface = roundSurface;
			if ( string.IsNullOrEmpty( surface ) )
				surface = physicsSurfaces.Count == 1 ? physicsSurfaces[0] : terrainSurface ?? fallbackSurface ?? "default";
			builder.WithSurface( Sandbox.Surface.FindByName( surface ) is null ? "default" : surface );
		}
		if ( collisionIndices.Count > 0 )
		{
			foreach ( var name in physicsSurfaces ) builder.AddSurface( Sandbox.Surface.FindByName( name ) );
			builder.AddCollisionMesh( collisionVertices, collisionIndices, triangleSurfaces );
		}
		foreach ( var round in roundColliders ) round.AddTo( builder );
		foreach ( var shape in boxColliders ) builder.AddCollisionBox( shape.HalfSize, shape.Center, shape.Rotation );
		return builder.Create();
	}
}
