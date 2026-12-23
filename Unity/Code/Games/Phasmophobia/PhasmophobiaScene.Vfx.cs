using Sandbox;
using Sandbox.Mounting;
using Sandbox.Rendering;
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

public sealed partial class PhasmophobiaMount
{
	readonly HashSet<string> registeredVfxTextures = [];
	readonly Dictionary<int, PhasmophobiaParticles[]> mapParticles = [];
	readonly Dictionary<int, UnityPrecipitation> precipitation = [];
	internal UnityPrecipitation PrecipitationFor( int index ) => precipitation.GetValueOrDefault( index );
	internal static readonly UnityParticles.Sheet SingleFrame = new( 1, 1, 0, 0, 1 );

	void RegisterVisualEffects( MountContext context, int index, UnityScene scene )
	{
		var effects = PhasmophobiaParticles.Read( Content, scene, Controls( index ).Values, message => Log.Warning( message ) ).ToArray();
		mapParticles[index] = effects;
		foreach ( var visual in effects )
			if ( visual.Texture is { } texture ) Register( context, texture, visual.Source.Sheet );
		try
		{
			var weather = new UnityPrecipitation( Content, scene );
			precipitation[index] = weather;
			foreach ( var layer in weather.Layers ) Register( context, layer.Sprite, SingleFrame );
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			Log.Warning( $"Could not import precipitation for {scene.File.Name}. {error.Message}" );
		}

		void Register( MountContext registry, Asset texture, UnityParticles.Sheet sheet )
		{
			var data = new Lazy<TextureAsset>( () => VfxTextureLoader.ReadAtlas( texture, sheet ) );
			for ( var frame = sheet.FirstFrame; frame < sheet.FirstFrame + sheet.FrameCount; frame++ )
			{
				var path = VfxTextureLoader.ResourcePath( texture, sheet, frame );
				if ( registeredVfxTextures.Add( path ) )
					registry.Add( ResourceType.Texture, path, new VfxTextureLoader( data, sheet, frame ) );
			}
		}
	}

	internal PhasmophobiaParticles[] MapParticles( int index ) => mapParticles.GetValueOrDefault( index ) ?? [];
}

