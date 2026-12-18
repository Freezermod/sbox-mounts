using Kind = Unity.ResourceIndex.Kind;

namespace Unity;

internal readonly record struct ModelKey( Kind Kind, ObjectRef Controller, ObjectRef[] Assets, int Layout )
{
	public bool Equals( ModelKey other ) => Kind == other.Kind && Layout == other.Layout && Controller == other.Controller && Assets.AsSpan().SequenceEqual( other.Assets );
	public override int GetHashCode() => HashCode.Combine( Kind, Layout, Controller, Assets.Length, Assets[0] );
}

/// <summary>A game object that makes a model, with the renderers and colliders that are part of it.</summary>
internal sealed class ModelSource
{
	/// <summary>Prefabs with more renderers than this are pieces of a level.</summary>
	const int LargestPrefab = 100;
	const int LargestProp = 20;

	public readonly record struct Part( SceneNode Node, RendererData Renderer, ObjectRef Mesh );

	public SceneNode Root { get; }

	/// <summary>How large the root object is in the world. Its parts are relative to it without this.</summary>
	public Vector3 Scale { get; }
	public List<Part> Parts { get; } = [];
	public List<(SceneNode Node, ColliderData Shape)> Shapes { get; } = [];
	public float? Mass => Root.Body?.Mass;

	public ModelSource( GameMount mount, SceneNode root, Kind kind )
	{
		Root = root;
		bool character = kind is Kind.Character or Kind.Rig;
		bool ownMeshOnly = kind == Kind.Mesh;
		Scale = ScaleOf( root );

		foreach ( var node in ownMeshOnly ? [root] : character ? root.Rig() : Attached( root ) )
		{
			Parts.AddRange( PartsOf( mount, node ).Where( p => !p.Renderer.IsBatched ) );
			if ( mount.IsPassable( node ) ) continue;
			foreach ( var component in node.Components )
				if ( ColliderData.Is( component.Class ) && new ColliderData( component ) is { IsSolid: true } shape ) Shapes.Add( (node, shape) );
		}

		// Renderers in a group's lower levels of detail are the same objects again.
		if ( !ownMeshOnly && LowerLods( root ) is { Count: > 0 } lower )
			Parts.RemoveAll( p => lower.Contains( p.Renderer.Self ) );
	}

	public static Vector3 ScaleOf( SceneNode root )
	{
		root.World.TryDecompose( out var transform );
		var scale = transform.Scale;
		static float Axis( float s ) => Math.Abs( s ) < 1e-4f ? 1 : Math.Abs( s );
		return new( Axis( scale.x ), Axis( scale.y ), Axis( scale.z ) );
	}

	// Only follow links needed to identify an independently spawnable object. Geometry, poses,
	// physics, skeletons and breakable pieces belong to the model loader.
	public static IEnumerable<(SceneNode Node, Kind Kind, ModelKey Key)> Find( GameMount mount, SceneNode node, bool prefab )
	{
		bool own = !node.Component( ClassId.MeshRenderer ).IsNull || !node.Component( ClassId.LODGroup ).IsNull;
		// A scene container can contain jointed props. Only look for a rig on a prefab
		// that has geometry or physics of its own.
		bool rig = prefab && (own || node.Body is not null || node.Components.Any( c => ColliderData.Is( c.Class ) ))
			&& node.Rig().Any( n => n.Body is not null && n.Components.Any( c => JointData.Is( c.Class ) ) );
		bool animated = rig || IsAnimated( node );
		bool separate = animated || node.DynamicBody is not null;
		if ( separate || prefab || own )
		{
			var nodes = (animated ? node.Rig() : Attached( node )).ToArray();
			var parts = new List<Part>();
			var lower = new HashSet<ObjectRef>();
			foreach ( var child in nodes )
			{
				ReadLods( child, lower );
				foreach ( var part in PartsOf( mount, child ) )
					if ( !part.Renderer.IsBatched ) parts.Add( part );
			}
			if ( lower.Count > 0 ) parts.RemoveAll( p => lower.Contains( p.Renderer.Self ) );
			bool whole = separate || prefab && parts.Count <= LargestPrefab;
			bool prop = parts.Any( p => p.Node == node ) || !node.Component( ClassId.LODGroup ).IsNull;
			if ( !whole && prop && parts.Count <= LargestProp ) whole = true;
			if ( !whole ) parts.RemoveAll( p => p.Node != node );
			if ( parts.Count > 0 )
			{
				var kind = rig ? Kind.Rig : animated ? Kind.Character : whole ? Kind.Model : Kind.Mesh;
				var controller = animated && !rig ? AnimatorData.Read( node.Component( ClassId.Animator ) ).Controller : default;
				var assets = new List<ObjectRef>();
				var layout = new HashCode();
				layout.Add( node.Body );
				if ( rig ) layout.Add( node.Object ); // joint references belong to this hierarchy
				foreach ( var part in parts )
				{
					if ( part.Node != node ) layout.Add( part.Node.RelativeTo( node ) );
					assets.Add( part.Mesh );
					assets.AddRange( part.Renderer.Materials );
				}
				foreach ( var child in nodes )
					foreach ( var component in child.Components )
						if ( ColliderData.Is( component.Class ) )
						{
							layout.Add( child.Layer );
							layout.Add( component.Class );
							layout.AddBytes( component.Open().RemainingData[12..] ); // exclude the owner reference
							if ( child != node ) layout.Add( child.RelativeTo( node ) );
						}
				yield return (node, kind, new( kind, controller, [.. assets], layout.ToHashCode() ));
			}
			if ( animated ) yield break;
			if ( whole && (separate || parts.Count > 0) )
			{
				foreach ( var parent in nodes )
					foreach ( var child in parent.Children )
						if ( child.IsActive && IsSeparate( child ) )
							foreach ( var model in Find( mount, child, false ) ) yield return model;
				yield break;
			}
		}

		foreach ( var child in node.Children )
			if ( child.IsActive )
				foreach ( var model in Find( mount, child, false ) ) yield return model;
	}

