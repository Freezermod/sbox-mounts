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
			public ObjectRef[] Probes { get; set; } = [];
			public float[] Weights { get; set; } = [];
			public long LeverObject { get; init; }
			public NMatrix LeverInverse { get; init; }
			public UnityGeometry LeverGeometry { get; init; }
		}

		readonly Dictionary<long, LightSource> lightSources = [];
		readonly Dictionary<long, Switch> switches = [];
		readonly Dictionary<long, HashSet<MountedLight>> fixtureLights = [];
		readonly Dictionary<long, HashSet<MountedLight>> fixtureMaterialLights = [];

		readonly Dictionary<long, UnityScene.FuseBox> breakers = [];
		readonly HashSet<long> directLightIds = [];
		readonly Dictionary<long, MountedInteraction> breakerPanels = [];
		readonly Dictionary<long, MountedInteraction> breakerFixtures = [];

		void AddBeam( SpotLight source, UnityScene.Behaviour beam )
		{
			// VLB HD 2.2 stores the resolved length and angle independently
			// of the spotlight range, even when they are linked in Unity.
			var data = beam.Data;
			if ( data.Length != 296 || BitConverter.ToInt32( data, 0 ) != 20200 ) return;
			var intensity = BitConverter.ToSingle( data, 196 );
			var angle = BitConverter.ToSingle( data, 208 );
			var meters = BitConverter.ToSingle( data, 228 );
			if ( !(intensity > 0 && float.IsFinite( intensity ) && angle > 0 && angle < 175 && meters > 0 && meters <= 500) ) return;
			var length = meters * UnityCoordinates.UnitsPerMeter;
			var radius = length * MathF.Tan( angle * MathF.PI / 360 );
			var tint = LightTint( new( BitConverter.ToSingle( data, 12 ), BitConverter.ToSingle( data, 16 ), BitConverter.ToSingle( data, 20 ), 1 ) );
			var material = Material.Create( $"{host.ResourcePrefix}/beam/{beam.Object}", "shaders/unity/phasmophobia_beam.shader" );
			material.SetFeature( "F_TRANSLUCENT", 1 );
			material.SetFeature( "F_DOUBLE_SIDED", 1 );
			material.Set( "g_vBeamColor", new Vector4( tint.r, tint.g, tint.b, intensity / UnityCoordinates.UnitsPerMeter ) );
			var geometry = new UnityGeometry();
			geometry.AddVolume( material, Vector3.Forward * (length / 2), new( length / 2, radius, radius ) );
			var lamp = source.GameObject;
			Attach( lamp, geometry, $"beam_{beam.Object}", false, ModelRenderer.ShadowRenderType.Off );
			var volume = lamp.AddComponent<MountedBeam>();
			volume.Volume = lamp.GetComponent<ModelRenderer>( true );
			volume.Source = source;
			volume.Length = length;
			volume.Radius = radius;
			volume.Start = lamp.LocalPosition;
			volume.Orientation = lamp.LocalRotation;
			var parent = scene.Parent( beam.Object );
			var tween = scene.Behaviours.Values.FirstOrDefault( x => x.Object == parent && x.Type == "DOTweenRotate" );
			if ( tween.Data is not { Length: >= 20 } || BitConverter.ToInt32( tween.Data, 0 ) != 1 || BitConverter.ToInt32( tween.Data, 4 ) != 1 ) return;
			var yaw = BitConverter.ToSingle( tween.Data, 12 );
			if ( !float.IsFinite( yaw ) ) return;
			volume.Pivot = UnityCoordinates.Position( scene.World( parent ).Matrix.Translation );
			volume.Speed = yaw;
		}

		void PrepareBreakers()
		{
			foreach ( var input in scene.Behaviours.Values )
			{
				if ( input.Type != "FuseBox" || !host.Effects.TryGetValue( input.Object, out var effect ) ||
					!effect.Breaker || scene.ReadFuseBox( input ) is not { } box ) continue;
				breakers[input.Object] = box;
				foreach ( var light in box.Lights )
					if ( light.File == 0 && scene.Lights.ContainsKey( light.Id ) ) directLightIds.Add( light.Id );
				foreach ( var source in box.Sources )
					if ( source.File == 0 && lightSources.TryGetValue( source.Id, out var fixture ) )
						directLightIds.Add( fixture.Light );
			}
		}

		readonly List<(Light Source, float Near)> shadowPlanes = [];

		void RegisterShadowPlane( Light light, UnityScene.Light input )
		{
			if ( input.Shadows && input.Kind is 0 or 2 && float.IsFinite( input.ShadowNear ) &&
				input.ShadowNear > 0 && input.ShadowNear < input.Range )
				shadowPlanes.Add( (light, input.ShadowNear * UnityCoordinates.UnitsPerMeter) );
		}

		void BindShadowPlanes( ModelRenderer renderer, UnityGeometry geometry, BBox bounds )
		{
			// Geometry can contain an entire static cell. Prefer the lights with
			// the most nearby vertices when several fixtures share a draw.
			List<(Light Source, float Near, int Count)> matches = null;
			var transform = renderer.WorldTransform;
			foreach ( var (source, near) in shadowPlanes )
			{
				var center = transform.PointToLocal( source.WorldPosition );
				if ( !bounds.Grow( near ).Contains( center ) ) continue;
				var count = geometry.ShadowOverlap( center, near );
				if ( count == 0 ) continue;
				(matches ??= []).Add( (source, near, count) );
			}
			if ( matches is null ) return;
			matches.Sort( (a, b) => b.Count.CompareTo( a.Count ) );
			var planes = renderer.GameObject.AddComponent<MountedShadowPlanes>();
			planes.Renderer = renderer;
			planes.Sources = matches.Select( m => m.Source ).ToArray();
			planes.Distances = matches.Select( m => m.Near ).ToArray();
		}

		void ConnectBreaker( long id, MountedInteraction control )
		{
			control.Running = true;
			foreach ( var state in switchable.Values ) state.Breaker = control;
			if ( !breakers.TryGetValue( id, out var box ) ) return;
			foreach ( var panel in box.Panels )
				if ( panel.File == 0 ) breakerPanels[panel.Id] = control;
			foreach ( var fixture in box.Renderers )
				if ( fixture.File == 0 && fixture.Id != 0 ) breakerFixtures[fixture.Id] = control;

			// The diner's exit signs and monitors only appear in the LightSource
			// list. Keep inactive scene variants (such as the UV beam) dormant.
			foreach ( var source in box.Sources )
			{
				if ( source.File != 0 || !lightSources.TryGetValue( source.Id, out var fixture ) ||
					fixture.Renderers is null || !switchable.TryGetValue( fixture.Light, out var state ) ) continue;
				foreach ( var reference in fixture.Renderers )
					LinkFixture( reference, state );
			}
		}

		bool TryPlaceBreakerLever( UnityScene.Renderer renderer, ObjectRef reference, NMatrix world )
		{
			foreach ( var (id, box) in breakers )
			{
				if ( box.Lever != renderer.Object || !controls.TryGetValue( id, out var control ) ) continue;
				var rotation = scene.WorldRotation( box.Lever );
				var pivot = NMatrix.CreateFromQuaternion( rotation ) * NMatrix.CreateTranslation( world.Translation );
				if ( !NMatrix.Invert( pivot, out var inverse ) ) return false;
				var geometry = new UnityGeometry();
				PlaceRenderer( renderer, reference, (renderer.PartCount > 0 ? NMatrix.Identity : world) * inverse, geometry, true );
				if ( !geometry.HasGeometry ) return false;

				var parent = UnityCoordinates.Orientation( scene.WorldRotation( scene.Parent( box.Lever ) ) );
				control.PowerOff = parent * UnityCoordinates.Orientation( UnityCoordinates.Euler( box.Off ) );
				control.PowerOn = parent * UnityCoordinates.Orientation( UnityCoordinates.Euler( box.On ) );
				control.PowerLever = new GameObject( root, false, "Breaker handle" )
				{
					LocalPosition = UnityCoordinates.Position( world.Translation ),
					LocalRotation = control.PowerOn
				};
				Attach( control.PowerLever, geometry, $"breaker_{renderer.Id}", false );
				control.PowerLever.Enabled = true;
				return true;
			}
			return false;
		}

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
				entry.Probes = reader.References();
				var count = reader.Count( 4 );
				entry.Weights = new float[count];
				for ( var i = 0; i < count; i++ ) entry.Weights[i] = reader.ReadSingle();
				// State, lever and pose fields precede the switch's Noise target.
				using var settings = behaviour.Open();
				settings.Skip( reader.BaseStream.Position + 72 );
				var source = UnityAudio.NoiseSource( scene, settings.Reference() );
				entry.Control.Emitter = Emitter( control, scene.ControlSources.GetValueOrDefault( behaviour.Object, source ) );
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
		readonly Dictionary<long, MountedCallBell> callBells = [];

		void LinkFixture( ObjectRef reference, MountedLight state )
		{
			if ( reference.File != 0 || reference.Id == 0 ) return;
			if ( !fixtureLights.TryGetValue( reference.Id, out var lights ) )
				fixtureLights.Add( reference.Id, lights = [] );
			lights.Add( state );
		}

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
					if ( scene.Nodes[fixture.Object].Name.StartsWith( "Lightbulb", StringComparison.OrdinalIgnoreCase ) )
						shadeLights[scene.Parent( fixture.Object )] = state;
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
						LinkFixture( reference, state );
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
				var ring = bell.AddComponent<MountedCallBell>();
				ring.Samples = samples;
				ring.Emitter = Emitter( bell, scene.ControlSources.GetValueOrDefault( id ) );
				callBells[id] = ring;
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
				var flush = handle.AddComponent<MountedFlush>();
				flush.Samples = samples;
				flush.Emitter = Emitter( handle, scene.ControlSources.GetValueOrDefault( id ) );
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

		bool TryPlaceCallBell( UnityScene.Renderer renderer, ObjectRef reference, NMatrix world )
		{
			// The diner bell is one mesh. The stem starts above the dome's
			// 42 mm rim. Split by whole triangles so the button can slide inside.
			var owner = scene.Parent( scene.Parent( renderer.Object ) );
			if ( !callBells.TryGetValue( owner, out var bell ) || renderer.PartCount != 0 ||
				Content.Resolve( scene.File, reference, UnityClass.Mesh ) is not { } asset ||
				ReadMesh( asset ) is not { Parts.Length: 1 } mesh ) return false;
			var shell = new List<int>();
			var button = new List<int>();
			var indices = mesh.Triangles( mesh.Parts[0] );
			for ( var i = 0; i < indices.Length; i += 3 )
			{
				var top = mesh.Positions[indices[i]].Y > 0.043f || mesh.Positions[indices[i + 1]].Y > 0.043f ||
					mesh.Positions[indices[i + 2]].Y > 0.043f;
				var destination = top ? button : shell;
				for ( var j = 0; j < 3; j++ ) destination.Add( indices[i + j] );
			}
			if ( button.Count == 0 || shell.Count == 0 ) return false;
			var material = RendererMaterial( renderer, 0 );
			var geometry = new UnityGeometry();
			var local = world * NMatrix.CreateTranslation( -world.Translation );
			geometry.AddVisual( mesh, button.ToArray(), material, local, renderer.LightmapUv );
			if ( !geometry.HasGeometry ) return false;
			Cell( cells, world ).AddVisual( mesh, shell.ToArray(), material, world, renderer.LightmapUv );
			bell.Rest = UnityCoordinates.Position( world.Translation );
			bell.Button = new GameObject( root, true, "Bell button" ) { LocalPosition = bell.Rest };
			Attach( bell.Button, geometry, $"button_{renderer.Id}", false );
			return true;
		}

		BoxCollider AddControlCollider( GameObject obj, long id, IEnumerable<UnityScene.Collider> boxes, bool exact = false )
		{
			var shape = boxes.FirstOrDefault( x => x.Size.LengthSquared() > 0 );
			var box = obj.AddComponent<BoxCollider>();
			NMatrix.Decompose( scene.World( id ).Matrix, out var scale, out _, out _ );
			box.Center = UnityCoordinates.Position( shape.Center * scale );
			var size = UnityCoordinates.Size( shape.Size * NVector3.Abs( scale ) );
			box.Scale = exact && size.LengthSquared > 0 ? size : Vector3.Max( size, new Vector3( 3, 3, 5 ) );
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
		readonly Dictionary<long, MountedLight> shadeLights = [];

		readonly HashSet<NVector3> flamePositions = [];

		bool TryPlaceFixtureRenderer( UnityScene.Renderer renderer, ObjectRef reference, NMatrix world )
		{
			if ( renderer.PartCount == 0 && scene.CameraFacing.Contains( scene.Parent( renderer.Object ) ) && renderer.Materials.Length == 1 &&
				RendererMaterial( renderer, 0 ).GetVector4( "g_vUnityFlame" ).w > 0 &&
				NMatrix.Decompose( world, out var size, out _, out var center ) )
			{
				var flame = new UnityGeometry();
				PlaceRenderer( renderer, reference, NMatrix.CreateScale( size ), flame );
				if ( !flame.HasGeometry ) return false;
				if ( !flamePositions.Add( center ) ) return true;
				var sprite = new GameObject( root, false, "Candle flame" ) { LocalPosition = UnityCoordinates.Position( center ) };
				Attach( sprite, flame, $"flame_{renderer.Id}", false, ModelRenderer.ShadowRenderType.Off );
				sprite.AddComponent<MountedFlame>();
				sprite.Enabled = true;
				return true;
			}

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

			var name = scene.Nodes[renderer.Object].Name;
			var shade = name.Contains( "lampshade", StringComparison.OrdinalIgnoreCase ) ||
				name.Contains( "lamp_shade", StringComparison.OrdinalIgnoreCase ) ||
				name.Contains( "lamp shade", StringComparison.OrdinalIgnoreCase );
			var panel = breakerPanels.TryGetValue( renderer.Id, out var breaker );
			if ( !panel ) breakerFixtures.TryGetValue( renderer.Id, out breaker );
			var useEmissionMapOnly = false;
			if ( !fixtureLights.TryGetValue( renderer.Id, out var lights ) && breaker is null )
			{
				// Standing lamps often list only the bulb, leaving the shade as its sibling.
				if ( shade && (shadeLights.TryGetValue( scene.Parent( renderer.Object ), out var bulb ) ||
					shadeLights.TryGetValue( renderer.Object, out bulb )) )
					lights = [bulb];
				else if ( fixtureMaterialLights.TryGetValue( SwitchOwner( renderer.Object ), out lights ) )
					useEmissionMapOnly = true;
				else return false;
			}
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
			// A solid shadow from a fabric shade or bulb envelope can enclose the light.
			var envelope = shade || hasTransmission || name.Contains( "Lightbulb_Glass", StringComparison.OrdinalIgnoreCase ) ||
				name.EndsWith( "-Bulb", StringComparison.Ordinal ) || name is "ChandelierCandleTips" or "CellingLightBulb";
			Attach( fixture, geometry, $"fixture_{renderer.Id}", false,
				envelope || !renderer.CastsShadows ? ModelRenderer.ShadowRenderType.Off : ModelRenderer.ShadowRenderType.On );
			var emission = fixture.AddComponent<MountedLightEmission>();
			emission.Lights = lights?.ToArray() ?? [];
			emission.Breaker = breaker;
			emission.Panel = panel;
			emission.ShadeStrength = shade ? 1f : 0f;
			emission.HasTransmission = shade || hasTransmission;
			// The diner sign stores its off-state tint in the material. Boost
			// the original emission mask only while its switch is powered.
			if ( scene.NeonClicks.ContainsKey( renderer.Object ) ) emission.EmissionStrength = 32;
			fixture.Enabled = true;
			return true;
		}
	}
}

