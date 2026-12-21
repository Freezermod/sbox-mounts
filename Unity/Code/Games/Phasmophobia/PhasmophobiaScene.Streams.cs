using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityMount.Formats;
using UnityMount.Resources;
using NMatrix = System.Numerics.Matrix4x4;
using NVector3 = System.Numerics.Vector3;

namespace UnityMount.Phasmophobia;

internal sealed partial class PhasmophobiaScene
{
	sealed partial class SceneBuilder
	{
		readonly Dictionary<long, Vector3> impacts = [];

		void PrepareStreams()
		{
			const float units = UnityCoordinates.UnitsPerMeter;
			var children = scene.Nodes.Keys.ToLookup( scene.Parent );
			var basinByControl = scene.SinkPlanes().ToDictionary( x => x.Control );
			var plumbing = scene.Renderers().Where( x => IsPlumbing( scene.Nodes[x.Data.Object].Name ) ).ToArray();
			foreach ( var instance in particles )
			{
				var source = instance.Source;
				var id = source.Object;
				var name = scene.Nodes[id].Name;
				var shower = name.StartsWith( "Shower water falling", StringComparison.Ordinal );
				if ( !shower && !name.StartsWith( "SinkParticles", StringComparison.Ordinal ) ) continue;
				if ( ControlFor( visualControls, id ) is null ) continue;
				var parent = scene.Parent( id );
				var start = UnityCoordinates.Position( scene.World( id ).Matrix.Translation );
				var direction = Vector3.Down;
				var drop = 0.24f;
				var radius = Math.Min( source.Shape.Radius, 0.028f );
				if ( shower )
				{
					var rotation = scene.WorldRotation( id ) * UnityCoordinates.Euler( source.Shape.Rotation );
					direction = UnityCoordinates.Orientation( rotation ).Forward;
					// Mirrored bathtub assemblies can invert the vertical component.
					direction = direction.WithZ( -Math.Abs( direction.z ) ).Normal;
					if ( scene.Nodes[parent].Name == "Showerhead" )
					{
						// Prison and campsite emitters sit below the nozzle plate.
						var scale = System.Numerics.Vector3.TransformNormal( System.Numerics.Vector3.UnitY, scene.World( parent ).Matrix ).Length();
						// The outlet is a circular face 26 mm behind the emitter in mesh space.
						start -= direction * (0.026f * scale * units);
						radius = 0.044f * scale;
					}
					else if ( source.Shape.Radius > 0.1f ) radius = 0.075f;
					drop = 1.85f;
					var splash = children[id].FirstOrDefault( child => scene.Nodes[child].Name == "Shower splashes" );
					if ( splash != 0 )
					{
						var height = start.z / units - scene.World( splash ).Matrix.Translation.Y;
						if ( height is > 1 and < 2.65f ) drop = height;
					}
				}
				else
				{
					var world = scene.World( id ).Matrix;
					var emitter = NVector3.Transform( source.Shape.Offset, world );
					var nearby = PlumbingMeshes( plumbing, emitter );
					var (outlet, depth) = FindTapOutlet( nearby, emitter );
					// Overlap the rim slightly so the stream joins the mesh even viewed from below.
					start = UnityCoordinates.Position( outlet + NVector3.UnitY * 0.002f );
					var sink = children[parent].FirstOrDefault( basinByControl.ContainsKey );
					if ( float.IsFinite( depth ) ) drop = depth + 0.005f;
					else if ( sink != 0 ) drop = Math.Clamp( start.z / units - scene.World( basinByControl[sink].Data.Object ).Matrix.Translation.Y, 0.06f, 0.6f );
				}
				var speed = shower ? source.StartSpeed.Mean : TapSpeed( source );
				var down = -speed * direction.z;
				var gravity = 9.81f * source.Gravity;
				var duration = gravity > 0 ? 2 * drop / (MathF.Sqrt( down * down + 2 * gravity * drop ) + down) : drop / down;
				impacts[id] = start + (direction.WithZ( 0 ) * (speed * duration) + Vector3.Down * drop) * units;
				streams[id] = (start, direction, duration, radius);
			}
		}

		readonly Dictionary<long, (Vector3 Start, Vector3 Direction, float Duration, float Radius)> streams = [];

