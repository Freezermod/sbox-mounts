using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Numerics;
using NVector3 = System.Numerics.Vector3;
using NVector4 = System.Numerics.Vector4;
using NQuaternion = System.Numerics.Quaternion;

namespace UnityMount.Formats;

internal sealed class UnityScene
{
	public readonly record struct Node( string Name, int Layer, bool Active, string Tag );
	public readonly record struct Placement( long Parent, Matrix4x4 Local, NQuaternion Rotation );
	public readonly record struct Renderer( long Id, long Object, bool Enabled, bool ShadowsOnly, ObjectRef[] Materials, int FirstPart, int PartCount, int Lightmap, NVector4 LightmapUv );
	public readonly record struct ParticleRenderer( Renderer Renderer, int Mode, ObjectRef Mesh );
	public readonly record struct Skin( Renderer Renderer, ObjectRef Mesh, ObjectRef RootBone, ObjectRef[] Bones );
	public readonly record struct Environment( NVector4 AmbientSky, ObjectRef Sun, float Reflections );
	public readonly record struct Collider( long Object, bool Trigger, UnityClass Kind, ObjectRef Mesh, NVector3 Size,
		NVector3 Center, float Radius = 0, float Height = 0, int Axis = 0 );
	public readonly record struct Light( long Object, bool Enabled, int Kind, NVector4 Color, float Intensity, float Range, float Outer, float Inner, bool Shadows );
	public readonly record struct Behaviour( long Object, string Type, byte[] Data )
	{
		public UnityReader Open() => new( new MemoryStream( Data, writable: false ) );
	}
	public readonly record struct Probe( long Object, NVector3 Size, NVector3 Offset, float Intensity, float Blend, int Priority, ObjectRef Cube );
	public List<Probe> Probes { get; } = [];
	public Dictionary<long, float> SlideLimits { get; } = [];
	public readonly record struct Hinge( NVector3 Anchor, NVector3 Axis, float MinimumAngle, float MaximumAngle );
	public readonly record struct Body( float Mass, bool Gravity, bool Kinematic );

	readonly Dictionary<long, (Matrix4x4 Matrix, bool Active)> world = [];
	readonly Dictionary<long, NQuaternion> rotations = [];
	readonly Dictionary<long, long> transformObjects = [];
	readonly Dictionary<long, ObjectRef> filters = [];
	readonly Dictionary<long, Light> lights = [];
	readonly List<(long Object, float Far)> sceneCameras = [];
	readonly Dictionary<long, Behaviour> behaviours = [];
	readonly HashSet<long> grabComponents = [];
	public Dictionary<long, ObjectRef> PropDrops { get; } = [];
	readonly HashSet<long> equipmentComponents = [];
	readonly List<Collider> colliders = [];
	public Dictionary<long, Collider> BoxColliders { get; } = [];
	public Dictionary<long, UnityAudio.Source> AudioSources { get; } = [];
	readonly List<Renderer> renderers = [];
	readonly List<Skin> skinned = [];
	readonly HashSet<long> lowerLods = [];
	readonly HashSet<long> fingerprintRenderers = [];

	public SerializedFile File { get; }
	public Dictionary<long, Node> Nodes { get; } = [];
	public Dictionary<long, Placement> Placements { get; } = [];
	public Dictionary<long, Hinge> Hinges { get; } = [];
	public Dictionary<long, Body> Rigidbodies { get; } = [];
	public Dictionary<long, long> RigidBodyOwners { get; } = [];
	public Dictionary<long, ObjectRef> Terrains { get; } = [];
	public HashSet<long> TerrainColliders { get; } = [];
	public Environment Lighting { get; private set; }
	public UnityFog.RenderSettings DistanceFog { get; private set; }
	public List<ObjectEntry> ParticleSystems { get; } = [];
	public Dictionary<long, ParticleRenderer> ParticleRenderers { get; } = [];
	public ObjectRef[] Lightmaps { get; private set; } = [];
	public IReadOnlyDictionary<long, Light> Lights => lights;
	public float ViewDistance => sceneCameras.Where( camera => World( camera.Object ).Active )
		.Select( camera => camera.Far ).DefaultIfEmpty().Max();
	public IReadOnlyDictionary<long, Behaviour> Behaviours => behaviours;
	public Dictionary<long, ObjectEntry> Cloth { get; } = [];
	public IEnumerable<Collider> Colliders => colliders.Where( x => World( x.Object ).Active );

