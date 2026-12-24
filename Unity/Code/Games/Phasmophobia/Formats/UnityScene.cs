using NVector2 = System.Numerics.Vector2;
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
	public readonly record struct Receiver( bool NoReflections, bool NoShadows );
	public readonly record struct Renderer( long Id, long Object, bool Enabled, bool CastsShadows, bool ShadowsOnly, ObjectRef[] Materials, int FirstPart, int PartCount, int Lightmap, NVector4 LightmapUv, uint? RenderingLayers, Receiver Receiver = default );
	public readonly record struct Sink( ObjectRef Plane, ObjectRef Target, ObjectRef Renderer );
	public readonly record struct ParticleRenderer( Renderer Renderer, int Mode, ObjectRef Mesh );
	public readonly record struct Skin( Renderer Renderer, ObjectRef Mesh, ObjectRef RootBone, ObjectRef[] Bones );
	public readonly record struct Environment( NVector4 AmbientSky, ObjectRef Sun, float Reflections );
	public readonly record struct Collider( long Object, bool Trigger, UnityClass Kind, ObjectRef Mesh, NVector3 Size,
		NVector3 Center, float Radius = 0, float Height = 0, int Axis = 0 );
	public readonly record struct Light( long Object, bool Enabled, int Kind, NVector4 Color, float Intensity, float Range, float Outer, float Inner, int ShadowMode, float ShadowStrength, float ShadowNear, ObjectRef Cookie )
	{
		public bool BakedOnly { get; init; }
		public bool HasBakedOutput { get; init; }
		public bool Shadows => ShadowMode != 0 && ShadowStrength > 0;
	}
	public readonly record struct Behaviour( long Object, string Type, byte[] Data )
	{
		public UnityReader Open() => new( new MemoryStream( Data, writable: false ) );
	}
	public readonly record struct Probe( long Id, long Object, NVector3 Size, NVector3 Offset, float Intensity, float Blend, bool BoxProjection, int Priority, ObjectRef Cube );
	public List<(Renderer Renderer, NVector3[] Points, float Width, NVector2 Scale)> Ribbons { get; } = [];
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
	public Dictionary<long, ObjectRef[]> PropDrops { get; } = [];
	public ObjectRef[][] FootstepClips { get; private set; } = [];
	readonly HashSet<long> equipmentComponents = [];
	readonly List<Collider> colliders = [];
	public Dictionary<long, Collider> BoxColliders { get; } = [];
	public List<UnityAudio.ReverbZone> ReverbZones { get; } = [];
	public HashSet<long> RandomSoundStarts { get; } = [];
	public Dictionary<long, UnityAudio.Source> AudioSources { get; } = [];
	readonly List<Renderer> renderers = [];
	readonly List<Skin> skinned = [];
	readonly HashSet<long> lowerLods = [];
	readonly HashSet<long> litFlames = [];
	public readonly record struct Pulse( float MinInterval, float MaxInterval, float MinIntensity, float MaxIntensity, ObjectRef Renderer );
	public Dictionary<long, Pulse> LightPulses { get; } = [];
	readonly HashSet<long> hiddenRenderers = [];

	public SerializedFile File { get; }
	public Dictionary<long, Node> Nodes { get; } = [];
	public Dictionary<long, Placement> Placements { get; } = [];
	public HashSet<long> EnabledAnimators { get; } = [];
	public Dictionary<long, ObjectRef> Animators { get; } = [];
	public Dictionary<long, Hinge> Hinges { get; } = [];
	public Dictionary<long, Body> Rigidbodies { get; } = [];
	public Dictionary<long, long> RigidBodyOwners { get; } = [];
	public Dictionary<long, ObjectRef> Terrains { get; } = [];
	public HashSet<long> TerrainFoliage { get; } = [];
	public HashSet<long> TerrainColliders { get; } = [];
	public Environment Lighting { get; private set; }
	public UnityFog.RenderSettings DistanceFog { get; private set; }
	public Dictionary<long, ObjectEntry> ParticleSystems { get; } = [];
	public Dictionary<long, ParticleRenderer> ParticleRenderers { get; } = [];
	public ObjectRef[] Lightmaps { get; private set; } = [];
	public IReadOnlyDictionary<long, Light> Lights => lights;
	public float ViewDistance => sceneCameras.Where( camera => World( camera.Object ).Active )
		.Select( camera => camera.Far ).DefaultIfEmpty().Max();
	public UnityWeatherEvents WeatherEvents { get; }
	public IReadOnlyDictionary<long, Behaviour> Behaviours => behaviours;
	public Dictionary<long, ObjectEntry> Cloth { get; } = [];
	public Dictionary<long, Sink> Sinks { get; } = [];
	public HashSet<long> CameraFacing { get; } = [];
	public IEnumerable<Collider> LayoutColliders => colliders.Where( x => World( x.Object ).Active || VariantOwner( x.Object ) != 0 );
	public IEnumerable<Collider> Colliders => colliders.Where( x => World( x.Object ).Active );

	public Dictionary<long, long> ControlSources { get; } = [];
	public Dictionary<long, UnityAudio.Switch> NeonClicks { get; } = [];
	public Dictionary<long, ObjectRef[]> FlushControls { get; } = [];
	public Dictionary<long, ObjectRef[]> CallBells { get; } = [];
	readonly HashSet<long> fixedControls = [];

	public bool IsMovableProp( long obj ) => !fixedControls.Contains( obj ) && grabComponents.Contains( obj ) &&
		(PropDrops.ContainsKey( obj ) || IsPickupEquipment( obj )) &&
		Rigidbodies.TryGetValue( obj, out var body ) && body is { Kinematic: false, Gravity: true };

	public bool IsGrabbable( long obj ) => grabComponents.Contains( obj );
	public bool IsPickupEquipment( long obj ) => equipmentComponents.Contains( obj );

	public IEnumerable<(Renderer Data, ObjectRef Mesh)> Renderers( bool includeShadowCasters = false, bool includeVariants = false )
	{
		foreach ( var data in renderers )
			if ( Visible( data, includeShadowCasters, includeVariants ) &&
				filters.TryGetValue( data.Object, out var mesh ) && mesh.Id != 0 )
				yield return (data, mesh);
	}

	bool IsDetailChild( Renderer child, Renderer parent ) =>
		Nodes[child.Object].Name is "LOD1" or "LOD2" or "LOD3" &&
		Placements[child.Object].Local.IsIdentity && child.Materials.SequenceEqual( parent.Materials );

	// Weather-controlled renderers typically start inactive. Keep the same LOD
	// selection as the main pass and leave unrelated inactive meshes alone.
	public IEnumerable<(Renderer Data, ObjectRef Mesh, int Mask)> WeatherRenderers( Func<long, bool> include )
	{
		var candidates = new Dictionary<long, (Renderer Data, ObjectRef Mesh, int Mask)>();
		foreach ( var data in renderers )
		{
			if ( !data.Enabled || data.ShadowsOnly || lowerLods.Contains( data.Id ) || hiddenRenderers.Contains( data.Id ) ||
				!filters.TryGetValue( data.Object, out var mesh ) || mesh.Id == 0 || !include( data.Object ) ) continue;
			var mask = WeatherEvents.Hierarchy( data.Object );
			if ( mask != 0 && mask != UnityWeatherEvents.All ) candidates[data.Object] = (data, mesh, mask);
		}
		foreach ( var (id, candidate) in candidates )
		{
			if ( candidates.TryGetValue( Parent( id ), out var parent ) && parent.Mask == candidate.Mask &&
				IsDetailChild( candidate.Data, parent.Data ) ) continue;
			yield return candidate;
		}
	}

	// The water plane starts inactive and is raised by the sink controller.
	public IEnumerable<(long Control, long Target, Renderer Data, ObjectRef Mesh)> SinkPlanes()
	{
		if ( Sinks.Count == 0 ) yield break;
		var byId = renderers.ToDictionary( x => x.Id );
		foreach ( var (control, sink) in Sinks )
		{
			var plane = TransformOwner( sink.Plane );
			var target = TransformOwner( sink.Target );
			if ( target != 0 && World( control ).Active && sink.Renderer.File == 0 &&
				byId.TryGetValue( sink.Renderer.Id, out var renderer ) && renderer.Object == plane &&
				filters.TryGetValue( plane, out var mesh ) && mesh.Id != 0 )
				yield return (control, target, renderer, mesh);
		}
	}

	public IEnumerable<Skin> SkinnedRenderers( bool includeInactive = false )
	{
		foreach ( var skin in skinned )
			if ( skin.Mesh.Id != 0 && (includeInactive ? skin.Renderer.Enabled && !lowerLods.Contains( skin.Renderer.Id ) : Visible( skin.Renderer )) )
				yield return skin;
	}

	bool Visible( Renderer renderer, bool includeShadowCasters = false, bool includeVariants = false ) => renderer.Enabled && (includeShadowCasters || !renderer.ShadowsOnly) &&
		!lowerLods.Contains( renderer.Id ) && !hiddenRenderers.Contains( renderer.Id ) && (World( renderer.Object ).Active || (includeVariants && VariantOwner( renderer.Object ) != 0) || litFlames.Contains( renderer.Id ));

	public long TransformOwner( ObjectRef reference ) => reference.File == 0 ? transformObjects.GetValueOrDefault( reference.Id ) : 0;

	public Dictionary<long, int> Variants { get; } = [];
	readonly Dictionary<long, long> variantOwners = [];

	void IndexVariants()
	{
		const string prefix = "Small Map ";
		foreach ( var (id, node) in Nodes )
		{
			if ( !node.Name.StartsWith( prefix, StringComparison.Ordinal ) ||
				node.Name.Contains( "NOTINUSE", StringComparison.OrdinalIgnoreCase ) ||
				Nodes.GetValueOrDefault( Parent( id ) ).Name != "Small Map Variants" ) continue;
			var end = node.Name.IndexOf( " (", StringComparison.Ordinal );
			if ( end > prefix.Length && int.TryParse( node.Name[prefix.Length..end], out var number ) && number > 0 )
				Variants[id] = number;
		}
	}

	// Only the layout root is switched. Keep disabled children dormant, and
	// leave the ordinary active hierarchy alone for prop and interaction import.
	public long VariantOwner( long id )
	{
		if ( id == 0 || Variants.Count == 0 ) return 0;
		if ( variantOwners.TryGetValue( id, out var owner ) ) return owner;
		variantOwners[id] = 0;
		if ( Variants.ContainsKey( id ) ) return variantOwners[id] = World( Parent( id ) ).Active ? id : 0;
		return variantOwners[id] = Nodes.GetValueOrDefault( id ).Active ? VariantOwner( Parent( id ) ) : 0;
	}

	public UnityScene( Workspace workspace, SerializedFile file )
	{
		File = file;
		var tags = workspace.GameObjectTags();
		var candles = new Dictionary<long, long>();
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
				case UnityClass.Animator:
					var animated = reader.Reference().Id;
					if ( reader.ReadBoolean() ) EnabledAnimators.Add( animated );
					reader.Skip( 15 ); // Alignment and avatar
					Animators[animated] = reader.Reference();
					break;
				case UnityClass.MeshFilter:
					filters[reader.Reference().Id] = reader.Reference();
					break;
				case UnityClass.LineRenderer:
					var line = ReadRenderer( id, reader );
					reader.Skip( 44 ); // Batch root, probes and sorting
					var count = reader.Count( 12 );
					// Static open world-space strips with a constant width curve.
					if ( !line.Enabled || line.Materials.Length == 0 || count < 2 ||
						entry.Offset + entry.Size - reader.BaseStream.Position != 12L * count + 251 ) break;
					var points = new NVector3[count];
					for ( var i = 0; i < count; i++ ) points[i] = reader.Vector3();
					var width = reader.ReadSingle();
					if ( reader.ReadInt32() != 1 ) break;
					reader.Skip( 4 ); // Key time
					width *= reader.ReadSingle();
					reader.Skip( 208 ); // Tangents, gradient, corner and cap settings
					if ( reader.ReadInt32() != 1 ) break; // Tile per metre
					var tiling = reader.Vector2();
					reader.Skip( 12 );
					if ( reader.ReadBoolean() && !reader.ReadBoolean() && width > 0 && float.IsFinite( width ) )
						Ribbons.Add( (line, points, width, tiling) );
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
					ParticleSystems.Add( id, entry );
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
				case UnityClass.AudioReverbZone:
					if ( entry.Size == 80 && UnityAudio.ReadReverb( reader ) is { } zone ) ReverbZones.Add( zone );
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
					lights[id] = ReadLight( reader, entry );
					break;
				case UnityClass.Cloth:
					Cloth[reader.Reference().Id] = entry;
					break;
				case UnityClass.MonoBehaviour:
					var obj = reader.Reference().Id;
					var enabled = reader.ReadBoolean();
					reader.Align();
					var script = workspace.ScriptName( file, reader.Reference() );
					if ( enabled && script == "Candle" ) candles[id] = obj;
					if ( enabled && script == "FaceCamera" ) CameraFacing.Add( obj );
					if ( enabled && script == "Sink" )
					{
						reader.SkipBlob();
						if ( entry.Offset + entry.Size - reader.BaseStream.Position >= 36 )
							Sinks[obj] = new( reader.Reference(), reader.Reference(), reader.Reference() );
						break;
					}
					if ( enabled && script == "LightPulse" )
					{
						reader.SkipBlob();
						if ( entry.Offset + entry.Size - reader.BaseStream.Position != 68 ) break;
						var target = reader.Reference();
						var sprite = reader.Reference();
						reader.Skip( 16 ); // Emission colour
						var pulse = new Pulse( reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), sprite );
						if ( target.File == 0 && target.Id != 0 && float.IsFinite( pulse.MinInterval + pulse.MaxInterval +
							pulse.MinIntensity + pulse.MaxIntensity ) ) LightPulses[target.Id] = pulse;
						break;
					}
					if ( enabled && script == "VRGrabbable" ) grabComponents.Add( obj );
					if ( enabled && script == "Prop" )
					{
						reader.SkipBlob();
						var end = entry.Offset + entry.Size;
						ObjectRef[] drops = [];
						if ( end - reader.BaseStream.Position >= 72 )
						{
							reader.Skip( 68 );
							drops = UnityAudio.ReadClipArray( reader, end ) ?? [];
						}
						PropDrops[obj] = drops;
						break;
					}
					if ( enabled && script == "RandomSoundStart" )
					{
						reader.SkipBlob();
						if ( entry.Offset + entry.Size - reader.BaseStream.Position == 12 &&
							reader.Reference() is { File: 0 } target ) RandomSoundStarts.Add( target.Id );
						break;
					}
					if ( enabled && script == "Footstep" && FootstepClips.Length == 0 )
					{
						reader.SkipBlob();
						FootstepClips = UnityAudio.ReadFootsteps( reader, entry.Offset + entry.Size );
						break;
					}
					if ( enabled && script is ("Equipment" or "PropHelmet" or "Locomotive" or "Matchbox") ) equipmentComponents.Add( obj );
					if ( script == "Fingerprint" )
					{
						reader.SkipBlob(); // Component name
						ReadFingerprintRenderer( reader, entry );
						break;
					}
					if ( !enabled || script is not ("ItemSpawner" or "PCSocket" or "TierSocket" or "FixedEventTrigger" or "VolumetricLightBeamHD" or "DOTweenRotate" or "DOTweenAnimation" or "Candlebra" or "HingeDoor" or "SlideDoor" or "Drawer" or "InteractEffects" or "Toilet" or "FuseBox" or "GarageDoorAnimator" or
						"ClothDoor" or "LightSwitch" or "LightSource" or "Noise" or "InteractEffects2" or "HouseAmbientSoundController" or
						"PlayOnEnableOnDisable" or "CollisionNoiseOverride" or "RandomAudioClip" or "InteractEffectsAudioController" or "PlayOneshotAudioByTime" or "EnvironmentEffects" or
						"VolumetricFog" or "FogVoid" or "FogPointLight" or "AzureSkyRenderController" or "AzureEnvironmentController" or "AzureWeatherController" or "AzureTimeController" or "ChangeMixer" or "AudioGroupOverride" or "LevelRoom" or "RandomWeather" or "WeatherObject" or "FogManager" or "AzureEffectsController") ) break;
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
					reader.Skip( 1 ); // HDR
					var boxProjection = reader.ReadBoolean();
					reader.Skip( 2 ); // Culling flags and alignment
					var priority = reader.ReadInt16();
					reader.Align();
					var custom = reader.Reference();
					var baked = reader.Reference();
					if ( intensity > 0 && float.IsFinite( intensity + blend + boxSize.LengthSquared() + offset.LengthSquared() ) )
						Probes.Add( new( id, probeOwner, boxSize, offset, intensity, blend, boxProjection, priority, custom.Id != 0 ? custom : baked ) );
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
					reader.Skip( 1 ); // DrawInstanced
					if ( visible && reader.ReadBoolean() ) TerrainFoliage.Add( ground );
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
		IndexVariants();
		WeatherEvents = new( this );
		// The stand powers a group of wicks with one shared light. Restore
		// only the referenced sprites, leaving individual lights and audio dormant.
		var burning = new HashSet<long>();
		foreach ( var stand in behaviours.Values )
		{
			if ( stand.Type != "Candlebra" || stand.Data.Length < 20 || !World( stand.Object ).Active ) continue;
			using var settings = stand.Open();
			var count = settings.ReadInt32();
			if ( count <= 0 || stand.Data.Length != 20 + 12L * count ) continue;
			var members = new ObjectRef[count];
			for ( var i = 0; i < count; i++ ) members[i] = settings.Reference();
			var shared = settings.Reference();
			if ( shared.File != 0 || !lights.TryGetValue( shared.Id, out var lamp ) ||
				!lamp.Enabled || !World( lamp.Object ).Active ) continue;
			foreach ( var member in members )
				if ( member.File == 0 && candles.TryGetValue( member.Id, out var candle ) && World( candle ).Active )
					burning.Add( candle );
		}
		if ( burning.Count > 0 )
			foreach ( var child in renderers )
				if ( Nodes[child.Object].Name == "Candle Flame" && burning.Contains( Parent( Parent( Parent( child.Object ) ) ) ) )
					litFlames.Add( child.Id );

		// The fountain Animator starts its source disabled and fades it to 0.2
		// in "Fountain Turn on". Only restore the source linked by EnvironmentEffects.
		foreach ( var effect in behaviours.Values )
		{
			if ( effect.Type != "EnvironmentEffects" || effect.Data.Length < 44 ||
				Nodes.GetValueOrDefault( effect.Object ).Name != "Fountain" ) continue;
			using var settings = effect.Open();
			settings.Skip( 32 );
			var source = settings.Reference();
			if ( source.File != 0 || !file.Objects.TryGetValue( source.Id, out var entry ) || entry.Class != UnityClass.AudioSource ) continue;
			reader.At( entry );
			if ( UnityAudio.ReadSource( reader, entry, animatedVolume: 0.2f ) is { Loop: true } audio && audio.Object == effect.Object )
				AudioSources[source.Id] = audio;
		}
		// Some prefabs have orphaned detail meshes outside the LODGroup.
		// Require a visible, coincident parent with the same material slots.
		var visibleMeshes = new Dictionary<long, Renderer>();
		foreach ( var (renderer, _) in Renderers() ) visibleMeshes[renderer.Object] = renderer;
		foreach ( var child in visibleMeshes.Values )
		{
			var name = Nodes[child.Object].Name;
			// The animated scratch-reveal quad is transparent at rest. The
			// crucifix itself is a separate solid mesh on the same parent.
			if ( name == "Scratch Reveal" && Nodes.GetValueOrDefault( Parent( child.Object ) ).Name?.StartsWith( "Wall Crucifix", StringComparison.Ordinal ) == true )
			{
				hiddenRenderers.Add( child.Id );
				continue;
			}
			if ( name == "Candle Flame" && Nodes.GetValueOrDefault( Parent( Parent( child.Object ) ) ).Name == "Scaler" )
			{
				// The ignition effect on individual matchsticks starts hidden in the game.
				hiddenRenderers.Add( child.Id );
				continue;
			}
			if ( !visibleMeshes.TryGetValue( Parent( child.Object ), out var parent ) || !IsDetailChild( child, parent ) ) continue;
			lowerLods.Add( child.Id );
		}

		// Some pressable controls also carry Prop and VRGrabbable components.
		// Keep their visible mesh and interaction collider in the same place.
		foreach ( var behaviour in behaviours.Values )
		{
			var owner = behaviour.Object;
			if ( behaviour.Type == "LightSwitch" || (Nodes.TryGetValue( owner, out var control ) && control.Name == "Garage Door Remote") ) fixedControls.Add( owner );
			if ( behaviour.Type != "InteractEffects2" || !Nodes.TryGetValue( owner, out var node ) ) continue;
			var neon = node.Name.StartsWith( "Neon_Sign DIN", StringComparison.Ordinal );
			var bell = node.Name.StartsWith( "CallBell", StringComparison.Ordinal );
			var flush = node.Name.StartsWith( "Flush interaction", StringComparison.OrdinalIgnoreCase ) ||
				node.Name.StartsWith( "Toilet Flush", StringComparison.OrdinalIgnoreCase ) ||
				node.Name.StartsWith( "Urinal Flush", StringComparison.OrdinalIgnoreCase );
			if ( !neon && !bell && !flush ) continue;

			foreach ( var (start, end, kind) in UnityAudio.PlayerActionRanges( behaviour ) )
			{
				if ( kind != "InteractEffects2/ToggleSound" || UnityAudio.ReadBanks( behaviour, start, end ) is not { } banks ||
					banks.On.Length == 0 ) continue;
				ControlSources[owner] = UnityAudio.NoiseSource( this, banks.Target );
				if ( neon ) NeonClicks[owner] = new( [], banks.On, banks.Off );
				else if ( bell ) CallBells[owner] = banks.On;
				else FlushControls[owner] = banks.On;
				fixedControls.Add( owner );
				break;
			}
		}
	}

	// Keep the tier roots inactive for normal scene import. Only the hook
	// renderers under each root are switched with the live truck loadout.
	public IEnumerable<(long Root, Renderer Data, ObjectRef Mesh)> SocketRenderers( HashSet<long> roots )
	{
		foreach ( var data in renderers )
		{
			if ( !data.Enabled || data.ShadowsOnly || lowerLods.Contains( data.Id ) || hiddenRenderers.Contains( data.Id ) ||
				World( data.Object ).Active || !filters.TryGetValue( data.Object, out var mesh ) || mesh.Id == 0 ) continue;
			var owner = data.Object;
			while ( owner != 0 && Nodes.GetValueOrDefault( owner ).Active ) owner = Parent( owner );
			if ( roots.Contains( owner ) ) yield return (owner, data, mesh);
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
			hiddenRenderers.Add( renderer.Id );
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
		var shadowMode = reader.ReadByte();
		var receiveShadows = reader.ReadBoolean();
		reader.Skip( 3 ); // Dynamic occlusion, static shadow caster and motion vectors
		var useProbes = reader.ReadByte() != 0;
		var reflections = reader.ReadByte() != 0;
		reader.Skip( 5 ); // Ray tracing flags
		reader.Align();
		var layers = reader.ReadUInt32();
		reader.Skip( 4 ); // Renderer priority
		var lightmap = reader.ReadUInt16();
		reader.Skip( 2 ); // Realtime lightmap index
		var uv = reader.Vector4();
		reader.Skip( 16 ); // Realtime lightmap UV transform
		var materials = new ObjectRef[reader.Count( 12 )];
		for ( var i = 0; i < materials.Length; i++ ) materials[i] = reader.Reference();
		return new( id, owner, enabled, shadowMode != 0, shadowMode == 3, materials, reader.ReadUInt16(), reader.ReadUInt16(), lightmap, uv, useProbes ? layers : null, new( !reflections, !receiveShadows ) );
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

	public readonly record struct FuseBox( ObjectRef[] Panels, ObjectRef[] Lights, ObjectRef[] Renderers,
		ObjectRef[] Sources, long Lever, NVector3 Off, NVector3 On, ObjectRef LoopSource, ObjectRef OnClip, ObjectRef OffClip, long ShakeObject, ObjectRef Noise );

	public FuseBox? ReadFuseBox( Behaviour input )
	{
		if ( input.Type != "FuseBox" || input.Data.Length < 76 ) return null;
		try
		{
			using var reader = input.Open();
			reader.Skip( 4 ); // Generator variant
			var panels = reader.References();
			var direct = reader.References();
			reader.SkipArray( 12 );
			reader.SkipArray( 12 );
			var fixtures = reader.References();
			var sources = reader.References();
			reader.SkipArray( 12 ); // Rotating objects
			var loop = reader.Reference();
			var noise = reader.Reference();
			reader.Skip( 12 ); // Noise transform
			var start = reader.Reference();
			var stop = reader.Reference();

			// Variable-length sound and switch lists precede a fixed tail containing
			// the lever transform, local Euler endpoints and broken-fuse effect.
			using var tail = input.Open();
			tail.Skip( input.Data.Length - 64 );
			var shake = TransformOwner( tail.Reference() );
			var lever = TransformOwner( tail.Reference() );
			// Both cabinet and exposed blade switches serialize the powered pose first.
			var on = tail.Vector3();
			var off = tail.Vector3();
			if ( !float.IsFinite( off.LengthSquared() + on.LengthSquared() ) || off == on ||
				(lever != input.Object && Parent( lever ) != input.Object) ) lever = 0;
			if ( shake != input.Object && Parent( shake ) != input.Object && Parent( Parent( shake ) ) != input.Object ) shake = 0;
			return new( panels, direct, fixtures, sources, lever, off, on, loop, start, stop, shake, noise );
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			return null;
		}
	}

	static Light ReadLight( UnityReader reader, ObjectEntry entry )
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
		var shadows = reader.ReadInt32();
		reader.Skip( 8 ); // Shadow resolution and custom resolution
		var strength = reader.ReadSingle();
		reader.Skip( 8 ); // Depth and normal bias
		var near = reader.ReadSingle();
		ObjectRef cookie = default;
		if ( kind == 0 && entry.Size >= 164 )
		{
			reader.Skip( 68 ); // Culling matrix and override
			cookie = reader.Reference();
		}
		// Unity 6 Light.m_Lightmapping follows the baking output, flare,
		// render mode, culling mask and rendering layer mask.
		var bakedOnly = false;
		var hasBakedOutput = false;
		if ( entry.Size == 272 )
		{
			reader.Skip( kind == 0 ? 12 : 92 );
			var bakeType = reader.ReadInt32(); // BakingOutput.lightmapBakeMode.lightmapBakeType
			reader.Skip( 4 );
			hasBakedOutput = reader.ReadBoolean() && bakeType == 2;
			reader.Skip( 27 );
			bakedOnly = reader.ReadInt32() == 2;
		}
		return new( owner, enabled, kind, color, intensity, range, outer, inner, shadows, strength, near, cookie ) { BakedOnly = bakedOnly, HasBakedOutput = hasBakedOutput };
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
