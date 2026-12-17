using Sandbox;
using Sandbox.Mounting;
using Sandbox.Volumes;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityMount.Formats;
using UnityMount.Resources;
using NMatrix = System.Numerics.Matrix4x4;
using NVector3 = System.Numerics.Vector3;
using NVector4 = System.Numerics.Vector4;

namespace UnityMount.Phasmophobia;

internal sealed partial class PhasmophobiaScene( int level, string title ) : SceneLoader<PhasmophobiaMount>
{
	readonly List<Model> models = [];
	UnitySurfaces surfaces;
	PhasmophobiaMount.SkyAssets Sky => Host.SkyFor( level );
	Dictionary<long, PhasmophobiaEffect> Effects => Host.Controls( level );
	string ResourcePrefix => $"phasmophobia/{Name}";

	public override string Title => title;

	protected override void BuildScene()
	{
		var source = Host.Content.GetFile( $"level{level}" );
		var scene = new UnityScene( Host.Content, source );
		var root = new GameObject( true, Title );
		surfaces = new( Host.Content, ResourcePrefix, message => Log.Warning( message ) );
		var builder = new SceneBuilder( this, scene, root, Host.MovableProps( level ), Host.MapParticles( level ) );
		builder.Build();
		surfaces.ClearMeshes();
	}

	protected override void OnSceneUnloaded()
	{
		models.Clear();
		surfaces = null;
	}

	sealed partial class SceneBuilder( PhasmophobiaScene host, UnityScene scene, GameObject root, PhasmophobiaProps props, PhasmophobiaParticles[] particles )
	{
		const float CellSize = 12f;
		readonly Dictionary<(int X, int Y, int Z), UnityGeometry> cells = [];
		readonly Dictionary<(int X, int Y, int Z), UnityGeometry> shadowCells = [];
		readonly Dictionary<long, (GameObject Object, MountedDoor Control, UnityGeometry Geometry, NMatrix Inverse)> doors = [];
		readonly Dictionary<long, long> doorOwners = [];
		readonly Dictionary<long, long> switchOwners = [];
		readonly PhasmophobiaObjects objects = new( scene );
		readonly PhasmophobiaSurfaces physics = new( host.Host.Content, scene );
		readonly Dictionary<long, GameObject> placedProps = [];
		readonly Dictionary<long, MountedLight> switchable = [];
		readonly HashSet<long> switchLightIds = [];
		readonly HashSet<Asset> invalid = [];
		uint collisionMask;
		bool usesMoonlight;

		Workspace Content => host.Host.Content;
		UnitySurfaces Surfaces => host.surfaces;

		public void Build()
		{
			collisionMask = Content.PlayerCollisionMask();
			PrepareInteractions();
			PlaceProps();
			BuildLights();
			ConnectSwitches();
			ConnectControls();
			BuildVisuals();
			AttachMirrors();
			foreach ( var (id, geometry) in ornaments )
				if ( geometry.HasGeometry ) Attach( controls[id].GameObject, geometry, $"ornament_{id}", false );
			BuildCollision();
			BuildTerrain();
			BuildSpawnPoints();
			BuildAudio();
			BuildVisualEffects();
			BuildProbes();

			foreach ( var (id, door) in clothDoors )
				if ( door.Geometry.HasGeometry ) Attach( door.Closed, door.Geometry, $"cloth_closed_{id}", true );

			AttachCells( cells.Values, "World geometry", "world" );
			AttachCells( shadowCells.Values, "Light blockers", "light_blockers", ModelRenderer.ShadowRenderType.ShadowsOnly );
			foreach ( var (id, door) in doors )
			{
				if ( !door.Geometry.HasGeometry )
				{
					door.Object.Destroy();
					continue;
				}
				var model = Attach( door.Object, door.Geometry, $"door_{id}", false );
				if ( door.Control.IsValid() ) door.Control.PanelCenter = model.Bounds.Center;
				door.Object.Enabled = true;
			}
		}

