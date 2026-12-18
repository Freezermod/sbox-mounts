using System.Buffers.Binary;
using System.Numerics;

namespace Unity;

/// <summary>A mesh asset in Unity's own space. Vertex attributes that the mesh doesn't have are null.</summary>
internal sealed class MeshData
{
	public readonly record struct SubMesh( int FirstIndex, int IndexCount, int FirstVertex, int VertexCount );

	public readonly record struct BlendDelta( int Vertex, Vector3 Position, Vector3 Normal );

	public sealed record BlendShape( string Name, ReadOnlyMemory<BlendDelta> Deltas );

	/// <summary>Up to four bones that move a vertex, strongest first.</summary>
	public readonly record struct Skin( int Bone0, int Bone1, int Bone2, int Bone3, Vector4 Weights );

	enum Channel
	{
		Position,
		Normal,
		Tangent,
		Color,
		TexCoord0,
		BlendWeight = 12,
		BlendIndices = 13
	}

	readonly record struct ChannelInfo( int Stream, int Offset, int Format, int Dimension )
	{
		public int Size => Dimension * ComponentSize( Format );
	}

	public string Name { get; }
	public SubMesh[] SubMeshes { get; }
	public BlendShape[] BlendShapes { get; }
	public Matrix4x4[] BindPoses { get; }

	public int VertexCount { get; }
	public Vector3[] Positions { get; }
	public Vector3[] Normals { get; }
	public Vector4[] Tangents { get; }
	public Color32[] Colors { get; }
	public Vector2[] TexCoords { get; }
	public Skin[] Skins { get; }

	/// <summary>Triangle list that indexes the whole vertex buffer.</summary>
	public int[] Indices { get; }

	public MeshData( UnityData game, ObjectRef asset )
	{
		var reader = asset.Open();
		Name = reader.String();

		var subMeshes = reader.Array( () =>
		{
			var (firstByte, indexCount, topology, baseVertex) = (reader.Int32(), reader.Int32(), reader.Int32(), reader.Int32());
			var (firstVertex, vertexCount) = (reader.Int32(), reader.Int32());
			reader.Skip( 24 ); // bounds
			return (firstByte, indexCount, topology, baseVertex, firstVertex, vertexCount);
		} );
		BlendShapes = ReadBlendShapes( reader );
		BindPoses = reader.Array( () => Space.ReadBindPose( reader ) );
		reader.SkipArray( 4 ); // bone name hashes
		reader.Skip( 4 ); // root bone
		reader.SkipArray( 24 ); // bone bounds
		reader.SkipArray( 4 ); // bone weights past the fourth
		reader.Skip( 4 ); // compression, access flags
		bool wideIndices = reader.Int32() != 0;
		var indexData = reader.Bytes();

		VertexCount = reader.Int32();
		var channels = reader.Array( () => new ChannelInfo( reader.Byte(), reader.Byte(), reader.Byte(), reader.Byte() & 15 ) );
		var vertexData = reader.Bytes();

		var vertices = new PackedBits( reader, true );
		var uvs = new PackedBits( reader, true );
		var normals = new PackedBits( reader, true );
		var tangents = new PackedBits( reader, true );
		var weights = new PackedBits( reader, false );
		var normalSigns = new PackedBits( reader, false );
		var tangentSigns = new PackedBits( reader, false );
		var colors = new PackedBits( reader, true );
		var boneIndices = new PackedBits( reader, false );
		var triangles = new PackedBits( reader, false );
		uint uvInfo = reader.UInt32();

		reader.Skip( 24 + 4 ); // bounds, usage
		if ( asset.File.Fields.HasCookingOptions ) reader.Skip( 4 );
		reader.SkipBytes(); // cooked convex collision
		reader.SkipBytes(); // cooked triangle collision
		reader.Skip( 8 ); // metrics
		long offset = reader.Int64();
		int size = reader.Int32();
		var source = reader.String();
		if ( size > 0 ) vertexData = game.Read( source, offset, size );

		if ( vertices.Count > 0 )
		{
			VertexCount = vertices.Count / 3;
			Positions = new Vector3[VertexCount];
			for ( int i = 0; i < VertexCount; i++ )
				Positions[i] = new( vertices.Float( i * 3 ), vertices.Float( i * 3 + 1 ), vertices.Float( i * 3 + 2 ) );
			Normals = UnpackNormals( normals, normalSigns );
			Tangents = UnpackTangents( tangents, tangentSigns );
			Colors = UnpackColors( colors );
			TexCoords = UnpackTexCoords( uvs, uvInfo );
			Skins = UnpackSkins( weights, boneIndices );
		}
		else
		{
			var streams = StreamLayout( channels );
			Positions = Read( Channel.Position, v => new Vector3( v.X, v.Y, v.Z ) );
			Normals = Read( Channel.Normal, v => new Vector3( v.X, v.Y, v.Z ) );
			Tangents = Read( Channel.Tangent, v => new Vector4( v.X, v.Y, v.Z, v.W ) );
			Colors = Read( Channel.Color, v => new Color( v.X, v.Y, v.Z, v.W ).ToColor32() );
			TexCoords = Read( Channel.TexCoord0, v => new Vector2( v.X, v.Y ) );

			var indices = Read( Channel.BlendIndices, v => v );
			if ( indices is not null )
			{
				// Meshes with one bone per vertex leave out the weights.
				var blend = Read( Channel.BlendWeight, v => new Vector4( v.X, v.Y, v.Z, v.W ) );
				Skins = new Skin[VertexCount];
				for ( int i = 0; i < VertexCount; i++ )
					Skins[i] = new( (int)indices[i].X, (int)indices[i].Y, (int)indices[i].Z, (int)indices[i].W, blend?[i] ?? new( 1, 0, 0, 0 ) );
			}

			T[] Read<T>( Channel type, Func<(float X, float Y, float Z, float W), T> convert )
			{
				if ( (int)type >= channels.Length || channels[(int)type].Dimension == 0 ) return null;
				var channel = channels[(int)type];
				var (start, stride) = streams[channel.Stream];
				var values = new T[VertexCount];
				int componentSize = ComponentSize( channel.Format );
				for ( int i = 0; i < values.Length; i++ )
				{
					var data = vertexData.Span.Slice( start + i * stride + channel.Offset, channel.Size );
					float Component( ReadOnlySpan<byte> data, int index, float missing ) =>
						index < channel.Dimension ? ReadComponent( data[(index * componentSize)..], channel.Format ) : missing;
					values[i] = convert( (Component( data, 0, 0 ), Component( data, 1, 0 ), Component( data, 2, 0 ),
						Component( data, 3, type == Channel.Color ? 1 : 0 )) );
				}
				return values;
			}
		}

		int indexSize = wideIndices ? 4 : 2;
		Indices = new int[triangles.Count > 0 ? triangles.Count : indexData.Length / indexSize];
		for ( int i = 0; i < Indices.Length; i++ )
		{
			Indices[i] = triangles.Count > 0 ? (int)triangles.Int( i )
				: wideIndices ? BinaryPrimitives.ReadInt32LittleEndian( indexData.Span[(i * 4)..] )
				: BinaryPrimitives.ReadUInt16LittleEndian( indexData.Span[(i * 2)..] );
		}

		SubMeshes = new SubMesh[subMeshes.Length];
		for ( int i = 0; i < SubMeshes.Length; i++ )
		{
			var (firstByte, indexCount, topology, baseVertex, firstVertex, vertexCount) = subMeshes[i];
			int first = firstByte / indexSize;
			if ( topology != 0 ) indexCount = 0; // only triangles are drawn as surfaces
			if ( first < 0 || indexCount < 0 || first > Indices.Length - indexCount || firstVertex < 0 || vertexCount < 0 || firstVertex > VertexCount - vertexCount )
				throw new InvalidDataException( $"Mesh {Name} has an invalid submesh." );
			foreach ( ref var index in Indices.AsSpan( first, indexCount ) )
			{
				index += baseVertex;
				if ( (uint)index >= (uint)VertexCount )
					throw new InvalidDataException( $"Mesh {Name} has an invalid index." );
			}
			SubMeshes[i] = new( first, indexCount, firstVertex, vertexCount );
		}
	}