	public Dictionary<long, UnityAudio.Switch> NeonClicks { get; } = [];
	public Dictionary<long, ObjectRef[]> FlushControls { get; } = [];
	public Dictionary<long, ObjectRef[]> CallBells { get; } = [];
	readonly HashSet<long> fixedControls = [];

	public bool IsMovableProp( long obj ) => !fixedControls.Contains( obj ) && grabComponents.Contains( obj ) &&
		(PropDrops.ContainsKey( obj ) || IsPickupEquipment( obj )) &&
		Rigidbodies.TryGetValue( obj, out var body ) && body is { Kinematic: false, Gravity: true };

	public bool IsPickupEquipment( long obj ) => equipmentComponents.Contains( obj );

	public IEnumerable<(Renderer Data, ObjectRef Mesh)> Renderers( bool includeShadowCasters = false )
	{
		foreach ( var data in renderers )
			if ( Visible( data, includeShadowCasters ) &&
				filters.TryGetValue( data.Object, out var mesh ) && mesh.Id != 0 )
				yield return (data, mesh);
	}

	public IEnumerable<Skin> SkinnedRenderers( bool includeInactive = false )
	{
		foreach ( var skin in skinned )
			if ( skin.Mesh.Id != 0 && (includeInactive ? skin.Renderer.Enabled && !lowerLods.Contains( skin.Renderer.Id ) : Visible( skin.Renderer )) )
				yield return skin;
	}

	bool Visible( Renderer renderer, bool includeShadowCasters = false ) => renderer.Enabled && (includeShadowCasters || !renderer.ShadowsOnly) &&
		!lowerLods.Contains( renderer.Id ) && !fingerprintRenderers.Contains( renderer.Id ) && World( renderer.Object ).Active;

	public long TransformOwner( ObjectRef reference ) => reference.File == 0 ? transformObjects.GetValueOrDefault( reference.Id ) : 0;