		void BuildProbes()
		{
			foreach ( var input in scene.Probes )
			{
				var (matrix, active) = scene.World( input.Object );
				if ( !active || input.Size.LengthSquared() > 500 * 500 || Content.Resolve( scene.File, input.Cube, UnityClass.Cubemap ) is not { } cube ) continue;
				var texture = Texture.Load( $"mount://{host.Host.Ident}/{SkyTextureLoader.ResourcePath( cube )}.vtex" );
				if ( !texture.IsValid() || texture.IsError ) continue;
				var obj = new GameObject( root, false, scene.Nodes[input.Object].Name )
				{
					LocalPosition = UnityCoordinates.Position( matrix.Translation )
				};
				var probe = obj.AddComponent<EnvmapProbe>();
				probe.Mode = EnvmapProbe.EnvmapProbeMode.CustomTexture;
				probe.Texture = texture;
				probe.Projection = SceneCubemap.ProjectionMode.Box;
				var center = UnityCoordinates.Position( input.Offset );
				var half = UnityCoordinates.Size( input.Size ) * 0.5f;
				probe.Bounds = new BBox( center - half, center + half );
				probe.Feathering = input.Blend * UnityCoordinates.UnitsPerMeter;
				probe.Priority = input.Priority;
				// Keep the baked highlight contribution subdued under the mount’s night exposure.
				probe.TintColor = Color.White * (0.25f * Math.Min( input.Intensity, 1 ));
				obj.Enabled = true;
			}
		}

		void PlaceProps()
		{
			if ( props is null ) return;
			foreach ( var (id, path) in props.Placements )
			{
				if ( !scene.Nodes.TryGetValue( id, out var node ) ||
					Model.Load( $"mount://{host.Host.Ident}/{path}.vmdl" ) is not { IsError: false, Physics.Parts.Count: > 0 } model ) continue;

				// MapInstance spawns scene-root network objects when it loads the mount.
				var instance = new GameObject( root.Scene, false, node.Name )
				{
					NetworkMode = NetworkMode.Object,
					LocalPosition = UnityCoordinates.Position( scene.World( id ).Matrix.Translation ),
					LocalRotation = UnityCoordinates.Orientation( scene.WorldRotation( id ) )
				};
				var prop = instance.AddComponent<Prop>();
				// Loose equipment can be authored just above its resting surface.
				prop.StartAsleep = !scene.IsPickupEquipment( id );
				prop.Model = model;
				instance.Enabled = true;
				placedProps.Add( id, instance );
			}
		}

		void AttachCells( IEnumerable<UnityGeometry> source, string title, string prefix,
			ModelRenderer.ShadowRenderType shadows = ModelRenderer.ShadowRenderType.On )
		{
			var index = 0;
			foreach ( var cell in source )
			{
				if ( !cell.HasGeometry ) continue;
				var geometry = new GameObject( root, false, title ) { IsStatic = true };
				if ( shadows != ModelRenderer.ShadowRenderType.ShadowsOnly ) geometry.Tags.Add( "world" );
				Attach( geometry, cell, $"{prefix}_{index++}", true, shadows );
				geometry.Enabled = true;
			}
		}

