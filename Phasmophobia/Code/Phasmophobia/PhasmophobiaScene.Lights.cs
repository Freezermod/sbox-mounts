using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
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
		readonly record struct LightSource( long Object, long Light, ObjectRef[] Renderers );

		sealed record Switch( GameObject Object, MountedLightSwitch Control, NMatrix Inverse, ObjectRef[] Sources )
		{
			public long LeverObject { get; init; }
			public NMatrix LeverInverse { get; init; }
			public UnityGeometry LeverGeometry { get; init; }
		}

		readonly Dictionary<long, LightSource> lightSources = [];
		readonly Dictionary<long, Switch> switches = [];
		readonly Dictionary<long, HashSet<MountedLight>> fixtureLights = [];
		readonly Dictionary<long, HashSet<MountedLight>> fixtureMaterialLights = [];

		void ReadLightSource( long id, UnityScene.Behaviour behaviour )
		{
			if ( behaviour.Data.Length < 12 ) return;
			using var reader = new UnityReader( new MemoryStream( behaviour.Data, writable: false ) );
			var light = reader.Reference();
			if ( light.File != 0 || !scene.Lights.ContainsKey( light.Id ) ) return;

			ObjectRef[] renderers = null;
			try
			{
				reader.Skip( 84 ); // Effect references, idle-audio settings and idle clip
				renderers = reader.References();
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				// Keep the switch connected to its native light if the renderer list changed.
			}
			lightSources[id] = new( behaviour.Object, light.Id, renderers );
		}

		void CreateSwitch( UnityScene.Behaviour behaviour, string name, NMatrix world )
		{
			using var reader = new UnityReader( new MemoryStream( behaviour.Data, writable: false ) );
			ObjectRef[] sources;
			UnityAudio.Switch audio;
			try
			{
				audio = UnityAudio.ReadSwitch( reader );
				sources = reader.References();
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				return;
			}

			NMatrix.Decompose( world, out _, out var rotation, out var position );
			var control = new GameObject( root, false, name )
			{
				LocalPosition = UnityCoordinates.Position( position ),
				LocalRotation = UnityCoordinates.Orientation( rotation )
			};
			var rigid = NMatrix.CreateFromQuaternion( rotation ) * NMatrix.CreateTranslation( position );
			NMatrix.Invert( rigid, out var inverse );
			var entry = new Switch( control, control.AddComponent<MountedLightSwitch>(), inverse, sources );
			entry.Control.ToggleSamples = AudioPaths( audio.Toggle );
			entry.Control.OnSamples = AudioPaths( audio.On );
			entry.Control.OffSamples = AudioPaths( audio.Off );
			if ( scene.NeonClicks.TryGetValue( behaviour.Object, out var clicks ) )
			{
				entry.Control.OnSamples = AudioPaths( clicks.On );
				entry.Control.OffSamples = AudioPaths( clicks.Off );
			}
			switches[behaviour.Object] = entry;
			entry.Control.IsRemote = name.StartsWith( "Remote", StringComparison.OrdinalIgnoreCase );

			try
			{
				reader.SkipArray( 12 ); // Reflection probes
				reader.SkipArray( 4 ); // Reflection probe weights
				reader.Skip( 24 ); // State, motion sensor and fuse-box settings
				var lever = scene.TransformOwner( reader.Reference() );
				if ( lever == 0 || lever == behaviour.Object || SwitchOwner( lever ) != behaviour.Object ) return;

				var off = reader.Vector3();
				var on = reader.Vector3();
				if ( !float.IsFinite( off.LengthSquared() ) || !float.IsFinite( on.LengthSquared() ) ) return;

				var leverWorld = scene.World( lever ).Matrix;
				var leverRotation = scene.WorldRotation( lever );
				var leverRigid = NMatrix.CreateFromQuaternion( leverRotation ) * NMatrix.CreateTranslation( leverWorld.Translation );
				NMatrix.Invert( leverRigid, out var leverInverse );
				entry.Control.Lever = new GameObject( control, true, scene.Nodes[lever].Name )
				{
					LocalPosition = UnityCoordinates.Position( NVector3.Transform( leverWorld.Translation, inverse ) )
				};
				var parent = UnityCoordinates.Orientation( scene.WorldRotation( scene.Parent( lever ) ) );
				var localParent = control.LocalRotation.Inverse * parent;
				entry.Control.OffRotation = localParent * UnityCoordinates.Orientation( UnityCoordinates.Euler( off ) );
				entry.Control.OnRotation = localParent * UnityCoordinates.Orientation( UnityCoordinates.Euler( on ) );
				switches[behaviour.Object] = entry with { LeverObject = lever, LeverInverse = leverInverse, LeverGeometry = new() };
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				// The switch can still control its lights when it has no readable lever data.
			}
		}

		readonly HashSet<long> soundControls = [];

		void ConnectSwitches()
		{
			var interactionBoxes = scene.Colliders.Where( x => x.Mesh.Id == 0 ).ToLookup( x => x.Object );
			foreach ( var (id, entry) in switches.ToArray() )
			{
				var targets = new HashSet<MountedLight>();
				foreach ( var source in entry.Sources )
				{
					if ( source.File != 0 || !lightSources.TryGetValue( source.Id, out var fixture ) ||
						!switchable.TryGetValue( fixture.Light, out var state ) ) continue;

					targets.Add( state );
					ConnectFixtureAudio( source.Id, state );
					fixturePower[fixture.Object] = state;
					if ( fixture.Renderers is { Length: 0 } && fixture.Object == id )
					{
						// Some self-contained lamps leave the renderer list empty. Their
						// authored emission textures still identify which surfaces can glow.
						if ( !fixtureMaterialLights.TryGetValue( id, out var materials ) )
							fixtureMaterialLights.Add( id, materials = [] );
						materials.Add( state );
					}
					if ( fixture.Renderers is null ) continue;
					foreach ( var reference in fixture.Renderers )
					{
						if ( reference.File != 0 || reference.Id == 0 ) continue;
						if ( !fixtureLights.TryGetValue( reference.Id, out var lights ) )
							fixtureLights.Add( reference.Id, lights = [] );
						lights.Add( state );
					}
				}

				if ( targets.Count == 0 )
				{
					entry.Object.Destroy();
					switches.Remove( id );
					continue;
				}

				entry.Control.Lights = targets.ToArray();
				if ( entry.Control.Lever.IsValid() ) entry.Control.Lever.LocalRotation = entry.Control.LeverTarget;
				AddControlCollider( entry.Object, id, interactionBoxes[id] );
				entry.Object.Enabled = true;
			}

			foreach ( var (id, clips) in scene.CallBells )
			{
				var (world, active) = scene.World( id );
				if ( !active || objects.Role( id ) != ObjectRole.World ) continue;
				var samples = AudioPaths( clips );
				if ( samples.Length == 0 ) continue;
				var bell = new GameObject( root, false, scene.Nodes[id].Name )
				{
					LocalPosition = UnityCoordinates.Position( world.Translation ),
					LocalRotation = UnityCoordinates.Orientation( scene.WorldRotation( id ) )
				};
				bell.AddComponent<MountedCallBell>().Samples = samples;
				AddControlCollider( bell, id, interactionBoxes[id] );
				soundControls.Add( id );
				bell.Enabled = true;
			}

			foreach ( var (id, clips) in scene.FlushControls )
			{
				var (world, active) = scene.World( id );
				if ( !active || objects.Role( id ) != ObjectRole.World ) continue;
				var samples = AudioPaths( clips );
				var boxes = interactionBoxes[id].Where( shape => shape.Kind == UnityClass.BoxCollider ).ToArray();
				if ( samples.Length == 0 || boxes.Length == 0 ) continue;

				var handle = new GameObject( root, false, scene.Nodes[id].Name )
				{
					LocalPosition = UnityCoordinates.Position( world.Translation ),
					LocalRotation = UnityCoordinates.Orientation( scene.WorldRotation( id ) )
				};
				handle.AddComponent<MountedFlush>().Samples = samples;
				var collider = AddControlCollider( handle, id, boxes );
				var parent = scene.Parent( id );
				if ( scene.Nodes.TryGetValue( parent, out var toilet ) &&
					toilet.Name.StartsWith( "Toilet TGL", StringComparison.Ordinal ) )
				{
					// The Unity button sits inside the mounted cistern collision.
					// Extend the use target slightly toward the front of the tank.
					collider.Center += Vector3.Forward * 3;
					collider.Scale = collider.Scale.WithX( Math.Max( 10, collider.Scale.x ) );
				}
				soundControls.Add( id );
				handle.Enabled = true;
			}
		}

		BoxCollider AddControlCollider( GameObject obj, long id, IEnumerable<UnityScene.Collider> boxes )
		{
			var shape = boxes.FirstOrDefault( x => x.Size.LengthSquared() > 0 );
			var box = obj.AddComponent<BoxCollider>();
			NMatrix.Decompose( scene.World( id ).Matrix, out var scale, out _, out _ );
			box.Center = UnityCoordinates.Position( shape.Center * scale );
			box.Scale = Vector3.Max( UnityCoordinates.Size( shape.Size * NVector3.Abs( scale ) ), new Vector3( 3, 3, 5 ) );
			box.Static = true;
			return box;
		}

		bool TryPlaceLeverRenderer( UnityScene.Renderer renderer, ObjectRef reference, NMatrix world )
		{
			var owner = SwitchOwner( renderer.Object );
			if ( !switches.TryGetValue( owner, out var entry ) || entry.LeverObject == 0 ) return false;
			var lever = renderer.Object;
			while ( lever != 0 && lever != owner && lever != entry.LeverObject ) lever = scene.Parent( lever );
			if ( lever != entry.LeverObject ) return false;

			var transform = renderer.PartCount > 0 ? NMatrix.Identity : world;
			PlaceRenderer( renderer, reference, transform * entry.LeverInverse, entry.LeverGeometry, useLocalTransform: true );
			return true;
		}

		bool TrySplitSwitchSkin( UnityScene.Skin skin, long rootBone, Switch entry, UnityGeometry plate )
		{
			if ( entry.LeverObject == 0 || skin.Bones.Length != 2 || skin.Renderer.PartCount != 0 ||
				Content.Resolve( scene.File, skin.Mesh, UnityClass.Mesh ) is not { } asset ||
				ReadMesh( asset ) is not { RigidBones: { }, BindPoses.Length: 2 } mesh ) return false;

			var leverIndex = Array.FindIndex( skin.Bones, bone => scene.TransformOwner( bone ) == entry.LeverObject );
			if ( leverIndex < 0 ) return false;
			var rootIndex = 1 - leverIndex;
			if ( scene.TransformOwner( skin.Bones[rootIndex] ) != rootBone ||
				mesh.RigidBones.Any( index => (uint)index > 1 ) ) return false;

			var triangles = mesh.Parts.Select( mesh.Triangles ).ToArray();
			foreach ( var part in triangles )
			for ( var i = 0; i < part.Length; i += 3 )
				if ( mesh.RigidBones[part[i]] != mesh.RigidBones[part[i + 1]] ||
					mesh.RigidBones[part[i]] != mesh.RigidBones[part[i + 2]] ) return false;

			var plateTransform = mesh.BindPoses[rootIndex] * scene.World( rootBone ).Matrix * entry.Inverse;
			var leverTransform = mesh.BindPoses[leverIndex] * scene.World( entry.LeverObject ).Matrix * entry.LeverInverse;
			for ( var i = 0; i < triangles.Length; i++ )
			{
				var material = RendererMaterial( skin.Renderer, i );
				var part = triangles[i];
				plate.AddVisual( mesh, part.Where( vertex => mesh.RigidBones[vertex] == rootIndex ).ToArray(),
					material, plateTransform, skin.Renderer.LightmapUv );
				entry.LeverGeometry.AddVisual( mesh, part.Where( vertex => mesh.RigidBones[vertex] == leverIndex ).ToArray(),
					material, leverTransform, skin.Renderer.LightmapUv );
			}
			return true;
		}

		readonly Dictionary<long, MountedLight> fixturePower = [];

		bool TryPlaceFixtureRenderer( UnityScene.Renderer renderer, ObjectRef reference, NMatrix world )
		{
			// The separate blade mesh has its pivot at the motor. Keep the housing fixed.
			if ( scene.Nodes[renderer.Object].Name == "CellingFanBlade" &&
				fixturePower.TryGetValue( scene.Parent( renderer.Object ), out var power ) )
			{
				var blades = new UnityGeometry();
				var local = (renderer.PartCount > 0 ? NMatrix.Identity : world) * NMatrix.CreateTranslation( -world.Translation );
				PlaceRenderer( renderer, reference, local, blades, useLocalTransform: true );
				if ( !blades.HasGeometry ) return false;

				var rotor = new GameObject( root, false, "Fan blades" ) { LocalPosition = UnityCoordinates.Position( world.Translation ) };
				Attach( rotor, blades, $"fan_{renderer.Id}", false );
				var motor = rotor.AddComponent<MountedFan>();
				motor.Power = power;
				motor.Axis = UnityCoordinates.Direction( NVector3.TransformNormal( NVector3.UnitY, world ) ).Normal;
				rotor.Enabled = true;
				return true;
			}

			var useEmissionMapOnly = !fixtureLights.TryGetValue( renderer.Id, out var lights );
			if ( useEmissionMapOnly && !fixtureMaterialLights.TryGetValue( SwitchOwner( renderer.Object ), out lights ) ) return false;

			var name = scene.Nodes[renderer.Object].Name;
			var shade = !useEmissionMapOnly && name.Replace( "_", "" ).Replace( " ", "" ).Contains( "lampshade", StringComparison.OrdinalIgnoreCase );
			var hasTransmission = false;
			var hasEmission = false;
			for ( var slot = 0; slot < renderer.Materials.Length; slot++ )
			{
				var material = RendererMaterial( renderer, slot );
				hasTransmission |= !useEmissionMapOnly && material.GetVector4( "g_flUnityShadeTransmission" ).x > 0;
				hasEmission |= useEmissionMapOnly ? Surfaces.HasEmissionMap( material ) :
					material.GetVector4( "g_vUnityEmissionTint" ).LengthSquared > 0;
			}
			if ( !hasEmission && !hasTransmission && !shade ) return false;

			var geometry = new UnityGeometry();
			var parent = root;
			var localPosition = Vector3.Zero;
			if ( doors.TryGetValue( DoorOwner( renderer.Object ), out var door ) )
			{
				parent = door.Object;
				world = (renderer.PartCount > 0 ? NMatrix.Identity : world) * door.Inverse;
			}
			else
			{
				var pivot = world.Translation;
				localPosition = UnityCoordinates.Position( pivot );
				world = (renderer.PartCount > 0 ? NMatrix.Identity : world) * NMatrix.CreateTranslation( -pivot );
			}

			PlaceRenderer( renderer, reference, world, geometry, useLocalTransform: true );
			if ( !geometry.HasGeometry ) return false;

			var fixture = new GameObject( parent, false, name ) { LocalPosition = localPosition };
			Attach( fixture, geometry, $"fixture_{renderer.Id}", false );
			var emission = fixture.AddComponent<MountedLightEmission>();
			emission.Lights = lights.ToArray();
			emission.ShadeStrength = shade ? 0.55f : 0f;
			emission.HasTransmission = shade || hasTransmission;
			// The diner sign stores its off-state tint in the material. Boost
			// the original emission mask only while its switch is powered.
			if ( scene.NeonClicks.ContainsKey( renderer.Object ) ) emission.EmissionStrength = 32;
			fixture.Enabled = true;
			return true;
		}
	}
}
