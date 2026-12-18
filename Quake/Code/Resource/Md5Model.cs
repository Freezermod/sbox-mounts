using System;
using System.Globalization;
using Sandbox.Animation;
using System.Runtime.InteropServices;

namespace Quake;

internal sealed class Md5Model( string pakDir, string fileName ) : ResourceLoader<GameMount>
{
	private Transform[][] viewFrames;

	protected override object Load()
	{
		using var reader = new StreamReader( Host.GetFileStream( pakDir, fileName ) );
		var builder = Model.Builder;
		var text = reader.ReadToEnd();
		var mesh = ParseMd5Mesh( text, builder );

		var animFile = System.IO.Path.ChangeExtension( fileName, ".md5anim" );
		if ( Host.FileExists( pakDir, animFile ) )
		{
			using var animReader = new StreamReader( Host.GetFileStream( pakDir, animFile ) );
			var animText = animReader.ReadToEnd();
			var frames = ParseMd5Anim( animText, out int frameRate );
			var animation = builder.AddAnimation( "default", frameRate );
			foreach ( var frame in frames ) animation.AddFrame( frame );
			if ( System.IO.Path.GetFileName( fileName ).StartsWith( "v_", StringComparison.OrdinalIgnoreCase ) )
				viewFrames = frames;
		}

		return builder.WithName( Path ).AddMesh( mesh ).Create();
	}

	protected override ResourceLoader ResolveChild( string name, out ResourceType type )
	{
		if ( name.EndsWith( ".vmat", StringComparison.OrdinalIgnoreCase ) )
		{
			type = ResourceType.Material;
			return new Skin( pakDir, System.IO.Path.GetDirectoryName( fileName )?.Replace( '\\', '/' ), name[..^5] );
		}
		type = ResourceType.AnimationGraph;
		return name == "frames.ag" ? new FramePlayback() : null;
	}

	private sealed class Skin( string game, string directory, string shader ) : ResourceLoader<GameMount>
	{
		protected override object Load()
		{
			var texture = Host.AssetPath( game, $"{directory}/{shader}.lmp", "vtex" )
				?? Host.AssetPath( game, $"{directory}/{shader}_00_00.lmp", "vtex" );
			if ( texture is null ) return null;
			var material = Material.Create( Path, "simple_color" );
			material.Attributes.Set( "NeedsLightProbe", true );
			material.Attributes.Set( "UsesBakedLightingFromProbe", true );
			material.Set( "g_tColor", Texture.Load( texture ) );
			return material;
		}
	}

	private sealed class FramePlayback : ResourceLoader<GameMount>
	{
		protected override object Load()
		{
			var parent = (Md5Model)Parent;
			if ( Model.Load( parent.Path ) is not { IsError: false } model || parent.viewFrames is not { Length: > 0 } frames ) return null;
			var bones = new SkeletonBuilder();
			foreach ( var bone in model.Bones.AllBones )
			{
				var bind = bone.LocalTransform;
				if ( bone.Parent is { } ancestor ) bind = ancestor.LocalTransform.ToLocal( bind );
				bones.AddBone( bone.Name, bind, bone.Parent?.Name );
			}
			var skeleton = bones.Create( $"{parent.Path}/skeleton.skel" );
			var clip = new ClipBuilder { Skeleton = skeleton, FrameRate = 10, DisableInterpolation = true };
			foreach ( var frame in frames ) clip.AddFrame( frame );
			return FrameInterpolation.BuildGraph( clip.Create( $"{parent.Path}/frames.anim" ), Path, stepped: true );
		}
	}

