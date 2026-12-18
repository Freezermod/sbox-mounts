using System.Numerics;

namespace Unity;

internal sealed partial class CharacterBuilder
{
	readonly List<(ObjectRef Owner, JointData Joint)> joints = [];

	// A shared mesh binds the same vertex indices to the same bone slots in both prefabs.
	// Require a complete mapping before using a separate rig, even for identical bone names.
	Dictionary<SceneNode, SceneNode> FindLimbs( ModelSource physics, Dictionary<ObjectRef, SceneNode> nodes )
	{
		// Keep intermediate links even without a collider. An unconnected transform used
		// to sync the prefab itself isn't a limb.
		var connected = new HashSet<ObjectRef>();
		foreach ( var node in physics.Root.Rig() )
		{
			if ( node.Body is null ) continue;
			foreach ( var component in node.Components )
			{
				if ( !JointData.Is( component.Class ) ) continue;
				var joint = JointData.Read( component );
				if ( joint.Body.IsNull ) continue;
				var owner = node.Component( ClassId.Rigidbody );
				joints.Add( (owner, joint) );
				connected.Add( owner );
				connected.Add( joint.Body );
			}
		}

		var limbs = new Dictionary<SceneNode, SceneNode>();
		foreach ( var node in physics.Root.Rig() )
			if ( node.Body is not null && connected.Contains( node.Component( ClassId.Rigidbody ) ) ) limbs[node] = node;
		if ( limbs.Count < 2 ) return null;
		if ( physics == source ) return limbs;

		var remap = new Dictionary<ObjectRef, SceneNode>();
		foreach ( var part in physics.Parts )
		{
			var other = source.Parts.FirstOrDefault( p => p.Mesh == part.Mesh );
			if ( other.Renderer is null ) continue;
			var from = part.Renderer.Bones;
			var to = other.Renderer.Bones;
			if ( from.Length != to.Length ) return null;
			for ( int i = 0; i < from.Length; i++ )
			{
				if ( from[i].IsNull || !nodes.TryGetValue( to[i], out var bone ) ) continue;
				if ( !remap.TryAdd( from[i], bone ) && remap[from[i]] != bone ) return null;
			}
		}

		if ( remap.Count == 0 ) return null;

		// Bones without skin weights have no slot. Follow the actual hierarchy from a
		// matched child or parent, requiring the same bone at each step.
		foreach ( var node in physics.Root.Rig() )
		{
			if ( !remap.TryGetValue( node.Component( ClassId.Transform ), out var target ) ) continue;
			for ( var parent = node.Parent; parent is not null && target != source.Root; parent = parent.Parent )
			{
				target = target.Parent;
				if ( target.Name != parent.Name || !remap.TryAdd( parent.Component( ClassId.Transform ), target ) ) break;
			}
		}

		SceneNode Map( SceneNode node )
		{
			if ( remap.TryGetValue( node.Component( ClassId.Transform ), out var target ) ) return target;
			if ( node == physics.Root ) return source.Root;
			if ( Map( node.Parent ) is not { } parent ) return null;
			SceneNode match = null;
			foreach ( var child in parent.Children )
			{
				if ( child.Name != node.Name ) continue;
				if ( match is not null ) return null;
				match = child;
			}
			return match;
		}

		var assigned = new HashSet<SceneNode>();
		foreach ( var limb in limbs.Keys )
		{
			if ( Map( limb ) is not { } target || !assigned.Add( target ) ) return null;
			limbs[limb] = target;
		}
		return limbs;
	}

	void AddPhysics( ModelBuilder builder, ModelSource physics, Dictionary<SceneNode, SceneNode> limbs )
	{
		var parts = new List<PhysicsBodyBuilder>( limbs.Count );
		var bodies = new Dictionary<ObjectRef, (int Index, Transform Pose, Vector3 Scale)>();
		foreach ( var (limb, target) in limbs )
		{
			var bone = bones[indices[target]];
			bone.Bind.TryDecompose( out var transform );
			var settings = limb.Body.Value;
			var body = builder.AddBody( settings.Mass, boneName: bone.Name )
				.SetBindPose( bone.Pose ).SetDamping( settings.LinearDamping, settings.AngularDamping );
			parts.Add( body );
			bodies.Add( limb.Component( ClassId.Rigidbody ), (bodies.Count, bone.Pose, transform.Scale) );
		}

		mount.ConfigureBodies( physics, parts );
		foreach ( var (node, shape) in physics.Shapes )
		{
			var owner = node;
			while ( owner is not null && owner.Body is null ) owner = owner.Parent;
			if ( owner is null || !bodies.TryGetValue( owner.Component( ClassId.Rigidbody ), out var body ) ) continue;
			var scale = Matrix4x4.CreateScale( body.Scale.x, body.Scale.y, body.Scale.z );
			parts[body.Index].Surface ??= Surface.FindByName( mount.SurfaceName( shape.Surface ) );
			Geometry.AddShape( parts[body.Index], shape.Mesh.IsNull ? null : new( mount.Data, shape.Mesh ), shape, node.RelativeTo( owner ) * scale, true );
		}

		foreach ( var (owner, joint) in joints )
		{
			if ( !bodies.TryGetValue( owner, out var child ) || !bodies.TryGetValue( joint.Body, out var parent ) ) continue;

			// Unity measures the connected body's rotation relative to the owner. Reversing
			// the body order cancels the handedness change, so the twist limits stay signed.
			// With no twist axis there is no frame in which to apply angular limits.
			var axis = joint.Axis.IsNearZeroLength ? Rotation.Identity : Rotation.LookAt( Space.Direction( joint.Axis ) ) * Rotation.FromPitch( 90 );
			var b = new Transform( Space.Position( joint.Anchor ) * child.Scale, axis );
			var a = parent.Pose.ToLocal( child.Pose.ToWorld( b ) );
			if ( joint.ConnectedAnchor is { } connected ) a.Position = Space.Position( connected ) * parent.Scale;

			PhysicsJointBuilder link;
			if ( joint.Axis.IsNearZeroLength )
				link = builder.AddBallJoint( parent.Index, child.Index, a, b );
			else if ( joint.Swing == 0 )
			{
				var hinge = builder.AddHingeJoint( parent.Index, child.Index, a, b );
				if ( joint.Twist is { } twist ) hinge.WithTwistLimit( twist.x, twist.y );
				link = hinge;
			}
			else
			{
				var ball = builder.AddBallJoint( parent.Index, child.Index, a, b );
				if ( joint.Swing is { } swing ) ball.WithSwingLimit( swing );
				if ( joint.Twist is { } twist ) ball.WithTwistLimit( twist.x, twist.y );
				link = ball;
			}
			link.EnableCollision = joint.Collision;
		}
	}
}
