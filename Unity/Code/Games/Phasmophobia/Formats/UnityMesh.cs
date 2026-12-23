using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;
using NVector4 = System.Numerics.Vector4;

namespace UnityMount.Formats;

internal sealed class UnityMesh
{
	internal readonly record struct Part( uint FirstByte, int IndexCount, int Topology, int BaseVertex );
	readonly record struct Channel( byte Stream, byte Offset, byte Format, int Dimensions );

	public NVector3[] Positions { get; }
	public NVector3[] Normals { get; }
	public NVector4[] Tangents { get; }
	public NVector2[] Uvs { get; }
	public NVector2[] LightmapUvs { get; }
	readonly NVector2[] uv2, uv3;
	public NVector2[] TextureUvs( int channel ) => channel switch
	{
		1 => hasUv1 ? LightmapUvs : Uvs,
		2 => uv2 ?? Uvs,
		3 => uv3 ?? Uvs,
		_ => Uvs
	};
	readonly bool hasUv1;
	public NVector4[] Paint { get; }
	public Part[] Parts { get; }
	public Matrix4x4[] BindPoses { get; }
	public int[] RigidBones { get; }
	public NVector4[] BoneWeights { get; }
	public NVector4[] BoneIndices { get; }
	readonly byte[] indices;
	readonly int indexWidth;
	readonly bool[] invalidPositions;

	UnityMesh( int count, Part[] parts, byte[] indices, int indexWidth, Channel[] channels, byte[] vertices, Matrix4x4[] bindPoses )
	{
		Positions = new NVector3[count];
		invalidPositions = new bool[count];
		Normals = new NVector3[count];
		Tangents = new NVector4[count];
		Uvs = new NVector2[count];
		LightmapUvs = new NVector2[count];
		hasUv1 = channels.Length > 5 && channels[5].Dimensions >= 2;
		if ( channels.Length > 6 && channels[6].Dimensions >= 2 ) uv2 = new NVector2[count];
		if ( channels.Length > 7 && channels[7].Dimensions >= 2 ) uv3 = new NVector2[count];
		if ( channels.Length > 3 && channels[3].Dimensions > 0 ) Paint = new NVector4[count];
		Parts = parts;
		BindPoses = bindPoses;
		// Unity omits the weight stream when each vertex is attached to one bone.
		if ( bindPoses.Length > 0 && channels.Length > 13 && channels[13].Dimensions == 1 )
			RigidBones = new int[count];
		else if ( bindPoses.Length > 0 && channels.Length > 13 && channels[12].Dimensions == channels[13].Dimensions &&
			channels[12].Dimensions > 0 )
		{
			BoneWeights = new NVector4[count];
			BoneIndices = new NVector4[count];
		}
		this.indices = indices;
		this.indexWidth = indexWidth;

		var strides = new int[256];
		var starts = new int[strides.Length];
		foreach ( var channel in channels )
			strides[channel.Stream] = Math.Max( strides[channel.Stream], channel.Offset + channel.Dimensions * Size( channel.Format ) );

		var offset = 0;
		for ( var i = 0; i < strides.Length; i++ )
		{
			starts[i] = offset;
			offset = checked((offset + count * strides[i] + 15) & ~15);
		}

		if ( channels.Length == 0 || channels[0].Dimensions < 3 )
			throw new InvalidDataException( "Unity mesh has no position channel." );

		NVector4 Read( int index, int vertex )
		{
			if ( index >= channels.Length || channels[index].Dimensions == 0 ) return default;
			var channel = channels[index];
			var values = vertices.AsSpan( starts[channel.Stream] + vertex * strides[channel.Stream] + channel.Offset,
				channel.Dimensions * Size( channel.Format ) );
			var stride = Size( channel.Format );
			return new( Value( values, channel.Format ), channel.Dimensions > 1 ? Value( values[stride..], channel.Format ) : 0,
				channel.Dimensions > 2 ? Value( values[(2 * stride)..], channel.Format ) : 0,
				channel.Dimensions > 3 ? Value( values[(3 * stride)..], channel.Format ) : 0 );
		}

		for ( var i = 0; i < count; i++ )
		{
			if ( RigidBones is not null ) RigidBones[i] = (int)Read( 13, i ).X;
			else if ( BoneWeights is not null )
			{
				BoneWeights[i] = Read( 12, i );
				BoneIndices[i] = Read( 13, i );
			}
			var position = Read( 0, i );
			var normal = Read( 1, i );
			var uv = Read( 4, i );
			var lightmapUv = Read( 5, i );
			invalidPositions[i] = !Finite( position );
			if ( !invalidPositions[i] ) Positions[i] = new( position.X, position.Y, position.Z );
			if ( Finite( normal ) ) Normals[i] = new( normal.X, normal.Y, normal.Z );
			var tangent = Read( 2, i );
			if ( Finite( tangent ) ) Tangents[i] = tangent;
			if ( Finite( uv ) ) Uvs[i] = new( uv.X, uv.Y );
			if ( Finite( lightmapUv ) ) LightmapUvs[i] = new( lightmapUv.X, lightmapUv.Y );
			if ( uv2 != null && Read( 6, i ) is var second && Finite( second ) ) uv2[i] = new( second.X, second.Y );
			if ( uv3 != null && Read( 7, i ) is var third && Finite( third ) ) uv3[i] = new( third.X, third.Y );
			if ( Paint is not null )
			{
				var color = Read( 3, i );
				if ( Finite( color ) ) Paint[i] = NVector4.Clamp( color, NVector4.Zero, NVector4.One );
			}
		}
	}