public sealed class MountedFlame : Component
{
	protected override void OnUpdate()
	{
		if ( Scene.Camera is not { } camera || !camera.IsValid() ) return;
		var direction = (camera.WorldPosition - WorldPosition).WithZ( 0 );
		if ( direction.LengthSquared > 0.001f ) WorldRotation = Rotation.LookAt( direction );
	}
}

public sealed class MountedLightPulse : Component
{
	[Property] public Light Source { get; set; }
	[Property] public float BaseIntensity { get; set; }
	[Property] public float MinInterval { get; set; }
	[Property] public float MaxInterval { get; set; }
	[Property] public float Amount { get; set; }

	float previous, target, elapsed, duration;

	protected override void OnUpdate()
	{
		if ( !Source.IsValid() || !Source.Enabled ) return;
		elapsed += Time.Delta;
		if ( elapsed >= duration )
		{
			previous = target;
			target = (Random.Shared.NextSingle() * 2 - 1) * Amount;
			duration = MinInterval + Random.Shared.NextSingle() * (MaxInterval - MinInterval);
			elapsed = 0;
		}
		var t = elapsed / Math.Max( duration, 0.001f );
		var blend = t * t * (3 - 2 * t);
		Source.Intensity = BaseIntensity * (1 + previous + (target - previous) * blend);
	}