	public UnityScene( Workspace workspace, SerializedFile file )
	{
		File = file;
		var tags = workspace.GameObjectTags();
		using var reader = file.Open();
		foreach ( var (id, entry) in file.Objects )
		{
			reader.At( entry );
			switch ( entry.Class )
			{
				case UnityClass.GameObject:
					reader.SkipArray( 12 );
					var layer = reader.ReadInt32();
					var name = reader.Text();
					var tag = reader.ReadUInt16() - 20000;
					Nodes[id] = new( name, layer, reader.ReadBoolean(), (uint)tag < tags.Length ? tags[tag] : "" );
					break;
				case UnityClass.Camera:
					ReadSceneCamera( reader );
					break;
				case UnityClass.Transform:
					var owner = reader.Reference().Id;
					var rotation = reader.Quaternion();
					var position = reader.Vector3();
					var scale = reader.Vector3();
					reader.SkipArray( 12 );
					Placements[owner] = new( reader.Reference().Id, Matrix4x4.CreateScale( scale ) *
						Matrix4x4.CreateFromQuaternion( rotation ) * Matrix4x4.CreateTranslation( position ), rotation );
					transformObjects[id] = owner;
					break;
				case UnityClass.MeshFilter:
					filters[reader.Reference().Id] = reader.Reference();
					break;
				case UnityClass.MeshRenderer:
					renderers.Add( ReadRenderer( id, reader ) );
					break;
				case UnityClass.SkinnedMeshRenderer:
					var renderer = ReadRenderer( id, reader );
					reader.Skip( 52 ); // Batch root, probe overrides, sorting, skinned quality and flags
					var skinMesh = reader.Reference();
					var bones = reader.References();
					reader.SkipArray( 4 ); // Blend-shape weights
					skinned.Add( new( renderer, skinMesh, reader.Reference(), bones ) );
					break;
				case UnityClass.BoxCollider:
				case UnityClass.MeshCollider:
				case UnityClass.SphereCollider:
				case UnityClass.CapsuleCollider:
					if ( ReadCollider( reader, entry.Class ) is { } collider )
					{
						colliders.Add( collider );
						if ( entry.Class == UnityClass.BoxCollider ) BoxColliders[id] = collider;
					}
					break;
				case UnityClass.Rigidbody:
					var bodyObject = reader.Reference().Id;
					var mass = reader.ReadSingle();
					reader.Skip( 58 ); // Damping, center of mass, inertia and automatic settings
					Rigidbodies[bodyObject] = new( mass, reader.ReadBoolean(), reader.ReadBoolean() );
					RigidBodyOwners[id] = bodyObject;
					break;
				case UnityClass.RenderSettings:
					var fogEnabled = reader.ReadBoolean();
					reader.Align();
					DistanceFog = new( fogEnabled, reader.Vector4(), reader.ReadInt32(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle() );
					Lighting = ReadEnvironment( reader );
					break;
				case UnityClass.ParticleSystem:
					ParticleSystems.Add( entry );
					break;
				case UnityClass.ParticleSystemRenderer:
					try
					{
						var particle = ReadRenderer( id, reader );
						reader.Skip( 44 ); // Batch root, probe overrides and sorting
						var mode = reader.ReadUInt16();
						ObjectRef particleMesh = default;
						if ( mode == 4 )
						{
							reader.Skip( 74 ); // Rendering flags, dimensions, pivot and custom stream flag
							reader.SkipArray( 1 );
							reader.Align();
							reader.Skip( 4 ); // Trail stream flag
							reader.SkipArray( 1 );
							reader.Align();
							particleMesh = reader.Reference();
						}
						ParticleRenderers[particle.Object] = new( particle, mode, particleMesh );
					}
					catch ( Exception error ) when ( error is IOException or InvalidDataException )
					{
						// A particle renderer may use a different serialized layout.
					}
					break;
				case UnityClass.AudioSource:
					try
					{
						if ( UnityAudio.ReadSource( reader, entry ) is { } audio ) AudioSources[id] = audio;
					}
					catch ( Exception error ) when ( error is IOException or InvalidDataException )
					{
						// Other scene objects remain usable if Unity changes the audio layout.
					}
					break;
				case UnityClass.Light:
					lights[id] = ReadLight( reader );
					break;
				case UnityClass.Cloth:
					Cloth[reader.Reference().Id] = entry;
					break;
				case UnityClass.MonoBehaviour:
					var obj = reader.Reference().Id;
					var enabled = reader.ReadBoolean();
					reader.Align();
					var script = workspace.ScriptName( file, reader.Reference() );
					if ( enabled && script == "VRGrabbable" ) grabComponents.Add( obj );
					if ( enabled && script == "Prop" )
					{
						reader.SkipBlob();
						// Prop's first drop clip often identifies the material of an untagged item.
						ObjectRef drop = default;
						if ( entry.Offset + entry.Size - reader.BaseStream.Position >= 84 )
						{
							reader.Skip( 68 );
							if ( reader.ReadInt32() is > 0 and <= 64 ) drop = reader.Reference();
						}
						PropDrops[obj] = drop;
						break;
					}
					if ( enabled && script is ("Equipment" or "PropHelmet" or "Locomotive" or "Matchbox") ) equipmentComponents.Add( obj );
					if ( script == "Fingerprint" )
					{
						reader.SkipBlob(); // Component name
						ReadFingerprintRenderer( reader, entry );
						break;
					}
					if ( !enabled || script is not ("HingeDoor" or "SlideDoor" or "Drawer" or "InteractEffects" or "Toilet" or "FuseBox" or "GarageDoorAnimator" or
						"ClothDoor" or "LightSwitch" or "LightSource" or "Noise" or "InteractEffects2" or "HouseAmbientSoundController" or
						"VolumetricFog" or "FogVoid" or "FogPointLight" or "AzureSkyRenderController" or "AzureEnvironmentController") ) break;
					reader.SkipBlob(); // Component name
					var size = checked((int)(entry.Offset + entry.Size - reader.BaseStream.Position));
					behaviours[id] = new( obj, script, reader.Bytes( size ) );
					break;
				case UnityClass.ReflectionProbe when entry.Size >= 140:
					var probeOwner = reader.Reference().Id;
					if ( !reader.ReadBoolean() ) break;
					reader.Skip( 27 ); // Alignment, probe type, mode, refresh, resolution and slicing
					var boxSize = reader.Vector3();
					var offset = reader.Vector3();
					reader.Skip( 36 ); // Clip planes, clear flags, background and culling mask
					var intensity = reader.ReadSingle();
					var blend = reader.ReadSingle();
					reader.Skip( 4 ); // HDR, box projection and culling flags
					var priority = reader.ReadInt32();
					var custom = reader.Reference();
					var baked = reader.Reference();
					if ( intensity > 0 && float.IsFinite( intensity + blend + boxSize.LengthSquared() + offset.LengthSquared() ) )
						Probes.Add( new( probeOwner, boxSize, offset, intensity, blend, priority, custom.Id != 0 ? custom : baked ) );
					break;
				case UnityClass.LODGroup:
					ReadLods( reader );
					break;
				case UnityClass.ConfigurableJoint:
					var (joint, hinge) = ReadConfigurableHinge( reader, entry );
					if ( hinge is { } range ) Hinges[joint] = range;
					break;
				case UnityClass.Terrain:
					var ground = reader.Reference().Id;
					var visible = reader.ReadBoolean();
					reader.Align();
					var terrain = reader.Reference();
					reader.Skip( 44 ); // Tree, detail, heightmap LOD and shadow settings
					if ( visible && reader.ReadBoolean() ) Terrains[ground] = terrain;
					break;
				case UnityClass.TerrainCollider:
					var groundCollider = reader.Reference().Id;
					reader.Skip( 28 ); // Material, layer masks, priority and contact flag
					if ( reader.ReadBoolean() ) TerrainColliders.Add( groundCollider );
					break;
				case UnityClass.LightmapSettings:
					Lightmaps = ReadLightmaps( reader );
					break;
			}
		}
		// Some pressable controls also carry Prop and VRGrabbable components.
		// Keep their visible mesh and interaction collider in the same place.
		foreach ( var behaviour in behaviours.Values )
		{
			var owner = behaviour.Object;
			if ( behaviour.Type == "LightSwitch" || (Nodes.TryGetValue( owner, out var control ) && control.Name == "Garage Door Remote") ) fixedControls.Add( owner );
			if ( behaviour.Type != "InteractEffects2" || !Nodes.TryGetValue( owner, out var node ) ) continue;
			if ( UnityAudio.ReadNeonClicks( node.Name, behaviour ) is { } clicks ) NeonClicks[owner] = clicks;
			if ( UnityAudio.ReadFlush( node.Name, behaviour ) is { Length: > 0 } flush )
			{
				FlushControls[owner] = flush;
				fixedControls.Add( owner );
			}
			if ( !node.Name.StartsWith( "CallBell", StringComparison.Ordinal ) || behaviour.Data.Length != 260 ) continue;

			using var effects = UnityAudio.Payload( behaviour.Data );
			effects.Skip( 176 ); // CallBell effect settings and Noise reference
			if ( effects.ReadInt32() != 3 ) continue;
			CallBells[owner] = [effects.Reference(), effects.Reference(), effects.Reference()];
			fixedControls.Add( owner );
		}
	}

	public long Parent( long obj ) => Placements.TryGetValue( obj, out var node ) ? transformObjects.GetValueOrDefault( node.Parent ) : 0;

	public (Matrix4x4 Matrix, bool Active) World( long obj )
	{
		if ( obj == 0 ) return (Matrix4x4.Identity, true);
		if ( world.TryGetValue( obj, out var result ) ) return result;

		if ( !Nodes.TryGetValue( obj, out var node ) || !Placements.TryGetValue( obj, out var placement ) )
			return (Matrix4x4.Identity, false);

		// Mark the object during traversal so a malformed parent cycle cannot recurse indefinitely.
		world[obj] = (Matrix4x4.Identity, false);
		var parent = World( Parent( obj ) );
		return world[obj] = (placement.Local * parent.Matrix, node.Active && parent.Active);
	}

	public NQuaternion WorldRotation( long obj )
	{
		if ( !Placements.TryGetValue( obj, out var placement ) ) return NQuaternion.Identity;
		if ( rotations.TryGetValue( obj, out var rotation ) ) return rotation;
		// Unity's rotation and joint axes ignore scale, including mirrored prefab scale.
		rotations[obj] = NQuaternion.Identity;
		return rotations[obj] = NQuaternion.Normalize( WorldRotation( Parent( obj ) ) * placement.Rotation );
	}

	void ReadFingerprintRenderer( UnityReader reader, ObjectEntry entry )
	{
		if ( entry.Offset + entry.Size - reader.BaseStream.Position < 48 ) return;
		reader.Skip( 36 ); // Evidence and two media-value references
		var renderer = reader.Reference();
		if ( renderer.File == 0 && File.Objects.TryGetValue( renderer.Id, out var target ) && target.Class == UnityClass.MeshRenderer )
			fingerprintRenderers.Add( renderer.Id );
	}

	void ReadSceneCamera( UnityReader reader )
	{
		var owner = reader.Reference().Id;
		if ( !reader.ReadBoolean() ) return;
		reader.Align();
		reader.Skip( 104 ); // Clear settings, lens, viewport and near plane
		var far = reader.ReadSingle();
		reader.Skip( 4 ); // Field of view
		var orthographic = reader.ReadBoolean();
		reader.Align();
		reader.Skip( 16 ); // Orthographic size, depth, culling mask and rendering path
		var target = reader.Reference();
		if ( !orthographic && target.Id == 0 && float.IsFinite( far ) && far > 0 )
			sceneCameras.Add( (owner, far) );
	}

	static Renderer ReadRenderer( long id, UnityReader reader )
	{
		var owner = reader.Reference().Id;
		var enabled = reader.ReadBoolean();
		var shadowsOnly = reader.ReadByte() == 3;
		reader.Skip( 11 ); // Receive shadows, probe, motion-vector and ray tracing flags
		reader.Align();
		reader.Skip( 8 ); // Rendering layer mask and priority
		var lightmap = reader.ReadUInt16();
		reader.Skip( 2 ); // Realtime lightmap index
		var uv = reader.Vector4();
		reader.Skip( 16 ); // Realtime lightmap UV transform
		var materials = new ObjectRef[reader.Count( 12 )];
		for ( var i = 0; i < materials.Length; i++ ) materials[i] = reader.Reference();
		return new( id, owner, enabled, shadowsOnly, materials, reader.ReadUInt16(), reader.ReadUInt16(), lightmap, uv );
	}

	static Collider? ReadCollider( UnityReader reader, UnityClass kind )
	{
		var owner = reader.Reference().Id;
		reader.Skip( 24 ); // Material, collision-layer overrides and priority
		var trigger = reader.ReadBoolean();
		reader.Align();
		var enabled = reader.ReadBoolean();
		reader.Align();
		if ( !enabled ) return null;
		if ( kind == UnityClass.BoxCollider ) return new( owner, trigger, kind, default, reader.Vector3(), reader.Vector3() );
		if ( kind == UnityClass.SphereCollider )
		{
			var radius = reader.ReadSingle();
			return new( owner, trigger, kind, default, default, reader.Vector3(), radius );
		}
		if ( kind == UnityClass.CapsuleCollider )
		{
			var radius = reader.ReadSingle();
			var height = reader.ReadSingle();
			var axis = reader.ReadInt32();
			return new( owner, trigger, kind, default, default, reader.Vector3(), radius, height, axis );
		}
		reader.Skip( 8 ); // Convex flag and cooking options
		return new( owner, trigger, kind, reader.Reference(), default, default );
	}

	(long Object, Hinge? Range) ReadConfigurableHinge( UnityReader reader, ObjectEntry entry )
	{
		var owner = reader.Reference().Id;
		reader.Skip( 24 ); // Connected bodies
		var anchor = reader.Vector3();
		var xAxis = reader.Vector3();
		reader.Skip( 16 ); // Automatic and connected anchor
		var secondary = reader.Vector3();
		var linearX = reader.ReadInt32();
		reader.Skip( 4 );
		var linearZ = reader.ReadInt32();
		var xMotion = reader.ReadInt32();
		var yMotion = reader.ReadInt32();
		var zMotion = reader.ReadInt32();
		reader.Skip( 8 ); // Linear spring
		var travel = reader.ReadSingle();
		if ( (linearX == 1 || linearZ == 1) && travel is > 0 and < 3 ) SlideLimits[owner] = travel;
		reader.Skip( 16 ); // Limit remainder and X limit spring
		var low = reader.ReadSingle();
		reader.Skip( 8 );
		var high = reader.ReadSingle();
		reader.Skip( 16 ); // High limit remainder and Y/Z limit spring
		var yLimit = reader.ReadSingle();
		reader.Skip( 8 );
		var zLimit = reader.ReadSingle();

		if ( xMotion == 0 && yMotion == 0 && zMotion == 0 ) return (owner, new( anchor, xAxis, 0, 0 ));

		var motion = xMotion;
		var axis = xAxis;
		if ( xMotion == 0 )
		{
			// A Unity joint's secondary axis is orthogonalized against X.
			var x = xAxis.LengthSquared() > 0.01f ? NVector3.Normalize( xAxis ) : NVector3.UnitX;
			var y = secondary - x * NVector3.Dot( x, secondary );
			if ( y.LengthSquared() < 0.01f ) return (owner, null);
			y = NVector3.Normalize( y );
			axis = yMotion != 0 ? y : NVector3.Cross( x, y );
			motion = yMotion != 0 ? yMotion : zMotion;
			high = yMotion != 0 ? yLimit : zLimit;
			low = -high;
		}
		if ( motion == 2 ) (low, high) = (-90, 90);
		if ( !float.IsFinite( low ) || !float.IsFinite( high ) || low > high ) return (owner, null);

		reader.At( entry );
		reader.Skip( entry.Size - 23 ); // Swap-bodies flag before the break forces and mass scales
		var swapped = reader.ReadBoolean();
		// ConfigurableJoint measures the connected body's twist relative to the moving body.
		// The door moves in the opposite direction unless Unity swaps those bodies.
		return (owner, swapped ? new( anchor, axis, low, high ) : new( anchor, axis, -high, -low ));
	}

	public static (NVector3 Axis, bool Reverse) DoorRotationHint( Behaviour behaviour )
	{
		// HingeDoor ends with a reverse flag, axis enum, state flag, joint reference and sound fade.
		var data = behaviour.Data.AsSpan();
		if ( data.Length < 28 ) return (NVector3.UnitY, false);
		var axis = BinaryPrimitives.ReadInt32LittleEndian( data[^24..] ) switch
		{
			1 => NVector3.UnitX,
			3 => NVector3.UnitZ,
			_ => NVector3.UnitY
		};
		return (axis, data[^28] == 1);
	}

	static Environment ReadEnvironment( UnityReader reader )
	{
		var ambientSky = reader.Vector4();
		reader.Skip( 116 ); // Other ambient settings, sky material, flare, cookies and reflection settings
		var reflections = reader.ReadSingle();
		reader.Skip( 132 ); // Custom reflection, ambient probe and generated reflection
		return new( ambientSky, reader.Reference(), reflections );
	}

	static Light ReadLight( UnityReader reader )
	{
		var owner = reader.Reference().Id;
		var enabled = reader.ReadBoolean();
		reader.Align();
		var kind = reader.ReadInt32();
		var color = reader.Vector4();
		var intensity = reader.ReadSingle();
		var range = reader.ReadSingle();
		var outer = reader.ReadSingle();
		var inner = reader.ReadSingle();
		reader.Skip( 4 ); // Cookie size
		var shadows = reader.ReadInt32() != 0;
		return new( owner, enabled, kind, color, intensity, range, outer, inner, shadows );
	}

	void ReadLods( UnityReader reader )
	{
		reader.Skip( 34 ); // Owner, reference point, size, fade mode and flags
		reader.Align();
		var count = reader.Count( 12 );
		var highest = new HashSet<long>();
		var later = new HashSet<long>();
		for ( var i = 0; i < count; i++ )
		{
			reader.Skip( 8 ); // Distance and fade width
			var renderers = reader.Count( 12 );
			for ( var j = 0; j < renderers; j++ )
			{
				var reference = reader.Reference();
				if ( reference.File != 0 || reference.Id == 0 ) continue;
				(i == 0 ? highest : later).Add( reference.Id );
			}
		}
		if ( reader.ReadBoolean() && highest.Count > 0 ) lowerLods.UnionWith( later.Except( highest ) );
	}

	static ObjectRef[] ReadLightmaps( UnityReader reader )
	{
		// Legacy Enlighten mappings precede the lightmap table. The supported player build
		// leaves these arrays empty when using its baked lightmaps and probe volumes.
		for ( var i = 0; i < 5; i++ )
			if ( reader.ReadInt32() != 0 ) return [];

		reader.Skip( 16 ); // Bake on scene load and legacy light probe reference
		var maps = new ObjectRef[reader.Count( 36 )];
		for ( var i = 0; i < maps.Length; i++ )
		{
			maps[i] = reader.Reference();
			reader.Skip( 24 ); // Directional lightmap and shadow mask
		}
		return maps;
	}
}