	private static Transform[][] ParseMd5Anim( string text, out int frameRate )
	{
		frameRate = 24;
		int numJoints = 0;
		var hierarchy = new List<(int Flags, int Start)>();
		var baseFrames = new List<(Vector3 Position, Vector3 Rotation)>();
		Transform[][] frames = [];
		float[] values = [];
		string section = null;
		int frame = 0, cursor = 0;

		foreach ( var line in text.AsSpan().EnumerateLines() )
		{
			var row = new Md5Row( line );
			if ( row.Empty ) continue;
			if ( row.EndOfBlock )
			{
				if ( section == "frame" )
				{
					if ( cursor != values.Length ) throw new InvalidDataException( "Incomplete MD5 frame" );
					frames[frame] = DecodeFrame();
				}
				section = null;
				continue;
			}
			switch ( section )
			{
				case "hierarchy":
					row.Word();
					row.Int();
					hierarchy.Add( (row.Int(), row.Int()) );
					break;
				case "baseframe":
					baseFrames.Add( (row.Vector(), row.Vector()) );
					break;
				case "frame":
					while ( !row.Empty ) values[cursor++] = row.Float();
					break;
				default:
					switch ( row.Word() )
					{
						case "numFrames": frames = new Transform[row.Int()][]; break;
						case "numJoints": numJoints = row.Int(); break;
						case "frameRate": frameRate = row.Int(); break;
						case "numAnimatedComponents": values = new float[row.Int()]; break;
						case "hierarchy": section = "hierarchy"; break;
						case "baseframe": section = "baseframe"; break;
						case "frame":
							section = "frame";
							frame = row.Int();
							cursor = 0;
							break;
					}
					break;
			}
		}

		return frames;

		Transform[] DecodeFrame()
		{
			var transforms = new Transform[numJoints];

			for ( int i = 0; i < numJoints; i++ )
			{
				var (flags, index) = hierarchy[i];
				var pos = baseFrames[i].Position;
				var rot = baseFrames[i].Rotation;

				if ( (flags & 1) != 0 ) pos.x = values[index++];
				if ( (flags & 2) != 0 ) pos.y = values[index++];
				if ( (flags & 4) != 0 ) pos.z = values[index++];
				if ( (flags & 8) != 0 ) rot.x = values[index++];
				if ( (flags & 16) != 0 ) rot.y = values[index++];
				if ( (flags & 32) != 0 ) rot.z = values[index++];

				transforms[i] = new Transform( pos, ParseOrientation( rot ) );
			}

			return transforms;
		}
	}

	private Mesh ParseMd5Mesh( string text, ModelBuilder builder )
	{
		var joints = new List<Md5Joint>();
		var vertices = new List<Md5Vertex>();
		var weights = new List<Md5Weight>();
		var triangles = new List<Md5Triangle>();
		bool inJoints = false;
		string shaderName = string.Empty;
		foreach ( var line in text.AsSpan().EnumerateLines() )
		{
			var row = new Md5Row( line );
			if ( row.Empty ) continue;
			if ( row.EndOfBlock ) { inJoints = false; continue; }
			if ( inJoints )
			{
				var name = row.Word().ToString();
				int parent = row.Int();
				var position = row.Vector();
				var rotation = row.Vector();
				joints.Add( new( name, parent, position, ParseOrientation( rotation ).Normal ) );
				continue;
			}
			switch ( row.Word() )
			{
				case "joints": inJoints = true; break;
				case "shader": shaderName = row.Word().ToString(); break;
				case "vert":
					row.Int();
					vertices.Add( new( new Vector2( row.Float(), row.Float() ), row.Int(), row.Int() ) );
					break;
				case "tri":
					row.Int();
					triangles.Add( new( row.Int(), row.Int(), row.Int() ) );
					break;
				case "weight":
					row.Int();
					weights.Add( new( row.Int(), row.Float(), row.Vector() ) );
					break;
			}
		}

		var positions = new Vector3[vertices.Count];
		for ( int i = 0; i < vertices.Count; i++ )
		{
			var v = vertices[i];
			var pos = Vector3.Zero;
			for ( int j = 0; j < v.WeightCount; j++ )
			{
				var w = weights[v.StartWeight + j];
				var joint = joints[w.Joint];
				pos += (joint.Position + joint.Orientation * w.Position) * w.Bias;
			}
			positions[i] = pos;
		}

		var normals = new Vector3[vertices.Count];
		foreach ( var tri in triangles )
		{
			var n = Vector3.Cross(
				positions[tri.Index2] - positions[tri.Index0],
				positions[tri.Index1] - positions[tri.Index0] ).Normal;
			normals[tri.Index0] += n;
			normals[tri.Index1] += n;
			normals[tri.Index2] += n;
		}
		for ( int i = 0; i < normals.Length; i++ ) normals[i] = normals[i].Normal;

		var verts = new SkinnedVertex[vertices.Count];
		Span<byte> bones = stackalloc byte[4];
		Span<int> fractions = stackalloc int[4];
		for ( int i = 0; i < vertices.Count; i++ )
		{
			var vertex = vertices[i];
			bones.Clear();
			fractions.Clear();
			int sum = 0, strongest = 0;
			for ( int j = 0; j < Math.Min( 4, vertex.WeightCount ); j++ )
			{
				var weight = weights[vertex.StartWeight + j];
				bones[j] = (byte)weight.Joint;
				fractions[j] = (int)(weight.Bias * 255f + 0.5f);
				sum += fractions[j];
				if ( fractions[j] > fractions[strongest] ) strongest = j;
			}
			fractions[strongest] += 255 - sum;

			var blendIndices = new Color32( bones[0], bones[1], bones[2], bones[3] );
			var blendWeights = new Color32( (byte)fractions[0], (byte)fractions[1], (byte)fractions[2], (byte)fractions[3] );
			verts[i] = new SkinnedVertex( positions[i], normals[i], Vector3.Zero, vertex.UV, blendIndices, blendWeights );
		}

		var indices = new int[triangles.Count * 3];
		for ( int i = 0; i < triangles.Count; i++ )
		{
			var tri = triangles[i];
			indices[i * 3] = tri.Index2;
			indices[i * 3 + 1] = tri.Index1;
			indices[i * 3 + 2] = tri.Index0;
		}

		var boneBounds = new BBox[joints.Count];
		foreach ( var weight in weights )
			if ( weight.Bias > 0 ) boneBounds[weight.Joint] = boneBounds[weight.Joint].AddPoint( weight.Position );

		for ( int i = 0; i < joints.Count; i++ )
		{
			var j = joints[i];
			builder.AddBone( j.Name, j.Position, j.Orientation, boneBounds[i], j.Parent >= 0 ? joints[j.Parent].Name : null );
		}

		var material = Material.Load( $"{Path}/{shaderName}.vmat" );

		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer<SkinnedVertex>( verts.Length, verts );
		mesh.CreateIndexBuffer( indices.Length, indices );
		mesh.Bounds = BBox.FromPoints( positions );
		return mesh;
	}