		void PrepareInteractions()
		{
			foreach ( var (id, behaviour) in scene.Behaviours )
			{
				var (world, active) = scene.World( behaviour.Object );
				if ( behaviour.Type == "LightSource" )
				{
					ReadLightSource( id, behaviour );
					continue;
				}
				if ( !active || objects.Role( behaviour.Object ) != ObjectRole.World ||
					!scene.Nodes.TryGetValue( behaviour.Object, out var node ) ) continue;

				if ( behaviour.Type is "SlideDoor" or "Drawer" ) PrepareSlide( behaviour );

				if ( behaviour.Type == "HingeDoor" && !doors.ContainsKey( behaviour.Object ) )
				{
					var hint = UnityScene.DoorRotationHint( behaviour );
					var authored = scene.Hinges.TryGetValue( behaviour.Object, out var hinge );
					var axis = authored && hinge.Axis.LengthSquared() > 0.01f ? hinge.Axis : hint.Axis;
					var (minimum, maximum) = authored
						? (Math.Clamp( hinge.MinimumAngle, -180, 0 ), Math.Clamp( hinge.MaximumAngle, 0, 180 ))
						: hint.Reverse ? (0f, 90f) : (-90f, 0f);
					if ( minimum > -1 && maximum < 1 ) continue;
					var pivot = NVector3.Transform( hinge.Anchor, world );
					var rotation = scene.WorldRotation( behaviour.Object );
					var position = UnityCoordinates.Position( pivot );
					var closedRotation = UnityCoordinates.Orientation( rotation );
					var door = new GameObject( root, false, node.Name ) { LocalPosition = position, LocalRotation = closedRotation };
					var component = door.AddComponent<MountedDoor>();
					component.Axis = -UnityCoordinates.Direction( NVector3.Normalize( axis ) );
					component.MinimumAngle = minimum;
					component.MaximumAngle = maximum;
					component.ClosedRotation = closedRotation;
					var audio = ReadDoorAudio( behaviour );
					component.OpenSamples = AudioPaths( audio.Open );
					component.CloseSamples = AudioPaths( audio.Close );
					component.CloseVolume = audio.CloseVolume;
					component.MovementSound = DoorMovementSound( door, audio.LoopSource );
					var baseTransform = NMatrix.CreateFromQuaternion( rotation ) * NMatrix.CreateTranslation( pivot );
					NMatrix.Invert( baseTransform, out var inverse );
					doors[behaviour.Object] = (door, component, new(), inverse);
				}

				if ( behaviour.Type == "ClothDoor" ) PrepareClothDoor( behaviour );

				if ( behaviour.Type == "LightSwitch" && !switches.ContainsKey( behaviour.Object ) )
					CreateSwitch( behaviour, node.Name, world );
			}

			foreach ( var entry in switches.Values )
			foreach ( var source in entry.Sources )
				if ( source.File == 0 && lightSources.TryGetValue( source.Id, out var fixture ) ) switchLightIds.Add( fixture.Light );
		}

		void PrepareSlide( UnityScene.Behaviour input )
		{
			// The SlideDoor lives on a fixed handle. Its parent owns the joint, panel and glass.
			var drawer = input.Type == "Drawer";
			var id = drawer ? input.Object : scene.Parent( input.Object );
			if ( doors.ContainsKey( id ) || !scene.SlideLimits.TryGetValue( id, out var limit ) ) return;
			var matrix = scene.World( id ).Matrix;
			var rotation = scene.WorldRotation( id );
			var position = UnityCoordinates.Position( matrix.Translation );
			var door = new GameObject( root, false, scene.Nodes[id].Name )
			{
				LocalPosition = position, LocalRotation = UnityCoordinates.Orientation( rotation )
			};
			var control = door.AddComponent<MountedDoor>();
			control.ClosedPosition = position;
			// Slide away from the handle along the wider horizontal dimension.
			// The prison joints have a degenerate secondary axis and undersized limits.
			var travel = NVector3.UnitZ * limit;
			if ( !drawer )
			{
				var panel = scene.Colliders.Where( c => c.Object == id && !c.Trigger ).OrderByDescending( c => c.Size.LengthSquared() ).FirstOrDefault();
				var axis = panel.Size.X > panel.Size.Z ? NVector3.UnitX : NVector3.UnitZ;
				var side = NVector3.Dot( panel.Center - scene.Placements[input.Object].Local.Translation, axis );
				var width = NVector3.TransformNormal( axis * NVector3.Dot( panel.Size, axis ), matrix ).Length();
				travel = axis * MathF.CopySign( Math.Clamp( 2 * limit, width * 0.9f, width ), side );
			}
			control.Travel = UnityCoordinates.Position( NVector3.Transform( travel, rotation ) );
			var audio = ReadDoorAudio( input );
			control.OpenSamples = AudioPaths( audio.Open );
			control.CloseSamples = AudioPaths( audio.Close );
			control.CloseVolume = audio.CloseVolume;
			control.MovementSound = DoorMovementSound( door, audio.LoopSource );
			NMatrix.Invert( NMatrix.CreateFromQuaternion( rotation ) * NMatrix.CreateTranslation( matrix.Translation ), out var inverse );
			doors[id] = (door, control, new(), inverse);
		}

