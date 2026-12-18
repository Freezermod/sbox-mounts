using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace BeamNG;

internal sealed class TerrainData( int size, ushort[] heights, byte[] layers, string[] materialNames )
{
	const int PatchSize = 64;
	const byte Hole = 255;
	public int Size => size;
	public string[] MaterialNames => materialNames;
	public ReadOnlySpan<byte> Layers => layers;

	public static TerrainData Read( ZipArchiveEntry entry )
	{
		using var reader = new BinaryReader( entry.Open() );
		var version = reader.ReadByte();
		if ( version is not (7 or 8 or 9) ) throw new InvalidDataException( $"Unsupported BeamNG.drive terrain version {version}." );
		var size = reader.ReadInt32();
		if ( size is < 2 or > 8192 || (size & (size - 1)) != 0 || entry.Length < 5L + 3L * size * size )
			throw new InvalidDataException( $"Invalid BeamNG.drive terrain grid size {size}." );
		var count = size * size;
		var heights = new ushort[count];
		var samples = reader.ReadBytes( 2 * count );
		if ( samples.Length != 2 * count ) throw new EndOfStreamException();
		for ( int i = 0; i < count; i++ ) heights[i] = (ushort)(samples[2 * i] | samples[2 * i + 1] << 8);
		var layers = reader.ReadBytes( count );
		if ( layers.Length != count ) throw new EndOfStreamException();
		var materialCount = reader.ReadInt32();
		if ( materialCount is < 0 or > 254 ) throw new InvalidDataException( "Invalid BeamNG.drive terrain material count." );
		var names = new string[materialCount];
		for ( int i = 0; i < names.Length; i++ )
		{
			var length = reader.ReadByte();
			var bytes = reader.ReadBytes( length );
			if ( bytes.Length != length ) throw new EndOfStreamException();
			names[i] = System.Text.Encoding.UTF8.GetString( bytes );
		}
		return new( size, heights, layers, names );
	}

	public TerrainData Reduce( int maximumSize )
	{
		if ( size <= maximumSize ) return this;
		var stride = size / maximumSize;
		var coarseHeights = new ushort[maximumSize * maximumSize];
		var coarseLayers = new byte[coarseHeights.Length];
		for ( int y = 0; y < maximumSize; y++ )
		for ( int x = 0; x < maximumSize; x++ )
		{
			var start = y * stride * size + x * stride;
			var index = y * maximumSize + x;
			coarseHeights[index] = heights[start];
			coarseLayers[index] = layers[start];
			for ( int row = 0; row < stride; row++ )
				if ( layers.AsSpan( start + row * size, stride ).Contains( Hole ) ) coarseLayers[index] = Hole;
		}
		return new( maximumSize, coarseHeights, coarseLayers, materialNames );
	}

	public bool Sample( float x, float y, float maxHeight, out float height, out byte layer, out Vector3 normal )
	{
		height = 0;
		normal = Vector3.Up;
		layer = Hole;
		if ( x < 0 || y < 0 || x >= size || y >= size ) return false;
		var ix = (int)x;
		var iy = (int)y;
		layer = layers[iy * size + ix];
		if ( layer == Hole ) return false;
		var fx = x - ix;
		var fy = y - iy;
		var a = Height( ix, iy );
		var b = Height( ix + 1, iy );
		var c = Height( ix, iy + 1 );
		var d = Height( ix + 1, iy + 1 );
		int dx, dy, origin;
		if ( ((ix ^ iy) & 1) == 0 )
		{
			origin = a;
			(dx, dy) = fx > fy ? (b - a, d - b) : (d - c, c - a);
		}
		else if ( fx + fy < 1 ) (origin, dx, dy) = (a, b - a, c - a);
		else (origin, dx, dy) = (b + c - d, d - c, d - b);
		var scale = maxHeight / 65536f;
		height = (origin + dx * fx + dy * fy) * scale;
		normal = new Vector3( -dx * scale, -dy * scale, 1 );
		return true;
	}