internal sealed record PhasmophobiaParticles( UnityParticles.Source Source, UnityScene.ParticleRenderer Draw,
	Asset? Texture, NVector4 Tint, bool Additive, bool Lit, float DepthFeather )
{
	public int WeatherMask { get; init; }

	internal static IEnumerable<PhasmophobiaParticles> Read( Workspace content, UnityScene scene, IEnumerable<PhasmophobiaEffect> controls, Action<string> warn )
	{
		var objects = new PhasmophobiaObjects( scene );
		var targets = controls.SelectMany( x => x.Visuals ).ToHashSet();
		using var reader = scene.File.Open();
		foreach ( var (component, entry) in scene.ParticleSystems )
		{
			reader.At( entry );
			var owner = reader.Reference().Id;
			var controlled = false;
			for ( var id = owner; id != 0; id = scene.Parent( id ) )
				if ( targets.Contains( id ) ) { controlled = true; break; }
			var mask = controlled ? UnityWeatherEvents.All : scene.WeatherEvents.Hierarchy( owner );
			if ( mask == 0 || objects.Role( owner ) != ObjectRole.World ||
				!scene.ParticleRenderers.TryGetValue( owner, out var draw ) || !draw.Renderer.Enabled ) continue;

			PhasmophobiaParticles effect;
			try
			{
				reader.At( entry );
				var source = UnityParticles.Read( reader.Bytes( entry.Size ), controlled || scene.WeatherEvents.Controls( component ) );
				if ( source is null ) continue;
				if ( !controlled ) mask &= scene.WeatherEvents.Mask( component, source.Autoplay );
				if ( mask == 0 ) continue;
				var tap = controlled && scene.Nodes[owner].Name.StartsWith( "SinkParticles", StringComparison.Ordinal );
				if ( tap ) source = source with { Shape = source.Shape with { Type = -1 }, WorldVelocity = true };
				if ( source.StartSize.Max <= 0 && draw.Mode != 4 && !tap ) continue;
				if ( draw.Mode == 4 && draw.Mesh.Id != 0 )
					effect = new( source, draw, null, NVector4.One, false, true, 0 );
				else if ( draw.Mode < 4 && ReadSprite( content, scene.File, source, draw ) is { } sprite )
					effect = sprite;
				else
					continue;
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				warn( $"Could not read Phasmophobia particles at {scene.Nodes[owner].Name}. {error.Message}" );
				continue;
			}
			yield return effect with { WeatherMask = mask };
		}
	}

	static PhasmophobiaParticles ReadSprite( Workspace content, SerializedFile sourceFile, UnityParticles.Source source, UnityScene.ParticleRenderer draw )
	{
		foreach ( var reference in draw.Renderer.Materials )
		{
			if ( content.Resolve( sourceFile, reference, UnityClass.Material ) is not { } asset ) continue;
			var material = SurfaceAsset.Read( asset );
			var hasBaseMap = material.Textures.TryGetValue( "_BaseMap", out var image ) && image.Texture.Id != 0;
			if ( !hasBaseMap && (!material.Textures.TryGetValue( "_MainTex", out image ) || image.Texture.Id == 0) &&
				!material.Textures.TryGetValue( "_CandleSprite", out image ) &&
				!material.Textures.TryGetValue( "_ParticleMask", out image ) ) continue;
			if ( content.Resolve( asset.File, image.Texture, UnityClass.Texture2D ) is not { } texture ) continue;
			var tint = material.Colors.GetValueOrDefault( hasBaseMap ? "_BaseColor" : "_TintColor", NVector4.One );
			var lit = content.Resolve( asset.File, material.Shader, UnityClass.Shader ) is { } shader &&
				content.ShaderName( shader ) is "Universal Render Pipeline/Particles/Lit" or "Universal Render Pipeline/Particles/Simple Lit";
			var blend = material.Floats.GetValueOrDefault( "_Blend" );
			var emission = material.Keywords.Contains( "_EMISSION" ) && material.Colors.TryGetValue( "_EmissionColor", out var emissive )
				? emissive : NVector4.Zero;
			var additive = material.Textures.ContainsKey( "_CandleSprite" ) || blend == 2 || material.Floats.GetValueOrDefault( "_DstBlend" ) == 1;
			if ( new NVector3( emission.X, emission.Y, emission.Z ).LengthSquared() > 0.05f )
			{
				tint = new NVector4( emission.X, emission.Y, emission.Z, tint.W );
				additive = true;
				lit = false;
			}
			var feather = material.Keywords.Contains( "_SOFTPARTICLES_ON" )
				? material.Floats.GetValueOrDefault( "_SoftParticlesFarFadeDistance", 0.3f ) : 0;
			return new( source, draw, texture, tint, additive, lit, feather );
		}
		return null;
	}
}