		static float TapSpeed( UnityParticles.Source source ) => source.Velocity.Y < -0.1f ? -source.Velocity.Y : 2f;

		static bool IsPlumbing( string name ) => !name.Equals( "SinkWater", StringComparison.OrdinalIgnoreCase ) &&
			(name.Contains( "sink", StringComparison.OrdinalIgnoreCase ) || name.Contains( "tap", StringComparison.OrdinalIgnoreCase ) ||
			 name.Contains( "faucet", StringComparison.OrdinalIgnoreCase ) || name.Contains( "basin", StringComparison.OrdinalIgnoreCase ));

		List<(UnityMesh Mesh, int First, int Count, NMatrix Transform)> PlumbingMeshes(
			(UnityScene.Renderer Data, ObjectRef Mesh)[] plumbing, NVector3 emitter )
		{
			var nearby = new List<(UnityMesh Mesh, int First, int Count, NMatrix Transform)>();
			foreach ( var (renderer, reference) in plumbing )
			{
				var world = scene.World( renderer.Object ).Matrix;
				// The mesh pivot may be at the far end of a countertop.
				if ( NVector3.DistanceSquared( world.Translation, emitter ) > 3 * 3 ||
					Content.Resolve( scene.File, reference, UnityClass.Mesh ) is not { } asset || ReadMesh( asset ) is not { } mesh ) continue;
				var batched = renderer.PartCount > 0;
				nearby.Add( (mesh, batched ? renderer.FirstPart : 0, batched ? renderer.PartCount : mesh.Parts.Length,
					batched ? NMatrix.Identity : world) );
			}
			return nearby;
		}

		static (NVector3 Outlet, float Depth) FindTapOutlet(
			List<(UnityMesh Mesh, int First, int Count, NMatrix Transform)> nearby, NVector3 emitter )
		{
			var distance = float.PositiveInfinity;
			var outlet = emitter;
			foreach ( var (mesh, first, count, transform) in nearby )
			{
				var candidate = UnityTapOutlet.Find( mesh, first, count, transform, emitter );
				if ( candidate is not { } center || NVector3.DistanceSquared( center, emitter ) >= distance ) continue;
				distance = NVector3.DistanceSquared( center, emitter );
				outlet = center;
			}
			var depth = float.PositiveInfinity;
			foreach ( var (mesh, first, count, transform) in nearby )
				depth = Math.Min( depth, UnityTapOutlet.BasinDrop( mesh, first, count, transform, outlet ) );
			return (outlet, depth);
		}

		readonly Dictionary<long, MountedTapStream> taps = [];

		void BuildBasins()
		{
			var renderers = scene.Renderers().ToArray();
			foreach ( var (id, target, renderer, reference) in scene.SinkPlanes() )
			{
				if ( !controls.TryGetValue( id, out var control ) || renderer.Materials.Length == 0 ||
					Content.Resolve( scene.File, renderer.Materials[0], UnityClass.Material ) is not { } material ||
					Content.Resolve( scene.File, reference, UnityClass.Mesh ) is not { } asset || ReadMesh( asset ) is not { } mesh ) continue;

				var world = scene.World( renderer.Object ).Matrix;
				var full = scene.World( target ).Matrix.Translation.Y;
				var start = world.Translation.Y;
				if ( !float.IsFinite( full - start ) || full <= start ) continue;
				var fixture = scene.Parent( scene.Parent( id ) );
				var plumbing = renderers.Where( x => x.Data.Object != renderer.Object &&
					(IsPlumbing( scene.Nodes[x.Data.Object].Name ) || IsInFixture( x.Data.Object, fixture )) ).ToArray();
				var nearby = PlumbingMeshes( plumbing, world.Translation );
				var rims = UnityTapOutlet.BasinRims( mesh, world, start, full, nearby );
				var profile = rims.SelectMany( x => x ).Select( UnityCoordinates.Position ).ToArray();
				if ( !profile.Any( x => x.LengthSquared > 0 ) ) continue;
				if ( Surfaces.Water( material, out _, basin: true ) is not { } water ) continue;
				var basin = UnityGeometry.BuildBasin( $"{host.ResourcePrefix}/basin_{id}.vmdl", water, profile, rims[0].Length );
				host.models.Add( basin.Model );
				var plane = new GameObject( root, true, "Sink water" ) { LocalPosition = UnityCoordinates.Position( world.Translation ) };
				var surface = plane.AddComponent<ModelRenderer>();
				surface.Model = basin.Model;
				surface.RenderType = ModelRenderer.ShadowRenderType.Off;
				surface.Enabled = false;
				var flow = taps.Values.FirstOrDefault( x => x.Control == control ) ?? control.GameObject.AddComponent<MountedTapStream>();
				flow.Control = control;
				flow.Surface = surface;
				flow.Profile = profile;
				flow.PointsPerRim = rims[0].Length;
				flow.Rise = (full - start) * UnityCoordinates.UnitsPerMeter;
			}
		}

