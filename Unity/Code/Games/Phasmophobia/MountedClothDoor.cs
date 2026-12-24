using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;

namespace UnityMount.Phasmophobia;

public sealed class MountedClothSurface
{
	public int MaterialIndex { get; set; }
	public int[] Indices { get; set; } = [];
}

public sealed class MountedClothPanel
{
	public Model MaterialSource { get; set; }
	public Vector3[] Rest { get; set; } = [];
	public float[] MaxDistances { get; set; } = [];
	public bool Gravity { get; set; }
	public float Damping { get; set; }
	public float[] GrabWeights { get; set; } = [];
	public int[] VertexMap { get; set; } = [];
	public Vector2[] Uvs { get; set; } = [];
	public MountedClothSurface[] Surfaces { get; set; } = [];
}

public sealed class MountedClothDoor : Component, Component.IPressable
{
	[Property] public GameObject ClosedPanel { get; set; }
	[Property] public BoxCollider Handle { get; set; }
	[Property] public Vector3 GrabPoint { get; set; }
	[Property] public Vector3 AnchorPoint { get; set; }
	[Property] public float GrabReach { get; set; }
	[Property] public MountedClothPanel[] Panels { get; set; } = [];
	[Property] public string[] OpenSamples { get; set; } = [];
	[Property] public string[] CloseSamples { get; set; } = [];
	[Property] public MountedEmitter Emitter { get; set; }
	[Property] public float CloseVolume { get; set; } = 0.4f;
	[Property] public MountedMovementSound MovementSound { get; set; }
	[Sync] public Vector3 GrabOffset { get; private set; }
	[Sync] public bool IsHeld { get; private set; }