internal sealed partial class PhasmophobiaScene
{
	sealed partial class SceneBuilder
	{
		void BuildVisualEffects()
		{
			BuildFog();
			PrepareStreams();
			foreach ( var instance in particles.OrderByDescending( x => streams.ContainsKey( x.Source.Object ) ) )
			{
				var source = instance.Source;
				var world = scene.World( source.Object ).Matrix;
				if ( !NMatrix.Decompose( world, out var scale, out var rotation, out _ ) ) continue;
				var name = scene.Nodes[source.Object].Name;
				var trainSmoke = name is "Train Smoke" or "Train SubSmoke";
				var control = ControlFor( visualControls, source.Object );
				if ( trainSmoke && !control.IsValid() ) continue;
				var parent = AnimatedBone( source.Object )?.Object ??
					placedProps.GetValueOrDefault( objects.MovableOwner( source.Object ) ) ?? root;
				var obj = new GameObject( parent, false, name )
				{
					WorldPosition = UnityCoordinates.Position( NVector3.Transform( source.Shape.Offset, world ) ),
					WorldRotation = UnityCoordinates.Orientation( rotation * UnityCoordinates.Euler( source.Shape.Rotation ) )
				};
				var sink = name.StartsWith( "SinkParticles", StringComparison.Ordinal );
				var stove = control.IsValid() && source.Shape.Type == 10 &&
					name.StartsWith( "CampingStove Fire", StringComparison.Ordinal );
				var flameTint = instance.Tint;
				var fireflies = name.StartsWith( "FireFlies", StringComparison.OrdinalIgnoreCase );
				var flies = name.StartsWith( "Flies", StringComparison.OrdinalIgnoreCase );
				var native = obj.AddComponent<ParticleEffect>();
				var emitter = obj.AddComponent<MountedParticles>();
				emitter.Effect = native;
				if ( stopOnReveal.TryGetValue( source.Object, out var reveal ) ) reveal.StopEmitter = emitter;
				emitter.Control = control;
				if ( stove )
				{
					// Multi-burner fixtures can group the lights separately from the emitters.
					var light = scene.Lights.Values
						.Where( x => x.Kind == 2 && (scene.Parent( x.Object ) == source.Object ||
							(x.Enabled && ControlFor( visualControls, x.Object ) == control)) )
						.OrderBy( x => (scene.World( x.Object ).Matrix.Translation - world.Translation).LengthSquared() )
						.FirstOrDefault();
					var anchor = new GameObject( obj, true, "Flame light" );
					if ( light.Object != 0 )
						anchor.WorldPosition = UnityCoordinates.Position( scene.World( light.Object ).Matrix.Translation );
					var flame = anchor.AddComponent<PointLight>();
					flame.Radius = (light.Range > 0 ? light.Range : 0.76f) * UnityCoordinates.UnitsPerMeter;
					flame.LightColor = light.Range > 0 ? LightTint( light.Color ) : new Color( 1, 0.33f, 0 );
					// The usual one-metre attenuation clamp can exceed the entire
					// radius of a flame. Keep inverse-square falloff over its outer half.
					var clamp = Math.Clamp( flame.Radius * 0.5f / UnityCoordinates.UnitsPerMeter, 0.01f, 1 );
					var falloff = LocalLightScale / (clamp * clamp);
					flame.Attenuation = falloff;
					flame.Intensity = (light.Intensity > 0 ? light.Intensity : 0.88f) * falloff;
					flame.Shadows = light.Shadows;
					RegisterShadowPlane( flame, light );
					// Tanglewood reuses this emitter for its blue kitchen hob.
					if ( light.Color.Z > light.Color.X ) flameTint = light.Color;
					flame.Enabled = false;
					emitter.Flame = flame;
				}

				var sizeScale = instance.Texture.HasValue ? UnityCoordinates.UnitsPerMeter : 1;
				// Ambient billboards are built at unit scale. Restore Unity's
				// hierarchy (0), local (1) or shape-only (2) size convention.
				if ( instance.Texture.HasValue && !emitter.Control.IsValid() )
				{
					if ( source.ScalingMode == 0 ) sizeScale *= Math.Abs( scale.X );
					else if ( source.ScalingMode == 1 && scene.Placements.TryGetValue( source.Object, out var placement ) )
						sizeScale *= NVector3.TransformNormal( NVector3.UnitX, placement.Local ).Length();
				}
				var tint = ColorFrom( instance.Tint * source.Tint );
				native.Lifetime = ParticleValue( source.Lifetime );
				native.TimeScale = Math.Clamp( source.Speed, 0.05f, 5 );
				// A five-second warm-up can end before the first sparse emission.
				// Allow a full cycle for low-rate ambient systems only.
				var warmup = source.Rate.Max is > 0 and < 1 && source.Bursts.Length == 0 ? Math.Min( source.Duration, 30 ) : 5;
				native.PreWarm = !emitter.Control.IsValid() && source.Prewarm ? Math.Clamp( source.Lifetime.Max, 0, warmup ) : 0;
				native.MaxParticles = Math.Clamp( source.Limit, 1, 512 );
				native.LocalSpace = parent != root ? 1 : 0;
				native.ApplyShape = true;
				if ( emitter.Control.IsValid() && source.StartSize.Max >= 10 && instance.Texture.HasValue )
					sizeScale *= NVector3.Abs( scale ).X;
				native.InitialScale = ParticleValue( source.StartSize, sizeScale );
				native.Scale = source.Size is { } size ? ParticleValue( size, overLife: true ) : 1;
				native.ApplyRotation = true;
				native.InitialRoll = ParticleValue( source.StartRoll, -180 / MathF.PI );
				if ( source.Spin is { } spin ) native.Roll = ParticleValue( spin, -180 * source.Lifetime.Mean / MathF.PI, overLife: true );
				native.ApplyColor = true;
				// Gas Flame uses the material tint independently of the blue
				// start colour. Multiplying them leaves only green.
				native.Tint = stove ? new Color( flameTint.X * 2, flameTint.Y * 2, flameTint.Z * 2 ) : tint;
				if ( source.Color.Length != 0 && !stove )
				{
					native.Gradient = new ParticleGradient
					{
						Type = ParticleGradient.ValueType.Gradient,
						Evaluation = ParticleGradient.EvaluationType.Life,
						GradientA = new Gradient( source.Color.Select( key => new Gradient.ColorFrame( key.Time, ColorFrom( key.Value ) ) ).ToArray() )
					};
				}
				var velocity = UnityCoordinates.Position( source.Velocity );
				native.InitialVelocity = source.WorldVelocity ? velocity : UnityCoordinates.Orientation( rotation ) * velocity;
				native.Force = source.Gravity != 0;
				native.ForceDirection = Vector3.Down;
				native.ForceScale = source.Gravity * 9.81f * UnityCoordinates.UnitsPerMeter;

				emitter.Duration = Math.Clamp( source.Duration, 0.1f, 300 );
				emitter.Delay = source.Delay;
				emitter.Shape = source.Shape.Type;
				emitter.Extents = UnityCoordinates.Size( NVector3.Abs( scale * source.Shape.Scale ) ) / UnityCoordinates.UnitsPerMeter;
				if ( source.Shape.Type is 5 or 15 or 16 or 18 ) emitter.Extents *= UnityCoordinates.UnitsPerMeter;
				emitter.Radius = source.Shape.Radius * UnityCoordinates.UnitsPerMeter;
				emitter.Thickness = source.Shape.Thickness;
				emitter.ConeAngle = source.Shape.Angle;
				emitter.ConeLength = source.Shape.Length * UnityCoordinates.UnitsPerMeter;
				emitter.Rate = ParticleValue( source.Rate );
				emitter.Speed = ParticleValue( source.StartSpeed, UnityCoordinates.UnitsPerMeter );
				emitter.Bursts = source.Bursts.Select( burst => new MountedParticleBurst
				{
					Time = burst.Time, Count = ParticleValue( burst.Count ), Cycles = burst.Cycles,
					Interval = burst.Interval, Chance = burst.Chance
				} ).ToArray();
				emitter.NoiseFrequency = Math.Clamp( source.Frequency, 0.1f, 15 );
				// Unity's damping keeps displacement inversely proportional to frequency.
				var damping = source.Damping ? Math.Max( 1, emitter.NoiseFrequency ) : 1;
				var displacement = UnityCoordinates.Size( source.Turbulence );
				emitter.Turbulence = displacement / damping;
				// Stationary point emitters rely on noise for the whole flight path.
				if ( source.StartSpeed.Max == 0 && velocity.LengthSquared == 0 && source.Shape.Radius <= 0.001f &&
					source.Shape.Type is not (5 or 15 or 16 or 18) && source.Lifetime.Max > 1 )
					emitter.Wander = displacement - emitter.Turbulence;
				emitter.Octaves = source.Octaves;
				emitter.OctaveMultiplier = source.OctaveMultiplier;
				emitter.OctaveScale = source.OctaveScale;

				if ( instance.Texture is { } texture )
				{
					var draw = obj.AddComponent<ParticleSpriteRenderer>();
					draw.Additive = instance.Additive;
					draw.Lighting = instance.Lit;
					draw.DepthFeather = Math.Clamp( instance.DepthFeather * UnityCoordinates.UnitsPerMeter, 0, 40 );
					draw.SortMode = ParticleSpriteRenderer.ParticleSortMode.ByDistance;
					if ( instance.Draw.Mode == 2 ) draw.Alignment = ParticleSpriteRenderer.BillboardAlignment.Object;
					emitter.SpriteRenderer = draw;
					var sheet = source.Sheet;
					emitter.FramesPerSecond = sheet.FramesPerSecond;
					emitter.Frames = Enumerable.Range( sheet.FirstFrame, sheet.FrameCount )
						.Select( frame => $"mount://{host.Host.Ident}/{VfxTextureLoader.ResourcePath( texture, sheet, frame )}.vtex" ).ToArray();
				}
				else
				{
					var geometry = new UnityGeometry();
					PlaceRenderer( instance.Draw.Renderer, instance.Draw.Mesh, NMatrix.Identity, geometry, useLocalTransform: true );
					if ( !geometry.HasGeometry )
					{
						obj.Destroy();
						continue;
					}
					var model = geometry.Build( $"{host.ResourcePrefix}/particles_{source.Object}.vmdl" );
					host.models.Add( model );
					obj.AddComponent<ParticleModelRenderer>().Choices = [model];
				}
				if ( trainSmoke )
				{
					// Release the plume into world space at the moving chimney.
					// Both nested systems use local scaling for size and velocity.
					native.LocalSpace = 0;
					var local = scene.Placements[source.Object].Local;
					var factor = NVector3.TransformNormal( NVector3.UnitX, local ).Length();
					native.InitialScale = ParticleValue( source.StartSize, UnityCoordinates.UnitsPerMeter * factor );
					native.InitialVelocity = UnityCoordinates.Orientation( rotation ) * velocity * factor;
					emitter.Turbulence *= factor;
				}
				if ( (fireflies || flies) && emitter.SpriteRenderer.IsValid() )
				{
					// Fly2 has substantial transparent padding. Keep the wing animation
					// visible at the original swarm positions and let the glowing variant
					// emit independently of the dark insect texture.
					emitter.SpriteRenderer.DepthFeather = 0.15f;
					emitter.SpriteRenderer.Additive = fireflies;
					native.InitialScale = ParticleValue( source.StartSize, sizeScale * (fireflies ? 2.4f : 1.4f) );
					native.Tint = fireflies ? new Color( instance.Tint.X * 4, instance.Tint.Y * 4, instance.Tint.Z * 4 ) : new Color( 0.18f, 0.15f, 0.12f );
					if ( fireflies ) AddFireflyLights( obj, source, native );
				}
				if ( sink && streams.TryGetValue( source.Object, out var tap ) )
				{
					obj.WorldPosition = tap.Start;
					var speed = TapSpeed( source ) * UnityCoordinates.UnitsPerMeter;
					native.InitialVelocity = Vector3.Down * speed;
					// Scripts initialize the zero-size water sprite. Use the nozzle
					// footprint and span successive emissions along the flow.
					var width = source.Shape.Radius * Math.Max( source.Shape.Scale.X, source.Shape.Scale.Z ) * UnityCoordinates.UnitsPerMeter;
					native.InitialScale = source.StartSize.Max > 0 ? native.InitialScale : Math.Max( 0.1f, width * 2 );
					native.Scale = 1;
					native.Gradient = Color.White;
					native.Lifetime = tap.Duration;
					native.Tint = new Color( 0.72f, 0.84f, 0.93f, 0.9f );
					emitter.Speed = 0;
					if ( emitter.SpriteRenderer.IsValid() )
					{
						emitter.SpriteRenderer.FaceVelocity = true;
						emitter.SpriteRenderer.StretchTime = 1 / Math.Max( 1, source.Rate.Mean );
						emitter.SpriteRenderer.Additive = false;
						emitter.SpriteRenderer.DepthFeather = 0.08f;
					}
					var stream = taps[source.Object] = obj.AddComponent<MountedTapStream>();
					stream.Control = control;
					stream.Spray = native;
					stream.Speed = speed;
				}
				else if ( streams.TryGetValue( source.Object, out var flow ) )
				{
					obj.WorldPosition = flow.Start;
					obj.WorldRotation = Rotation.LookAt( flow.Direction );
					// Keep the original Rain_c spray and size-over-life curve.
					native.InitialScale = ParticleValue( source.StartSize, UnityCoordinates.UnitsPerMeter * 0.48f );
					if ( emitter.SpriteRenderer.IsValid() ) emitter.SpriteRenderer.FaceVelocity = true;
					emitter.Radius = flow.Radius * UnityCoordinates.UnitsPerMeter;
					native.Lifetime = flow.Duration;
				}
				if ( impacts.TryGetValue( scene.Parent( source.Object ), out var impact ) )
				{
					obj.WorldPosition = impact;
					if ( taps.TryGetValue( scene.Parent( source.Object ), out var stream ) )
						stream.Splashes = [..stream.Splashes, obj];
					if ( obj.Name == "Splash" && stream.IsValid() )
					{
						// Unity triggers this zero-rate child at particle collisions.
						// Emit at the moving waterline while the tap is running.
						emitter.Control = stream.Control;
						emitter.Bursts = [];
						emitter.Rate = 28;
						emitter.Shape = 4;
						emitter.Extents = Vector3.One;
						emitter.ConeAngle = 52;
						emitter.Radius = 0.16f;
						emitter.Speed = new ParticleFloat( 6, 13 );
						obj.WorldRotation = Rotation.LookAt( Vector3.Up, Vector3.Forward );
						native.InitialVelocity = Vector3.Zero;
						native.Force = true;
						native.ForceDirection = Vector3.Down;
						native.ForceScale = 95;
						native.Lifetime = new ParticleFloat( 0.1f, 0.23f );
						native.InitialScale = new ParticleFloat( 0.2f, 0.48f );
						native.Tint = new Color( 0.8f, 0.89f, 0.93f, 0.76f );
						if ( emitter.SpriteRenderer.IsValid() ) emitter.SpriteRenderer.DepthFeather = 0.025f;
					}
					if ( obj.Name == "Ripple" )
					{
						native.InitialScale = 3;
						emitter.Rate = 3;
					}
					if ( obj.Name == "Shower splashes" ) emitter.Radius = 8;
				}
				BindWeather( obj, instance.WeatherMask );
			}
			BuildBasins();
		}

