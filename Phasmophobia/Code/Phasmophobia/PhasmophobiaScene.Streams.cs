using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityMount.Formats;
using UnityMount.Resources;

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
			foreach ( var instance in particles )
			{
				var source = instance.Source;
				var id = source.Object;
				var name = scene.Nodes[id].Name;
				var shower = name.StartsWith( "Shower water falling", StringComparison.Ordinal );
				if ( !shower && !name.StartsWith( "SinkParticles", StringComparison.Ordinal ) ) continue;
				if ( !visualControls.ContainsKey( id ) ) continue;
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
					var basin = children[parent].FirstOrDefault( child => scene.Nodes[child].Name == "SinkWater" );
					if ( basin != 0 ) drop = Math.Clamp( start.z / units - scene.World( basin ).Matrix.Translation.Y, 0.1f, 0.5f );
				}
				var speed = shower ? source.StartSpeed.Mean : 2f;
				var down = -speed * direction.z;
				var gravity = 9.81f * source.Gravity;
				var duration = gravity > 0 ? 2 * drop / (MathF.Sqrt( down * down + 2 * gravity * drop ) + down) : drop / down;
				impacts[id] = start + (direction.WithZ( 0 ) * (speed * duration) + Vector3.Down * drop) * units;
				streams[id] = (start, direction, duration, radius);
			}
		}

		readonly Dictionary<long, (Vector3 Start, Vector3 Direction, float Duration, float Radius)> streams = [];

		// Sink particles in Unity are invisible, with a 1 cm trail. In showers
		// use short, faint streaks behind the spray to keep the cone readable.
		static void AddWaterTrails( GameObject obj, bool shower, float lifetime )
		{
			var trail = obj.AddComponent<ParticleTrailRenderer>();
			trail.PointDistance = shower ? 0.35f : 0.12f;
			trail.MaxPoints = shower ? 8 : 32;
			trail.LifeTime = shower ? 0.045f : lifetime;
			trail.TintFromParticle = false;
			trail.ScaleFromParticle = false;
			trail.CastShadows = false;
			trail.Opaque = true;
			var width = UnityCoordinates.UnitsPerMeter * (shower ? 0.0028f : 0.01f);
			trail.Width = new Curve( new Curve.Frame( 0, width ), new Curve.Frame( 1, width * (shower ? 0.3f : 1) ) );
			trail.Color = new Gradient(
				new Gradient.ColorFrame( 0, new Color( 0.31f, 0.38f, 0.43f, 1 ) ),
				new Gradient.ColorFrame( 1, new Color( 0.18f, 0.235f, 0.28f, 1 ) ) );
		}
	}
}