	public IEnumerable<(Vector3 Offset, Model Model)> Build( string path, Material material, Surface[] surfaces, float squareSize, float maxHeight,
		Dictionary<string, PropStreaming.Variants> streaming )
	{
		if ( squareSize <= 0 || maxHeight <= 0 ) throw new InvalidDataException( "Invalid BeamNG.drive terrain dimensions." );
		var spacing = squareSize * LevelData.UnitsPerMeter;
		var heightScale = maxHeight * LevelData.UnitsPerMeter / 65536f;
		for ( int startY = 0; startY < size; startY += PatchSize )
		for ( int startX = 0; startX < size; startX += PatchSize )
		{
			var width = Math.Min( PatchSize, size - startX );
			var depth = Math.Min( PatchSize, size - startY );
			var row = width + 1;
			var vertices = new Vertex[row * (depth + 1)];
			var positions = new Vector3[vertices.Length];
			var indices = new List<int>( width * depth * 6 );
			var faceLayers = new List<byte>( width * depth * 2 );
			for ( int y = 0; y <= depth; y++ )
			for ( int x = 0; x <= width; x++ )
			{
				var gx = startX + x;
				var gy = startY + y;
				var left = Math.Max( 0, gx - 1 );
				var right = Math.Min( size, gx + 1 );
				var down = Math.Max( 0, gy - 1 );
				var up = Math.Min( size, gy + 1 );
				var dx = (Height( right, gy ) - Height( left, gy )) * heightScale / ((right - left) * spacing);
				var dy = (Height( gx, up ) - Height( gx, down )) * heightScale / ((up - down) * spacing);
				var i = y * row + x;
				var position = positions[i] = new( x * spacing, y * spacing, Height( gx, gy ) * heightScale );
				vertices[i] = new Vertex( position, new Vector3( -dx, -dy, 1 ).Normal, new Vector4( new Vector3( 1, 0, dx ).Normal, -1 ),
					new Vector4( gx / (float)size, 1f - gy / (float)size, 0, 0 ) );
				if ( x == width || y == depth || layers[gy * size + gx] == Hole ) continue;
				var layer = layers[gy * size + gx];
				faceLayers.Add( layer );
				faceLayers.Add( layer );

				// Split each square along the same alternating diagonals as the heightfield.
				var b = i + 1;
				var c = i + row;
				var d = c + 1;
				if ( ((gx ^ gy) & 1) == 0 )
				{
					indices.Add( i ); indices.Add( d ); indices.Add( c );
					indices.Add( i ); indices.Add( b ); indices.Add( d );
				}
				else
				{
					indices.Add( i ); indices.Add( b ); indices.Add( c );
					indices.Add( b ); indices.Add( d ); indices.Add( c );
				}
			}
			if ( indices.Count == 0 ) continue;
			var triangles = indices.ToArray();
			var bounds = BBox.FromPoints( positions );
			var name = $"{path}/{startX}_{startY}";
			var builder = Model.Builder.WithName( $"{name}.vmdl" ).WithViewBounds( bounds );
			var canReduce = width % 4 == 0 && depth % 4 == 0 && triangles.Length == width * depth * 6;
			if ( canReduce )
			{
				// Keep full collision and matching boundary vertices at all distances.
				// Only upload the dense interior when the patch approaches the camera.
				builder.AddMesh( CoarseMesh( material, bounds, vertices, width, depth, 4 ) );
				streaming.Add( $"{name}.vmdl", new( Detail( 1 ), Detail( 2 ), 400, 680 ) );
				PropStreaming.Detail Detail( int step ) => new( () =>
					Model.Builder.WithName( $"{name}_{step}.vmdl" ).WithViewBounds( bounds )
						.AddMesh( step == 1 ? CreateMesh( material, bounds, vertices, triangles )
							: CoarseMesh( material, bounds, vertices, width, depth, step ) ).Create() );
			}
			else builder.AddMesh( CreateMesh( material, bounds, vertices, triangles ) );

			if ( surfaces.Length > 0 )
			{
				foreach ( var surface in surfaces ) builder.AddSurface( surface );
				for ( int i = 0; i < faceLayers.Count; i++ )
					if ( faceLayers[i] >= surfaces.Length ) faceLayers[i] = 0;
				builder.AddCollisionMesh( positions, triangles, faceLayers.ToArray() );
			}
			else builder.AddCollisionMesh( positions, triangles );
			yield return (new Vector3( startX * spacing, startY * spacing, 0 ), builder.Create());
		}
	}