		void BuildVisuals()
		{
			foreach ( var (renderer, reference) in scene.Renderers( includeShadowCasters: true ) )
			{
				var role = objects.Role( renderer.Object );
				if ( role == ObjectRole.World && (objects.IsOcclusionProxy( renderer.Object ) ||
					objects.IsWindowRain( renderer.Object )) ) continue;

				var world = scene.World( renderer.Object ).Matrix;
				if ( role == ObjectRole.World && !renderer.ShadowsOnly && ClothOwner( renderer.Object ) is { } flap )
				{
					var transform = renderer.PartCount > 0 ? NMatrix.Identity : world;
					PlaceRenderer( renderer, reference, transform * flap.Inverse, flap.Geometry, useLocalTransform: true );
				}
				else if ( role == ObjectRole.LightBlocker && renderer.ShadowsOnly )
					PlaceRenderer( renderer, reference, world, Cell( shadowCells, world ) );
				else if ( role == ObjectRole.World && !renderer.ShadowsOnly && !TryPlaceMirror( renderer, reference, world ) &&
					!placedProps.ContainsKey( objects.MovableOwner( renderer.Object ) ) &&
					!TryPlaceMovingPart( renderer, reference, world ) && !TryPlaceWater( renderer, reference, world ) && !TryPlaceLeverRenderer( renderer, reference, world ) &&
					!TryPlaceFixtureRenderer( renderer, reference, world ) )
					PlaceRenderer( renderer, reference, world );
			}

			var switchGeometry = new Dictionary<long, UnityGeometry>();
			foreach ( var skin in scene.SkinnedRenderers() )
			{
				var owner = SwitchOwner( skin.Renderer.Object );
				if ( !switches.TryGetValue( owner, out var control ) ) continue;
				// The plates have their bind pose in root-bone space. The renderer's own
				// transform still points to where the prefab mesh was originally authored.
				var bone = scene.TransformOwner( skin.RootBone );
				if ( bone == 0 || SwitchOwner( bone ) != owner ) continue;
				if ( !switchGeometry.TryGetValue( owner, out var geometry ) )
					switchGeometry.Add( owner, geometry = new UnityGeometry() );
				if ( TrySplitSwitchSkin( skin, bone, control, geometry ) ) continue;
				var transform = scene.World( bone ).Matrix * control.Inverse;
				PlaceRenderer( skin.Renderer, skin.Mesh, transform, geometry );
			}

			foreach ( var (owner, geometry) in switchGeometry )
				if ( geometry.HasGeometry ) Attach( switches[owner].Object, geometry, $"switch_{owner}", false );

			foreach ( var (owner, entry) in switches )
				if ( entry.LeverGeometry?.HasGeometry == true ) Attach( entry.Control.Lever, entry.LeverGeometry, $"lever_{owner}", false );
		}

		void PlaceRenderer( UnityScene.Renderer renderer, ObjectRef reference, NMatrix world, UnityGeometry geometry = null, bool useLocalTransform = false )
		{
			if ( Content.Resolve( scene.File, reference, UnityClass.Mesh ) is not { } asset || ReadMesh( asset ) is not { } mesh )
				return;

			var batched = renderer.PartCount > 0;
			var first = batched ? renderer.FirstPart : 0;
			var count = batched ? Math.Min( renderer.PartCount, mesh.Parts.Length - first ) : mesh.Parts.Length;
			var transform = world;
			var destination = geometry ?? Destination( renderer.Object, world, out transform );
			if ( batched && !useLocalTransform )
				transform = geometry is null && doors.TryGetValue( DoorOwner( renderer.Object ), out var door ) ? door.Inverse : NMatrix.Identity;

			for ( var i = 0; i < count; i++ )
				destination.AddVisual( mesh, mesh.Parts[first + i], RendererMaterial( renderer, i ), transform, renderer.LightmapUv );
		}