	static BlendShape[] ReadBlendShapes( ObjectReader reader )
	{
		var deltas = reader.Array( () =>
		{
			var (position, normal) = (reader.Vector3(), reader.Vector3());
			reader.Skip( 12 ); // tangent
			return new BlendDelta( reader.Int32(), position, normal );
		} );
		var frames = reader.Array( () =>
		{
			var range = (First: reader.Int32(), Count: reader.Int32());
			reader.Skip( 4 );
			return range;
		} );
		var channels = reader.Array( () =>
		{
			var name = reader.String();
			reader.Skip( 4 ); // name hash
			return (Name: name, Frame: reader.Int32(), FrameCount: reader.Int32());
		} );
		reader.SkipArray( 4 ); // frame weights

		// A shape can have in-between frames. The last one is the full shape.
		return [.. channels.Where( c => c.FrameCount > 0 ).Select( c =>
		{
			int frame = c.Frame + c.FrameCount - 1;
			return new BlendShape( c.Name, deltas.AsMemory( frames[frame].First, frames[frame].Count ) );
		} )];
	}

	(int Start, int Stride)[] StreamLayout( ChannelInfo[] channels )
	{
		var streams = new (int Start, int Stride)[channels.Length == 0 ? 0 : channels.Max( c => c.Stream ) + 1];
		int start = 0;
		for ( int i = 0; i < streams.Length; i++ )
		{
			int stride = channels.Where( c => c.Stream == i ).Sum( c => c.Size );
			streams[i] = (start, stride);
			start = (start + stride * VertexCount + 15) & ~15;
		}
		return streams;
	}

	static int ComponentSize( int format ) => format switch
	{
		0 or 10 or 11 => 4,
		1 or 4 or 5 or 8 or 9 => 2,
		_ => 1
	};

