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
		public float Limit, Length;
	}
	Node[] nodes;
	float remaining, accumulator;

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
		if ( remaining <= 0 ) return;
		remaining -= Time.Delta;
		const float step = 1f / 90;
		accumulator += Math.Min( Time.Delta, 0.08f );
		while ( accumulator >= step )
		{
			Step( eye, step );
			accumulator -= step;
		}
		for ( var i = 0; i < nodes.Length; i++ )
		{
			ref var node = ref nodes[i];
			if ( remaining <= 0 ) node.Position = node.Previous = node.Rest;
			foreach ( var particle in Links[i].Particles )
				fabric.Positions[particle] = Panel.Rest[particle] + node.Position - node.Rest;
		}
		fabric.Upload( WorldTransform );
	}

	void Step( Vector3 eye, float dt )
	{
		var gravity = Panel.Gravity ? Vector3.Down * (9.81f * Resources.UnityCoordinates.UnitsPerMeter) : Vector3.Zero;
		var retention = MathF.Exp( -(1 + 5 * Math.Clamp( Panel.Damping, 0, 1 )) * dt );
		for ( var i = 0; i < nodes.Length; i++ )
		{
			ref var n = ref nodes[i];
			if ( n.Limit == 0 ) continue;
			var velocity = (n.Position - n.Previous) * retention;
			n.Previous = n.Position;
			n.Position += velocity + (gravity + (n.Rest - n.Position) * 3) * (dt * dt);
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
			var offset = n.Position - eye;
			offset.z -= Math.Clamp( offset.z, -54, 0 );
			if ( offset.LengthSquared < 14 * 14 )
				n.Position += offset.Normal * (14 - offset.Length);
			var travel = n.Position - n.Rest;
			if ( travel.Length > n.Limit ) n.Position = n.Rest + travel.Normal * n.Limit;
		}
	}
}
