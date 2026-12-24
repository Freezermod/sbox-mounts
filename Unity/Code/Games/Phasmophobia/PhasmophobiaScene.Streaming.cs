using Sandbox;
using System;
using System.Collections.Generic;
using UnityMount.Resources;

namespace UnityMount.Phasmophobia;

internal sealed partial class PhasmophobiaScene
{
	// Keep Unity placements before static batching merges many rooms into one draw.
	readonly List<(Vector3 Position, Material Material)> placements = [];
	readonly Dictionary<Material, float> distances = [];
	readonly List<(float Distance, Material Material)> nearby = [];
	readonly HashSet<Texture> requested = [];

	internal UnitySurfaces MovableSurfaces => Host.PropSurfaces.GetValueOrDefault( level );

	internal void CollectMipRequests( Scene scene, CameraComponent camera, float radius, int budget,
		List<(Texture Texture, int Size)> result )
	{
		var origin = camera.WorldPosition;
		var forward = camera.WorldRotation.Forward;
		var rangeSquared = radius * radius;
		void Consider( Material material, Vector3 delta )
		{
			var distance = delta.LengthSquared;
			if ( distance > rangeSquared ) return;
			// Warm assets in all directions at arm's length, then favour the view.
			if ( Vector3.Dot( forward, delta ) < 0 ) distance *= 4;
			if ( distance <= rangeSquared && distance < distances.GetValueOrDefault( material, float.MaxValue ) )
				distances[material] = distance;
		}

		distances.Clear();
		foreach ( var (position, material) in placements ) Consider( material, position - origin );
		var props = MovableSurfaces;
		if ( props is not null )
		{
			foreach ( var prop in scene.GetAllComponents<Prop>() )
			{
				var delta = prop.WorldPosition - origin;
				if ( delta.LengthSquared > rangeSquared || prop.Model is not { IsError: false } model ) continue;
				foreach ( var material in model.Materials )
					if ( material is not null ) Consider( material, delta );
			}
		}

		nearby.Clear();
		foreach ( var (material, distance) in distances ) nearby.Add( (distance, material) );
		nearby.Sort( static (a, b) => a.Distance.CompareTo( b.Distance ) );
		requested.Clear();
		foreach ( var (distance, material) in nearby )
		{
			if ( budget <= 0 ) break;
			var size = distance < rangeSquared / 9 ? 2048 : distance < rangeSquared / 2 ? 1024 : 512;
			surfaces?.RequestMips( material, size, requested, result, ref budget );
			props?.RequestMips( material, size, requested, result, ref budget );
		}
		surfaces?.RetainCloseups( ref budget );
		props?.RetainCloseups( ref budget );
		// Only the active component holds the requested textures between frames.
		requested.Clear();
		nearby.Clear();
		distances.Clear();
	}
}
