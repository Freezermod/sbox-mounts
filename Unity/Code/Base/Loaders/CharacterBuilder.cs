using System.Numerics;
using Sandbox.Utility;
using System.Text;

namespace Unity;

/// <summary>An object with a skeleton, and the animations of its controller.</summary>
internal sealed partial class CharacterBuilder( GameMount mount, ModelSource source )
{
	sealed class Bone
	{
		public SceneNode Node;
		public int Parent;
		public string Name;

		/// <summary>The checksum of the path that animations use, if they can reach the bone.</summary>
		public uint? Path;

		/// <summary>Where the bone is when the mesh has its original shape.</summary>
		public Matrix4x4 Bind, Offset;
		public Transform Pose;
		public Transform Rest;
	}

	/// <summary>Skeletons with fewer bones are things like doors, which stay in one piece.</summary>
	const int FewestLimbs = 10;

	readonly List<Bone> bones = [];

	/// <summary>The vertices that follow each bone the most.</summary>
	List<Vector3>[] skin;
	readonly Dictionary<SceneNode, int> indices = [];

	/// <summary>The object that the animations' paths start from. It can be one below the animator.</summary>
	SceneNode pathRoot;
	AvatarData avatar;

	public Model Build( string path, ModelSource physics )
	{
		var root = source.Root;
		var nodes = new Dictionary<ObjectRef, SceneNode>();
		FindTransforms( root );
		void FindTransforms( SceneNode node )
		{
			nodes[node.Component( ClassId.Transform )] = node;
			foreach ( var child in node.Children ) FindTransforms( child );
		}

		var parts = source.Parts.Select( p => (p.Node, p.Renderer, Mesh: new MeshData( mount.Data, p.Mesh ),
			Bones: p.Renderer.Bones.Select( b => nodes.GetValueOrDefault( b, root ) ).ToArray()) ).ToList();
		var needed = new HashSet<SceneNode> { root };
		void Include( SceneNode node )
		{
			while ( node is not null && needed.Add( node ) ) node = node.Parent;
		}

		foreach ( var part in parts )
			foreach ( var bone in IsSkinned( part.Mesh, part.Bones ) ? part.Bones : [part.Node] ) Include( bone );

		var limbs = physics is null ? null : FindLimbs( physics, nodes );
		if ( limbs is not null )
			foreach ( var limb in limbs.Values ) Include( limb );

		if ( root.Component( ClassId.Animator ) is { IsNull: false } animator && AnimatorData.Read( animator ).Avatar is { IsNull: false } asset )
		{
			avatar = new( asset );
			pathRoot = root.Children.Prepend( root ).FirstOrDefault( n => n.Children.Any( c => avatar.Paths.Contains( Checksum( c.Name ) ) ), root );
		}
		AddBones( root, -1, null, needed );
		BindBones( parts );
		foreach ( var bone in bones )
		{
			Matrix4x4.Invert( bone.Bind, out var inverse );
			bone.Offset = Matrix( bone.Pose ) * inverse;
		}

		if ( limbs is null && mount.GenerateRagdolls && bones.Count >= FewestLimbs )
			skin = [.. bones.Select( _ => new List<Vector3>() )];
		var builder = Model.Builder.WithName( path );
		foreach ( var bone in bones ) builder.AddBone( bone.Name, bone.Pose.Position, bone.Pose.Rotation, bone.Parent < 0 ? null : bones[bone.Parent].Name );
		foreach ( var part in parts )
			for ( int i = 0; i < Math.Min( part.Renderer.Materials.Length, part.Mesh.SubMeshes.Length ); i++ )
				AddMesh( builder, part.Node, part.Mesh, part.Bones, i, part.Renderer.Materials[i] );

		if ( limbs is not null )
			AddPhysics( builder, physics, limbs );
		else if ( skin is not null )
			Ragdoll.Add( builder, [.. bones.Select( b => (b.Name, b.Parent, b.Pose) )], skin );
		else if ( source.Shapes.Count > 0 )
		{
			var body = builder.AddBody( source.Mass ?? 0, Surface.FindByName( mount.SurfaceName( source.Shapes[0].Shape.Surface ) ), bones[0].Name );
			if ( root.Body is { } settings ) body.SetDamping( settings.LinearDamping, settings.AngularDamping );
			foreach ( var (node, shape) in source.Shapes )
				Geometry.AddShape( body, shape.Mesh.IsNull ? null : new( mount.Data, shape.Mesh ), shape, node.RelativeTo( root ) * Size, true );
		}

		var clips = Clips( root, avatar?.IsHuman == true );
		foreach ( var (name, clip) in clips ) AddAnimation( builder, name, clip );
		foreach ( var clip in mount.MoreClips( root ) )
			if ( !clips.Any( c => c.Name == clip.Name ) ) AddAnimation( builder, clip.Name, clip );
		return builder.Create();
	}

