using Sandbox;
using Door = Sandbox.Mapping.Door;
using Sandbox.Mounting;
using Sandbox.Volumes;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityMount.Formats;
using UnityMount.Resources;
using NMatrix = System.Numerics.Matrix4x4;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;
using NVector4 = System.Numerics.Vector4;

namespace UnityMount.Phasmophobia;

internal sealed partial class PhasmophobiaScene( int level, string title, Asset? photo ) : SceneLoader<PhasmophobiaMount>
{
	readonly List<Model> models = [];
	UnitySurfaces surfaces;
	internal PrecipitationCover Cover { get; private set; }
	int MapIndex => level;
	PhasmophobiaMount.SkyAssets Sky => Host.SkyFor( level );
	Dictionary<long, PhasmophobiaEffect> Effects => Host.Controls( level );
	string FootstepSurface( string material ) => Host.FootstepSurface( level, material );
	string CollisionSurface( long obj, string material ) => Host.CollisionSurface( level, obj, material );
	string ResourcePrefix => $"phasmophobia/{Name}";

	public override string Title => title;

	Texture thumbnail;
	protected override Texture GetThumbnail()
	{
		if ( photo is not { } asset ) return null;
		if ( thumbnail.IsValid() ) return thumbnail;
		try
		{
			if ( TextureAsset.Read( asset ) is not { } image ) return null;
			var pixels = UnityMapPhotos.Pixels( image, out var width, out var height );
			if ( pixels is null ) return null;
			return thumbnail = Texture.Create( width, height, ImageFormat.RGBA8888 )
				.WithName( $"{ResourcePrefix}/thumbnail" ).WithStaticUsage().WithData( pixels ).Finish();
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			Log.Warning( $"Could not load map photo for {title}. {error.Message}" );
			return null;
		}
	}

	protected override void BuildScene()
	{
		var source = Host.Content.GetFile( $"level{level}" );
		var scene = new UnityScene( Host.Content, source );
		foreach ( var effect in Effects.Values )
			if ( effect.Completion is { Activated: { } activated } bank )
				scene.AudioSources[bank.Source] = activated;
		var root = new GameObject( true, Title );
		var quality = root.AddComponent<MountedTextureQuality>();
		quality.ScenePath = Path;
		quality.ProbeBias = new( Host.DesktopProfile?.ProbeNormalBias ?? CameraProfile.DefaultNormalBias,
			Host.DesktopProfile?.ProbeViewBias ?? CameraProfile.DefaultViewBias );
		surfaces = new( Host.Content, ResourcePrefix, message => Log.Warning( message ) );
		if ( !Application.IsHeadless )
		{
			try
			{
				if ( Host.ReadProbes( level ) is { } probes )
				{
					var texture = Texture.CreateVolume( ProbeVolume.Width, ProbeVolume.Width, probes.Depth, ImageFormat.RGBA16161616F )
						.WithStaticUsage().WithData( probes.Pixels ).Finish();
					if ( texture is { IsError: false } )
					{
						SetProbeLighting( MountedPostProcessing.Limit( PhasmophobiaMount.ProbeLighting ), PhasmophobiaMount.ProbeOptions( quality.ProbeBias ) );
						surfaces.SetProbes( probes, texture );
						Host.PropSurfaces.GetValueOrDefault( level )?.SetProbes( probes, texture );
					}
				}
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				Log.Warning( $"Could not read {Title} probe lighting. {error.Message}" );
			}
		}
		var builder = new SceneBuilder( this, scene, root, Host.MovableProps( level ), Host.MapParticles( level ) );
		builder.Build();
		surfaces.ClearMeshes();
	}

	internal void SetProbeLighting( float scale, Vector4 options )
	{
		surfaces?.SetProbeLighting( scale, options );
		Host.PropSurfaces.GetValueOrDefault( level )?.SetProbeLighting( scale, options );
	}

	internal void UpdateReflections()
	{
		surfaces?.UpdateReflections();
		MovableSurfaces?.UpdateReflections();
	}

	internal UnitySurfaces WorldSurfaces => surfaces;

	protected override void OnSceneUnloaded()
	{
		// A serialized scene may still be open in the editor. Never dispose
		// a generated texture while one of its models is in a live scene.
		var owned = models.ToHashSet();
		var retained = LiveScenes.Any( scene => scene.GetComponentsInChildren<ModelRenderer>( true )
			.Any( renderer => renderer.Model is { } model && owned.Contains( model ) ) );
		if ( !retained ) surfaces?.ReleaseTextures();
		placements.Clear();
		models.Clear();
		surfaces = null;
		Cover = null;
	}

	internal static Color LightTint( NVector4 color )
	{
		static float Linear( float value ) => value <= 0.04045f ? value / 12.92f : MathF.Pow( (value + 0.055f) / 1.055f, 2.4f );
		return new Color( Linear( color.X ), Linear( color.Y ), Linear( color.Z ) );
	}

	internal const float LocalLightScale = (100f / UnityCoordinates.UnitsPerMeter) * (100f / UnityCoordinates.UnitsPerMeter);

	sealed partial class SceneBuilder( PhasmophobiaScene host, UnityScene scene, GameObject root, PhasmophobiaProps props, PhasmophobiaParticles[] particles )
	{
		const float CellSize = 12f;
		readonly Dictionary<(int X, int Y, int Z), UnityGeometry> cells = [];
		readonly Dictionary<string, Dictionary<(int X, int Y, int Z), UnityGeometry>> collisionCells = [];
		readonly Dictionary<(int X, int Y, int Z), UnityGeometry> nonCastingCells = [];
		readonly Dictionary<(int X, int Y, int Z), UnityGeometry> directionalCells = [];
		readonly Dictionary<(int X, int Y, int Z), UnityGeometry> shadowCells = [];
		readonly Dictionary<long, (GameObject Object, MountedDoorAudio Control, UnityGeometry Geometry, NMatrix Inverse)> doors = [];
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
		readonly Dictionary<long, UnityGeometry> layouts = [];