		Material RendererMaterial( UnityScene.Renderer renderer, int slot )
		{
			var material = renderer.Materials.Length == 0 ? null :
				Content.Resolve( scene.File, renderer.Materials[Math.Min( slot, renderer.Materials.Length - 1 )], UnityClass.Material );
			var baked = renderer.Lightmap < scene.Lightmaps.Length
				? Content.Resolve( scene.File, scene.Lightmaps[renderer.Lightmap], UnityClass.Texture2D )
				: null;
			return Surfaces.Material( material, baked );
		}

		long SwitchOwner( long obj )
		{
			if ( obj == 0 ) return 0;
			if ( switchOwners.TryGetValue( obj, out var owner ) ) return owner;
			switchOwners[obj] = 0;
			return switchOwners[obj] = switches.ContainsKey( obj ) ? obj : SwitchOwner( scene.Parent( obj ) );
		}

		void BuildCollision()
		{
			physics.IndexRenderers();
			foreach ( var shape in scene.Colliders )
			{
				if ( shape.Trigger || clothGrabObjects.Contains( shape.Object ) || objects.IsTruckExitBlocker( shape.Object ) ||
					objects.Role( shape.Object ) != ObjectRole.World || waterSurfaces.Contains( shape.Object ) ||
					placedProps.ContainsKey( objects.MovableOwner( shape.Object ) ) ||
					(shape.Mesh.Id == 0 && (switches.ContainsKey( shape.Object ) || soundControls.Contains( shape.Object ))) || !scene.Nodes.TryGetValue( shape.Object, out var node ) ||
					(node.Layer is >= 0 and < 32 && (collisionMask & (1u << node.Layer)) == 0 && DoorOwner( shape.Object ) == 0) )
					continue;

				// Thin Unity VR teleport exclusion pads sit just above the actual floor.
				if ( shape.Kind == UnityClass.BoxCollider && shape.Size.Y <= 0.02f &&
					node.Name.Contains( "PlayerBlocker_TP", StringComparison.Ordinal ) ) continue;

				var (world, _) = scene.World( shape.Object );
				var destination = Destination( shape.Object, world, out var transform );
				var surface = physics.ForObject( shape.Object );
				switch ( shape.Kind )
				{
					case UnityClass.BoxCollider:
						destination.AddBoxCollision( shape.Center, shape.Size, transform, surface );
						break;
					case UnityClass.MeshCollider when Content.Resolve( scene.File, shape.Mesh, UnityClass.Mesh ) is { } asset &&
						ReadMesh( asset ) is { } mesh:
						destination.AddMeshCollision( mesh, transform, surface );
						break;
					case UnityClass.SphereCollider:
					case UnityClass.CapsuleCollider:
						destination.AddRoundCollision( shape, transform, surface );
						break;
				}
			}
		}