	Matrix4x4 Size => Matrix4x4.CreateScale( source.Scale.x, source.Scale.y, source.Scale.z );

	static bool IsSkinned( MeshData mesh, SceneNode[] bones ) => mesh.Skins is not null && bones.Length > 0 && mesh.BindPoses.Length == bones.Length;

	static uint Checksum( string path ) => Crc32.FromBytes( Encoding.UTF8.GetBytes( path ) );

	void AddBones( SceneNode node, int parent, string path, HashSet<SceneNode> needed )
	{
		if ( !needed.Contains( node ) ) return;
		int index = bones.Count;
		var name = node.Name;
		for ( int i = 2; bones.Any( b => b.Name.Equals( name, StringComparison.OrdinalIgnoreCase ) ); i++ ) name = $"{node.Name}_{i}";
		node.Local.TryDecompose( out var rest );
		bones.Add( new()
		{
			Node = node,
			Parent = parent,
			Name = name,
			Path = path is null ? null : Checksum( path ),
			Bind = node.RelativeTo( source.Root ) * Size,
			Rest = rest
		} );
		indices[node] = index;
		foreach ( var child in node.Children ) AddBones( child, index, node == pathRoot ? child.Name : path is null ? null : $"{path}/{child.Name}", needed );
	}

	/// <summary>
	/// Meshes are usually bound to their skeleton as it stands. Where a skeleton has been posed since, the bones go back to where
	/// the mesh was bound to them.
	/// </summary>
	void BindBones( List<(SceneNode Node, RendererData Renderer, MeshData Mesh, SceneNode[] Bones)> parts )
	{
		var moved = new HashSet<int>();
		foreach ( var part in parts )
		{
			if ( !IsSkinned( part.Mesh, part.Bones ) ) continue;
			var shapes = part.Bones.Select( ( b, i ) => part.Mesh.BindPoses[i] * bones[indices[b]].Bind ).ToArray();
			if ( shapes.All( s => IsClose( s, shapes[0] ) ) ) continue;

			var place = part.Node.RelativeTo( source.Root ) * Size;
			for ( int i = 0; i < part.Bones.Length; i++ )
			{
				int bone = indices[part.Bones[i]];
				if ( moved.Add( bone ) && Matrix4x4.Invert( part.Mesh.BindPoses[i], out var bind ) ) bones[bone].Bind = bind * place;
			}
		}

		foreach ( var bone in bones )
		{
			bone.Bind.TryDecompose( out var pose );
			bone.Pose = new( pose.Position, pose.Rotation );
		}
	}

	static bool IsClose( Matrix4x4 a, Matrix4x4 b )
	{
		var difference = a - b;
		float axes = Math.Abs( difference.M11 ) + Math.Abs( difference.M12 ) + Math.Abs( difference.M13 )
			+ Math.Abs( difference.M21 ) + Math.Abs( difference.M22 ) + Math.Abs( difference.M23 )
			+ Math.Abs( difference.M31 ) + Math.Abs( difference.M32 ) + Math.Abs( difference.M33 );
		return axes < 0.02f && difference.Translation.Length() < 0.1f;
	}