	int Height( int x, int y ) => heights[Math.Min( size - 1, y ) * size + Math.Min( size - 1, x )];

	static Mesh CreateMesh( Material material, BBox bounds, Vertex[] vertices, int[] indices )
	{
		var mesh = new Mesh( material ) { Bounds = bounds };
		mesh.CreateVertexBuffer( vertices.Length, vertices );
		mesh.CreateIndexBuffer( indices.Length, indices );
		return mesh;
	}

	static Mesh CoarseMesh( Material material, BBox bounds, Vertex[] source, int width, int depth, int step )
	{
		var remap = new int[source.Length];
		Array.Fill( remap, -1 );
		var vertices = new List<Vertex>();
		var indices = new List<int>();
		for ( int y = 0; y < depth; y += step )
		for ( int x = 0; x < width; x += step )
		{
			var a = Vertex( x, y );
			var b = Vertex( x + step, y );
			var c = Vertex( x + step, y + step );
			var d = Vertex( x, y + step );
			if ( x > 0 && y > 0 && x + step < width && y + step < depth )
			{
				indices.AddRange( [a, b, c, a, c, d] );
				continue;
			}
			// Preserve all border vertices so adjacent patches can select different LODs without cracking.
			var center = Vertex( x + step / 2, y + step / 2 );
			var previous = a;
			Edge( x, y, 1, 0, y == 0, b );
			Edge( x + step, y, 0, 1, x + step == width, c );
			Edge( x + step, y + step, -1, 0, y + step == depth, d );
			Edge( x, y + step, 0, -1, x == 0, a );

			void Edge( int ex, int ey, int dx, int dy, bool boundary, int last )
			{
				if ( boundary )
				{
					for ( int i = 1; i < step; i++ )
					{
						var current = Vertex( ex + i * dx, ey + i * dy );
						indices.AddRange( [center, previous, current] );
						previous = current;
					}
				}
				indices.AddRange( [center, previous, last] );
				previous = last;
			}
		}
		return CreateMesh( material, bounds, vertices.ToArray(), indices.ToArray() );

		int Vertex( int x, int y )
		{
			var index = y * (width + 1) + x;
			if ( remap[index] >= 0 ) return remap[index];
			remap[index] = vertices.Count;
			vertices.Add( source[index] );
			return remap[index];
		}
	}
}

internal sealed record TerrainSurface( TerrainData Data, Transform Pose, float Spacing, float MaxHeight )
{
	public bool Project( Vector3 point, out Vector3 result, out Vector3 normal )
	{
		var local = Pose.PointToLocal( point );
		var grid = local / (Spacing * LevelData.UnitsPerMeter);
		return At( grid.x, grid.y, out result, out normal, out _ );
	}

	public bool At( float x, float y, out Vector3 point, out Vector3 normal, out byte layer )
	{
		point = default;
		normal = Vector3.Up;
		if ( !Data.Sample( x, y, MaxHeight, out var height, out layer, out var slope ) ) return false;
		point = Pose.PointToWorld( new Vector3( x * Spacing, y * Spacing, height ) * LevelData.UnitsPerMeter );
		normal = Pose.Rotation * new Vector3( slope.x / Spacing, slope.y / Spacing, 1 ).Normal;
		return true;
	}
}