		void BuildTerrain()
		{
			const int PatchSize = 64;
			foreach ( var (id, reference) in scene.Terrains )
			{
				var (transform, active) = scene.World( id );
				if ( !active || Content.Resolve( scene.File, reference, UnityClass.TerrainData ) is not { } asset ) continue;
				try
				{
					var terrain = UnityTerrain.Read( Content, asset );
					var material = Surfaces.Ground( terrain, asset );
					var edge = terrain.Resolution - 1;
					// Decimate only fine, continuous terrain. A coarser grid can move the shoreline or bridge holes.
					var step = edge >= 512 && edge % 2 == 0 && !terrain.HasHoles &&
						Math.Max( terrain.Scale.X, terrain.Scale.Z ) <= 1 ? 2 : 1;
					var solid = scene.TerrainColliders.Contains( id );
					var layers = physics.TerrainLayers( terrain );
					for ( var z = 0; z < edge; z += PatchSize )
					for ( var x = 0; x < edge; x += PatchSize )
					{
						var patch = new UnityGeometry();
						patch.AddTerrain( terrain, material, transform.Translation, x, z,
							Math.Min( x + PatchSize, edge ), Math.Min( z + PatchSize, edge ), step, solid, layers );
						if ( !patch.HasGeometry ) continue;
						var obj = new GameObject( root, false, "Terrain" ) { IsStatic = true };
						obj.Tags.Add( "world" );
						Attach( obj, patch, $"terrain_{id}_{x}_{z}", true );
						obj.Enabled = true;
					}
				}
				catch ( Exception error ) when ( error is IOException or InvalidDataException or ArgumentOutOfRangeException )
				{
					Log.Warning( $"Could not import terrain {asset.File.Name}:{asset.Id}. {error.Message}" );
				}
			}
		}

		void BuildLights()
		{
			var moon = MoonDirection();
			var sun = scene.Lighting.Sun;
			var tint = moon.z > 0.1f ? EnvironmentTint() : scene.Lighting.AmbientSky;
			var night = Math.Max( Math.Max( tint.X, tint.Y ), tint.Z ) < 0.06f;
			var useMoon = moon.z > 0.1f && (night || sun.File != 0 || !scene.Lights.TryGetValue( sun.Id, out var sunLight ) ||
				NVector3.TransformNormal( NVector3.UnitZ, scene.World( sunLight.Object ).Matrix ).Y >= -0.1f);
			usesMoonlight = useMoon;
			BuildEnvironment( moon, useMoon, tint );

			var fogLights = ReadFogLights();
			var shadowedFixtures = new List<PointLight>();
			foreach ( var (id, input) in scene.Lights )
			{
				var (world, active) = scene.World( input.Object );
				var controlled = switchLightIds.Contains( id );
				if ( objects.Role( input.Object ) != ObjectRole.World || (useMoon && input.Kind == 1) || (!controlled && (!active || !input.Enabled)) ) continue;
				if ( input.Kind is < 0 or > 2 || input.Intensity <= 0 || !float.IsFinite( input.Intensity ) ) continue;

				NMatrix.Decompose( world, out _, out var rotation, out var position );
				var name = scene.Nodes.TryGetValue( input.Object, out var node ) ? node.Name : "Light";
				var lamp = new GameObject( root, true, name )
				{
					LocalPosition = UnityCoordinates.Position( position ),
					LocalRotation = UnityCoordinates.Orientation( rotation )
				};

				var radius = Math.Clamp( input.Range * UnityCoordinates.UnitsPerMeter, 1f, 4096f );
				Light light = input.Kind switch
				{
					0 => Spot( lamp, input, radius ),
					1 => lamp.AddComponent<DirectionalLight>(),
					_ => Point( lamp, radius )
				};
				light.Enabled = active && input.Enabled;
				light.Shadows = input.Shadows && input.Kind != 2;
				if ( input.Shadows && light is PointLight point ) shadowedFixtures.Add( point );
				light.LightColor = new Color( input.Color.X, input.Color.Y, input.Color.Z, 1 );
				light.Intensity = input.Intensity;
				light.FogStrength = fogLights.GetValueOrDefault( input.Object, input.Kind == 1 ? 0.08f : 0 );
				light.FogMode = light.FogStrength > 0 ? Light.FogInfluence.Enabled : Light.FogInfluence.Disabled;
				if ( controlled )
				{
					var state = lamp.AddComponent<MountedLight>();
					state.Source = light;
					state.IsOn = light.Enabled;
					switchable[id] = state;
				}
			}

			if ( shadowedFixtures.Count > 0 || switchable.Count > 0 )
			{
				var shadows = root.AddComponent<MountedLightShadows>();
				shadows.Fixtures = shadowedFixtures.ToArray();
				shadows.Lights = switchable.Values.ToArray();
			}
		}