	void AddMesh( ModelBuilder builder, SceneNode node, MeshData mesh, SceneNode[] skeleton, int surface, ObjectRef material )
	{
		var part = mesh.SubMeshes[surface];
		if ( part.IndexCount == 0 ) return;
		bool skinned = IsSkinned( mesh, skeleton );
		var joints = skinned ? skeleton.Select( b => indices[b] ).ToArray() : [indices[node]];
		var places = skinned
			? joints.Select( ( b, i ) => mesh.BindPoses[i] * bones[b].Bind ).ToArray()
			: [bones[joints[0]].Bind];

		var vertices = new SkinnedVertex[part.VertexCount];
		var matrices = mesh.BlendShapes.Length > 0 ? new Matrix4x4[part.VertexCount] : null;
		for ( int i = 0; i < vertices.Length; i++ )
		{
			int from = part.FirstVertex + i;
			var skin = skinned ? mesh.Skins[from] : new( 0, 0, 0, 0, new( 1, 0, 0, 0 ) );
			var matrix = places[skin.Bone0] * skin.Weights.x + places[skin.Bone1] * skin.Weights.y
				+ places[skin.Bone2] * skin.Weights.z + places[skin.Bone3] * skin.Weights.w;
			if ( matrices is not null ) matrices[i] = matrix;
			var vertex = Geometry.Vertex( mesh, from );
			var tangent = Geometry.Direction( matrix, (Vector3)vertex.Tangent );
			vertices[i] = new()
			{
				Position = matrix.Transform( vertex.Position ),
				Normal = Geometry.Direction( Geometry.NormalMatrix( matrix ), vertex.Normal ),
				Tangent = new( tangent.x, tangent.y, tangent.z, vertex.Tangent.w ),
				TexCoord = vertex.TexCoord,
				Color = vertex.Color,
				BlendIndices = new( (byte)joints[skin.Bone0], (byte)joints[skin.Bone1], (byte)joints[skin.Bone2], (byte)joints[skin.Bone3] ),
				BlendWeights = Weights( skin.Weights )
			};
			this.skin?[joints[skin.Bone0]].Add( vertices[i].Position );
		}

		var triangles = Geometry.Indices( mesh, part, places[0] );
		var result = new Mesh( mount.LoadMaterial( material ) ) { Bounds = BBox.FromPoints( vertices.Select( v => v.Position ) ) };
		result.CreateVertexBuffer( vertices.Length, vertices.AsSpan() );
		result.CreateIndexBuffer( triangles.Length, triangles.AsSpan() );
		foreach ( var shape in mesh.BlendShapes )
		{
			var deltas = new List<MorphDelta>();
			foreach ( var delta in shape.Deltas.Span )
			{
				int vertex = delta.Vertex - part.FirstVertex;
				if ( (uint)vertex >= (uint)part.VertexCount ) continue;
				var offset = matrices[vertex] with { Translation = default };
				deltas.Add( new( vertex, offset.Transform( Space.Position( delta.Position ) ), offset.Transform( Space.Direction( delta.Normal ) ) ) );
			}
			if ( deltas.Count > 0 ) result.AddMorph( shape.Name, System.Runtime.InteropServices.CollectionsMarshal.AsSpan( deltas ) );
		}
		builder.AddMesh( result );
	}

	/// <summary>Bytes that add up to exactly 255, with the rounding error on the strongest bone.</summary>
	static Color32 Weights( Vector4 weights )
	{
		int y = (int)MathF.Round( weights.y * 255 ), z = (int)MathF.Round( weights.z * 255 ), w = (int)MathF.Round( weights.w * 255 );
		return new( (byte)Math.Clamp( 255 - y - z - w, 0, 255 ), (byte)y, (byte)z, (byte)w );
	}