		void AddFireflyLights( GameObject obj, UnityParticles.Source source, ParticleEffect effect )
		{
			// The disabled child is Unity's light template. The particle renderer
			// pools lights, moves them with each insect and releases them on death.
			var lamp = scene.Lights.Values.FirstOrDefault( x => scene.Parent( x.Object ) == source.Object && x.Kind == 2 );
			if ( lamp.Range <= 0 || lamp.Intensity <= 0 ) return;
			var lights = obj.AddComponent<ParticleLightRenderer>();
			lights.CastShadows = false;
			lights.Ratio = 1;
			lights.MaximumLights = 12;
			lights.Scale = lamp.Range / Math.Max( 0.001f, source.StartSize.Mean * 2.4f );
			// The native renderer multiplies light colour by the pulse and
			// the sprite tint. Compensate for the much dimmer peak in s&box.
			lights.Brightness = lamp.Intensity * 12;
			lights.Attenuation = 0;
			lights.UseParticleColor = false;
			ParticleGradient Pulse( Color color ) => new()
			{
				Type = ParticleGradient.ValueType.Gradient,
				Evaluation = ParticleGradient.EvaluationType.Life,
				GradientA = new Gradient( new Gradient.ColorFrame( 0, color.WithAlpha( 0 ) ),
					new Gradient.ColorFrame( 0.4f, color ), new Gradient.ColorFrame( 0.55f, color ),
					new Gradient.ColorFrame( 1, color.WithAlpha( 0 ) ) )
			};
			lights.LightColor = Pulse( LightTint( lamp.Color ) );
			effect.Gradient = Pulse( Color.White );
		}