		Vector3 MoonDirection()
		{
			foreach ( var (id, node) in scene.Nodes )
			{
				if ( node.Name != "Moon Transform" || !scene.Nodes.TryGetValue( scene.Parent( id ), out var parent ) ||
					!parent.Name.StartsWith( "Azure[Sky]", StringComparison.Ordinal ) )
					continue;

				var (moon, active) = scene.World( id );
				var origin = scene.World( scene.Parent( id ) ).Matrix.Translation;
				var direction = UnityCoordinates.Direction( moon.Translation - origin );
				if ( active && direction.LengthSquared > 0.01f ) return direction.Normal;
			}
			return Vector3.Zero;
		}

		NVector4 EnvironmentTint()
		{
			// Several base scenes retain daytime editor RenderSettings even though
			// their active Azure environment is already set to dark night.
			foreach ( var controller in scene.Behaviours.Values )
			{
				if ( controller.Type != "AzureEnvironmentController" || controller.Data.Length < 64 ||
					!scene.World( controller.Object ).Active ) continue;
				using var reader = controller.Open();
				reader.Skip( 16 ); // Directional light reference and intensity
				var sky = reader.Vector4();
				if ( float.IsFinite( sky.LengthSquared() ) && sky.X >= 0 && sky.Y >= 0 && sky.Z >= 0 &&
					sky.X + sky.Y + sky.Z > 0 ) return sky;
			}
			return scene.Lighting.AmbientSky;
		}

		void BuildEnvironment( Vector3 moon, bool useMoon, NVector4 skyTint )
		{
			var ambient = new GameObject( root, true, "Ambient light" ).AddComponent<AmbientLight>();
			// Keep a little diffuse fill in rooms with no imported Unity probe lighting.
			// A large uniform ambient term washes out the contrast from the lamp shadows.
			ambient.Color = useMoon
				? new Color( skyTint.X, skyTint.Y, skyTint.Z )
				: new Color(
					Math.Clamp( skyTint.X, 0.04f, 0.25f ),
					Math.Clamp( skyTint.Y, 0.04f, 0.25f ),
					Math.Clamp( skyTint.Z, 0.05f, 0.30f ) );

			if ( moon.LengthSquared > 0 )
			{
				var sky = new GameObject( root, false, "Phasmophobia sky" );
				var visual = sky.AddComponent<PhasmophobiaSky>();
				visual.ResourcePrefix = host.ResourcePrefix;
				visual.Moon = moon;
				visual.Ambient = new Vector3( skyTint.X, skyTint.Y, skyTint.Z );
				if ( host.Sky is { } assets )
				{
					visual.MoonPath = assets.Moon;
					visual.StarsPath = assets.Stars;
					visual.CloudsPath = assets.Clouds;
				}
				visual.Night = useMoon;
				sky.Enabled = true;
			}

			if ( useMoon )
			{
				var lamp = new GameObject( root, true, "Moonlight" ) { LocalRotation = Rotation.LookAt( -moon ) };
				var light = lamp.AddComponent<DirectionalLight>();
				light.LightColor = new Color( 0.61f, 0.73f, 0.96f );
				light.Intensity = 0.32f;
				// Lift moonlit haze without changing the light on surfaces.
				light.FogStrength = 0.48f;
				light.Shadows = true;
				light.ShadowCascadeCount = 3;
				light.ContactShadows = true;
				light.IncludeStaticShadowCasters = true;

				var exposure = new GameObject( root, true, "Night exposure" );
				var volume = exposure.AddComponent<PostProcessVolume>();
				volume.SceneVolume = new SceneVolume { Type = SceneVolume.VolumeTypes.Infinite };
				var occlusion = exposure.AddComponent<AmbientOcclusion>();
				occlusion.Radius = (int)(UnityCoordinates.UnitsPerMeter * 0.45f);
				occlusion.Intensity = 0.8f;
				var tone = exposure.AddComponent<Tonemapping>();
				tone.Mode = Tonemapping.TonemappingMode.HableFilmic;
				tone.AutoExposureEnabled = false;
			}
		}

