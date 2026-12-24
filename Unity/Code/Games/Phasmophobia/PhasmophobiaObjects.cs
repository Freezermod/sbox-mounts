using System;
using System.Collections.Generic;
using UnityMount.Formats;
using NVector3 = System.Numerics.Vector3;

namespace UnityMount.Phasmophobia;

internal enum ObjectRole { World, Hidden, LightBlocker }

internal sealed class PhasmophobiaObjects( UnityScene scene )
{
	readonly Dictionary<long, ObjectRole> roles = [];
	readonly Dictionary<long, long> movableOwners = [];

	public ObjectRole Role( long obj )
	{
		if ( obj == 0 || !scene.Nodes.TryGetValue( obj, out var node ) ) return ObjectRole.World;
		if ( roles.TryGetValue( obj, out var role ) ) return role;
		roles[obj] = ObjectRole.World;

		role = Role( scene.Parent( obj ) );
		if ( role != ObjectRole.World ) return roles[obj] = role;
		if ( node.Name is "---NAV---" or "Volumetric Fog" or "ObjectPooler" or "Cursed Possessions" or
			"GhostController" or "GhostEventPlayer" or "Slenderman Spawn Points" or "_Fall Teleport Boxes" ||
			IsOversizedDisplay( obj, node ) )
			return roles[obj] = ObjectRole.Hidden;
		if ( node.Name is "Skybox Blockers" or "Directional Shadow Casters" ||
			node.Name.StartsWith( "Skyblocker ", StringComparison.OrdinalIgnoreCase ) ||
			node.Name.StartsWith( "Skyblockers ", StringComparison.OrdinalIgnoreCase ) ||
			node.Name.StartsWith( "Skyblockers_", StringComparison.OrdinalIgnoreCase ) )
			return roles[obj] = ObjectRole.LightBlocker;
		return role;
	}

	public bool HasWorldCollision( long obj )
	{
		if ( Role( obj ) == ObjectRole.World ) return true;
		// Some levels keep player collision alongside their navigation data.
		// Keep these boxes subject to the regular player layer and trigger filters.
		for ( var id = obj; scene.Nodes.TryGetValue( id, out var node ); id = scene.Parent( id ) )
			if ( node.Name == "---NAV---" ) return true;
		return false;
	}

	public long MovableOwner( long obj )
	{
		if ( obj == 0 ) return 0;
		if ( movableOwners.TryGetValue( obj, out var owner ) ) return owner;

		movableOwners[obj] = 0;
		if ( Role( obj ) != ObjectRole.World ) return 0;
		// A descendant with its own rigid body owns its geometry even if it
		// belongs to a hinged or scripted fixture rather than a movable prop.
		return movableOwners[obj] = scene.Rigidbodies.ContainsKey( obj )
			? (scene.IsMovableProp( obj ) ? obj : 0)
			: MovableOwner( scene.Parent( obj ) );
	}

	public bool IsOcclusionProxy( long obj )
	{
		for ( var id = obj; scene.Nodes.TryGetValue( id, out var node ); id = scene.Parent( id ) )
		{
			var name = node.Name;
			// Sunny Meadows and Brownstone ship separate occlusion meshes alongside their visible structure.
			if ( name.StartsWith( "Plane_OcculsionBlocking", StringComparison.Ordinal ) ||
				name.StartsWith( "OcculsionBlocking", StringComparison.Ordinal ) ||
				name.StartsWith( "CubeForOcculsion_", StringComparison.Ordinal ) ||
				name is "Occulsion_Planes" or "Occlusion Planes" or "OcclusionPlanes" ) return true;
		}
		return false;
	}

	public bool IsWindowRain( long obj )
	{
		for ( var id = obj; scene.Nodes.TryGetValue( id, out var node ); id = scene.Parent( id ) )
			if ( node.Name.StartsWith( "Window_Rain", StringComparison.Ordinal ) ) return true;
		return false;
	}

	public bool IsTruckExitBlocker( long obj )
	{
		if ( !scene.Nodes.TryGetValue( obj, out var node ) || node.Name != "DoorWallCollider" ) return false;
		for ( var parent = scene.Parent( obj ); parent != 0 && scene.Nodes.TryGetValue( parent, out var ancestor ); parent = scene.Parent( parent ) )
			if ( ancestor.Name.StartsWith( "MediumTruck01_Anim", StringComparison.Ordinal ) ) return true;
		return false;
	}

	bool IsOversizedDisplay( long obj, UnityScene.Node node )
	{
		// Preview props are independent scene roots. In-world props share their
		// meshes, so identify the previews by both their names and their scale.
		if ( scene.Parent( obj ) != 0 ) return false;
		var name = node.Name;
		var display = name == "Cassette" || name.StartsWith( "Pin_", StringComparison.Ordinal ) ||
			(node.Layer == 5 && (name is "Waveform" or "Quad" || name.StartsWith( "Quad.", StringComparison.Ordinal )));
		if ( !display ) return false;
		var matrix = scene.World( obj ).Matrix;
		return NVector3.TransformNormal( NVector3.UnitX, matrix ).LengthSquared() > 100 * 100;
	}
}
