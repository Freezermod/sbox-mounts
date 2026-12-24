using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;
using NVector4 = System.Numerics.Vector4;
using NQuaternion = System.Numerics.Quaternion;

namespace UnityMount.Formats;

internal enum UnityClass
{
	GameObject = 1,
	Transform = 4,
	Camera = 20,
	Material = 21,
	Shader = 48,
	ScriptMapper = 94,
	MeshRenderer = 23,
	Texture2D = 28,
	Sprite = 213,
	Texture3D = 117,
	VisualEffect = 2083052967,
	VisualEffectAsset = 2058629509,
	MeshFilter = 33,
	Mesh = 43,
	Rigidbody = 54,
	PhysicsManager = 55,
	MeshCollider = 64,
	BoxCollider = 65,
	TagManager = 78,
	AudioSource = 82,
	AudioClip = 83,
	AudioReverbZone = 167,
	AudioMixer = 241,
	AudioMixerGroup = 243,
	AudioMixerSnapshot = 245,
	Cubemap = 89,
	AnimationClip = 74,
	AnimatorController = 91,
	Animator = 95,
	RenderSettings = 104,
	Light = 108,
	LineRenderer = 120,
	MonoBehaviour = 114,
	MonoScript = 115,
	SphereCollider = 135,
	CapsuleCollider = 136,
	SkinnedMeshRenderer = 137,
	BuildSettings = 141,
	ConfigurableJoint = 153,
	TerrainCollider = 154,
	TerrainData = 156,
	LightmapSettings = 157,
	Cloth = 183,
	Texture2DArray = 187,
	ReflectionProbe = 215,
	LODGroup = 205,
	Terrain = 218,
	ParticleSystem = 198,
	ParticleSystemRenderer = 199,
	TerrainLayer = 1953259897
}

internal readonly record struct ObjectRef( int File, long Id );
internal readonly record struct ObjectEntry( UnityClass Class, long Offset, int Size );
internal readonly record struct StreamingData( long Offset, int Size, string Path );

internal sealed class SerializedFile
{
	readonly Workspace workspace;

	public string Name { get; }
	public IReadOnlyDictionary<long, ObjectEntry> Objects { get; }
	public string[] Externals { get; }

	public SerializedFile( Workspace workspace, string name )
	{
		this.workspace = workspace;
		Name = name;
		using var stream = workspace.Open( name );
		Span<byte> header = stackalloc byte[48];
		stream.ReadExactly( header );

		if ( BinaryPrimitives.ReadUInt32BigEndian( header[8..] ) != 22 || header[16] != 0 )
			throw new InvalidDataException( $"Unsupported Unity serialized file in {name}." );

		var metadataSize = BinaryPrimitives.ReadInt32BigEndian( header[20..] );
		var dataOffset = BinaryPrimitives.ReadInt64BigEndian( header[32..] );
		if ( metadataSize < 0 || metadataSize > dataOffset - header.Length || dataOffset > stream.Length )
			throw new InvalidDataException( $"Invalid Unity file header in {name}." );

		using var metadata = new MemoryStream( new byte[metadataSize], 0, metadataSize, true, true );
		stream.ReadExactly( metadata.GetBuffer() );
		using var reader = new UnityReader( metadata );
		var version = reader.CString();
		if ( !version.StartsWith( "6000.0.", StringComparison.Ordinal ) )
			throw new InvalidDataException( $"Unity version {version} in {name} uses an unverified object layout." );

		reader.Skip( 4 ); // Target platform
		var hasTypeTree = reader.ReadBoolean();
		var types = new UnityClass[reader.Count( 23 )];
		for ( var i = 0; i < types.Length; i++ )
		{
			types[i] = (UnityClass)reader.ReadInt32();
			reader.Skip( 19 ); // Stripped flag, script type index, and type hash
			if ( types[i] == UnityClass.MonoBehaviour ) reader.Skip( 16 );
			if ( hasTypeTree )
			{
				var nodes = reader.Count( 32 );
				var strings = reader.Count( 1 );
				reader.Skip( nodes * 32L + strings );
				reader.SkipArray( 4 );
			}
		}

		var count = reader.Count( 24 );
		reader.Align();
		var objects = new Dictionary<long, ObjectEntry>( count );
		for ( var i = 0; i < count; i++ )
		{
			var id = reader.ReadInt64();
			var offset = reader.ReadInt64();
			var size = reader.ReadInt32();
			var type = reader.ReadInt32();
			if ( (uint)type >= types.Length || size < 0 || offset < 0 || offset > stream.Length - dataOffset - size )
				throw new InvalidDataException( $"Invalid Unity object record in {name}." );

			objects.Add( id, new( types[type], dataOffset + offset, size ) );
		}
		Objects = objects;

		var scripts = reader.Count( 12 );
		for ( var i = 0; i < scripts; i++ )
		{
			reader.Skip( 4 );
			reader.Align();
			reader.Skip( 8 );
		}

		Externals = new string[reader.Count( 22 )];
		for ( var i = 0; i < Externals.Length; i++ )
		{
			reader.CString();
			reader.Skip( 20 ); // GUID and external type
			Externals[i] = reader.CString();
		}
	}

	public UnityReader Open() => new( workspace.Open( Name ) );

	public byte[] ReadStream( StreamingData data ) => workspace.ReadStream( data );
}

internal sealed class UnityReader( Stream stream ) : BinaryReader( stream, Encoding.UTF8 )
{
	public void At( ObjectEntry entry ) => BaseStream.Position = entry.Offset;

	public string CString()
	{
		var data = new List<byte>();
		for ( var next = ReadByte(); next != 0; next = ReadByte() )
			data.Add( next );
		return Encoding.UTF8.GetString( data.ToArray() );
	}

	public int Count( int minimumBytes )
	{
		var count = ReadInt32();
		if ( count < 0 || (long)count * minimumBytes > BaseStream.Length - BaseStream.Position )
			throw new InvalidDataException( "Invalid Unity array length." );
		return count;
	}

	public void Align( int boundary = 4 )
	{
		var position = BaseStream.Position;
		Skip( (-position) & (boundary - 1) );
	}

	public void Skip( long bytes )
	{
		if ( bytes < 0 || bytes > BaseStream.Length - BaseStream.Position )
			throw new EndOfStreamException();
		BaseStream.Position += bytes;
	}

	public void SkipArray( int elementSize ) => Skip( (long)Count( elementSize ) * elementSize );

	public byte[] Bytes( int count )
	{
		var data = new byte[count];
		BaseStream.ReadExactly( data );
		return data;
	}

	public byte[] Blob()
	{
		var data = Bytes( Count( 1 ) );
		Align();
		return data;
	}

	public void SkipBlob()
	{
		SkipArray( 1 );
		Align();
	}

	public string Text() => Encoding.UTF8.GetString( Blob() );
	public ObjectRef Reference() => new( ReadInt32(), ReadInt64() );

	public ObjectRef[] References()
	{
		var references = new ObjectRef[Count( 12 )];
		for ( var i = 0; i < references.Length; i++ ) references[i] = Reference();
		return references;
	}
	public NVector2 Vector2() => new( ReadSingle(), ReadSingle() );
	public NVector3 Vector3() => new( ReadSingle(), ReadSingle(), ReadSingle() );
	public NVector4 Vector4() => new( ReadSingle(), ReadSingle(), ReadSingle(), ReadSingle() );
	public NQuaternion Quaternion() => new( ReadSingle(), ReadSingle(), ReadSingle(), ReadSingle() );
	public StreamingData StreamingData() => new( ReadInt64(), ReadInt32(), Text() );
}