		bool IsInFixture( long id, long fixture )
		{
			for ( ; id != 0; id = scene.Parent( id ) )
				if ( id == fixture ) return true;
			return false;
		}

		// Use short, faint streaks behind the spray to keep the shower cone readable.
		static void AddShowerTrails( GameObject obj )
		{
			var trail = obj.AddComponent<ParticleTrailRenderer>();
			trail.PointDistance = 0.35f;
			trail.MaxPoints = 8;
			trail.LifeTime = 0.045f;
			trail.TintFromParticle = false;
			trail.ScaleFromParticle = false;
			trail.CastShadows = false;
			trail.Opaque = true;
			var width = UnityCoordinates.UnitsPerMeter * 0.0028f;
			trail.Width = new Curve( new Curve.Frame( 0, width ), new Curve.Frame( 1, width * 0.3f ) );
			trail.Color = new Gradient(
				new Gradient.ColorFrame( 0, new Color( 0.31f, 0.38f, 0.43f, 1 ) ),
				new Gradient.ColorFrame( 1, new Color( 0.18f, 0.235f, 0.28f, 1 ) ) );
		}
	}
}

public sealed class MountedTapStream : Component
{
	[Property] public MountedInteraction Control { get; set; }
	[Property] public ParticleEffect Spray { get; set; }
	[Property] public ModelRenderer Surface { get; set; }
	[Property] public GameObject[] Splashes { get; set; } = [];
	[Property] public float Speed { get; set; }
	[Property] public Vector3[] Profile { get; set; } = [];
	[Property] public int PointsPerRim { get; set; }
	[Property] public float Rise { get; set; }

	Mesh mesh;
	BBox bounds;
	Vector3 rest;
	float fill;
	bool flowing;

	protected override void OnUpdate()
	{
		var running = Control.IsValid() && Control.ActiveEffect;
		if ( !Surface.IsValid() || (running == flowing && (!running || fill >= 1)) ) return;
		flowing = running;
		// A closed tap stops the waves but leaves the plug in place.
		if ( running && fill < 1 )
		{
			if ( mesh is null )
			{
				var water = Surface.Model?.Materials.FirstOrDefault();
				if ( water is null || PointsPerRim < 3 || Profile.Length < PointsPerRim ) return;
				rest = Surface.LocalPosition;
				var basin = UnityGeometry.BuildBasin( $"phasmophobia/basin_{Surface.Id}.vmdl", water, Profile, PointsPerRim );
				Surface.Model = basin.Model;
				mesh = basin.Mesh;
				bounds = basin.Bounds;
			}
			fill = Math.Min( fill + Time.Delta / 8, 1 );
			UnityGeometry.UpdateBasin( mesh, Profile, PointsPerRim, fill, bounds );
		}
		Surface.Enabled = fill > 0;
		Surface.LocalPosition = rest + Vector3.Up * (Rise * fill);
		var impact = Spray.IsValid() ? WorldPosition : Surface.WorldPosition;
		Surface.Attributes.Set( "UnityImpact", new Vector4( impact.x, impact.y, UnityCoordinates.UnitsPerMeter, running && Spray.IsValid() ? 1 : 0 ) );
		var waterline = Surface.WorldPosition.z;
		if ( Spray.IsValid() ) Spray.Lifetime = Math.Max( 0.01f, (WorldPosition.z - waterline) / Speed );
		foreach ( var splash in Splashes )
			if ( splash.IsValid() ) splash.WorldPosition = splash.WorldPosition.WithZ( waterline + 0.03f );
	}
}
