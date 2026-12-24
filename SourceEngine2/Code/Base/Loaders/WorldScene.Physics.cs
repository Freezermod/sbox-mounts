using Sandbox;
using Sandbox.Mounting;
using System;
using System.Collections.Generic;
using System.Linq;
using KV = System.Collections.Generic.Dictionary<string, object>;

namespace SourceEngine2.Base;

sealed partial class WorldScene
{
	readonly List<BBox> waterVolumes = [];

	void ReadWater( MapLoader.ObjectEntry entry )
	{
		if ( entry.GetValue<bool>( "startdisabled" ) || entry.GetString( "model" ) is not { Length: > 0 } path ) return;
		if ( local.ReadDependency( path.Replace( '\\', '/' ) ) is not { } bytes ) return;

		foreach ( var group in CompiledModel.ReadPhysics( bytes, local ) )
		foreach ( var part in Objects( group.GetValueOrDefault( "m_parts" ) ) )
		{
			if ( part.GetValueOrDefault( "m_rnShape" ) is not KV shapes ) continue;
			foreach ( var shape in Objects( shapes.GetValueOrDefault( "m_hulls" ) ) )
			{
				if ( shape.GetValueOrDefault( "m_Hull" ) is not KV hull || hull.GetValueOrDefault( "m_Bounds" ) is not KV bounds ) continue;
				var box = new BBox( Vector( bounds["m_vMinBounds"] ), Vector( bounds["m_vMaxBounds"] ) );
				// WaterBody is rectangular. Keep irregular water and its shoreline on the original mesh.
				var size = box.Size;
				if ( size.z <= 1 || Convert.ToSingle( hull.GetValueOrDefault( "m_flVolume" ) ) < size.x * size.y * size.z * 0.999f ) continue;
				waterVolumes.Add( box.Transform( entry.Transform ) );
			}
		}
	}

	// A func_water brush and its visible surface are stored separately. Replace
	// only a matching plane so WaterBody owns both rendering and simulation.
	bool CreateWater( GameObject parent, BBox plane )
	{
		foreach ( var box in waterVolumes )
		{
			if ( !plane.Mins.AlmostEqual( box.Mins.WithZ( box.Maxs.z ), 0.01f ) || !plane.Maxs.AlmostEqual( box.Maxs, 0.01f ) ) continue;
			var go = new GameObject( parent, false, "Water" ) { LocalPosition = box.Center.WithZ( box.Maxs.z ) };
			var water = go.AddComponent<WaterBody>();
			water.Size = new Vector2( box.Size.x, box.Size.y );
			water.Depth = box.Size.z;
			go.Enabled = true;
			return true;
		}
		return false;
	}

	PhysicsGroupDescription ReadPhysics( GameObject root )
	{
		var path = $"{folder}/world_physics";
		var surfaces = new List<Surface>();
		var bodies = new List<PhysicsBodyBuilder>();
		var clips = new List<PhysicsBodyBuilder>();
		if ( local.ReadDependency( path + ".vphys" ) is { } bytes )
			AddGroup( root, CompiledResource.Read( bytes ).ReadData(), surfaces, bodies, clips );
		else if ( local.ReadDependency( path + ".vmdl" ) is { } model )
			foreach ( var group in CompiledModel.ReadPhysics( model, local ) )
				AddGroup( root, group, surfaces, bodies, clips );

		playerClip = clips.Count > 0 ? PhysicsGroupDescription.Create( $"{ResourcePrefix}/playerclip.vphys", clips, surfaces ) : null;
		return bodies.Count > 0 ? PhysicsGroupDescription.Create( $"{ResourcePrefix}/world_physics.vphys", bodies, surfaces ) : null;
	}

