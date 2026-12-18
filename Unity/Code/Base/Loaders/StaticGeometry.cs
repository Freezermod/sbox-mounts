using System.Runtime.InteropServices;

namespace Unity;

/// <summary>
/// The parts of a level that never move. What's solid is drawn in batches of one material each, where copies of an object
/// use the same vertices.
/// </summary>
internal sealed class StaticGeometry
{
	public sealed record Part( Vertex[] Vertices, int[] Indices, BBox Bounds );

	readonly record struct Fragment( Part Part, Transform Transform )
	{
		public bool IsMirrored => Transform.Scale.x * Transform.Scale.y * Transform.Scale.z < 0;
		public BBox Bounds => Part.Bounds.Transform( Transform );
	}

	readonly Dictionary<(Material Material, bool Shadows), List<Fragment>> batches = [];
	readonly Dictionary<string, PhysicsBodyBuilder> bodies = [];

	public void Add( Part part, Transform transform, Material material, bool shadows )
	{
		if ( material is null || part.Indices.Length == 0 ) return;
		if ( !batches.TryGetValue( (material, shadows), out var fragments ) ) batches[(material, shadows)] = fragments = [];
		fragments.Add( new( part, transform ) );
	}

	public PhysicsBodyBuilder Body( string surface )
	{
		if ( !bodies.TryGetValue( surface, out var body ) )
			bodies[surface] = body = new() { Surface = Surface.FindByName( surface ), Mass = 1000 };
		return body;
	}

	public PhysicsGroupDescription CreatePhysics( string path ) =>
		bodies.Count == 0 ? null : PhysicsGroupDescription.Create( $"{path}/world.vphys", [.. bodies.Values], [.. bodies.Values.Select( b => b.Surface )] );

	/// <summary>Returns the models, which have to be kept for as long as the level is loaded.</summary>
	public List<Model> Build( GameObject parent, string path )
	{
		var models = new List<Model>();
		foreach ( var ((material, shadows), fragments) in batches )
		{
			// Batches always count as solid, which would hide everything behind water and glass.
			if ( material.GetFeature( "F_TRANSLUCENT" ) != 0 )
			{
				foreach ( var copies in fragments.GroupBy( f => f.Part ) )
					models.Add( BuildTranslucent( parent, $"{path}/static_{models.Count}", material, shadows, copies ) );
				continue;
			}
			foreach ( var batch in fragments.Chunk( AggregateRenderer.MaxFragments ) )
				models.Add( BuildBatch( parent, $"{path}/static_{models.Count}", material, shadows, batch ) );
		}
		return models;
	}

	static Model BuildTranslucent( GameObject parent, string name, Material material, bool shadows, IGrouping<Part, Fragment> copies )
	{
		var part = copies.Key;
		var mesh = new Mesh( material ) { Bounds = part.Bounds };
		mesh.CreateVertexBuffer<Vertex>( part.Vertices.Length, part.Vertices );
		mesh.CreateIndexBuffer( part.Indices.Length, part.Indices );
		var model = Model.Builder.WithName( name ).AddMesh( mesh ).Create();
		foreach ( var copy in copies )
		{
			var go = new GameObject( false, "Static geometry" ) { Parent = parent, LocalTransform = copy.Transform, IsStatic = true };
			go.Tags.Add( "world" );
			var renderer = go.AddComponent<ModelRenderer>();
			renderer.Model = model;
			renderer.RenderType = shadows ? ModelRenderer.ShadowRenderType.On : ModelRenderer.ShadowRenderType.Off;
			go.Enabled = true;
		}
		return model;
	}

	static Model BuildBatch( GameObject parent, string name, Material material, bool shadows, Fragment[] batch )
	{
		var vertices = new List<Vertex>();
		var indices = new List<int>();
		var firstVertices = new Dictionary<Part, int>( ReferenceEqualityComparer.Instance );
		var firstIndices = new Dictionary<(int FirstVertex, bool Mirrored), int>();
		var bounds = batch[0].Bounds;
		foreach ( var fragment in batch )
		{
			bounds = bounds.AddBBox( fragment.Bounds );
			if ( firstVertices.TryAdd( fragment.Part, vertices.Count ) ) vertices.AddRange( fragment.Part.Vertices );
			if ( !firstIndices.TryAdd( (firstVertices[fragment.Part], fragment.IsMirrored), indices.Count ) ) continue;
			int first = indices.Count;
			indices.AddRange( fragment.Part.Indices );
			// A batch is drawn at once, so it can't turn mirrored triangles around by itself.
			if ( fragment.IsMirrored ) Geometry.Flip( CollectionsMarshal.AsSpan( indices )[first..] );
		}

		var mesh = new Mesh( material ) { Bounds = bounds };
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.SetVertexRange( 0, batch[0].Part.Vertices.Length );
		mesh.SetIndexRange( 0, batch[0].Part.Indices.Length );
		foreach ( var fragment in batch.Skip( 1 ) )
		{
			int firstVertex = firstVertices[fragment.Part];
			mesh.AddSubMesh( material, firstIndices[(firstVertex, fragment.IsMirrored)], fragment.Part.Indices.Length, firstVertex, fragment.Part.Vertices.Length );
		}

		var model = Model.Builder.WithName( name ).WithViewBounds( bounds ).AddMesh( mesh ).Create();
		var go = new GameObject( false, "Static geometry" ) { Parent = parent, IsStatic = true };
		go.Tags.Add( "world" );
		var renderer = go.AddComponent<AggregateRenderer>();
		renderer.Model = model;
		renderer.Fragments = [.. batch.Select( f => new AggregateFragmentInfo( f.Part.Bounds ) { LocalTransform = f.Transform } )];
		renderer.RenderType = shadows ? ModelRenderer.ShadowRenderType.On : ModelRenderer.ShadowRenderType.Off;
		go.Enabled = true;
		return model;
	}
}