	// Bake the imported pose without modifying a shared source mesh.
	// Vertex attributes unrelated to the pose are immutable across instances.
	UnityMesh( UnityMesh source )
	{
		Positions = new NVector3[source.Positions.Length];
		Normals = new NVector3[Positions.Length];
		Tangents = new NVector4[Positions.Length];
		Uvs = source.Uvs;
		LightmapUvs = source.LightmapUvs;
		hasUv1 = source.hasUv1;
		uv2 = source.uv2;
		uv3 = source.uv3;
		Paint = source.Paint;
		Parts = source.Parts;
		indices = source.indices;
		indexWidth = source.indexWidth;
		invalidPositions = source.invalidPositions;
		BindPoses = [];
	}

	public UnityMesh Pose( Matrix4x4[] bones )
	{
		if ( BoneWeights is null || BoneIndices is null || bones.Length != BindPoses.Length ) return null;
		var posed = new UnityMesh( this );
		for ( var i = 0; i < Positions.Length; i++ )
		{
			var matrix = default(Matrix4x4);
			float total = 0;
			for ( var j = 0; j < 4; j++ )
			{
				var weight = BoneWeights[i][j];
				if ( weight <= 0 ) continue;
				var index = (int)BoneIndices[i][j];
				if ( (uint)index >= bones.Length || bones[index] == default ) return null;
				matrix += bones[index] * weight;
				total += weight;
			}
			if ( !(total > 0) || !float.IsFinite( total ) ) return null;
			matrix *= 1 / total;
			posed.Positions[i] = NVector3.Transform( Positions[i], matrix );
			posed.Normals[i] = NVector3.TransformNormal( Normals[i], matrix );
			var tangent = Tangents[i];
			posed.Tangents[i] = new( NVector3.TransformNormal( new( tangent.X, tangent.Y, tangent.Z ), matrix ), tangent.W );
		}
		return posed;
	}