	/// <summary>Objects that move by themselves: characters and physics props.</summary>
	public static bool IsSeparate( SceneNode node ) => IsAnimated( node ) || node.DynamicBody is not null;

	static bool IsRenderer( ObjectRef component ) => component.Class is ClassId.MeshRenderer or ClassId.SkinnedMeshRenderer;

	static bool IsAnimated( SceneNode node ) =>
		node.Component( ClassId.Animator ) is { IsNull: false } animator && !AnimatorData.Read( animator ).Avatar.IsNull
		&& node.Rig().Any( n => !n.Component( ClassId.SkinnedMeshRenderer ).IsNull );

	/// <summary>This object and everything below it that doesn't move by itself.</summary>
	public static IEnumerable<SceneNode> Attached( SceneNode node )
	{
		yield return node;
		foreach ( var child in node.Children )
			if ( child.IsActive && !IsSeparate( child ) )
				foreach ( var part in Attached( child ) ) yield return part;
	}

	/// <summary>The enabled renderers on an object, with their meshes.</summary>
	public static IEnumerable<Part> PartsOf( GameMount mount, SceneNode node )
	{
		if ( mount.IsHidden( node.Layer ) ) yield break;
		foreach ( var component in node.Components )
		{
			if ( !IsRenderer( component ) ) continue;
			var renderer = new RendererData( component );
			if ( !renderer.IsEnabled || renderer.ShadowsOnly ) continue;
			if ( renderer.Materials.Any( mount.Markers.Contains ) ) continue;
			var mesh = renderer.SkinnedMesh;
			if ( component.Class == ClassId.MeshRenderer && node.Component( ClassId.MeshFilter ) is { IsNull: false } filter )
			{
				var reader = filter.Open();
				reader.Reference();
				mesh = reader.Reference();
			}
			if ( !mesh.IsNull && mesh.Class == ClassId.Mesh ) yield return new( node, renderer, mesh );
		}
	}

	/// <summary>Renderers that only show from further away.</summary>
	public static HashSet<ObjectRef> LowerLods( SceneNode root )
	{
		var lower = new HashSet<ObjectRef>();
		foreach ( var node in root.Active() ) ReadLods( node, lower );
		return lower;
	}

	static void ReadLods( SceneNode node, HashSet<ObjectRef> lower )
	{
		if ( node.Component( ClassId.LODGroup ) is not { IsNull: false } group ) return;
		var reader = group.Open();
		reader.Skip( 36 ); // owner, bounds and fading
		var levels = reader.Array( () =>
		{
			reader.Skip( 8 ); // height and fade width
			return reader.References();
		} );
		if ( !reader.Bool() || levels.Length < 2 ) return;
		for ( int i = 1; i < levels.Length; i++ ) lower.UnionWith( levels[i] );
		lower.ExceptWith( levels[0] );
	}
}
