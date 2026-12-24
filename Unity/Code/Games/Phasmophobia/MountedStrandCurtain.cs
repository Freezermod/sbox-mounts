using Sandbox;
using System;
using System.Collections.Generic;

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
	sealed class Contact
	{
		public PlayerController Player;
		public Vector3 Top, Movement;
		public float Radius, Span;
		public bool Seen;
	}
	readonly List<Contact> contacts = [];
	BBox bounds;

	protected override void OnDisabled()
	{
		fabric?.Delete();
		fabric = null;
		contacts.Clear();
		remaining = accumulator = 0;
	}

	protected override void OnUpdate()
	{
		if ( Panel is null || Application.IsHeadless ) return;
		if ( fabric is null )
		{
			fabric = new( Panel, Scene.SceneWorld, false );
			nodes = new Node[Links.Length];
			bounds = BBox.FromPoints( Panel.Rest );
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

		const float step = 1f / 90;
		accumulator += Math.Min( Time.Delta, 0.08f );
		var steps = (int)(accumulator / step);
		if ( steps == 0 ) return;
		accumulator -= steps * step;
		UpdateContacts( steps );
		if ( contacts.Count > 0 ) remaining = 5;
		if ( remaining <= 0 ) return;
		remaining -= steps * step;
		for ( var frame = 0; frame < steps; frame++ )
		{
			foreach ( var contact in contacts ) contact.Top += contact.Movement;
			Step( step );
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

	// Each client simulates the visual cloth against all controllers it sees,
	// including network proxies. Spectator and third-person cameras have no mass.
	void UpdateContacts( int steps )
	{
		foreach ( var contact in contacts ) contact.Seen = false;
		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
		{
			if ( !player.Active ) continue;
			var feet = WorldTransform.PointToLocal( player.WorldPosition );
			var head = WorldTransform.PointToLocal( player.WorldTransform.PointToWorld( Vector3.Up * player.CurrentHeight ) );
			var radius = feet.Distance( WorldTransform.PointToLocal( player.WorldTransform.PointToWorld( Vector3.Forward * player.BodyRadius ) ) );
			if ( radius <= 0 || feet.z > bounds.Maxs.z || head.z < bounds.Mins.z ||
				Math.Abs( feet.x - bounds.Center.x ) > bounds.Size.x * 0.5f + 2 * radius ||
				Math.Abs( feet.y - bounds.Center.y ) > bounds.Size.y * 0.5f + 2 * radius ) continue;

			Contact body = null;
			foreach ( var contact in contacts )
				if ( contact.Player == player ) { body = contact; break; }
			var top = head - Vector3.Up * (radius * 0.5f);
			if ( body is null )
			{
				body = new() { Player = player, Top = top };
				contacts.Add( body );
			}
			body.Seen = true;
			body.Radius = radius;
			body.Span = Math.Max( 0, head.z - feet.z - radius );
			if ( top.Distance( body.Top ) > 3 * radius ) body.Top = top;
			body.Movement = (top - body.Top) / steps;
		}
		contacts.RemoveAll( c => !c.Seen );
	}

	void Step( float dt )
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

		// Keep link lengths under gravity. Player contacts move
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
			foreach ( var body in contacts )
			{
				// Narrow the collision profile above and below the shoulders.
				var offset = n.Position - body.Top;
				var height = offset.z;
				offset.z -= Math.Clamp( height, -body.Span, 0 );
				var shoulder = Math.Clamp( 1 - Math.Abs( height / body.Radius + 0.75f ), 0, 1 );
				var radius = body.Radius * (0.5f + 0.375f * shoulder);
				if ( offset.LengthSquared >= radius * radius ) continue;
				var normal = offset.LengthSquared > 0.0001f ? offset.Normal : Vector3.Left;
				n.Position += normal * (radius - offset.Length);
				if ( pass == 0 )
				{
					var slide = body.Movement - (n.Position - n.Previous);
					var roll = Vector3.Cross( normal, slide ).z;
					n.Spin += Math.Clamp( roll * 25, -80, 80 );
				}
			}
			var travel = n.Position - n.Rest;
			if ( travel.Length > n.Limit ) n.Position = n.Rest + travel.Normal * n.Limit;
		}
	}
}