		void BuildFog()
		{
			UnityFog.Profile? horizon = null;
			var horizonMask = 0;
			foreach ( var (id, volume) in scene.Behaviours )
			{
				if ( volume.Type != "VolumetricFog" || !scene.World( volume.Object ).Active ) continue;
				try
				{
					if ( UnityFog.ReadProfile( Content, scene, volume ) is not { } profile ) continue;
					var mask = scene.WeatherEvents.Mask( id, true );
					BuildLocalFog( volume.Object, profile, mask );
					if ( profile.HasDistantFog && profile.DistantDensity > 0 )
					{
						horizon ??= profile;
						if ( profile == horizon ) horizonMask |= mask;
					}
				}
				catch ( Exception error ) when ( error is IOException or InvalidDataException )
				{
					Log.Warning( $"Could not read the Phasmophobia fog profile. {error.Message}" );
				}
			}

			if ( horizon is { } distant )
			{
				var fog = AddFog( distant.DistantColor );
				// Start blending before the far edge of the finite local fog volume,
				// especially across open shoreline and parking lots.
				fog.StartDistance = Math.Max( 0, distant.DistantStart ) * UnityCoordinates.UnitsPerMeter * 0.65f;
				// Convert the separate exponential horizon pass to native distance fog.
				var distance = distant.DistantStart > 0 ? distant.DistantStart : 60;
				fog.AttenuationDistance = distance * UnityCoordinates.UnitsPerMeter / Math.Clamp( distant.DistantDensity, 0.05f, 2 );
				if ( weather.IsValid() ) weather.HorizonMask = horizonMask;
				return;
			}

			var input = scene.DistanceFog;
			if ( !input.Enabled ) return;
			if ( input.Mode == 1 && input.End > input.Start )
			{
				var fog = AddFog( input.Color );
				fog.Mode = FogMode.Distance;
				fog.DistanceRange = new( input.Start * UnityCoordinates.UnitsPerMeter, input.End * UnityCoordinates.UnitsPerMeter );
			}
			else if ( input.Mode is 2 or 3 && float.IsFinite( input.Density ) && input.Density > 0 )
			{
				var fog = AddFog( input.Color );
				fog.AttenuationDistance = UnityCoordinates.UnitsPerMeter / input.Density;
			}
		}

