using System;
using System.Collections.Generic;
using System.Linq;
using UnityMount.Formats;
using NMatrix = System.Numerics.Matrix4x4;
using NVector3 = System.Numerics.Vector3;

namespace UnityMount.Phasmophobia;

internal sealed class PhasmophobiaProps
{
	public readonly record struct Piece( Asset Mesh, Asset?[] Materials, NMatrix Transform );
	public readonly record struct Shape( UnityScene.Collider Collider, Asset? Mesh, NMatrix Transform );
	public sealed record Model( string Path, string Surface, float Mass, Piece[] Pieces, Shape[] Shapes );

	sealed class Candidate
	{
		public NMatrix Inverse { get; }
		public float Mass { get; }
		public bool Unsupported { get; set; }
		public List<Piece> Pieces { get; } = [];
		public List<Shape> Shapes { get; } = [];

		public Candidate( NMatrix inverse, float mass )
		{
			Inverse = inverse;
			Mass = mass;
		}
	}

	public List<Model> Models { get; } = [];
	public Dictionary<long, string> Placements { get; } = [];

	public static PhasmophobiaProps Read( Workspace content, UnityScene scene, string map )
	{
		var result = new PhasmophobiaProps();
		var objects = new PhasmophobiaObjects( scene );
		var candidates = new Dictionary<long, Candidate>();
		foreach ( var (id, body) in scene.Rigidbodies )
		{
			if ( !scene.IsMovableProp( id ) || !scene.World( id ).Active || objects.Role( id ) != ObjectRole.World ) continue;
			var pose = NMatrix.CreateFromQuaternion( scene.WorldRotation( id ) ) *
				NMatrix.CreateTranslation( scene.World( id ).Matrix.Translation );
			if ( NMatrix.Invert( pose, out var inverse ) )
				candidates[id] = new Candidate( inverse, float.IsFinite( body.Mass ) && body.Mass > 0 ? body.Mass : 1 );
		}
		if ( candidates.Count == 0 ) return result;

		foreach ( var (renderer, reference) in scene.Renderers() )
		{
			if ( !candidates.TryGetValue( objects.MovableOwner( renderer.Object ), out var candidate ) ) continue;
			if ( renderer.PartCount > 0 || content.Resolve( scene.File, reference, UnityClass.Mesh ) is not { } mesh )
			{
				candidate.Unsupported = true;
				continue;
			}
			var materials = renderer.Materials.Select( material => content.Resolve( scene.File, material, UnityClass.Material ) ).ToArray();
			candidate.Pieces.Add( new( mesh, materials, scene.World( renderer.Object ).Matrix * candidate.Inverse ) );
		}
		foreach ( var skin in scene.SkinnedRenderers() )
			if ( candidates.TryGetValue( objects.MovableOwner( skin.Renderer.Object ), out var candidate ) )
				candidate.Unsupported = true;

		foreach ( var collider in scene.Colliders )
		{
			if ( collider.Trigger || !candidates.TryGetValue( objects.MovableOwner( collider.Object ), out var candidate ) ) continue;
			var mesh = content.Resolve( scene.File, collider.Mesh, UnityClass.Mesh );
			candidate.Shapes.Add( new( collider with { Object = 0, Mesh = default }, mesh, scene.World( collider.Object ).Matrix * candidate.Inverse ) );
		}

		var surfaces = new PhasmophobiaSurfaces( content, scene );
		var byName = new Dictionary<string, List<Model>>( StringComparer.Ordinal );
		var paths = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var (id, candidate) in candidates )
		{
			if ( candidate.Unsupported || candidate.Pieces.Count == 0 ) continue;
			var name = TemplateName( scene.Nodes[id].Name );
			if ( !byName.TryGetValue( name, out var variants ) ) byName[name] = variants = [];
			var materials = candidate.Pieces[0].Materials;
			var surface = surfaces.ForObject( id, materials.Length == 1 ? materials[0] : null );
			var model = variants.FirstOrDefault( existing => existing.Surface == surface && Matches( existing, candidate ) );
			if ( model is null )
			{
				var suffix = variants.Count == 0 ? "" : $"_{variants.Count + 1}";
				var path = $"models/{map}/movable/{name}{suffix}";
				while ( !paths.Add( path ) ) path += $"_{id}";
				model = new Model( path, surface, candidate.Mass, candidate.Pieces.ToArray(), candidate.Shapes.ToArray() );
				variants.Add( model );
				result.Models.Add( model );
			}
			result.Placements[id] = model.Path;
		}
		return result;
	}

	static bool Matches( Model model, Candidate candidate )
	{
		if ( model.Mass != candidate.Mass || model.Pieces.Length != candidate.Pieces.Count || model.Shapes.Length != candidate.Shapes.Count ) return false;
		for ( var i = 0; i < model.Pieces.Length; i++ )
		{
			var a = model.Pieces[i];
			var b = candidate.Pieces[i];
			if ( a.Mesh != b.Mesh || !a.Materials.SequenceEqual( b.Materials ) || !SameTransform( a.Transform, b.Transform ) ) return false;
		}
		for ( var i = 0; i < model.Shapes.Length; i++ )
		{
			var a = model.Shapes[i];
			var b = candidate.Shapes[i];
			if ( a.Collider != b.Collider || a.Mesh != b.Mesh || !SameTransform( a.Transform, b.Transform ) ) return false;
		}
		return true;
	}

	// Removing the world pose leaves tiny differences between otherwise identical prefab instances.
	static bool SameTransform( NMatrix a, NMatrix b ) =>
		NVector3.DistanceSquared( a.Translation, b.Translation ) < 1e-8f &&
		NVector3.DistanceSquared( NVector3.TransformNormal( NVector3.UnitX, a ), NVector3.TransformNormal( NVector3.UnitX, b ) ) < 1e-8f &&
		NVector3.DistanceSquared( NVector3.TransformNormal( NVector3.UnitY, a ), NVector3.TransformNormal( NVector3.UnitY, b ) ) < 1e-8f &&
		NVector3.DistanceSquared( NVector3.TransformNormal( NVector3.UnitZ, a ), NVector3.TransformNormal( NVector3.UnitZ, b ) ) < 1e-8f;

	static string TemplateName( string name )
	{
		var dot = name.LastIndexOf( '.' );
		if ( dot > 0 && int.TryParse( name.AsSpan( dot + 1 ), out _ ) ) name = name[..dot];
		var bracket = name.LastIndexOf( " (", StringComparison.Ordinal );
		if ( bracket > 0 && name.EndsWith( ')' ) && int.TryParse( name.AsSpan( bracket + 2, name.Length - bracket - 3 ), out _ ) )
			name = name[..bracket];
		var key = PhasmophobiaMount.ResourceName( name );
		return key.Length > 0 ? key : "prop";
	}
}