	/// <summary>The animations of a character with the names its model gives them. The one that plays first is at the start.</summary>
	public static List<(string Name, AnimationData Clip)> Clips( SceneNode root, bool isHuman, string[] include = null )
	{
		var result = new List<(string, AnimationData)>();
		if ( root.Component( ClassId.Animator ) is not { IsNull: false } animator ) return result;
		var (_, controller) = AnimatorData.Read( animator );
		if ( controller.Class != ClassId.AnimatorController ) return result;

		var data = new AnimatorControllerData( controller );
		var names = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var asset in data.Clips.Prepend( data.DefaultClip ).Where( c => !c.IsNull ).Distinct() )
		{
			if ( include is not null && !include.Contains( asset.Name ) ) continue;
			AnimationData clip;
			try
			{
				clip = new( asset );
			}
			catch ( NotSupportedException )
			{
				continue;
			}
			if ( clip.IsHumanoid && !isHuman ) continue;
			var name = clip.Name;
			for ( int i = 2; !names.Add( name ); i++ ) name = $"{clip.Name}_{i}";
			result.Add( (name, clip) );
		}
		return result;
	}

	void AddAnimation( ModelBuilder builder, string name, AnimationData clip )
	{
		var targets = new List<(int Bone, AnimationData.Binding Binding)>();
		foreach ( var binding in clip.Bindings )
			for ( int i = 1; i < bones.Count; i++ )
				if ( bones[i].Path == binding.Path ) targets.Add( (i, binding) );
		var body = clip.IsHumanoid ? avatar.Body.Select( p => (Bone: bones.FindIndex( b => b.Path == p.Path ), p.Index) ).ToArray() : [];
		if ( targets.Count == 0 && !body.Any( p => p.Bone >= 0 ) ) return;

		var animation = builder.AddAnimation( name, clip.SampleRate ).WithLooping( clip.IsLooping );
		var locals = new Transform[bones.Count];
		var world = new Matrix4x4[bones.Count];
		var poses = new Transform[bones.Count];
		var frame = new Transform[bones.Count];
		int frames = Math.Max( (int)MathF.Round( (clip.Stop - clip.Start) * clip.SampleRate ), 0 ) + 1;
		for ( int f = 0; f < frames; f++ )
		{
			float time = Math.Min( clip.Start + f / clip.SampleRate, clip.Stop );
			for ( int i = 0; i < locals.Length; i++ ) locals[i] = bones[i].Rest;
			var pose = body.Length > 0 ? avatar.Pose( clip, time ) : [];
			for ( int i = 0; i < body.Length; i++ )
			{
				var (bone, index) = body[i];
				if ( bone < 0 ) continue;
				locals[bone].Rotation = Space.Rotate( pose[index].Rotation );
				if ( i == 0 ) locals[bone].Position = Space.Position( pose[index].Position );
			}
			foreach ( var (bone, binding) in targets )
			{
				ref var local = ref locals[bone];
				switch ( binding.Target )
				{
					case AnimationData.Target.Position:
						local.Position = Space.Position( clip.EvaluateVector( binding.Curve, time ) );
						if ( clip.MovesObject && bones[bone].Node.Parent == pathRoot )
							local.Position = Space.Position( clip.EvaluateVector( binding.Curve, clip.Start ) ).WithZ( local.Position.z );
						break;
					case AnimationData.Target.Rotation: local.Rotation = Space.Rotate( clip.EvaluateRotation( binding.Curve, time ) ); break;
					case AnimationData.Target.Scale: local.Scale = Space.Size( clip.EvaluateVector( binding.Curve, time ) ); break;
					case AnimationData.Target.Euler: local.Rotation = Space.Rotate( Euler( clip.EvaluateVector( binding.Curve, time ), binding.Order ) ); break;
				}
			}

			for ( int i = 0; i < bones.Count; i++ )
			{
				int parent = bones[i].Parent;
				world[i] = parent < 0 ? Size : Matrix( locals[i] ) * world[parent];
				(bones[i].Offset * world[i]).TryDecompose( out poses[i] );
				// Bones only have one scale. Parts that are scaled away stay just above nothing.
				poses[i].Scale = Math.Max( (Math.Abs( poses[i].Scale.x ) + Math.Abs( poses[i].Scale.y ) + Math.Abs( poses[i].Scale.z )) / 3, 0.001f );
				frame[i] = parent < 0 ? poses[i] : poses[parent].ToLocal( poses[i] );
			}
			animation.AddFrame( frame );
		}
	}

	static Matrix4x4 Matrix( Transform t )
	{
		var matrix = Matrix4x4.CreateScale( t.Scale.x, t.Scale.y, t.Scale.z )
			* Matrix4x4.CreateFromQuaternion( new( t.Rotation.x, t.Rotation.y, t.Rotation.z, t.Rotation.w ) );
		matrix.Translation = new( t.Position.x, t.Position.y, t.Position.z );
		return matrix;
	}

	static Rotation Euler( Vector3 degrees, string order )
	{
		var result = Quaternion.Identity;
		foreach ( char name in order )
		{
			int axis = name - 'X';
			var (sin, cos) = MathF.SinCos( degrees[axis] * (MathF.PI / 360) );
			result = new Quaternion( axis == 0 ? sin : 0, axis == 1 ? sin : 0, axis == 2 ? sin : 0, cos ) * result;
		}
		return new( result.X, result.Y, result.Z, result.W );
	}
}
