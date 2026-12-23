using Sandbox;
using System;

namespace UnityMount.Phasmophobia;

public sealed class MountedStrandLink
{
	public int Parent { get; set; }
	public int[] Particles { get; set; }
}

public sealed class MountedStrandCurtain : Component
{
	[Property] public MountedClothPanel Panel { get; set; }
	[Property] public MountedStrandLink[] Links { get; set; } = [];
	MountedClothDoor.ClothPanel fabric;
	struct Node
	{
		public Vector3 Rest, Position, Previous;
		public float Limit, Length, Twist, Spin;
	}
	Node[] nodes;
	float remaining, accumulator;
	Vector3 previousEye;

	protected override void OnDisabled()
	{
		fabric?.Delete();
		fabric = null;
	}

	protected override void OnUpdate()
	{
		if ( Panel is null || Application.IsHeadless || !Scene.Camera.IsValid() ) return;
		if ( fabric is null )
		{
			fabric = new( Panel, Scene.SceneWorld, false );
			nodes = new Node[Links.Length];
			for ( var i = 0; i < nodes.Length; i++ )
			{
				var link = Links[i];
				ref var node = ref nodes[i];
				node.Limit = float.MaxValue;
				foreach ( var particle in link.Particles )
				{
					node.Rest += Panel.Rest[particle];
					node.Limit = Math.Min( node.Limit, Panel.MaxDistances[particle] );
				}
				node.Rest /= link.Particles.Length;
				node.Previous = node.Position = node.Rest;
				if ( link.Parent >= 0 ) node.Length = node.Rest.Distance( nodes[link.Parent].Rest );
			}
			fabric.Upload( WorldTransform );
			fabric.SetVisible( true );
		}

		var eye = WorldTransform.PointToLocal( Scene.Camera.WorldPosition );
		if ( Math.Abs( eye.y ) < 22 && Math.Abs( eye.x ) < 80 && eye.z < 0 && eye.z > -125 ) remaining = 5;
		if ( remaining <= 0 ) { previousEye = eye; return; }
		remaining -= Time.Delta;
		const float step = 1f / 90;
		accumulator += Math.Min( Time.Delta, 0.08f );
		if ( previousEye.Distance( eye ) > 40 ) previousEye = eye;
		var movement = (eye - previousEye) / Math.Max( 1, (int)(accumulator / step) );
		while ( accumulator >= step )
		{
			previousEye += movement;
			Step( previousEye, movement, step );
			accumulator -= step;
		}
		for ( var i = 0; i < nodes.Length; i++ )
		{
			ref var node = ref nodes[i];
			if ( remaining <= 0 )
			{
				node.Position = node.Previous = node.Rest;
				node.Twist = node.Spin = 0;
			}
			// Rotate each cross section with the local curve, including roll
			// from sliding around the player. The top row stays pinned.
			var parent = Links[i].Parent;
			var rotation = Rotation.Identity;
			if ( parent >= 0 && node.Limit > 0 )
			{
				var end = i + 1 < nodes.Length && Links[i + 1].Parent == i ? i + 1 : i;
				var axis = nodes[end].Position - nodes[parent].Position;
				if ( axis.LengthSquared > 0.001f )
					rotation = Rotation.FromToRotation( Vector3.Down, axis.Normal ) * Rotation.FromAxis( Vector3.Down, node.Twist );
			}
			foreach ( var particle in Links[i].Particles )
				fabric.Positions[particle] = node.Position + rotation * (Panel.Rest[particle] - node.Rest);
		}
		fabric.Upload( WorldTransform );
	}

	void Step( Vector3 eye, Vector3 movement, float dt )
	{
		var gravity = Panel.Gravity ? Vector3.Down * (9.81f * Resources.UnityCoordinates.UnitsPerMeter) : Vector3.Zero;
		var retention = MathF.Exp( -(1 + 5 * Math.Clamp( Panel.Damping, 0, 1 )) * dt );
		for ( var i = 0; i < nodes.Length; i++ )
		{
			ref var n = ref nodes[i];
			if ( n.Limit == 0 ) continue;
			var velocity = (n.Position - n.Previous) * retention;
			n.Previous = n.Position;
			n.Position += velocity + (gravity + (n.Rest - n.Position) * 0.6f) * (dt * dt);
			var parent = Links[i].Parent;
			var above = parent >= 0 ? nodes[parent].Twist : 0;
			var below = i + 1 < nodes.Length && Links[i + 1].Parent == i ? nodes[i + 1].Twist : n.Twist;
			n.Spin += (90 * (above + below - 2 * n.Twist) - 12 * n.Twist - 3 * n.Spin) * dt;
			n.Twist = Math.Clamp( n.Twist + n.Spin * dt, -80, 80 );
		}

		// Keep link lengths under gravity. The local player's capsule moves
		// the cloth without applying a reciprocal impulse to the controller.
		for ( var pass = 0; pass < 10; pass++ )
		for ( var i = 0; i < nodes.Length; i++ )
		{
			ref var n = ref nodes[i];
			if ( n.Limit == 0 || Links[i].Parent < 0 ) continue;
			ref var above = ref nodes[Links[i].Parent];
			var link = n.Position - above.Position;
			var delta = link - link.Normal * n.Length;
			if ( above.Limit > 0 )
			{
				delta *= 0.5f;
				above.Position += delta;
			}
			n.Position -= delta;
			// A single wide capsule held each strand straight from head to feet.
			// Approximate the head, shoulders and lower body separately.
			var offset = n.Position - eye;
			var height = offset.z;
			offset.z -= Math.Clamp( height, -54, 0 );
			var radius = 8 + 6 * Math.Clamp( 1 - Math.Abs( height + 12 ) / 14, 0, 1 );
			if ( offset.LengthSquared < radius * radius )
			{
				var normal = offset.Normal;
				n.Position += normal * (radius - offset.Length);
				if ( pass == 0 )
				{
					var slide = movement - (n.Position - n.Previous);
					var roll = Vector3.Cross( normal, slide ).z;
					n.Spin += Math.Clamp( roll * 25, -80, 80 );
				}
			}
			var travel = n.Position - n.Rest;
			if ( travel.Length > n.Limit ) n.Position = n.Rest + travel.Normal * n.Limit;
		}
	}
}