		void BuildLayouts()
		{
			foreach ( var (id, geometry) in layouts )
			{
				if ( !geometry.HasGeometry ) continue;
				var obj = new GameObject( root, false, scene.Nodes[id].Name );
				obj.Tags.Add( "world" );
				Attach( obj, geometry, $"layout_{id}", true );
				// Keep the controller on the active root so it can restore a disabled layout.
				var layout = root.AddComponent<MountedLayout>();
				layout.Barriers = obj;
				layout.Number = scene.Variants[id];
				obj.Enabled = layout.Number == PhasmophobiaMount.Restricted;
			}
		}
		MountedWeather weather;

		void BindWeather( GameObject obj, int mask )
		{
			if ( weather.IsValid() && mask != UnityWeatherEvents.All )
				weather.Targets.Add( new() { Object = obj, Mask = mask } );
			obj.Enabled = (mask & UnityWeather.DefaultMask) != 0;
		}

		Workspace Content => host.Host.Content;
		UnitySurfaces Surfaces => host.surfaces;

		public void Build()
		{
			collisionMask = Content.PlayerCollisionMask();
			Surfaces.SelectDetail( scene, objects );
			BuildMixer();
			PrepareInteractions();
			PrepareBreakers();
			PlaceProps();
			BuildLights();
			ConnectSwitches();
			ConnectControls();
			PrepareWeatherModels();
			PrepareFixtureAnimations();
			foreach ( var id in scene.Variants.Keys ) layouts[id] = new();
			BuildVisuals();
			BuildTruck();
			if ( !Application.IsHeadless && weather.IsValid() && host.Host.PrecipitationFor( host.MapIndex ) is { Layers.Count: > 0 } rain )
			{
				var cover = new PrecipitationCover( rain.Layers[0] );
				foreach ( var geometry in cells.Values ) geometry.AddCover( cover );
				foreach ( var geometry in nonCastingCells.Values ) geometry.AddCover( cover );
				cover.Seal();
				host.Cover = cover;
				BuildRainGlass();
			}
			foreach ( var (id, geometry) in ornaments )
				if ( geometry.HasGeometry ) Attach( controls[id].GameObject, geometry, $"ornament_{id}", false );
			BuildCollision();
			BuildLayouts();
			BuildTerrain();
			BuildSpawnPoints();
			BuildAudio();
			if ( !Application.IsHeadless ) root.AddComponent<MountedFootsteps>();
			BuildVisualEffects();
			AttachFixtureAnimations();
			BuildProbes();

			foreach ( var (id, door) in clothDoors )
				if ( door.Geometry.HasGeometry ) Attach( door.Closed, door.Geometry, $"cloth_closed_{id}", true );

			AttachCells( cells.Values, "World geometry", "world" );
			foreach ( var (surface, group) in collisionCells )
				AttachCells( group.Values, "World collision", $"collision_{surface}" );
			AttachCells( nonCastingCells.Values, "Non-casting geometry", "non_casting", ModelRenderer.ShadowRenderType.Off );
			AttachCells( directionalCells.Values, "Directional blockers", "directional_blockers", ModelRenderer.ShadowRenderType.ShadowsOnly, true );
			AttachCells( shadowCells.Values, "Light blockers", "light_blockers", ModelRenderer.ShadowRenderType.ShadowsOnly );
			foreach ( var (id, door) in doors )
			{
				if ( !door.Geometry.HasGeometry )
				{
					door.Object.Destroy();
					continue;
				}
				var model = Attach( door.Object, door.Geometry, $"door_{id}", false );
				if ( door.Control.IsValid() )
				{
					door.Control.PanelCenter = model.Bounds.Center;
					var native = door.Control.Door;
					if ( native.Mode == Door.DoorMode.Rotating && native.OpenAwayFromPlayer )
					{
						// Native doors reverse the angle on the forward side.
						var tangent = Vector3.Cross( native.Pivot.LocalRotation.Up, model.Bounds.Center );
						native.TargetAngle = MathF.CopySign( native.TargetAngle, tangent.x );
					}
				}
				door.Object.Enabled = true;
			}
		}

		void BuildProbes()
		{
			var probes = new List<EnvmapProbe>();
			var intensities = new List<float>();
			var links = new List<MountedProbeLink>();
			var skies = scene.Behaviours.Values.Where( b => b.Type == "AzureSkyRenderController" ).Select( b => b.Object ).ToHashSet();
			foreach ( var input in scene.Probes )
			{
				var (matrix, active) = scene.World( input.Object );
				if ( !active || Content.Resolve( scene.File, input.Cube, UnityClass.Cubemap ) is not { } cube ) continue;
				var texture = Texture.Load( $"mount://{host.Host.Ident}/{SkyTextureLoader.ResourcePath( cube )}.vtex" );
				if ( !texture.IsValid() || texture.IsError ) continue;
				var obj = new GameObject( root, false, scene.Nodes[input.Object].Name )
				{
					LocalPosition = UnityCoordinates.Position( matrix.Translation )
				};
				var probe = obj.AddComponent<EnvmapProbe>();
				probe.Mode = EnvmapProbe.EnvmapProbeMode.CustomTexture;
				probe.Texture = texture;
				// Weather rigs include a scene-wide sky capture. Break priority
				// ties in favour of the smaller, local room volumes.
				var sky = skies.Contains( scene.Parent( input.Object ) );
				probe.Projection = input.BoxProjection ? SceneCubemap.ProjectionMode.Box : SceneCubemap.ProjectionMode.Sphere;
				var center = UnityCoordinates.Position( input.Offset );
				var half = UnityCoordinates.Size( input.Size ) * 0.5f;
				probe.Bounds = new BBox( center - half, center + half );
				probe.Feathering = input.Blend * UnityCoordinates.UnitsPerMeter;
				probe.Priority = sky ? Math.Min( input.Priority, -1 ) : input.Priority;
				probe.TintColor = Color.White * (MountedPostProcessing.Limit( MountedReflections.Strength ) * input.Intensity);
				foreach ( var entry in switches.Values )
				for ( var i = 0; i < entry.Probes.Length; i++ )
				{
					var reference = entry.Probes[i];
					if ( reference.File != 0 || reference.Id != input.Id || entry.Control.Lights.Length == 0 ) continue;
					var weight = i < entry.Weights.Length ? entry.Weights[i] : 1f;
					if ( !float.IsFinite( weight ) || weight < 0 ) continue;
					links.Add( new() { Index = probes.Count, Switch = entry.Control, Weight = weight } );
				}
				probes.Add( probe );
				intensities.Add( input.Intensity );
				obj.Enabled = true;
			}
			if ( probes.Count == 0 ) return;
			var reflections = root.AddComponent<MountedReflections>();
			reflections.Links = links.ToArray();
			reflections.Probes = probes.ToArray();
			reflections.Intensities = intensities.ToArray();
		}

