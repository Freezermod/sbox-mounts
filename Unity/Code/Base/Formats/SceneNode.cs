using System.Numerics;

namespace Unity;

internal readonly record struct BodyData( float Mass, float LinearDamping, float AngularDamping );

/// <summary>Follow transform references within a single hierarchy. A prop never needs the rest of its level.</summary>
internal sealed class SceneNode
{
	public ObjectRef Object { get; }
	public string Name { get; }
	public int Layer { get; }
	public bool IsActive { get; }
	public ObjectRef[] Components { get; }
	public SceneNode Parent { get; }

	public BodyData? Body { get; }

	// Only a non-kinematic body splits a prop from its parent.
	public BodyData? DynamicBody { get; }
	public SceneNode[] Children => field ??= ReadChildren();
	Matrix4x4? world;
	public Matrix4x4 World => world ??= Parent is null ? Local : Local * Parent.World;
	Matrix4x4? local;
	public Matrix4x4 Local => local ??= ReadLocal();

	public SceneNode( ObjectRef obj, SceneNode parent = null )
	{
		Object = obj;
		Parent = parent;
		var reader = obj.Open();
		Components = reader.References();
		Layer = reader.Int32();
		Name = reader.String();
		reader.Skip( 2 );
		IsActive = reader.Bool();
		if ( Component( ClassId.Rigidbody ) is { IsNull: false } body )
		{
			var physics = body.Open();
			physics.Skip( 12 ); // owner
			Body = new BodyData( physics.Single(), physics.Single(), physics.Single() );
			if ( body.File.Fields.HasLayerOverrides( ClassId.Rigidbody ) )
				physics.Skip( 40 + 8 + 2 ); // centre of mass, inertia, layers and automatic calculation flags
			physics.Skip( 1 ); // gravity
			if ( !physics.Bool() ) DynamicBody = Body;
		}
	}

	Matrix4x4 ReadLocal()
	{
		var reader = Components[0].Open();
		reader.Skip( 12 );
		var rotation = reader.Quaternion();
		return Space.Matrix( reader.Vector3(), rotation, reader.Vector3() );
	}

	SceneNode[] ReadChildren()
	{
		var reader = Components[0].Open();
		reader.Skip( 52 );
		var children = new SceneNode[reader.Count( 12 )];
		for ( int i = 0; i < children.Length; i++ )
			children[i] = new( reader.Reference().Open().Reference(), this );
		return children;
	}

	// A model selected inside a level inherits its parents' scale and name context.
	public static SceneNode Read( ObjectRef obj )
	{
		var reader = obj.Open();
		reader.Skip( 4 );
		return ReadTransform( reader.Reference() );
	}

	static SceneNode ReadTransform( ObjectRef transform )
	{
		var reader = transform.Open();
		var obj = reader.Reference();
		reader.Skip( 40 );
		reader.SkipArray( 12 );
		var parent = reader.Reference();
		return new( obj, parent.IsNull ? null : ReadTransform( parent ) );
	}

	public static IEnumerable<SceneNode> Roots( SerializedFile file )
	{
		foreach ( var transform in file.All( ClassId.Transform ) )
		{
			var reader = transform.Open();
			var obj = reader.Reference();
			reader.Skip( 40 );
			reader.SkipArray( 12 );
			if ( reader.Reference().IsNull && !obj.IsNull ) yield return new( obj );
		}
	}

	public Matrix4x4 RelativeTo( SceneNode ancestor )
	{
		var matrix = Matrix4x4.Identity;
		for ( var node = this; node != ancestor; node = node.Parent ) matrix *= node.Local;
		return matrix;
	}

	// A prefab can wrap the character. Its first animator owns the skeleton.
	public IEnumerable<SceneNode> Rig() => Active( singleRig: !Component( ClassId.Animator ).IsNull );

	public IEnumerable<SceneNode> Active( bool singleRig = false )
	{
		yield return this;
		foreach ( var child in Children )
		{
			if ( !child.IsActive ) continue;
			// A held item can have its own skeleton and animation controller.
			if ( singleRig && child.Component( ClassId.Animator ) is { IsNull: false } animator && !AnimatorData.Read( animator ).Avatar.IsNull ) continue;
			foreach ( var node in child.Active( singleRig ) ) yield return node;
		}
	}

	public ObjectRef Component( ClassId type )
	{
		foreach ( var c in Components )
			if ( c.Class == type ) return c;
		return default;
	}

	public override string ToString() => Parent is null ? Name : $"{Parent}/{Name}";
}
