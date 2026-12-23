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
		void BuildLocalFog( long owner, UnityFog.Profile profile, int mask )
		{
			if ( profile.Density <= 0 ) return;

			var world = scene.World( owner ).Matrix;
			var rotation = scene.WorldRotation( owner );
			var rigid = NMatrix.CreateFromQuaternion( rotation ) * NMatrix.CreateTranslation( world.Translation );
			if ( !NMatrix.Invert( rigid, out var inverse ) ) return;

			if ( FogBounds( world * inverse ) is not { } bounds ) return;
			var boxes = LocalFogBoxes( bounds, inverse );
			if ( boxes.Count == 0 ) return;
			var group = new GameObject( root, false, "Local volumetric fog" )
			{
				LocalPosition = UnityCoordinates.Position( world.Translation ),
				LocalRotation = UnityCoordinates.Orientation( rotation )
			};
			var strength = Math.Min( 0.09f + profile.Density * 0.9f, 0.55f );
			// The native tint multiplies already dim in-scattered light. Preserve
			// the profile's hue while using strength for the density conversion.
			var tint = LightTint( profile.Color );
			var peak = Math.Max( tint.r, Math.Max( tint.g, tint.b ) );
			if ( peak > 0 ) tint = (tint * (1 / peak)).WithAlpha( 1 );
			foreach ( var box in boxes )
			{
				var cell = new GameObject( group, true, "Fog volume" );
				var fog = cell.AddComponent<VolumetricFogVolume>();
				fog.Bounds = box;
				fog.Strength = strength;
				fog.Color = tint;
				fog.FalloffExponent = 0;
			}
			BindWeather( group, mask );
			if ( usesMoonlight && !root.Components.TryGet<MountedFogAmbient>( out _ ) )
			{
				var ambient = root.AddComponent<MountedFogAmbient>( false );
				ambient.Irradiance = peak;
				ambient.Enabled = true;
			}
		}

		List<BBox> LocalFogBoxes( BBox bounds, NMatrix inverse )
		{
			var cutouts = new List<BBox>();
			foreach ( var hole in scene.Behaviours.Values )
			{
				if ( hole.Type != "FogVoid" || hole.Data.Length != 8 ) continue;
				var (transform, active) = scene.World( hole.Object );
				if ( active && FogBounds( transform * inverse ) is { } cutout ) cutouts.Add( cutout );
			}

			// Native fog volumes combine by maximum density. Split the positive
			// volume around the cutouts so interiors don't inherit outdoor fog.
			var boxes = new List<BBox> { bounds };
			foreach ( var cutout in cutouts.OrderByDescending( x => x.Size.x * x.Size.y * x.Size.z ) )
			{
				var remaining = new List<BBox>();
				foreach ( var box in boxes ) SubtractFogBox( remaining, box, cutout );
				boxes = remaining;
			}

			// Join adjacent slabs with identical cross sections so the renderer
			// sees fewer fog volumes, especially around clusters of small rooms.
			for ( var i = 0; i < boxes.Count; i++ )
			{
				for ( var j = i + 1; j < boxes.Count; j++ )
				{
					if ( !TryJoinFogBoxes( boxes[i], boxes[j], out var combined ) ) continue;
					boxes[i] = combined;
					boxes.RemoveAt( j );
					i = -1;
					break;
				}
			}
			return boxes;
		}

		static bool TryJoinFogBoxes( BBox a, BBox b, out BBox merged )
		{
			var mins = a.Mins - b.Mins;
			var maxs = a.Maxs - b.Maxs;
			var xAligned = mins.x == 0 && maxs.x == 0;
			var yAligned = mins.y == 0 && maxs.y == 0;
			var zAligned = mins.z == 0 && maxs.z == 0;
			var touching =
				(yAligned && zAligned && (a.Maxs.x == b.Mins.x || b.Maxs.x == a.Mins.x)) ||
				(xAligned && zAligned && (a.Maxs.y == b.Mins.y || b.Maxs.y == a.Mins.y)) ||
				(xAligned && yAligned && (a.Maxs.z == b.Mins.z || b.Maxs.z == a.Mins.z));
			merged = touching ? new BBox( Vector3.Min( a.Mins, b.Mins ), Vector3.Max( a.Maxs, b.Maxs ) ) : default;
			return touching;
		}

		static BBox? FogBounds( NMatrix transform )
		{
			var mins = new Vector3( float.PositiveInfinity );
			var maxs = new Vector3( float.NegativeInfinity );
			for ( var corner = 0; corner < 8; corner++ )
			{
				var local = new NVector3(
					(corner & 1) == 0 ? -0.5f : 0.5f,
					(corner & 2) == 0 ? -0.5f : 0.5f,
					(corner & 4) == 0 ? -0.5f : 0.5f );
				var point = UnityCoordinates.Position( NVector3.Transform( local, transform ) );
				mins = Vector3.Min( mins, point );
				maxs = Vector3.Max( maxs, point );
			}
			return HasFogSize( mins, maxs ) ? new BBox( mins, maxs ) : null;
		}

		static bool HasFogSize( Vector3 mins, Vector3 maxs )
		{
			var size = maxs - mins;
			return float.IsFinite( size.LengthSquared ) && size.x > 0.1f && size.y > 0.1f && size.z > 0.1f;
		}

		static void SubtractFogBox( List<BBox> boxes, BBox box, BBox cutout )
		{
			var min = Vector3.Max( box.Mins, cutout.Mins );
			var max = Vector3.Min( box.Maxs, cutout.Maxs );
			if ( !HasFogSize( min, max ) )
			{
				boxes.Add( box );
				return;
			}

			void Add( Vector3 start, Vector3 end )
			{
				if ( HasFogSize( start, end ) ) boxes.Add( new BBox( start, end ) );
			}
			Add( box.Mins, box.Maxs.WithX( min.x ) );
			Add( box.Mins.WithX( max.x ), box.Maxs );
			Add( new Vector3( min.x, box.Mins.y, box.Mins.z ), new Vector3( max.x, min.y, box.Maxs.z ) );
			Add( new Vector3( min.x, max.y, box.Mins.z ), new Vector3( max.x, box.Maxs.y, box.Maxs.z ) );
			Add( min.WithZ( box.Mins.z ), max.WithZ( min.z ) );
			Add( min.WithZ( max.z ), max.WithZ( box.Maxs.z ) );
		}

		Dictionary<long, float> ReadFogLights()
		{
			var strengths = new Dictionary<long, float>();
			foreach ( var marker in scene.Behaviours.Values )
			{
				if ( marker.Type != "FogPointLight" || marker.Data.Length != 8 ) continue;
				// Fairy lights use invisible point lights between strings. Scattering
				// at those positions creates floating orbs away from the bulbs.
				if ( scene.Nodes[marker.Object].Name.StartsWith( "Fairy ", StringComparison.OrdinalIgnoreCase ) ) continue;
				using var reader = marker.Open();
				reader.Skip( 4 );
				var strength = reader.ReadSingle();
				if ( float.IsFinite( strength ) && strength > 0 )
					strengths[marker.Object] = Math.Clamp( strength / 3, 0, 1 );
			}
			return strengths;
		}
	}
}