	void AddGroup( GameObject root, KV data, List<Surface> surfaces, List<PhysicsBodyBuilder> bodies, List<PhysicsBodyBuilder> clips )
	{
		var attributes = data.GetValueOrDefault( "m_collisionAttributes" ) as object[];
		var hashes = data.GetValueOrDefault( "m_surfacePropertyHashes" ) as object[] ?? [];
		var offset = surfaces.Count;
		foreach ( var hash in hashes ) surfaces.Add( local.ResolveSurface( unchecked((uint)Convert.ToInt64( hash )) ) );
		var bySlot = new Dictionary<(int Slot, bool Clip), PhysicsBodyBuilder>();

		bool Include( KV shape, out bool clip )
		{
			clip = false;
			var index = Convert.ToInt32( shape.GetValueOrDefault( "m_nCollisionAttributeIndex" ) );
			if ( attributes?.ElementAtOrDefault( index ) is not KV attr ||
				attr.GetValueOrDefault( "m_InteractAsStrings" ) is not object[] { Length: > 0 } layers ) return true;
			if ( layers.Contains( "ladder" ) )
			{
				if ( shape.GetValueOrDefault( "m_Mesh" ) is KV mesh ) CreateLadders( root, mesh );
				if ( shape.GetValueOrDefault( "m_Compound" ) is KV compound )
					foreach ( var part in Objects( compound.GetValueOrDefault( "m_Meshes" ) ) ) CreateLadders( root, part );
			}
			if ( layers.OfType<string>().Any( x => x.ToLowerInvariant() is "solid" or "contents_solid" or "window" or "passbullets" ) ) return true;
			clip = layers.OfType<string>().Contains( "playerclip", StringComparer.OrdinalIgnoreCase );
			return clip;
		}

		PhysicsBodyBuilder Body( int slot, bool clip )
		{
			if ( bySlot.TryGetValue( (slot, clip), out var body ) ) return body;
			body = new PhysicsBodyBuilder { Surface = (uint)slot < hashes.Length ? surfaces[offset + slot] : null };
			bySlot.Add( (slot, clip), body );
			(clip ? clips : bodies).Add( body );
			return body;
		}

		foreach ( var part in Objects( data.GetValueOrDefault( "m_parts" ) ) )
		{
			var shapes = (KV)part["m_rnShape"];
			foreach ( var kind in ShapeKinds )
			{
				foreach ( var entry in Objects( shapes.GetValueOrDefault( kind.List ) ) )
				{
					if ( !Include( entry, out var clip ) ) continue;
					var body = Body( Convert.ToInt32( entry.GetValueOrDefault( "m_nSurfacePropertyIndex" ) ), clip );
					AddShape( body, kind.Shape, (KV)entry[kind.Shape], hashes.Length, offset );
				}
			}

			// Newer worlds pack shapes with the same collision rules into a compound.
			// Its material palette follows the shape IDs (sphere, capsule, hull, mesh).
			foreach ( var entry in Objects( shapes.GetValueOrDefault( "m_compounds" ) ) )
			{
				if ( !Include( entry, out var clip ) ) continue;
				var compound = (KV)entry["m_Compound"];
				var slots = compound.GetValueOrDefault( "m_CompoundMaterialIndices" ) as object[];
				int index = 0;
				foreach ( var kind in ShapeKinds )
				{
					foreach ( var shape in Objects( compound.GetValueOrDefault( kind.CompoundList ) ) )
						AddShape( Body( Convert.ToInt32( slots?.ElementAtOrDefault( index++ ) ), clip ), kind.Shape, shape, hashes.Length, offset );
				}
			}
		}
	}

	// A single collision mesh can contain every ladder in the map. Both triangles
	// of each upright rectangle span the same bounds, even on angled walls.
	static void CreateLadders( GameObject root, KV mesh )
	{
		if ( mesh.GetValueOrDefault( "m_Triangles" ) is not byte[] data ) return;
		var vertices = CompiledModel.CollisionVertices( mesh );
		int stride = mesh.GetValueOrDefault( "identifyEdges" ) is true ? 16 : 12;
		var panels = new HashSet<BBox>();
		for ( int i = 0; i + stride <= data.Length; i += stride )
		{
			var ia = BitConverter.ToUInt32( data, i );
			var ib = BitConverter.ToUInt32( data, i + 4 );
			var ic = BitConverter.ToUInt32( data, i + 8 );
			if ( ia >= vertices.Length || ib >= vertices.Length || ic >= vertices.Length ) continue;
			var a = vertices[ia];
			var b = vertices[ib];
			var c = vertices[ic];
			var normal = Vector3.Cross( b - a, c - a ).WithZ( 0 );
			if ( normal.IsNearlyZero() ) continue;
			var bounds = BBox.FromPoints( [a, b, c] );
			if ( !panels.Add( bounds ) ) continue;

			var ladder = new GameObject( root, false, "Ladder" ) { IsStatic = true, LocalPosition = bounds.Center, LocalRotation = Rotation.LookAt( normal ) };
			ladder.Tags.Add( "ladder" );
			var box = ladder.AddComponent<BoxCollider>();
			box.Static = true;
			box.IsTrigger = true;
			box.Scale = new Vector3( 8, bounds.Size.WithZ( 0 ).Length, bounds.Size.z );
			ladder.Enabled = true;
		}
	}

	static IEnumerable<KV> Objects( object value ) => value is object[] items ? items.OfType<KV>() : [];
	static Vector3 Vector( object value ) => value is object[] { Length: >= 3 } v ? new Vector3( Convert.ToSingle( v[0] ), Convert.ToSingle( v[1] ), Convert.ToSingle( v[2] ) ) : default;

	static readonly (string List, string Shape, string CompoundList)[] ShapeKinds =
		[("m_spheres", "m_Sphere", "m_Spheres"), ("m_capsules", "m_Capsule", "m_Capsules"), ("m_hulls", "m_Hull", "m_Hulls"), ("m_meshes", "m_Mesh", "m_Meshes")];

	static void AddShape( PhysicsBodyBuilder body, string kind, KV shape, int surfaceCount, int surfaceOffset )
	{
		switch ( kind )
		{
			case "m_Sphere":
				body.AddSphere( new Sphere( Vector( shape["m_vCenter"] ), Convert.ToSingle( shape["m_flRadius"] ) ) );
				break;
			case "m_Capsule":
				var ends = (object[])shape["m_vCenter"];
				body.AddCapsule( new Capsule( Vector( ends[0] ), Vector( ends[1] ), Convert.ToSingle( shape["m_flRadius"] ) ) );
				break;
			case "m_Hull":
				body.AddHull( CompiledModel.CollisionVertices( shape ) );
				break;
			case "m_Mesh":
				CompiledModel.AddCollisionMesh( body, shape, surfaceCount, surfaceOffset );
				break;
		}
	}
}