	public static UnityMesh Read( Asset asset )
	{
		using var reader = asset.Open();
		reader.Text();
		var parts = new Part[reader.Count( 48 )];
		for ( var i = 0; i < parts.Length; i++ )
		{
			parts[i] = new( reader.ReadUInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32() );
			reader.Skip( 32 ); // Vertex range and local bounds
		}

		reader.SkipArray( 40 ); // Blend shape vertices
		reader.SkipArray( 12 ); // Blend shape frames
		reader.Align();
		var shapeChannels = reader.Count( 16 );
		for ( var i = 0; i < shapeChannels; i++ )
		{
			reader.Text();
			reader.Skip( 12 );
		}
		reader.SkipArray( 4 ); // Full blend shape weights
		var bindPoses = new Matrix4x4[reader.Count( 64 )];
		// Serialized bind poses store rows with translation at floats 3, 7 and 11.
		// Numerics multiplies row vectors, so translation belongs in the last row.
		for ( var i = 0; i < bindPoses.Length; i++ )
			bindPoses[i] = Matrix4x4.Transpose( new( reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
				reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
				reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
				reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle() ) );
		reader.SkipArray( 4 ); // Bone name hashes
		reader.Skip( 4 ); // Root bone name hash
		reader.SkipArray( 24 ); // Bone bounds
		reader.SkipArray( 4 ); // Variable bone weights
		var compression = reader.ReadByte();
		reader.Skip( 3 ); // Readable and retention flags
		var format = reader.ReadInt32();
		if ( format is < 0 or > 1 ) throw new InvalidDataException( "Unknown Unity mesh index format." );
		var indices = reader.Blob();
		var count = reader.ReadInt32();
		var channels = new Channel[reader.Count( 4 )];
		for ( var i = 0; i < channels.Length; i++ )
			channels[i] = new( reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte() & 15 );
		var vertices = reader.Blob();

		// The Windows player stores normal vertex streams for the mounted static meshes.
		if ( count <= 0 || compression != 0 ) return null;
		if ( vertices.Length == 0 )
		{
			for ( var i = 0; i < 10; i++ )
			{
				reader.Skip( i is 4 or 5 or 6 or 8 or 9 ? 4 : 12 );
				reader.SkipBlob();
				reader.Skip( 1 );
				reader.Align();
			}

			reader.Skip( 36 ); // Packed UV info, local bounds, flags and cooking options
			reader.SkipBlob(); // Baked convex collider
			reader.SkipBlob(); // Baked triangle collider
			reader.Skip( 8 ); // Mesh metrics
			var stream = reader.StreamingData();
			if ( stream.Size == 0 ) return null;
			vertices = asset.File.ReadStream( stream );
		}

		return new( count, parts, indices, format == 0 ? 2 : 4, channels, vertices, bindPoses );
	}

	public int[] Triangles( Part part )
	{
		if ( part.Topology != 0 || part.IndexCount < 3 || part.IndexCount % 3 != 0 ||
			part.FirstByte + (long)part.IndexCount * indexWidth > indices.Length )
			return [];

		int ReadIndex( int index )
		{
			var data = indices.AsSpan( (int)part.FirstByte + index * indexWidth );
			return part.BaseVertex + (indexWidth == 2 ? BinaryPrimitives.ReadUInt16LittleEndian( data ) : BinaryPrimitives.ReadInt32LittleEndian( data ));
		}

		bool ValidIndex( int index ) => (uint)index < Positions.Length && !invalidPositions[index];

		var output = new int[part.IndexCount];
		var count = 0;
		for ( var i = 0; i < part.IndexCount; i += 3 )
		{
			var a = ReadIndex( i );
			var b = ReadIndex( i + 1 );
			var c = ReadIndex( i + 2 );
			if ( !ValidIndex( a ) || !ValidIndex( b ) || !ValidIndex( c ) ) continue;
			output[count++] = a;
			output[count++] = b;
			output[count++] = c;
		}
		if ( count != output.Length ) Array.Resize( ref output, count );
		return output;
	}

	static bool Finite( NVector4 value ) =>
		float.IsFinite( value.X ) && float.IsFinite( value.Y ) && float.IsFinite( value.Z ) && float.IsFinite( value.W );

	static int Size( int format ) => format switch
	{
		0 or 10 or 11 => 4,
		1 or 4 or 5 or 8 or 9 => 2,
		2 or 3 or 6 or 7 => 1,
		_ => throw new InvalidDataException( "Unknown Unity vertex format." )
	};

	static float Value( ReadOnlySpan<byte> data, int format ) => format switch
	{
		0 => BinaryPrimitives.ReadSingleLittleEndian( data ),
		1 => (float)BinaryPrimitives.ReadHalfLittleEndian( data ),
		2 => data[0] / 255f,
		3 => Math.Max( (sbyte)data[0] / 127f, -1f ),
		4 => BinaryPrimitives.ReadUInt16LittleEndian( data ) / 65535f,
		5 => Math.Max( BinaryPrimitives.ReadInt16LittleEndian( data ) / 32767f, -1f ),
		6 => data[0],
		7 => (sbyte)data[0],
		8 => BinaryPrimitives.ReadUInt16LittleEndian( data ),
		9 => BinaryPrimitives.ReadInt16LittleEndian( data ),
		10 => BinaryPrimitives.ReadUInt32LittleEndian( data ),
		11 => BinaryPrimitives.ReadInt32LittleEndian( data ),
		_ => 0
	};
}