	static float ReadComponent( ReadOnlySpan<byte> data, int format ) => format switch
	{
		0 => BinaryPrimitives.ReadSingleLittleEndian( data ),
		1 => (float)BinaryPrimitives.ReadHalfLittleEndian( data ),
		2 => data[0] / 255f,
		3 => Math.Max( (sbyte)data[0] / 127f, -1 ),
		4 => BinaryPrimitives.ReadUInt16LittleEndian( data ) / 65535f,
		5 => Math.Max( BinaryPrimitives.ReadInt16LittleEndian( data ) / 32767f, -1 ),
		6 => data[0],
		7 => (sbyte)data[0],
		8 => BinaryPrimitives.ReadUInt16LittleEndian( data ),
		9 => BinaryPrimitives.ReadInt16LittleEndian( data ),
		10 => BinaryPrimitives.ReadUInt32LittleEndian( data ),
		11 => BinaryPrimitives.ReadInt32LittleEndian( data ),
		_ => throw new NotSupportedException( $"Vertex format {format} is not supported." )
	};

	/// <summary>Numbers of any bit width packed together. Floats are stored as a fraction of a range.</summary>
	readonly struct PackedBits
	{
		readonly float range, start;
		readonly ReadOnlyMemory<byte> data;
		readonly int bits;

		public int Count { get; }

		public PackedBits( ObjectReader reader, bool isFloat )
		{
			Count = reader.Int32();
			if ( isFloat ) (range, start) = (reader.Single(), reader.Single());
			data = reader.Bytes();
			bits = reader.Byte();
			reader.Align();
		}

		public uint Int( int index )
		{
			ulong value = 0;
			long first = (long)index * bits;
			int offset = (int)(first >> 3), shift = (int)(first & 7);
			for ( int i = 0; i * 8 < shift + bits; i++ ) value |= (ulong)data.Span[offset + i] << (i * 8);
			return (uint)(value >> shift & (1ul << bits) - 1);
		}

		public float Float( int index ) => bits == 0 ? start : Int( index ) / (float)((1ul << bits) - 1) * range + start;
	}

	/// <summary>Packed normals leave out z, apart from its sign.</summary>
	static Vector3 UnpackNormal( PackedBits values, int index, bool positive )
	{
		float x = values.Float( index * 2 ), y = values.Float( index * 2 + 1 );
		float z = MathF.Sqrt( Math.Max( 1 - x * x - y * y, 0 ) );
		return new Vector3( x, y, positive ? z : -z ).Normal;
	}

	static Vector3[] UnpackNormals( PackedBits values, PackedBits signs )
	{
		if ( values.Count == 0 ) return null;
		var normals = new Vector3[values.Count / 2];
		for ( int i = 0; i < normals.Length; i++ ) normals[i] = UnpackNormal( values, i, signs.Int( i ) != 0 );
		return normals;
	}

	static Vector4[] UnpackTangents( PackedBits values, PackedBits signs )
	{
		if ( values.Count == 0 ) return null;
		var tangents = new Vector4[values.Count / 2];
		for ( int i = 0; i < tangents.Length; i++ )
			tangents[i] = new( UnpackNormal( values, i, signs.Int( i * 2 ) != 0 ), signs.Int( i * 2 + 1 ) != 0 ? 1 : -1 );
		return tangents;
	}

	static Color32[] UnpackColors( PackedBits values )
	{
		if ( values.Count == 0 ) return null;
		var colors = new Color32[values.Count / 4];
		for ( int i = 0; i < colors.Length; i++ )
			colors[i] = new Color( values.Float( i * 4 ), values.Float( i * 4 + 1 ), values.Float( i * 4 + 2 ), values.Float( i * 4 + 3 ) ).ToColor32();
		return colors;
	}

	Vector2[] UnpackTexCoords( PackedBits values, uint info )
	{
		// The low nibble describes UV0, the only channel in our vertex layout.
		if ( values.Count == 0 || (info & 4) == 0 ) return null;
		int dimension = (int)(info & 3) + 1;
		var uv = new Vector2[VertexCount];
		for ( int i = 0; i < uv.Length; i++ )
			uv[i] = new( values.Float( i * dimension ), dimension > 1 ? values.Float( i * dimension + 1 ) : 0 );
		return uv;
	}

	/// <summary>A vertex's weights are in 31sts and stop once they add up. A fourth weight is whatever remains.</summary>
	Skin[] UnpackSkins( PackedBits weights, PackedBits bones )
	{
		if ( weights.Count == 0 ) return null;
		const int one = 31;
		var skins = new Skin[VertexCount];
		Span<int> bone = stackalloc int[4];
		Span<int> weight = stackalloc int[4];
		int nextWeight = 0, nextBone = 0;
		foreach ( ref var skin in skins.AsSpan() )
		{
			bone.Clear();
			weight.Clear();
			int sum = 0;
			for ( int i = 0; i < 4 && sum < one; i++ )
			{
				bone[i] = (int)bones.Int( nextBone++ );
				weight[i] = i == 3 ? one - sum : (int)weights.Int( nextWeight++ );
				sum += weight[i];
			}
			skin = new( bone[0], bone[1], bone[2], bone[3],
				new( weight[0] / (float)one, weight[1] / (float)one, weight[2] / (float)one, weight[3] / (float)one ) );
		}
		return skins;
	}
}