	const float LatchDistance = 8f;
	bool fabricVisible;
	bool? wasClosed;
	Transform fabricTransform;
	ClothPanel[] cloth;
	Component heldBy;
	Connection grabber;
	float lastGrab;
	float rayDepth;
	Vector3 startPointer;
	Vector3 startOffset;
	float nextSend;
	Vector3 pose;
	Vector3 simulatedPose;
	readonly List<Vector3> spans = [];
	float settling;
	float stepTime;

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) =>
		new( "Grab", null, null );

	bool IPressable.CanPress( IPressable.Event e ) => !IsHeld && !heldBy.IsValid();

	bool IPressable.Press( IPressable.Event e )
	{
		if ( IsHeld || heldBy.IsValid() || !e.Source.IsValid() || e.Ray is not { } ray ) return false;
		heldBy = e.Source;
		startOffset = GrabOffset;
		var handle = WorldTransform.PointToWorld( GrabPoint + pose );
		rayDepth = MathF.Max( 1, Vector3.Dot( handle - ray.Position, ray.Forward ) );
		startPointer = WorldTransform.PointToLocal( ray.Project( rayDepth ) );
		nextSend = 0;
		BeginGrab();
		return true;
	}

	bool IPressable.Pressing( IPressable.Event e )
	{
		if ( heldBy != e.Source || e.Ray is not { } ray ) return false;
		if ( Time.Now >= nextSend )
		{
			nextSend = Time.Now + 0.05f;
			UpdateGrab( PointerOffset( ray ), false );
		}
		return true;
	}

	void IPressable.Release( IPressable.Event e )
	{
		if ( heldBy != e.Source ) return;
		heldBy = null;
		var offset = GrabOffset;
		if ( e.Ray is { } ray )
		{
			offset = PointerOffset( ray );
			// A fixed-depth drag can't always reach the original point from another
			// angle. Allow aiming back at the closed position after moving toward it.
			if ( Vector3.Dot( offset, startOffset ) < startOffset.LengthSquared * 0.6f &&
				(AimedAt( ray, startPointer - startOffset ) || AimedAt( ray, GrabPoint )) )
				offset = Vector3.Zero;
		}
		UpdateGrab( offset, true );
	}

	bool AimedAt( Ray ray, Vector3 target )
	{
		var point = WorldTransform.PointToWorld( target );
		var depth = Vector3.Dot( point - ray.Position, ray.Forward );
		return depth > 0 && (point - ray.Project( depth )).LengthSquared <= LatchDistance * LatchDistance;
	}

	Vector3 PointerOffset( Ray ray ) => startOffset + WorldTransform.PointToLocal( ray.Project( rayDepth ) ) - startPointer;

	[Rpc.Host]
	void BeginGrab()
	{
		if ( IsHeld ) return;
		grabber = Rpc.Caller;
		lastGrab = Time.Now;
		IsHeld = true;
	}

	[Rpc.Host]
	void UpdateGrab( Vector3 offset, bool release )
	{
		if ( !IsHeld || Rpc.Caller != grabber ) return;
		if ( !float.IsFinite( offset.LengthSquared ) ) return;
		lastGrab = Time.Now;
		GrabOffset = ConstrainGrab( offset );
		if ( release ) EndGrab();
	}

	void EndGrab()
	{
		IsHeld = false;
		grabber = null;
		if ( GrabOffset.LengthSquared <= LatchDistance * LatchDistance ) GrabOffset = Vector3.Zero;
	}

	Vector3 ConstrainGrab( Vector3 offset )
	{
		var fromAnchor = GrabPoint + offset - AnchorPoint;
		if ( fromAnchor.LengthSquared > GrabReach * GrabReach )
			offset = AnchorPoint + fromAnchor.Normal * GrabReach - GrabPoint;

		// The source joint's reach alone permits pulling the cloth far beyond its width.
		// Every moving attachment has to stay within a panel length of each fixed pin.
		if ( spans.Count == 0 )
		{
			foreach ( var panel in Panels )
			{
				var pins = Enumerable.Range( 0, panel.Rest.Length ).Where( i => panel.MaxDistances[i] == 0 ).ToArray();
				foreach ( var a in pins )
				foreach ( var b in pins )
					if ( panel.GrabWeights[a] < 0.5f && panel.GrabWeights[b] >= 0.5f )
						spans.Add( panel.Rest[b] - panel.Rest[a] );
			}
		}
		for ( var pass = 0; pass < 4; pass++ )
		{
			var changed = false;
			foreach ( var span in spans )
			{
				var delta = span + offset;
				if ( delta.LengthSquared <= span.LengthSquared + 0.001f ) continue;
				offset = delta.Normal * span.Length - span;
				changed = true;
			}
			if ( !changed ) break;
		}
		return offset;
	}

	protected override void OnUpdate()
	{
		if ( Networking.IsHost && IsHeld && Time.Now - lastGrab > 0.6f ) EndGrab();
		var oldPose = pose;
		var motion = GrabOffset - pose;
		// Limit the impulse from network updates to the solver's convergence speed.
		pose += motion.Normal * Math.Min( 180 * Time.Delta, motion.Length * (1 - MathF.Exp( -22 * Time.Delta )) );
		if ( (GrabOffset - pose).LengthSquared < 0.01f ) pose = GrabOffset;
		var closed = pose == Vector3.Zero && GrabOffset == Vector3.Zero;
		if ( Handle.IsValid() && oldPose != pose ) Handle.Center = GrabPoint + pose;
		if ( ClosedPanel.IsValid() ) ClosedPanel.Enabled = closed;
		var soundPosition = WorldTransform.PointToWorld( GrabPoint + pose );
		if ( wasClosed is { } previous && previous != closed )
			MountedEmitter.PlayVariant( this, Emitter, closed ? CloseSamples : OpenSamples, soundPosition, closed ? CloseVolume : 0.4f, 450 );
		wasClosed = closed;
		if ( MovementSound.IsValid() )
			MovementSound.UpdateSound( ((oldPose - pose).Length / Math.Max( Time.Delta, 0.001f ) - 3) / 85, soundPosition );

		if ( closed )
		{
			simulatedPose = Vector3.Zero;
			if ( fabricVisible )
			{
				fabricVisible = false;
				foreach ( var panel in cloth )
				{
					panel.SetVisible( false );
					panel.Reset();
				}
			}
			return;
		}
		if ( Application.IsDedicatedServer ) return;
		EnsureFabric();
		var world = WorldTransform;
		var redraw = !fabricVisible || world != fabricTransform;
		if ( !fabricVisible )
		{
			fabricVisible = true;
			foreach ( var panel in cloth ) panel.SetVisible( true );
		}

		if ( oldPose != pose ) settling = 0.9f;
		if ( settling > 0 )
		{
			settling -= Time.Delta;
			stepTime += Math.Min( Time.Delta, 0.05f );
			const float step = 1f / 120;
			var steps = (int)(stepTime / step);
			while ( steps > 0 )
			{
				simulatedPose += (pose - simulatedPose) / steps--;
				foreach ( var panel in cloth ) panel.Step( simulatedPose, step );
				stepTime -= step;
				redraw = true;
			}
		}
		if ( !redraw ) return;
		foreach ( var panel in cloth ) panel.Upload( world );
		fabricTransform = world;
	}

	protected override void OnDisabled()
	{
		if ( cloth is not null )
			foreach ( var panel in cloth ) panel.Delete();
		cloth = null;
		fabricVisible = false;
		wasClosed = null;
		heldBy = null;
		pose = simulatedPose = Vector3.Zero;
		stepTime = 0;
	}

	void EnsureFabric()
	{
		if ( cloth is not null ) return;
		cloth = Panels.Select( panel => new ClothPanel( panel, Scene.SceneWorld ) ).ToArray();
		settling = 0.7f;
	}

	internal sealed class ClothPanel
	{
		readonly record struct Edge( int A, int B, float Length );
		readonly MountedClothPanel data;
		readonly Vector3[] current;
		readonly Vector3[] previous;
		readonly Vector3[] normals;
		readonly Vector3[] tangents;
		readonly Vertex[] vertices;
		readonly SceneDynamicObject[] draws;
		readonly Vertex[][] drawVertices;
		readonly Vector3[] skinPose;
		readonly List<Edge> edges = [];

		public Vector3[] Positions => current;

		public ClothPanel( MountedClothPanel panel, SceneWorld world, bool buildEdges = true )
		{
			data = panel;
			current = new Vector3[panel.Rest.Length];
			previous = new Vector3[panel.Rest.Length];
			Reset();
			normals = new Vector3[current.Length];
			tangents = new Vector3[current.Length];
			vertices = new Vertex[panel.VertexMap.Length];
			draws = new SceneDynamicObject[panel.Surfaces.Length];
			drawVertices = new Vertex[draws.Length][];
			skinPose = new Vector3[current.Length];
			var seen = new HashSet<(int, int)>();
			for ( var p = 0; buildEdges && p < draws.Length; p++ )
			{
				var surface = panel.Surfaces[p];
				var indices = surface.Indices;
				for ( var i = 0; i < indices.Length; i += 3 )
				{
					var a = panel.VertexMap[indices[i]];
					var b = panel.VertexMap[indices[i + 1]];
					var c = panel.VertexMap[indices[i + 2]];
					AddEdge( a, b );
					AddEdge( b, c );
					AddEdge( c, a );
				}
			}

			// These meshes often model the lining as a second sheet sewn only at
			// the perimeter. Keep the faces together when they fold over.
			const float thickness = 0.015f * Resources.UnityCoordinates.UnitsPerMeter;
			for ( var a = 0; buildEdges && a < current.Length; a++ )
			for ( var b = 0; b < a; b++ )
				if ( (current[a] - current[b]).LengthSquared < thickness * thickness ) AddEdge( a, b );

			var materials = panel.MaterialSource.Materials.ToArray();
			for ( var p = 0; p < draws.Length; p++ )
			{
				var surface = panel.Surfaces[p];
				var material = materials[surface.MaterialIndex];
				var draw = new SceneDynamicObject( world ) { Material = material, RenderingEnabled = false };
				var translucent = material.GetFeature( "F_TRANSLUCENT" ) != 0;
				draw.Flags.IsOpaque = !translucent;
				draw.Flags.IsTranslucent = translucent;
				draw.Flags.CastShadows = !translucent;
				draws[p] = draw;
				drawVertices[p] = new Vertex[surface.Indices.Length];
			}

			void AddEdge( int a, int b )
			{
				if ( a == b || !seen.Add( (Math.Min( a, b ), Math.Max( a, b )) ) ) return;
				edges.Add( new( a, b, (current[a] - current[b]).Length ) );
			}
		}

		public void Reset()
		{
			data.Rest.CopyTo( current, 0 );
			data.Rest.CopyTo( previous, 0 );
		}

		public void Step( Vector3 grabOffset, float step )
		{
			var gravity = data.Gravity ? Vector3.Down * (9.81f * Resources.UnityCoordinates.UnitsPerMeter * step * step) : Vector3.Zero;
			var retention = 0.94f - Math.Clamp( data.Damping, 0, 1 ) * 0.3f;
			for ( var i = 0; i < current.Length; i++ )
			{
				skinPose[i] = data.Rest[i] + grabOffset * data.GrabWeights[i];
				if ( data.MaxDistances[i] == 0 )
				{
					// Unity's zero-distance particles are attached to the skinned mesh.
					// Only vertices weighted to the grab bones move with the hand.
					current[i] = previous[i] = skinPose[i];
					continue;
				}
				var velocity = (current[i] - previous[i]) * retention;
				previous[i] = current[i];
				current[i] += velocity + gravity;
			}

			// Restore rest lengths first, then allow folds to compress. Finish on
			// stretch constraints so a skin limit cannot pull a single vertex out.
			for ( var pass = 0; pass < 48; pass++ )
			{
				var stretchOnly = pass >= 16;
				for ( var index = 0; index < edges.Count; index++ )
				{
					var edge = edges[(pass & 1) == 0 ? index : edges.Count - 1 - index];
					var displacement = current[edge.B] - current[edge.A];
					var length = displacement.Length;
					if ( length < 0.0001f || (stretchOnly && length <= edge.Length) ) continue;
					var a = data.MaxDistances[edge.A] == 0 ? 0f : 1f;
					var b = data.MaxDistances[edge.B] == 0 ? 0f : 1f;
					if ( a + b == 0 ) continue;
					var correction = (length - edge.Length) / (length * (a + b));
					var delta = displacement * (correction * (stretchOnly ? 1.33f : 1f));
					current[edge.A] += delta * a;
					current[edge.B] -= delta * b;
				}

				if ( pass >= 30 ) continue;
				for ( var i = 0; i < current.Length; i++ )
				{
					var limit = data.MaxDistances[i];
					if ( limit == 0 || limit == float.MaxValue ) continue;
					var displacement = current[i] - skinPose[i];
					if ( displacement.LengthSquared > limit * limit )
						current[i] = skinPose[i] + displacement.Normal * limit;
				}
			}
		}

		public void SetVisible( bool visible )
		{
			foreach ( var draw in draws ) draw.RenderingEnabled = visible;
		}

		public void Delete()
		{
			foreach ( var draw in draws )
				if ( draw.IsValid() ) draw.Delete();
		}

		public void Upload( Transform world )
		{
			WriteVertices();
			var bounds = new BBox( current[0], current[0] );
			foreach ( var point in current ) bounds = bounds.AddPoint( point );
			for ( var i = 0; i < draws.Length; i++ )
			{
				var draw = draws[i];
				draw.Transform = world;
				draw.Bounds = bounds.Transform( world ).Grow( 1 );
				draw.Init( Graphics.PrimitiveType.Triangles );
				var indices = data.Surfaces[i].Indices;
				var output = drawVertices[i];
				for ( var j = 0; j < output.Length; j++ ) output[j] = vertices[indices[j]];
				draw.AddVertex( output.AsSpan() );
			}
		}

		void WriteVertices()
		{
			Array.Clear( normals );
			Array.Clear( tangents );
			foreach ( var surface in data.Surfaces )
			for ( var i = 0; i < surface.Indices.Length; i += 3 )
			{
				var ia = surface.Indices[i];
				var ib = surface.Indices[i + 1];
				var ic = surface.Indices[i + 2];
				var a = data.VertexMap[ia];
				var b = data.VertexMap[ib];
				var c = data.VertexMap[ic];
				var ab = current[b] - current[a];
				var ac = current[c] - current[a];
				var normal = Vector3.Cross( ab, ac );
				var uvb = data.Uvs[ib] - data.Uvs[ia];
				var uvc = data.Uvs[ic] - data.Uvs[ia];
				var uvArea = uvb.x * uvc.y - uvc.x * uvb.y;
				var tangent = MathF.Abs( uvArea ) > 0.0001f ? (ab * uvc.y - ac * uvb.y) / uvArea : ab;
				normals[a] += normal;
				normals[b] += normal;
				normals[c] += normal;
				tangents[a] += tangent;
				tangents[b] += tangent;
				tangents[c] += tangent;
			}

			for ( var i = 0; i < vertices.Length; i++ )
			{
				var p = data.VertexMap[i];
				var normal = normals[p].LengthSquared > 0.0001f ? normals[p].Normal : Vector3.Up;
				var tangent = tangents[p] - normal * Vector3.Dot( tangents[p], normal );
				vertices[i] = new()
				{
					Position = current[p],
					Normal = normal,
					Tangent = new( tangent.LengthSquared > 0.0001f ? tangent.Normal : Vector3.Forward, -1 ),
					TexCoord0 = new( data.Uvs[i].x, data.Uvs[i].y, 0, 0 ),
					Color = Color32.White
				};
			}
		}
	}
}