	private static Rotation ParseOrientation( Vector3 xyz ) =>
		new( xyz.x, xyz.y, xyz.z, -MathF.Sqrt( MathF.Max( 0, 1 - xyz.LengthSquared ) ) );

	private readonly record struct Md5Joint( string Name, int Parent, Vector3 Position, Rotation Orientation );
	private readonly record struct Md5Weight( int Joint, float Bias, Vector3 Position );
	private readonly record struct Md5Vertex( Vector2 UV, int StartWeight, int WeightCount );
	private readonly record struct Md5Triangle( int Index0, int Index1, int Index2 );

	private ref struct Md5Row( ReadOnlySpan<char> line )
	{
		private const string Separators = " \t()";
		private ReadOnlySpan<char> remaining = line.Trim().TrimStart( Separators );
		public readonly bool Empty => remaining.IsEmpty || remaining.StartsWith( "//" );
		public readonly bool EndOfBlock => remaining.StartsWith( "}" );

		public ReadOnlySpan<char> Word()
		{
			if ( remaining.IsEmpty ) throw new InvalidDataException( "Missing MD5 field" );
			bool quoted = remaining[0] == '"';
			var value = quoted ? remaining[1..] : remaining;
			int end = quoted ? value.IndexOf( '"' ) : value.IndexOfAny( Separators );
			if ( end < 0 && quoted ) throw new InvalidDataException( "Unclosed MD5 string" );
			if ( end < 0 ) end = value.Length;
			remaining = value[(end + (quoted ? 1 : 0))..].TrimStart( Separators );
			return value[..end];
		}

		public int Int() => int.Parse( Word(), CultureInfo.InvariantCulture );
		public float Float() => float.Parse( Word(), NumberStyles.Float, CultureInfo.InvariantCulture );
		public Vector3 Vector() => new( Float(), Float(), Float() );
	}
}

[StructLayout( LayoutKind.Sequential )]
file struct SkinnedVertex( Vector3 position, Vector3 normal, Vector3 tangent, Vector2 texcoord, Color32 blendIndices, Color32 blendWeights )
{
	[VertexLayout.Position]
	public Vector3 position = position;

	[VertexLayout.Normal]
	public Vector3 normal = normal;

	[VertexLayout.Tangent]
	public Vector3 tangent = tangent;

	[VertexLayout.TexCoord]
	public Vector2 texcoord = texcoord;

	[VertexLayout.BlendIndices]
	public Color32 blendIndices = blendIndices;

	[VertexLayout.BlendWeight]
	public Color32 blendWeights = blendWeights;
}