		static void BindRefraction( GameObject obj, Model model )
		{
			if ( model.Materials.Any( m => m.Shader.ToString().Contains( "phasmophobia_refraction", StringComparison.OrdinalIgnoreCase ) ) )
				obj.AddComponent<MountedRefraction>();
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
				BindRefraction( instance, model );
				instance.Enabled = true;
				placedProps.Add( id, instance );
			}
		}

		void AttachCells( IEnumerable<UnityGeometry> source, string title, string prefix,
			ModelRenderer.ShadowRenderType shadows = ModelRenderer.ShadowRenderType.On, bool directional = false )
		{
			var index = 0;
			foreach ( var cell in source )
			{
				if ( !cell.HasGeometry ) continue;
				var geometry = new GameObject( root, false, title ) { IsStatic = true };
				if ( shadows != ModelRenderer.ShadowRenderType.ShadowsOnly ) geometry.Tags.Add( "world" );
				Attach( geometry, cell, $"{prefix}_{index++}", true, shadows );
				if ( directional && geometry.GetComponent<ModelRenderer>( true ) is { } renderer )
				{
					var planes = geometry.GetComponent<MountedShadowPlanes>( true ) ?? geometry.AddComponent<MountedShadowPlanes>();
					planes.Renderer = renderer;
					planes.DirectionalOnly = true;
				}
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
					var component = CreateDoor( door, behaviour );
					var hingeAxis = -UnityCoordinates.Direction( NVector3.Normalize( axis ) );
					var native = component.Door;
					native.Mode = Door.DoorMode.Rotating;
					native.Pivot = new GameObject( door, true, "Hinge" )
					{
						LocalPosition = Vector3.Zero,
						// Up to Down has no unique cross product. Build an orthogonal
						// basis so inverted Unity axes still give a valid pivot.
						LocalRotation = Rotation.LookAt( Vector3.Cross( MathF.Abs( hingeAxis.z ) > 0.9f
							? Vector3.Left : Vector3.Up, hingeAxis ).Normal, hingeAxis )
					};
					native.TargetAngle = MathF.Abs( minimum ) > maximum ? minimum : maximum;
					native.OpenAwayFromPlayer = minimum < -1 && maximum > 1;
					native.Speed = 205;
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

		MountedDoorAudio CreateDoor( GameObject obj, UnityScene.Behaviour input )
		{
			var native = obj.AddComponent<Door>();
			native.IsUsable = true;
			native.AutoClose = false;
			var control = obj.AddComponent<MountedDoorAudio>();
			control.Door = native;
			var audio = ReadDoorAudio( input );
			control.OpenSamples = AudioPaths( audio.Open );
			control.CloseSamples = AudioPaths( audio.Close );
			control.CloseVolume = audio.CloseVolume;
			control.Emitter = Emitter( obj, UnityAudio.NoiseSource( scene, audio.Noise ) );
			control.MovementSound = DoorMovementSound( obj, audio.LoopSource, control.Emitter );
			return control;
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
			var control = CreateDoor( door, input );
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
			control.Door.Mode = Door.DoorMode.Sliding;
			control.Door.OpenAwayFromPlayer = false;
			control.Door.SlideOffset = UnityCoordinates.Position( NVector3.Transform( travel, rotation ) );
			control.Door.Speed = Math.Clamp( control.Door.SlideOffset.Length * 2.5f, 1, 60 );
			NMatrix.Invert( NMatrix.CreateFromQuaternion( rotation ) * NMatrix.CreateTranslation( matrix.Translation ), out var inverse );
			doors[id] = (door, control, new(), inverse);
		}

		void BuildRainGlass()
		{
			var groups = new Dictionary<int, Dictionary<(int, int, int), UnityGeometry>>();
			foreach ( var (renderer, reference, mask) in scene.WeatherRenderers( objects.IsWindowRain ) )
			{
				if ( objects.Role( renderer.Object ) != ObjectRole.World ||
					renderer.Materials.Length != 1 || Content.Resolve( scene.File, renderer.Materials[0], UnityClass.Material ) is not { } source ||
					Surfaces.RainGlass( source ) is not { } material ||
					Content.Resolve( scene.File, reference, UnityClass.Mesh ) is not { } asset || ReadMesh( asset ) is not { } mesh ) continue;
				if ( !groups.TryGetValue( mask, out var cells ) ) groups[mask] = cells = new();
				var world = scene.World( renderer.Object ).Matrix;
				var geometry = Cell( cells, world );
				var batched = renderer.PartCount > 0;
				var first = batched ? renderer.FirstPart : 0;
				var end = batched ? Math.Min( first + renderer.PartCount, mesh.Parts.Length ) : mesh.Parts.Length;
				for ( int part = first; part < end; part++ )
					geometry.AddVisual( mesh, mesh.Parts[part], material, batched ? NMatrix.Identity : world, renderer.LightmapUv );
			}
			int index = 0;
			foreach ( var (mask, cells) in groups )
			foreach ( var geometry in cells.Values )
			{
				if ( !geometry.HasGeometry ) continue;
				var obj = new GameObject( root, false, "Window rain" );
				Attach( obj, geometry, $"rain_glass_{index++}", true, ModelRenderer.ShadowRenderType.Off );
				weather.Targets.Add( new() { Object = obj, Mask = mask & ~UnityWeather.DefaultMask, RainGlass = true } );
			}
		}

		void BuildVisuals()
		{
			// A fixture can export its mesh on both the animated transform
			// and its LOD0 child. Keep the child only for matching geometry.
			var duplicates = new HashSet<long>();
			var animated = scene.Renderers().Where( x => FixtureBoneOwner( x.Data.Object ) != 0 )
				.ToLookup( x => x.Data.Object );
			foreach ( var group in animated )
			{
				var id = group.Key;
				var parent = scene.Parent( id );
				if ( parent == 0 || !animated.Contains( parent ) ||
					scene.Nodes[id].Name != scene.Nodes[parent].Name + "_LOD0" ||
					scene.World( id ).Matrix != scene.World( parent ).Matrix ) continue;
				foreach ( var child in group )
				foreach ( var other in animated[parent] )
				{
					if ( child.Data.Materials.SequenceEqual( other.Data.Materials ) &&
						Content.Resolve( scene.File, child.Mesh, UnityClass.Mesh ) is { } a &&
						Content.Resolve( scene.File, other.Mesh, UnityClass.Mesh ) is { } b &&
						ReadMesh( a ) is { } first && ReadMesh( b ) is { } second &&
						first.Positions.AsSpan().SequenceEqual( second.Positions ) ) duplicates.Add( other.Data.Id );
				}
			}
			foreach ( var (renderer, reference) in scene.Renderers( includeShadowCasters: true, includeVariants: true ) )
			{
				if ( duplicates.Contains( renderer.Id ) ) continue;
				if ( weatherModels.ContainsKey( renderer.Object ) ) continue;
				var role = objects.Role( renderer.Object );
				if ( role == ObjectRole.World && (objects.IsOcclusionProxy( renderer.Object ) ||
					objects.IsWindowRain( renderer.Object )) ) continue;

				var world = scene.World( renderer.Object ).Matrix;
				if ( layouts.TryGetValue( scene.VariantOwner( renderer.Object ), out var layout ) )
				{
					if ( role == ObjectRole.World && !renderer.ShadowsOnly )
						PlaceRenderer( renderer, reference, world, layout );
					continue;
				}
				if ( role == ObjectRole.World && !renderer.ShadowsOnly && ClothOwner( renderer.Object ) is { } flap )
				{
					var transform = renderer.PartCount > 0 ? NMatrix.Identity : world;
					PlaceRenderer( renderer, reference, transform * flap.Inverse, flap.Geometry, useLocalTransform: true );
				}
				// Many authored shadow casters are ordinary room children, including
				// the Sunny Meadows entrance and the diner ceiling blockers.
				else if ( renderer.ShadowsOnly && role is ObjectRole.World or ObjectRole.LightBlocker )
					PlaceRenderer( renderer, reference, world, Cell( role == ObjectRole.LightBlocker ? directionalCells : shadowCells, world ) );
				else if ( role == ObjectRole.World && !renderer.ShadowsOnly && !placedProps.ContainsKey( objects.MovableOwner( renderer.Object ) ) &&
					!TryPlaceAnimatedFixture( renderer, reference, world ) && !TryPlaceMovingPart( renderer, reference, world ) && !TryPlaceWater( renderer, reference, world ) && !TryPlaceLeverRenderer( renderer, reference, world ) &&
					!TryPlaceFixtureRenderer( renderer, reference, world ) )
				{
					var grass = renderer.Materials.Length == 1 && Surfaces.IsGrassCard( RendererMaterial( renderer, 0 ) );
					var fixedVisual = (!renderer.CastsShadows || grass) && DoorOwner( renderer.Object ) == 0;
					PlaceRenderer( renderer, reference, world, fixedVisual ? Cell( nonCastingCells, world ) : null );
				}
			}

			foreach ( var (line, sourcePoints, width, scale) in scene.Ribbons )
			{
				var (world, active) = scene.World( line.Object );
				if ( !active || objects.Role( line.Object ) != ObjectRole.World ) continue;
				// Preserve authored world points, including any intersection
				// with supports. Unity's strip starts on the opposite V edge.
				Cell( line.CastsShadows ? cells : nonCastingCells, world ).AddRibbon( RendererMaterial( line, 0 ), sourcePoints, width, scale );
			}

			BuildWeatherModels();

			var switchGeometry = new Dictionary<long, UnityGeometry>();
			foreach ( var skin in scene.SkinnedRenderers() )
			{
				var owner = SwitchOwner( skin.Renderer.Object );
				if ( !switches.TryGetValue( owner, out var control ) )
				{
					PlaceStrands( skin );
					PlaceSkin( skin );
					continue;
				}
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

		// Legacy furniture and doors share a renderer across the fixed frame,
		// moving panels and handles. Each triangle belongs to one rigid bone.
		void PlaceSkin( UnityScene.Skin skin )
		{
			var renderer = skin.Renderer;
			if ( objects.Role( renderer.Object ) != ObjectRole.World || scene.Cloth.ContainsKey( renderer.Object ) ||
				placedProps.ContainsKey( objects.MovableOwner( renderer.Object ) ) || renderer.PartCount != 0 ||
				Content.Resolve( scene.File, skin.Mesh, UnityClass.Mesh ) is not { } asset ||
				ReadMesh( asset ) is not { } mesh || mesh.BindPoses.Length != skin.Bones.Length ) return;

			var bones = skin.Bones.Select( scene.TransformOwner ).ToArray();
			if ( mesh.BoneWeights is not null )
			{
				// A static pose can use multiple bones per vertex. Leave dynamic
				// rigs to the animation player rather than freezing them mid-clip.
				if ( bones.Any( id => id != 0 && FixtureBoneOwner( id ) != 0 ) ) return;
				var basis = scene.World( renderer.Object ).Matrix;
				if ( !NMatrix.Invert( basis, out var inverse ) ) return;
				var matrices = bones.Select( (id, i) => id == 0 ? default :
					mesh.BindPoses[i] * scene.World( id ).Matrix * inverse ).ToArray();
				if ( mesh.Pose( matrices ) is not { } posed ) return;
				var destination = Destination( renderer.Object, basis, out var transform );
				for ( var slot = 0; slot < posed.Parts.Length; slot++ )
					destination.AddVisual( posed, posed.Parts[slot], RendererMaterial( renderer, slot ), transform, renderer.LightmapUv );
				return;
			}
			if ( mesh.RigidBones is not { } indices || bones.Any( id => id == 0 ) || indices.Any( i => (uint)i >= bones.Length ) ) return;
			var parts = mesh.Parts.Select( mesh.Triangles ).ToArray();
			foreach ( var part in parts )
			for ( var i = 0; i < part.Length; i += 3 )
				if ( indices[part[i]] != indices[part[i + 1]] || indices[part[i]] != indices[part[i + 2]] ) return;

			for ( var slot = 0; slot < parts.Length; slot++ )
			foreach ( var group in parts[slot].GroupBy( vertex => indices[vertex] ) )
			{
				var bone = bones[group.Key];
				var world = mesh.BindPoses[group.Key] * scene.World( bone ).Matrix;
				var destination = Destination( bone, world, out var transform );
				destination.AddVisual( mesh, group.ToArray(), RendererMaterial( renderer, slot ), transform, renderer.LightmapUv );
			}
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

			var offset = NVector2.Zero;
			// Prison's cell meshes cover the top-left tile of a 7 x 15 atlas.
			// Preserve the gaps in Unity's prefab numbering on each cell block.
			if ( scene.Nodes[renderer.Object].Name == "CellNumberDecal" &&
				scene.Nodes.TryGetValue( scene.Parent( renderer.Object ), out var cell ) &&
				cell.Name.StartsWith( "Cell_01 (", StringComparison.Ordinal ) && cell.Name.EndsWith( ')' ) &&
				int.TryParse( cell.Name.AsSpan( 9, cell.Name.Length - 10 ), out var index ) && index is > 0 and < 100 )
				offset = new( index % 7 / 7f, -(index / 7) / 15f );

			var position = UnityCoordinates.Position( scene.World( renderer.Object ).Matrix.Translation );
			for ( var i = 0; i < count; i++ )
			{
				var material = RendererMaterial( renderer, i );
				var indices = mesh.Triangles( mesh.Parts[first + i] );
				var projection = Surfaces.GroundProjection( material, mesh, indices );
				destination.AddVisual( mesh, indices, material, transform, renderer.LightmapUv, offset, batched, projection );
				// Static world submeshes only. Never leave a fixed shadow behind a moving object.
				if ( geometry is null && renderer.CastsShadows && DoorOwner( renderer.Object ) == 0 && Surfaces.NeedsSolidCaster( material ) )
					Cell( shadowCells, world ).AddVisual( mesh, indices, Surfaces.Material( null ), transform, default, batched: batched );
				if ( !renderer.ShadowsOnly && Surfaces.HasStreamedMaps( material ) ) host.placements.Add( (position, material) );
			}
		}

		Material RendererMaterial( UnityScene.Renderer renderer, int slot )
		{
			var material = renderer.Materials.Length == 0 ? null :
				Content.Resolve( scene.File, renderer.Materials[Math.Min( slot, renderer.Materials.Length - 1 )], UnityClass.Material );
			var baked = renderer.Lightmap < scene.Lightmaps.Length
				? Content.Resolve( scene.File, scene.Lightmaps[renderer.Lightmap], UnityClass.Texture2D )
				: null;
			return Surfaces.Material( material, baked, renderer.RenderingLayers, renderer.Receiver );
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
			// Perimeter kits provide colliders for the gate and frame but
			// omit the masonry. Its render mesh lacks rear faces, so use
			// each piece's local bounds to block travel in both directions.
			var authored = scene.Colliders.Select( x => x.Object ).ToHashSet();
			foreach ( var (renderer, reference) in scene.Renderers() )
			{
				var id = renderer.Object;
				var node = scene.Nodes[id];
				if ( node.Name is not ("Outside_post" or "Outside_wall") || authored.Contains( id ) ||
					renderer.PartCount != 0 || objects.Role( id ) != ObjectRole.World ||
					(collisionMask & (1u << node.Layer)) == 0 || DoorOwner( id ) != 0 || objects.MovableOwner( id ) != 0 ||
					Content.Resolve( scene.File, reference, UnityClass.Mesh ) is not { } asset || ReadMesh( asset ) is not { } mesh ) continue;

				var material = physics.ForFootsteps( id );
				var destination = Destination( id, scene.World( id ).Matrix, out var transform, material );
				if ( mesh.Positions.Length == 0 ) continue;
				var min = mesh.Positions.Aggregate( NVector3.Min );
				var max = mesh.Positions.Aggregate( NVector3.Max );
				destination.AddBoxCollision( (min + max) * 0.5f, max - min, transform, host.FootstepSurface( material ), primitive: true );
			}

			// Preserve the actual hit surface for mesh-operated devices. A horn
			// inside a closed cabin needs its vehicle shell to forward use.
			var meshOwners = scene.LayoutColliders.Where( c => !c.Trigger && c.Mesh.Id != 0 ).Select( c => c.Object ).ToHashSet();
			var hitTargets = new Dictionary<long, (MountedInteraction Control, UnityGeometry Geometry, NMatrix Inverse)>();
			foreach ( var (id, control) in controls )
			{
				var owner = control.Action == "Honk" ? scene.Parent( id ) : id;
				if ( owner == 0 || (control.Action != "Honk" && !control.CompoundTarget && !meshOwners.Contains( id )) ) continue;
				var pose = NMatrix.CreateFromQuaternion( scene.WorldRotation( id ) ) *
					NMatrix.CreateTranslation( scene.World( id ).Matrix.Translation );
				if ( NMatrix.Invert( pose, out var inverse ) ) hitTargets[owner] = (control, new(), inverse);
			}

			var playerBlockers = new UnityGeometry();
			foreach ( var shape in scene.LayoutColliders )
			{
				if ( shape.Trigger || clothGrabObjects.Contains( shape.Object ) || objects.IsTruckExitBlocker( shape.Object ) ||
					!objects.HasWorldCollision( shape.Object ) || waterSurfaces.Contains( shape.Object ) ||
					placedProps.ContainsKey( objects.MovableOwner( shape.Object ) ) ||
					(shape.Mesh.Id == 0 && (switches.ContainsKey( shape.Object ) || soundControls.Contains( shape.Object ))) || !scene.Nodes.TryGetValue( shape.Object, out var node ) ||
					(node.Layer is >= 0 and < 32 && (collisionMask & (1u << node.Layer)) == 0 && DoorOwner( shape.Object ) == 0) )
					continue;

				// Thin Unity VR teleport exclusion pads sit just above the actual floor.
				if ( shape.Kind == UnityClass.BoxCollider && shape.Size.Y <= 0.02f &&
					node.Name.Contains( "PlayerBlocker_TP", StringComparison.Ordinal ) ) continue;

				var (world, _) = scene.World( shape.Object );
				var material = physics.ForFootsteps( shape.Object );
				UnityGeometry destination;
				NMatrix transform;
				if ( layouts.TryGetValue( scene.VariantOwner( shape.Object ), out var layout ) )
				{
					destination = layout;
					transform = world;
				}
				else if ( node.Name is "PlayerBlocker" or "Player Blocker" )
				{
					destination = playerBlockers;
					transform = world;
				}
				else if ( AnimatedBone( shape.Object, interactiveOnly: true ) is { } bone )
				{
					destination = bone.Geometry;
					transform = world * bone.Inverse;
				}
				else
				{
					var owner = shape.Object;
					while ( owner != 0 && !hitTargets.ContainsKey( owner ) ) owner = scene.Parent( owner );
					if ( owner != 0 && DoorOwner( shape.Object ) == 0 &&
						(owner == shape.Object || hitTargets[owner].Control.Action == "Honk" || hitTargets[owner].Control.CompoundTarget) )
					{
						var target = hitTargets[owner];
						destination = target.Geometry;
						transform = world * target.Inverse;
					}
					else destination = Destination( shape.Object, world, out transform, material );
				}
				var surface = host.CollisionSurface( shape.Object, material );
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
			if ( playerBlockers.HasGeometry )
			{
				var obj = new GameObject( root, false, "Player blockers" );
				Attach( obj, playerBlockers, "player_blockers", true );
				obj.AddComponent<MountedPlayerBlocker>();
				obj.Enabled = true;
			}
			foreach ( var (id, target) in hitTargets )
				if ( target.Geometry.HasGeometry ) Attach( target.Control.GameObject, target.Geometry, $"interaction_{id}", true );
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
					var layers = Array.ConvertAll( physics.TerrainLayers( terrain ), host.FootstepSurface );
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
					if ( scene.TerrainFoliage.Contains( id ) ) BuildFoliage( terrain, transform.Translation, id );
				}
				catch ( Exception error ) when ( error is IOException or InvalidDataException or ArgumentOutOfRangeException )
				{
					Log.Warning( $"Could not import terrain {asset.File.Name}:{asset.Id}. {error.Message}" );
				}
			}
		}

		void BuildFoliage( UnityTerrain terrain, NVector3 origin, long id )
		{
			var edge = terrain.Resolution - 1;
			var size = terrain.Scale * new NVector3( edge, 1, edge );
			var placements = new Dictionary<Asset, List<NMatrix>>();
			foreach ( var tree in terrain.Trees )
			{
				if ( (uint)tree.Prototype >= terrain.Prototypes.Length || terrain.Prototypes[tree.Prototype] is not { } prefab ||
					!(tree.Width > 0 && tree.Height > 0) || !float.IsFinite( tree.Width + tree.Height + tree.Rotation + tree.Position.LengthSquared() ) ) continue;
				if ( !placements.TryGetValue( prefab, out var instances ) ) placements.Add( prefab, instances = [] );
				instances.Add( NMatrix.CreateScale( tree.Width, tree.Height, tree.Width ) *
					NMatrix.CreateRotationY( tree.Rotation ) * NMatrix.CreateTranslation( origin + tree.Position * size ) );
			}

			var foliage = new Dictionary<(int, int, int), UnityGeometry>();
			foreach ( var file in placements.Keys.Select( key => key.File ).Distinct() )
			{
				var prefabs = new UnityScene( Content, file );
				foreach ( var (renderer, reference) in prefabs.Renderers() )
				{
					var owner = renderer.Object;
					while ( owner != 0 && !placements.ContainsKey( new( file, owner ) ) ) owner = prefabs.Parent( owner );
					if ( owner == 0 || Content.Resolve( file, reference, UnityClass.Mesh ) is not { } asset ||
						ReadMesh( asset ) is not { } mesh ) continue;
					// TreeInstance replaces the root pose, preserving prefab scale and child transforms.
					var rootPose = prefabs.World( owner ).Matrix;
					if ( !NMatrix.Invert( rootPose, out var inverse ) || !NMatrix.Decompose( rootPose, out var scale, out _, out _ ) ) continue;
					var local = prefabs.World( renderer.Object ).Matrix * inverse * NMatrix.CreateScale( scale );
					for ( var i = 0; i < mesh.Parts.Length && renderer.Materials.Length > 0; i++ )
					{
						var source = Content.Resolve( file, renderer.Materials[Math.Min( i, renderer.Materials.Length - 1 )], UnityClass.Material );
						var material = Surfaces.Material( source, renderingLayers: renderer.RenderingLayers, receiver: renderer.Receiver );
						var indices = mesh.Triangles( mesh.Parts[i] );
						var streamed = Surfaces.HasStreamedMaps( material );
						foreach ( var world in placements[new( file, owner )] )
						{
							var destination = Cell( renderer.CastsShadows ? foliage : nonCastingCells, world );
							destination.AddVisual( mesh, indices, material, local * world, renderer.LightmapUv );
							if ( streamed ) host.placements.Add( (UnityCoordinates.Position( world.Translation ), material) );
						}
					}
				}
			}
			AttachCells( foliage.Values, "Terrain vegetation", $"foliage_{id}" );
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

			// Preserve fallback lighting when the scene lacks baked textures or probe data.
			var hasBake = Surfaces.HasProbes && scene.Lightmaps.Any( map => Content.Resolve( scene.File, map, UnityClass.Texture2D ) is not null );
			// Emissive fixtures also supply local fill for movable objects
			// that cannot sample the static lightmap. Respect explicit power links.
			var localOwners = scene.Lights.Values.Where( x => (!x.Enabled || x.BakedOnly) && x.Kind is 0 or 2 )
				.SelectMany( x => new[] { x.Object, scene.Parent( x.Object ) } ).ToHashSet();
			var glowing = new HashSet<long>();
			foreach ( var (renderer, _) in scene.Renderers() )
			{
				if ( !localOwners.Contains( renderer.Object ) || SwitchOwner( renderer.Object ) != 0 ||
					objects.Role( renderer.Object ) != ObjectRole.World ) continue;
				for ( var slot = 0; slot < renderer.Materials.Length; slot++ )
					if ( RendererMaterial( renderer, slot ).GetVector4( "g_vUnityEmissionTint" ).w > 0 )
						glowing.Add( renderer.Object );
			}
			var fogLights = ReadFogLights();
			var rotations = scene.Behaviours.Values.Where( x => x.Type == "DOTweenAnimation" ).ToLookup( x => x.Object );
			var beams = scene.Behaviours.Values.Where( x => x.Type == "VolumetricLightBeamHD" ).ToLookup( x => x.Object );
			foreach ( var (id, input) in scene.Lights )
			{
				var (world, active) = scene.World( input.Object );
				var switched = switchLightIds.Contains( id );
				var direct = directLightIds.Contains( id ) && !switched;
				var controlled = switched || direct;
				var independent = !controlled && input.Kind is 0 or 2 &&
					(glowing.Contains( input.Object ) || glowing.Contains( scene.Parent( input.Object ) ));
				// A disabled ancestor may be enabled by the weather controller.
				// Weather gates the object while switches control its light component.
				var mask = weather.IsValid() && input.Kind is 0 or 2
					? scene.WeatherEvents.Hierarchy( input.Object ) : UnityWeatherEvents.All;
				var weatherLight = mask != 0 && mask != UnityWeatherEvents.All;
				// Replaying a baked fixture adds its direct contribution twice.
				if ( hasBake && !controlled && !independent && !weatherLight && input.Kind is 0 or 2 && input.BakedOnly && input.HasBakedOutput ) continue;
				if ( weatherLight ) active = true;
				if ( objects.Role( input.Object ) != ObjectRole.World || (useMoon && input.Kind == 1) || (!controlled && (!active || (!input.Enabled && !independent))) ) continue;
				// Some switches drive an emission mask through a zero-output
				// LightSource. Retain the circuit without allocating a scene light.
				if ( switched && input.Intensity == 0 && input.Range == 0 )
				{
					var circuit = new GameObject( root, true, "Emission circuit" ).AddComponent<MountedLight>();
					circuit.IsOn = active && input.Enabled;
					switchable[id] = circuit;
					continue;
				}
				if ( input.Kind is < 0 or > 2 || input.Intensity <= 0 || !float.IsFinite( input.Intensity ) ) continue;

				NMatrix.Decompose( world, out _, out var rotation, out var position );
				var name = scene.Nodes.TryGetValue( input.Object, out var node ) ? node.Name : "Light";
				var lamp = new GameObject( root, !weatherLight, name )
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
				light.Enabled = active && (direct || independent || input.Enabled);
				if ( weatherLight ) BindWeather( lamp, mask );
				foreach ( var tween in rotations[input.Object] ) MountedWeatherRotation.Bind( lamp, scene, tween );
				// Keep the authored shadow flag as the camera moves. The renderer
				// budgets and caches local maps based on their size in each view.
				// The proxy for a baked-only emissive fixture supplies
				// diffuse spill. Realtime shadows here imprint moving grass on it.
				var bakedProxy = independent && input.BakedOnly && (!input.Enabled || input.HasBakedOutput);
				light.Shadows = input.Shadows && !bakedProxy;
				if ( light.Shadows ) RegisterShadowPlane( light, input );
				// Borealis uploads 1 + 4 * ShadowHardness. Zero selects the
				// unsharpened kernel used by our soft shadow filter.
				if ( light.Shadows && input.Kind != 1 )
					light.ShadowHardness = input.ShadowMode == 1 ? 1f : 0f;
				// Unity serializes inspector colours in sRGB. SceneLight consumes linear RGB.
				light.LightColor = LightTint( input.Color );
				// Native attenuation saturates at roughly 100 units. Move the
				// near clamp to one Unity metre. Scaling both coefficients
				// keeps the inverse-square tail and range cutoff unchanged.
				const float scale = LocalLightScale;
				if ( light is SpotLight spot ) spot.Attenuation = scale;
				if ( light is PointLight point ) point.Attenuation = scale;
				light.Intensity = input.Intensity * (input.Kind == 1 ? 1 : scale);
				// Unity blends shadow visibility with full light. Split the energy
				// for partial local shadows. Both lights follow the same switch.
				if ( input.Kind != 1 && light.Shadows && input.ShadowStrength < 1 )
				{
					var child = new GameObject( lamp, true, "Shadow fill" );
					Light fill = input.Kind == 0 ? Spot( child, input, radius ) : Point( child, radius );
					fill.Shadows = false;
					fill.FogMode = Light.FogInfluence.Disabled;
					fill.LightColor = light.LightColor;
					if ( fill is PointLight fillPoint ) fillPoint.Attenuation = scale;
					if ( fill is SpotLight fillSpot ) fillSpot.Attenuation = scale;
					fill.Enabled = light.Enabled;
					var blend = lamp.AddComponent<MountedShadowBlend>();
					blend.Source = light;
					blend.Fill = fill;
					blend.Ratio = (1 - input.ShadowStrength) / input.ShadowStrength;
					light.Intensity *= input.ShadowStrength;
					fill.Intensity = light.Intensity * blend.Ratio;
				}
				if ( input.Kind != 1 && scene.LightPulses.TryGetValue( id, out var pulse ) )
				{
					var flicker = lamp.AddComponent<MountedLightPulse>();
					flicker.Source = light;
					flicker.BaseIntensity = light.Intensity;
					flicker.MinInterval = Math.Clamp( Math.Min( pulse.MinInterval, pulse.MaxInterval ), 0.06f, 10 );
					flicker.MaxInterval = Math.Clamp( Math.Max( pulse.MinInterval, pulse.MaxInterval ), 0.14f, 10 );
					// Preserve the mounted exposure. Use relative variation from the
					// pulse bounds, with a smaller excursion for electric fixtures.
					var range = Math.Abs( pulse.MaxIntensity - pulse.MinIntensity );
					var mean = Math.Max( 0.001f, pulse.MaxIntensity + pulse.MinIntensity );
					flicker.Amount = Math.Min( range / mean, pulse.Renderer.Id == 0 ? 0.105f : 0.032f );
				}
				light.FogStrength = fogLights.GetValueOrDefault( input.Object, input.Kind == 1 ? 0.08f : 0 );
				if ( light is SpotLight source )
					foreach ( var beam in beams[input.Object] ) AddBeam( source, beam );
				light.FogMode = light.FogStrength > 0 ? Light.FogInfluence.Enabled : Light.FogInfluence.Disabled;
				if ( controlled )
				{
					var state = lamp.AddComponent<MountedLight>();
					state.Source = light;
					state.IsOn = light.Enabled;
					switchable[id] = state;
				}
			}

			if ( switchable.Count > 0 )
			{
				var controls = root.AddComponent<MountedLightControls>();
				controls.Lights = switchable.Values.ToArray();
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

			PhasmophobiaSky visual = null;
			if ( moon.LengthSquared > 0 )
			{
				var sky = new GameObject( root, false, "Phasmophobia sky" );
				visual = sky.AddComponent<PhasmophobiaSky>();
				visual.ResourcePrefix = host.ResourcePrefix;
				visual.Moon = moon;
				visual.Ambient = new Vector3( skyTint.X, skyTint.Y, skyTint.Z );
				if ( host.Sky is { } assets )
				{
					visual.SunPath = assets.Sun;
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
				light.ShadowCascadeCount = MountedWeather.CascadeCount;
				light.ContactShadows = true;
				light.IncludeStaticShadowCasters = true;

				if ( host.Sky?.Profiles is { Count: > 0 } )
				{
					weather = root.AddComponent<MountedWeather>();
					weather.Map = host.MapIndex;
					weather.Sky = visual;
					weather.Ambient = ambient;
					weather.KeyLight = light;
					if ( host.Host.PrecipitationFor( host.MapIndex ) is { Layers.Count: > 0 } precipitation )
					{
						// Some profiles combine multiple layers. Reuse enough emitters
						// for the largest combination in this scene.
						var count = host.Sky.Profiles.Values.Max( p => precipitation.Layers.Count( l => p.Scalar( l.Intensity ) > 0 ) );
						for ( int i = 0; i < count; i++ )
						{
							var rain = new GameObject( root, false, "Precipitation" );
							var emitter = rain.AddComponent<MountedPrecipitation>();
							emitter.Effect = rain.AddComponent<ParticleEffect>();
							emitter.Renderer = rain.AddComponent<ParticleSpriteRenderer>();
							weather.Precipitation.Add( emitter );
						}
					}
				}

				var exposure = new GameObject( root, MountedPostProcessing.ApplyEffects, "Night exposure" );
				var controls = root.AddComponent<MountedPostProcessing>();
				controls.Effects = exposure;
				var volume = exposure.AddComponent<PostProcessVolume>();
				volume.SceneVolume = new SceneVolume { Type = SceneVolume.VolumeTypes.Infinite };
				var occlusion = exposure.AddComponent<AmbientOcclusion>();
				occlusion.Radius = (int)(UnityCoordinates.UnitsPerMeter * 0.45f);
				occlusion.Intensity = 0.8f;
				var tone = exposure.AddComponent<Tonemapping>();
				var profile = host.Host.DesktopProfile;
				tone.Mode = profile?.Aces == true ? Tonemapping.TonemappingMode.ACES : Tonemapping.TonemappingMode.HableFilmic;
				tone.AutoExposureEnabled = false;
				if ( profile is null ) return;
				var grade = exposure.AddComponent<MountedCameraGrade>();
				grade.ExposureStops = profile.PostExposure;
				grade.ContrastOffset = profile.Contrast;
				controls.ProfileBloom = profile.BloomIntensity;
				if ( profile.BloomIntensity > 0 )
				{
					var bloom = exposure.AddComponent<Bloom>();
					bloom.Strength = profile.BloomIntensity;
					bloom.Threshold = profile.BloomThreshold;
					bloom.Scatter = profile.Scatter;
				}
			}
		}

		static PointLight Point( GameObject obj, float radius )
		{
			var light = obj.AddComponent<PointLight>();
			light.Radius = radius;
			return light;
		}

		SpotLight Spot( GameObject obj, UnityScene.Light input, float radius )
		{
			var light = obj.AddComponent<SpotLight>();
			light.Radius = radius;
			light.ConeOuter = Math.Clamp( input.Outer * 0.5f, 1f, 89f );
			light.ConeInner = Math.Clamp( input.Inner * 0.5f, 0f, light.ConeOuter );
			if ( input.Cookie.Id != 0 && Content.Resolve( scene.File, input.Cookie, UnityClass.Texture2D ) is { } cookie )
			{
				var path = SpotCookieLoader.ResourcePath( cookie, input );
				var texture = Texture.Load( $"mount://{host.Host.Ident}/{path}.vtex" );
				if ( texture.IsValid() && !texture.IsError ) light.Cookie = texture;
			}
			return light;
		}

		void BuildSpawnPoints()
		{
			foreach ( var (id, node) in scene.Nodes )
			{
				if ( !scene.Nodes.TryGetValue( scene.Parent( id ), out var parent ) ) continue;
				var spawn = parent.Name switch
				{
					"_SpawnPoints" => node.Name == "SpawnPoint" || node.Name.StartsWith( "SpawnPoint (", StringComparison.Ordinal ),
					"_Spawn" => node.Name == "Player Spawn",
					"Extras" => node.Name.StartsWith( "SpawnPoint ", StringComparison.Ordinal ) && int.TryParse( node.Name[11..], out _ ),
					_ => false
				};
				if ( !spawn ) continue;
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

		UnityGeometry Destination( long obj, NMatrix world, out NMatrix transform, string surface = null )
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
			// Hull traces may return the shape surface instead of a triangle.
			// Keep each static shape homogeneous, including overlapping floor coverings.
			if ( surface is null ) return Cell( cells, world );
			if ( !collisionCells.TryGetValue( surface, out var group ) )
				collisionCells.Add( surface, group = [] );
			return Cell( group, world );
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
			var model = geometry.Build( $"{host.ResourcePrefix}/{name}.vmdl", fallbackSurface: host.FootstepSurface( "default" ) );
			host.models.Add( model );
			if ( model.MeshCount > 0 )
			{
				var renderer = obj.AddComponent<ModelRenderer>();
				renderer.Model = model;
				BindRefraction( obj, model );
				renderer.RenderType = shadows;
				if ( shadows != ModelRenderer.ShadowRenderType.Off ) BindShadowPlanes( renderer, geometry, model.Bounds );
				if ( geometry.HasWind && weather.IsValid() ) weather.Vegetation.Add( renderer );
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