		static PointLight Point( GameObject obj, float radius )
		{
			var light = obj.AddComponent<PointLight>();
			light.Radius = radius;
			return light;
		}

		static SpotLight Spot( GameObject obj, UnityScene.Light input, float radius )
		{
			var light = obj.AddComponent<SpotLight>();
			light.Radius = radius;
			light.ConeOuter = Math.Clamp( input.Outer * 0.5f, 1f, 89f );
			light.ConeInner = Math.Clamp( input.Inner * 0.5f, 0f, light.ConeOuter );
			return light;
		}

		void BuildSpawnPoints()
		{
			foreach ( var (id, node) in scene.Nodes )
			{
				if ( node.Name != "SpawnPoint" && !node.Name.StartsWith( "SpawnPoint (", StringComparison.Ordinal ) ) continue;
				if ( !scene.Nodes.TryGetValue( scene.Parent( id ), out var parent ) || parent.Name != "_SpawnPoints" ) continue;
				var (world, active) = scene.World( id );
				if ( !active ) continue;
				NMatrix.Decompose( world, out _, out var rotation, out var position );
				var start = new GameObject( root, true, node.Name )
				{
					LocalPosition = UnityCoordinates.Position( position ),
					LocalRotation = UnityCoordinates.Orientation( rotation )
				};
				start.AddComponent<SpawnPoint>();
			}
		}

		UnityMesh ReadMesh( Asset asset )
		{
			if ( invalid.Contains( asset ) ) return null;
			try
			{
				return Surfaces.Mesh( asset );
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException or ArgumentOutOfRangeException )
			{
				invalid.Add( asset );
				Log.Warning( $"Skipping Unity mesh {asset.File.Name}:{asset.Id}. {error.Message}" );
				return null;
			}
		}

		UnityGeometry Destination( long obj, NMatrix world, out NMatrix transform )
		{
			if ( ClothOwner( obj ) is { } flap )
			{
				transform = world * flap.Inverse;
				return flap.Geometry;
			}
			if ( doors.TryGetValue( DoorOwner( obj ), out var door ) )
			{
				transform = world * door.Inverse;
				return door.Geometry;
			}
			transform = world;
			return Cell( cells, world );
		}

		static UnityGeometry Cell( Dictionary<(int X, int Y, int Z), UnityGeometry> cells, NMatrix world )
		{
			var key = ((int)MathF.Floor( world.M41 / CellSize ), (int)MathF.Floor( world.M42 / CellSize ), (int)MathF.Floor( world.M43 / CellSize ));
			if ( !cells.TryGetValue( key, out var cell ) ) cells.Add( key, cell = new() );
			return cell;
		}

		long DoorOwner( long obj )
		{
			if ( obj == 0 ) return 0;
			if ( doorOwners.TryGetValue( obj, out var owner ) ) return owner;
			doorOwners[obj] = 0;
			return doorOwners[obj] = doors.ContainsKey( obj ) ? obj : DoorOwner( scene.Parent( obj ) );
		}

		Model Attach( GameObject obj, UnityGeometry geometry, string name, bool isStatic,
			ModelRenderer.ShadowRenderType shadows = ModelRenderer.ShadowRenderType.On )
		{
			var model = geometry.Build( $"{host.ResourcePrefix}/{name}.vmdl" );
			host.models.Add( model );
			if ( model.MeshCount > 0 )
			{
				var renderer = obj.AddComponent<ModelRenderer>();
				renderer.Model = model;
				renderer.RenderType = shadows;
			}
			if ( model.Physics is not null )
			{
				var collider = obj.AddComponent<ModelCollider>();
				collider.Model = model;
				collider.Static = isStatic;
			}
			return model;
		}
	}
}
