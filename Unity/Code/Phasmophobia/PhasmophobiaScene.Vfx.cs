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

	void RegisterVisualEffects( MountContext context, int index, UnityScene scene )
	{
		var effects = PhasmophobiaParticles.Read( Content, scene, Controls( index ).Values, message => Log.Warning( message ) ).ToArray();
		mapParticles[index] = effects;
		foreach ( var visual in effects )
		{
			if ( visual.Texture is not { } texture ) continue;
			var sheet = visual.Source.Sheet;
			var data = new Lazy<TextureAsset>( () => TextureAsset.Read( texture ) );
			for ( var frame = sheet.FirstFrame; frame < sheet.FirstFrame + sheet.FrameCount; frame++ )
			{
				var path = VfxTextureLoader.ResourcePath( texture, sheet, frame );
				if ( registeredVfxTextures.Add( path ) )
					context.Add( ResourceType.Texture, path, new VfxTextureLoader( data, sheet, frame ) );
			}
		}
	}

	internal PhasmophobiaParticles[] MapParticles( int index ) => mapParticles.GetValueOrDefault( index ) ?? [];
}

internal sealed record PhasmophobiaParticles( UnityParticles.Source Source, UnityScene.ParticleRenderer Draw,
	Asset? Texture, NVector4 Tint, bool Additive, bool Lit, float DepthFeather )
{
	internal static IEnumerable<PhasmophobiaParticles> Read( Workspace content, UnityScene scene, IEnumerable<PhasmophobiaEffect> controls, Action<string> warn )
	{
		var objects = new PhasmophobiaObjects( scene );
		var targets = controls.SelectMany( x => x.Visuals ).ToHashSet();
		using var reader = scene.File.Open();
		foreach ( var entry in scene.ParticleSystems )
		{
			reader.At( entry );
			var owner = reader.Reference().Id;
			var controlled = false;
			for ( var id = owner; id != 0; id = scene.Parent( id ) )
				if ( targets.Contains( id ) ) { controlled = true; break; }
			if ( (!controlled && !scene.World( owner ).Active) || objects.Role( owner ) != ObjectRole.World ||
				!scene.ParticleRenderers.TryGetValue( owner, out var draw ) || !draw.Renderer.Enabled ) continue;

			PhasmophobiaParticles effect;
			try
			{
				reader.At( entry );
				var source = UnityParticles.Read( reader.Bytes( entry.Size ), controlled );
				if ( source is null ) continue;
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
			yield return effect;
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
			var blend = material.Floats.GetValueOrDefault( "_Blend" );
			var emission = material.Keywords.Contains( "_EMISSION" ) && material.Colors.TryGetValue( "_EmissionColor", out var emissive )
				? emissive : NVector4.Zero;
			var additive = material.Textures.ContainsKey( "_CandleSprite" ) || blend == 2 || material.Floats.GetValueOrDefault( "_DstBlend" ) == 1;
			if ( new NVector3( emission.X, emission.Y, emission.Z ).LengthSquared() > 0.05f )
			{
				tint = new NVector4( emission.X, emission.Y, emission.Z, tint.W );
				additive = true;
			}
			var feather = material.Keywords.Contains( "_SOFTPARTICLES_ON" )
				? material.Floats.GetValueOrDefault( "_SoftParticlesFarFadeDistance", 0.3f ) : 0;
			return new( source, draw, texture, tint, additive, false, feather );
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
			foreach ( var instance in particles )
			{
				var source = instance.Source;
				var world = scene.World( source.Object ).Matrix;
				if ( !NMatrix.Decompose( world, out var scale, out var rotation, out _ ) ) continue;
				var parent = placedProps.GetValueOrDefault( objects.MovableOwner( source.Object ) ) ?? root;
				var obj = new GameObject( parent, false, scene.Nodes[source.Object].Name )
				{
					WorldPosition = UnityCoordinates.Position( NVector3.Transform( source.Shape.Offset, world ) ),
					WorldRotation = UnityCoordinates.Orientation( rotation * UnityCoordinates.Euler( source.Shape.Rotation ) )
				};
				var native = obj.AddComponent<ParticleEffect>();
				var emitter = obj.AddComponent<MountedParticles>();
				emitter.Effect = native;
				emitter.Control = ControlFor( visualControls, source.Object );
				if ( emitter.Control.IsValid() && scene.Nodes[source.Object].Name == "CampingStove Fire" )
				{
					var flame = obj.AddComponent<PointLight>();
					flame.Radius = 45;
					flame.LightColor = new Color( 1, 0.52f, 0.22f );
					flame.Intensity = 0.3f;
					flame.Enabled = false;
					emitter.Flame = flame;
				}

				var sizeScale = instance.Texture.HasValue ? UnityCoordinates.UnitsPerMeter : 1;
				var tint = ColorFrom( instance.Tint * source.Tint );
				native.Lifetime = ParticleValue( source.Lifetime );
				native.TimeScale = Math.Clamp( source.Speed, 0.05f, 5 );
				native.PreWarm = !emitter.Control.IsValid() && source.Prewarm ? Math.Clamp( source.Lifetime.Max, 0, 5 ) : 0;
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
				native.Tint = tint;
				if ( source.Color.Length != 0 )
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
				emitter.Turbulence = UnityCoordinates.Size( source.Turbulence ) * 1.5f;
				emitter.NoiseFrequency = Math.Clamp( source.Frequency, 0.1f, 5 );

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
				if ( streams.TryGetValue( source.Object, out var flow ) )
				{
					obj.WorldPosition = flow.Start;
					if ( source.Shape.Type != -1 ) obj.WorldRotation = Rotation.LookAt( flow.Direction );
					var shower = source.Shape.Type != -1;
					AddWaterTrails( obj, shower, flow.Duration );
					if ( shower )
					{
						// Keep the original Rain_c spray and size-over-life curve.
						emitter.Rate = ParticleValue( source.Rate, 1.5f );
						native.InitialScale = ParticleValue( source.StartSize, UnityCoordinates.UnitsPerMeter * 0.48f );
						emitter.SpriteRenderer.FaceVelocity = true;
					}
					else
					{
						emitter.SpriteRenderer.Enabled = false;
						native.InitialVelocity = Vector3.Down * (2 * UnityCoordinates.UnitsPerMeter);
					}
					emitter.Radius = flow.Radius * UnityCoordinates.UnitsPerMeter;
					native.Lifetime = flow.Duration;
				}
				if ( impacts.TryGetValue( scene.Parent( source.Object ), out var impact ) )
				{
					obj.WorldPosition = impact;
					if ( obj.Name == "Ripple" ) native.InitialScale = 3;
					if ( obj.Name == "Shower splashes" ) emitter.Radius = 8;
				}
				obj.Enabled = true;
			}
		}

		void BuildFog()
		{
			UnityFog.Profile? horizon = null;
			foreach ( var volume in scene.Behaviours.Values )
			{
				if ( volume.Type != "VolumetricFog" || !scene.World( volume.Object ).Active ) continue;
				try
				{
					if ( UnityFog.ReadProfile( Content, scene, volume ) is not { } profile ) continue;
					BuildLocalFog( volume.Object, profile );
					if ( profile.HasDistantFog && profile.DistantDensity > 0 ) horizon ??= profile;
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
				fog.AttenuationDistance = 60 * UnityCoordinates.UnitsPerMeter / Math.Clamp( distant.DistantDensity, 0.05f, 2 );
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