	protected override void OnDisabled()
	{
		if ( Source.IsValid() ) Source.Intensity = BaseIntensity;
	}
}

public sealed class MountedShadowBlend : Component
{
	[Property] public Light Source { get; set; }
	[Property] public Light Fill { get; set; }
	[Property] public float Ratio { get; set; }

	protected override void OnUpdate()
	{
		if ( !Source.IsValid() || !Fill.IsValid() ) return;
		if ( Fill.Enabled != Source.Enabled ) Fill.Enabled = Source.Enabled;
		if ( Source.Enabled && Fill.Intensity != Source.Intensity * Ratio )
			Fill.Intensity = Source.Intensity * Ratio;
	}
}

// Only the depth pass reads these parameters. The forward pass, collisions,
// and unrelated lights all retain the complete mesh.
public sealed class MountedShadowPlanes : Component
{
	[Property] public bool DirectionalOnly { get; set; }

	protected override void OnEnabled()
	{
		if ( DirectionalOnly && Renderer.IsValid() ) Renderer.Attributes.Set( "UnityDirectionalBlocker", 1f );
	}

	[Property] public ModelRenderer Renderer { get; set; }
	[Property] public Light[] Sources { get; set; } = [];
	[Property] public float[] Distances { get; set; } = [];
	// Match the surface shader's depth parameters. A static cell may span
	// multiple rooms, whereas most standalone fixtures need just one slot.
	static readonly string[] Slots = Enumerable.Range( 0, 12 ).Select( i => $"UnityShadowSource{i}" ).ToArray();
	readonly Vector4[] previous = new Vector4[Slots.Length];

	int occupied;

	protected override void OnDisabled()
	{
		if ( Renderer.IsValid() )
			for ( var i = 0; i < occupied; i++ ) Set( i, Vector4.Zero );
		occupied = 0;
	}

	protected override void OnUpdate()
	{
		if ( !Renderer.IsValid() ) return;
		var slot = 0;
		for ( var i = 0; i < Sources.Length && i < Distances.Length && slot < Slots.Length; i++ )
		{
			var light = Sources[i];
			if ( !light.IsValid() || (Sources.Length > Slots.Length && !light.Active) ) continue;
			Set( slot++, new Vector4( light.WorldPosition, Distances[i] ) );
		}
		for ( var i = slot; i < occupied; i++ ) Set( i, Vector4.Zero );
		occupied = slot;
	}

	void Set( int slot, Vector4 value )
	{
		if ( previous[slot] == value ) return;
		Renderer.Attributes.Set( Slots[slot], value );
		previous[slot] = value;
	}
}
