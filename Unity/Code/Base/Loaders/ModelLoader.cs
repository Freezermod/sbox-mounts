using System.Numerics;
using Sandbox.ModelEditor.Nodes;

namespace Unity;

internal sealed class ModelLoader( ObjectRef asset, ResourceIndex.Kind kind, ObjectRef rig ) : ResourceLoader<GameMount>
{
	public bool IsCharacter => kind is ResourceIndex.Kind.Character or ResourceIndex.Kind.Rig;
	public Vector3 Scale { get; private set; }
	readonly record struct Piece( ObjectRef Object, ResourceIndex.Kind Kind, Matrix4x4 Place );
	Piece[] pieces;

	Piece[] Pieces( SceneNode root = null )
	{
		if ( pieces is not null ) return pieces;
		root ??= SceneNode.Read( asset );
		var parent = Host.PiecesOf( root );
		if ( parent.IsNull || !Matrix4x4.Invert( root.World, out var inverse ) ) return pieces = [];
		var origin = inverse * ScaleMatrix( ModelSource.ScaleOf( root ) );
		return pieces = [.. ModelSource.Find( Host, SceneNode.Read( parent ), false ).Select( p => new Piece( p.Node.Object, p.Kind, p.Node.World * origin ) )];
	}

	static Matrix4x4 ScaleMatrix( Vector3 scale ) => Matrix4x4.CreateScale( scale.x, scale.y, scale.z );

	protected override object Load()
	{
		var source = new ModelSource( Host, SceneNode.Read( asset ), kind );
		Scale = source.Scale;
		if ( IsCharacter )
		{
			var physics = kind == ResourceIndex.Kind.Rig ? source : null;
			if ( !rig.IsNull ) physics = new( Host, SceneNode.Read( rig ), ResourceIndex.Kind.Rig );
			return new CharacterBuilder( Host, source ).Build( Path, physics );
		}

		var size = ScaleMatrix( Scale );
		return new PropBuilder( Host, source ).Build( Path, size, Pieces( source.Root ).Length );
	}

	protected override ResourceLoader ResolveChild( string name, out ResourceType type )
	{
		type = ResourceType.Model;
		if ( IsCharacter || !name.EndsWith( ".vmdl", StringComparison.OrdinalIgnoreCase )
			|| !int.TryParse( name.AsSpan( 0, name.Length - 5 ), out int i ) || i < 0 ) return null;

		// A saved scene can reference debris before its parent has been loaded.
		var children = Pieces();
		if ( i >= children.Length ) return null;
		var piece = children[i];
		return new PieceLoader( piece.Object, piece.Kind, piece.Place ) { Flags = ResourceFlags.DeveloperOnly };
	}

	sealed class PieceLoader( ObjectRef obj, ResourceIndex.Kind kind, Matrix4x4 place ) : ResourceLoader<GameMount>
	{
		protected override object Load() => new PropBuilder( Host, new( Host, SceneNode.Read( obj ), kind ) ).Build( Path, place, 0 );
	}
}

file sealed class PropBuilder( GameMount mount, ModelSource source )
{
	/// <summary>How fast a breakable prop has to hit something, which is about what it reaches by falling off a table.</summary>
	const float BreakSpeed = 200;
	const float PieceTime = 10;

	public Model Build( string path, Matrix4x4 size, int pieces )
	{
		var root = source.Root;
		var builder = Model.Builder.WithName( path );
		var meshes = new Dictionary<ObjectRef, MeshData>();
		MeshData Mesh( ObjectRef asset )
		{
			if ( asset.IsNull ) return null;
			return meshes.TryGetValue( asset, out var mesh ) ? mesh : meshes[asset] = new( mount.Data, asset );
		}

		foreach ( var group in source.Parts.SelectMany( Surfaces ).GroupBy( s => s.Material ) )
		{
			var vertices = new List<Vertex>();
			var indices = new List<int>();
			foreach ( var (_, part, surface) in group )
			{
				var mesh = Mesh( part.Mesh );
				var matrix = part.Node.RelativeTo( root ) * size;
				int first = vertices.Count;
				vertices.AddRange( Geometry.Vertices( mesh, mesh.SubMeshes[surface], matrix ) );
				indices.AddRange( Geometry.Indices( mesh, mesh.SubMeshes[surface], matrix ).Select( i => i + first ) );
			}
			if ( indices.Count == 0 ) continue;

			var result = new Mesh( mount.LoadMaterial( group.Key ) ) { Bounds = BBox.FromPoints( vertices.Select( v => v.Position ) ) };
			result.CreateVertexBuffer( vertices.Count, vertices );
			result.CreateIndexBuffer( indices.Count, indices );
			builder.AddMesh( result );
		}

		if ( source.Shapes.Count > 0 )
		{
			var material = source.Shapes.Select( s => s.Shape.Surface ).FirstOrDefault( s => s is not null );
			var body = builder.AddBody( source.Mass ?? 0, Surface.FindByName( mount.SurfaceName( material ) ) );
			if ( root.Body is { } settings ) body.SetDamping( settings.LinearDamping, settings.AngularDamping );
			// A prop can move even when its source prefab was static. Triangle meshes are for level geometry.
			foreach ( var (node, shape) in source.Shapes )
				Geometry.AddShape( body, Mesh( shape.Mesh ), shape, node.RelativeTo( root ) * size, isDynamic: true );
		}
		if ( pieces > 0 )
		{
			builder.WithData( new ModelPropData { Health = 1, MinImpactDamageSpeed = BreakSpeed, ImpactDamage = Math.Max( (source.Mass ?? 0) / 10, 1 ) } );
			builder.WithData( Enumerable.Range( 0, pieces ).Select( i => new ModelBreakPiece { Model = $"{path}/{i}.vmdl", FadeTime = PieceTime, CollisionTags = "debris", IsClientOnly = true } ).ToArray() );
		}
		return builder.Create();

		IEnumerable<(ObjectRef Material, ModelSource.Part Part, int Surface)> Surfaces( ModelSource.Part part )
		{
			int count = Math.Min( part.Renderer.Materials.Length, Mesh( part.Mesh ).SubMeshes.Length );
			for ( int i = 0; i < count; i++ ) yield return (part.Renderer.Materials[i], part, i);
		}
	}
}