		Fog AddFog( NVector4 color )
		{
			var layer = new GameObject( root, true, "Distance fog" ).AddComponent<PostProcessVolume>();
			layer.SceneVolume = new SceneVolume { Type = SceneVolume.VolumeTypes.Infinite };
			var fog = layer.GameObject.AddComponent<Fog>();
			fog.Mode = FogMode.Exponential;
			fog.ColorSource = FogColorSource.Constant;
			fog.Color = ColorFrom( color );
			fog.SunLightingEnabled = false;
			// At sky depth the default distance fog completely hides the celestial
			// layer. Keep the full attenuation on geometry and a light haze on the sky.
			fog.SkyAffect = 0.1f;
			if ( weather.IsValid() ) weather.DistanceFog = fog;
			return fog;
		}

		static Color ColorFrom( NVector4 value ) => new( value.X, value.Y, value.Z, value.W );

		static ParticleFloat ParticleValue( UnityParticles.Range value, float multiplier = 1, bool overLife = false )
		{
			if ( overLife && value.Keys is { Length: > 0 } )
			{
				return new ParticleFloat
				{
					Type = ParticleFloat.ValueType.Curve,
					Evaluation = ParticleFloat.EvaluationType.Life,
					CurveA = new Curve( value.Keys.Select( key => new Curve.Frame( key.Time, key.Value * multiplier,
						-key.InSlope * multiplier, key.OutSlope * multiplier ) ).ToArray() )
				};
			}
			return value.Min == value.Max ? value.Min * multiplier
				: new ParticleFloat( Math.Min( value.Min * multiplier, value.Max * multiplier ),
					Math.Max( value.Min * multiplier, value.Max * multiplier ) );
		}
	}
}
