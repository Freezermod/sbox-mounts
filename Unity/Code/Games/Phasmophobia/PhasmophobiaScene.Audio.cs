using Sandbox;
using Sandbox.Mounting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityMount.Formats;
using UnityMount.Resources;
using NVector3 = System.Numerics.Vector3;

namespace UnityMount.Phasmophobia;

public sealed partial class PhasmophobiaMount
{
	readonly HashSet<string> registeredAudio = [];

	void RegisterAudio( MountContext context, UnityScene scene )
	{
		var objects = new PhasmophobiaObjects( scene );
		foreach ( var clips in scene.CallBells.Values.Concat( scene.FlushControls.Values ) )
		foreach ( var clip in clips ) RegisterClip( context, scene.File, clip, false );
		foreach ( var clips in scene.NeonClicks.Values )
		foreach ( var clip in clips.On.Concat( clips.Off ) ) RegisterClip( context, scene.File, clip, false );
		foreach ( var loop in scene.WeatherEvents.Loops.Values )
			RegisterClip( context, scene.File, loop.Clip, true );
		foreach ( var (id, audio) in scene.AudioSources )
			if ( PhasmophobiaScene.AmbientMask( scene, objects, id, audio ) != 0 )
				RegisterClip( context, scene.File, audio.Clip, true );

		foreach ( var behaviour in scene.Behaviours.Values )
		{
			if ( behaviour.Type == "LightSource" )
			{
				// A switch can power up a fixture that starts inactive.
				var clip = UnityAudio.FixtureClip( behaviour.Data );
				if ( clip.Id != 0 ) RegisterClip( context, scene.File, clip, true );
				continue;
			}
			if ( scene.WeatherEvents.Hierarchy( behaviour.Object ) == 0 || objects.Role( behaviour.Object ) != ObjectRole.World ) continue;
			try
			{
				switch ( behaviour.Type )
				{
					case "LightSwitch":
						using ( var reader = UnityAudio.Payload( behaviour.Data ) )
						{
							var audio = UnityAudio.ReadSwitch( reader );
							foreach ( var clip in audio.Toggle.Concat( audio.On ).Concat( audio.Off ) ) RegisterClip( context, scene.File, clip, false );
						}
						break;
					case "SlideDoor":
					case "Drawer":
					case "HingeDoor":
					case "ClothDoor":
						var door = UnityAudio.ReadDoor( behaviour );
						foreach ( var clip in door.Open.Concat( door.Close ) ) RegisterClip( context, scene.File, clip, false );
						if ( door.LoopSource.File == 0 && scene.AudioSources.TryGetValue( door.LoopSource.Id, out var moving ) )
							RegisterClip( context, scene.File, moving.Clip, true );
						break;
					case "PlayOneshotAudioByTime":
						if ( UnityAudio.ReadSpot( scene, behaviour.Data ) is { } spot )
							foreach ( var clip in spot.Clips ) RegisterClip( context, scene.File, clip, false );
						break;
					case "HouseAmbientSoundController":
						if ( UnityAudio.ReadRegion( behaviour.Data ) is { } region )
							foreach ( var clip in region.Clips ) RegisterClip( context, scene.File, clip, false );
						break;
				}
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				Log.Warning( $"Could not read Phasmophobia {behaviour.Type} audio references. {error.Message}" );
			}
		}
	}

	void RegisterClip( MountContext context, SerializedFile source, ObjectRef reference, bool loop )
	{
		if ( Content.Resolve( source, reference, UnityClass.AudioClip ) is not { } clip ) return;
		RegisterSound( context, clip, loop );
	}

	void RegisterSound( MountContext context, Asset clip, bool loop )
	{
		var path = AudioLoader.ResourcePath( clip, loop );
		if ( registeredAudio.Add( path ) )
			context.Add( ResourceType.Sound, path, new AudioLoader( clip, loop ) );
	}
}

internal sealed partial class PhasmophobiaScene
{
	internal static int AmbientMask( UnityScene scene, PhasmophobiaObjects objects, long id, UnityAudio.Source audio )
	{
		if ( !audio.Loop || audio.Clip.Id == 0 || objects.Role( audio.Object ) != ObjectRole.World ) return 0;
		var mask = scene.WeatherEvents.Mask( id, audio.Autoplay ) & scene.WeatherEvents.Hierarchy( audio.Object );
		if ( !objects.IsWindowRain( audio.Object ) ) return mask;
		return mask == UnityWeatherEvents.All ? 0 : mask & ~UnityWeather.DefaultMask;
	}

	sealed partial class SceneBuilder
	{
		readonly HashSet<long> doorLoopSources = [];

		string AudioPath( ObjectRef reference, bool loop = false ) =>
			Content.Resolve( scene.File, reference, UnityClass.AudioClip ) is { } clip
				? $"mount://{host.Host.Ident}/{AudioLoader.ResourcePath( clip, loop )}.vsnd" : null;

		string[] AudioPaths( IEnumerable<ObjectRef> references ) =>
			references.Select( reference => AudioPath( reference ) ).Where( path => path is not null ).Distinct().ToArray();

		UnityAudio.Door ReadDoorAudio( UnityScene.Behaviour behaviour )
		{
			try
			{
				var audio = UnityAudio.ReadDoor( behaviour );
				if ( audio.LoopSource.File == 0 && audio.LoopSource.Id != 0 ) doorLoopSources.Add( audio.LoopSource.Id );
				return audio;
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				return new( [], [], 0, default );
			}
		}

		MountedMovementSound DoorMovementSound( GameObject obj, ObjectRef reference )
		{
			if ( reference.File != 0 || !scene.AudioSources.TryGetValue( reference.Id, out var input ) ||
				AudioPath( input.Clip, true ) is not { } sample ) return null;
			var movement = obj.AddComponent<MountedMovementSound>();
			movement.Sample = sample;
			movement.Volume = input.Volume;
			movement.Pitch = input.Pitch;
			movement.Distance = Math.Max( 1, input.MaxDistance * UnityCoordinates.UnitsPerMeter );
			movement.MinimumDistance = Math.Clamp( input.MinDistance * UnityCoordinates.UnitsPerMeter, 0, movement.Distance );
			movement.Blend = input.Blend;
			if ( SourceCurve( input ) is { } curve )
			{
				movement.Falloff = curve;
				movement.UseCurve = true;
			}
			return movement;
		}

		readonly Dictionary<long, (ObjectRef Clip, MountedLight Power, float Volume)> fixtureAudio = [];

		void ConnectFixtureAudio( long source, MountedLight power )
		{
			var data = scene.Behaviours[source].Data;
			var clip = UnityAudio.FixtureClip( data );
			if ( clip.Id == 0 ) return;

			using var reader = UnityAudio.Payload( data );
			reader.Skip( 36 ); // Light, animator and effect
			var noise = reader.Reference();
			if ( noise.File != 0 || !scene.Behaviours.TryGetValue( noise.Id, out var emitter ) ||
				emitter.Type != "Noise" || emitter.Data.Length < 32 ) return;

			using var settings = UnityAudio.Payload( emitter.Data );
			var audio = settings.Reference();
			settings.Skip( 16 );
			var volume = settings.ReadSingle();
			if ( audio.File == 0 && audio.Id != 0 && float.IsFinite( volume ) && volume > 0 )
				fixtureAudio[audio.Id] = (clip, power, volume);
		}

		readonly Dictionary<ObjectRef, int> channels = [];
		MountedAmbience ambience;

		void BuildMixer()
		{
			if ( Application.IsHeadless ) return;
			try
			{
				if ( UnityMixer.Read( Content, scene ) is not { } mixer ) return;
				ambience = root.AddComponent<MountedAmbience>();
				ambience.Outside = mixer.Outside;
				ambience.Snapshots = mixer.Snapshots;
				foreach ( var zone in scene.ReverbZones )
				{
					var (world, active) = scene.World( zone.Object );
					if ( !active ) continue;
					var room = scene.Parent( zone.Object );
					while ( room != 0 && !mixer.Rooms.ContainsKey( room ) ) room = scene.Parent( room );
					ambience.Reverbs.Add( new()
					{
						Center = UnityCoordinates.Position( world.Translation ),
						Snapshot = mixer.Rooms.GetValueOrDefault( room, -1 ),
						Inner = zone.Inner * UnityCoordinates.UnitsPerMeter,
						Outer = zone.Outer * UnityCoordinates.UnitsPerMeter,
						Send = zone.Send
					} );
				}
				foreach ( var (box, snapshot, priority) in mixer.Zones )
				{
					var world = scene.World( box.Object ).Matrix;
					if ( !System.Numerics.Matrix4x4.Decompose( world, out var scale, out _, out _ ) ) continue;
					ambience.Zones.Add( new()
					{
						Center = UnityCoordinates.Position( NVector3.Transform( box.Center, world ) ),
						HalfSize = UnityCoordinates.Size( box.Size * NVector3.Abs( scale ) ) * 0.5f,
						Rotation = UnityCoordinates.Orientation( scene.WorldRotation( box.Object ) ),
						Snapshot = snapshot,
						Priority = priority
					} );
				}
				foreach ( var (reference, bus) in mixer.Channels )
				{
					channels[reference] = ambience.Buses.Count;
					ambience.Buses.Add( new() { Name = bus.Name, Gain = bus.Gain, Cutoff = bus.Cutoff } );
				}
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				Log.Warning( $"Could not import Phasmophobia ambience mixer. {error.Message}" );
			}
		}

		void Route( MountedAmbientLoop loop, UnityAudio.Source input )
		{
			if ( !channels.TryGetValue( input.Mixer, out var channel ) ) return;
			loop.Ambience = ambience;
			loop.Channel = channel;
		}

		void BuildAudio()
		{
			BuildMixer();
			if ( weather.IsValid() )
			{
				foreach ( var (channel, source) in scene.WeatherEvents.Loops )
				{
					if ( AudioPath( source.Clip, loop: true ) is not { } sample ) continue;
					var obj = new GameObject( root, false, scene.Nodes[source.Object].Name );
					var loop = obj.AddComponent<MountedAmbientLoop>();
					loop.Sample = sample;
					Route( loop, source );
					loop.Pitch = source.Pitch;
					loop.WeatherControlled = true;
					weather.Loops[channel] = loop;
				}
			}

			var interactionLoops = controls.Keys.Select( id => host.Effects[id].LoopSource ).ToHashSet();
			foreach ( var (id, input) in scene.AudioSources )
			{
				var controlled = fixtureAudio.TryGetValue( id, out var fixture );
				var mask = controlled ? UnityWeatherEvents.All : AmbientMask( scene, objects, id, input );
				if ( mask == 0 || (!controlled && (doorLoopSources.Contains( id ) || interactionLoops.Contains( id ))) ) continue;
				if ( AudioPath( controlled ? fixture.Clip : input.Clip, loop: true ) is not { } sample ) continue;

				var obj = new GameObject( root, false, scene.Nodes[input.Object].Name )
				{
					LocalPosition = UnityCoordinates.Position( scene.World( input.Object ).Matrix.Translation )
				};
				var ambient = obj.AddComponent<MountedAmbientLoop>();
				ambient.Sample = sample;
				Route( ambient, input );
				ambient.WeatherControlled = mask != UnityWeatherEvents.All;
				ambient.Power = fixture.Power;
				ambient.Volume = controlled ? fixture.Volume : input.Volume;
				ambient.Pitch = input.Pitch;
				ambient.Blend = input.Blend;
				ambient.Distance = Math.Max( 1, input.MaxDistance * UnityCoordinates.UnitsPerMeter );
				ambient.MinimumDistance = Math.Clamp( input.MinDistance * UnityCoordinates.UnitsPerMeter, 0, ambient.Distance );
				if ( fountains.TryGetValue( input.Object, out var water ) )
				{
					ambient.Fountain = water;
					ambient.Breaker = breakers.Keys.Select( key => controls.GetValueOrDefault( key ) ).FirstOrDefault( x => x.IsValid() );
					// The source pivot sits in the solid basin. Put the sound at
					// the top of the water and keep full gain across the basin.
					var bounds = water.Model.Bounds;
					obj.LocalPosition = obj.LocalPosition.WithZ( Math.Max( obj.LocalPosition.z, bounds.Maxs.z ) );
					ambient.Volume = Math.Min( 1, ambient.Volume * 2.5f );
					ambient.MinimumDistance = Math.Max( ambient.MinimumDistance, bounds.Size.WithZ( 0 ).Length );
					ambient.Distance = Math.Max( ambient.Distance, ambient.MinimumDistance * 2 );
					ambient.Falloff = LinearFalloff( ambient.MinimumDistance / ambient.Distance );
					ambient.UseCurve = true;
				}
				else if ( oceanElevation is { } seaLevel && scene.Nodes[input.Object].Name.StartsWith( "Ocean Loop", StringComparison.OrdinalIgnoreCase ) )
					ConfigureSurf( obj, ambient, input.Volume, seaLevel );
				else if ( SourceCurve( input ) is { } curve )
				{
					ambient.Falloff = curve;
					ambient.UseCurve = true;
				}
				BindWeather( obj, mask );
			}

			foreach ( var behaviour in scene.Behaviours.Values )
			{
				if ( behaviour.Type is not ("HouseAmbientSoundController" or "PlayOneshotAudioByTime") || scene.WeatherEvents.Hierarchy( behaviour.Object ) == 0 ||
					objects.Role( behaviour.Object ) != ObjectRole.World ) continue;
				try
				{
					if ( behaviour.Type == "PlayOneshotAudioByTime" )
					{
						if ( UnityAudio.ReadSpot( scene, behaviour.Data ) is { } spot ) BuildAmbientSpot( behaviour.Object, spot );
					}
					else if ( UnityAudio.ReadRegion( behaviour.Data ) is { } region ) BuildAmbientRegion( behaviour.Object, region );
				}
				catch ( Exception error ) when ( error is IOException or InvalidDataException )
				{
					Log.Warning( $"Could not read a Phasmophobia ambient sound volume. {error.Message}" );
				}
			}
		}

		static Curve? SourceCurve( UnityAudio.Source input )
		{
			if ( input.Rolloff == 1 && input.MaxDistance > input.MinDistance )
				return LinearFalloff( input.MinDistance / input.MaxDistance );
			if ( input.Rolloff != 2 || input.Attenuation.Length < 2 ) return null;
			var frames = input.Attenuation
				.Where( key => float.IsFinite( key.Time ) && float.IsFinite( key.Value ) &&
					float.IsFinite( key.InSlope ) && float.IsFinite( key.OutSlope ) )
				.Select( key => new Curve.Frame( key.Time, Math.Clamp( key.Value, 0, 1 ), -key.InSlope, key.OutSlope ) )
				.ToArray();
			return frames.Length > 1 ? new Curve( frames ) : null;
		}

		static Curve LinearFalloff( float inner ) => new(
			new Curve.Frame( inner, 1 ) { Mode = Curve.HandleMode.Linear },
			new Curve.Frame( 1, 0 ) { Mode = Curve.HandleMode.Linear } );

		void BuildAmbientSpot( long owner, UnityAudio.AmbientSpot input )
		{
			var samples = AudioPaths( input.Clips );
			if ( samples.Length == 0 ) return;
			var source = input.Source;
			// The noise cube starts inactive. Its timer lives on the active parent.
			var obj = new GameObject( root, false, scene.Nodes[owner].Name )
			{
				LocalPosition = UnityCoordinates.Position( scene.World( source.Object ).Matrix.Translation )
			};
			var spot = obj.AddComponent<MountedAmbientRegion>();
			spot.Samples = samples;
			spot.EnvironmentSamples = AudioPaths( input.Clips.Where( clip => !StagedNoise( clip ) ) );
			spot.MinimumInterval = input.MinInterval;
			spot.MaximumInterval = input.MaxInterval;
			spot.Volume = source.Volume;
			spot.Pitch = source.Pitch;
			spot.Blend = source.Blend;
			spot.Distance = Math.Max( 1, source.MaxDistance * UnityCoordinates.UnitsPerMeter );
			spot.MinimumDistance = Math.Clamp( source.MinDistance * UnityCoordinates.UnitsPerMeter, 0, spot.Distance );
			if ( SourceCurve( source ) is { } curve )
			{
				spot.Falloff = curve;
				spot.UseCurve = true;
			}
			BindWeather( obj, scene.WeatherEvents.Hierarchy( owner ) );
		}

		static void ConfigureSurf( GameObject obj, MountedAmbientLoop ambient, float sourceVolume, float seaLevel )
		{
			// The Phasmophobia ocean emitters use a 20 m curve and very low gain.
			// Match a shore ambience in s&box over the walkable cliffs and cove.
			obj.LocalPosition = obj.LocalPosition.WithZ( Math.Max( obj.LocalPosition.z, seaLevel ) );
			ambient.PreserveVolume = true;
			ambient.Volume = Math.Min( 0.2f, sourceVolume * 8 );
			ambient.Distance *= 7;
			ambient.UseCurve = true;
			ambient.Falloff = new Curve(
				new Curve.Frame( 0.2f, 1 ) { Mode = Curve.HandleMode.Linear },
				new Curve.Frame( 0.55f, 0.4f ) { Mode = Curve.HandleMode.Linear },
				new Curve.Frame( 1, 0 ) { Mode = Curve.HandleMode.Linear } );
		}

		// HouseAmbientSoundController mixes wildlife with staged movement,
		// voices and impacts. Keep the original banks registered for opt-in use.
		bool StagedNoise( ObjectRef clip )
		{
			if ( Content.Resolve( scene.File, clip, UnityClass.AudioClip ) is not { } asset ) return false;
			using var reader = asset.Open();
			var name = reader.Text().ToLowerInvariant();
			return name.StartsWith( "step" ) || name.Contains( "footstep" ) || name.Contains( "creak" ) ||
				(name.Contains( "bush" ) && name.Contains( "rustl" )) ||
				name.StartsWith( "impact" ) || name.StartsWith( "break_" ) || name.StartsWith( "talking " ) ||
				name.StartsWith( "squeak_metal_hinge" ) || name.StartsWith( "metal-pipe-" ) ||
				name.Contains( "_knock_" ) || name.Contains( "bangy_" ) || name.Contains( "scratchy_" ) ||
				name.Contains( "_wooden_rooms_" ) || name.Contains( "_groan_" );
		}

		void BuildAmbientRegion( long owner, UnityAudio.Region input )
		{
			var samples = AudioPaths( input.Clips );
			if ( samples.Length == 0 || !scene.BoxColliders.TryGetValue( input.Box.Id, out var box ) ||
				scene.WeatherEvents.Hierarchy( box.Object ) == 0 ) return;

			var world = scene.World( box.Object ).Matrix;
			if ( !System.Numerics.Matrix4x4.Decompose( world, out var scale, out var rotation, out _ ) ) return;
			var obj = new GameObject( root, false, scene.Nodes[owner].Name )
			{
				LocalPosition = UnityCoordinates.Position( NVector3.Transform( box.Center, world ) ),
				LocalRotation = UnityCoordinates.Orientation( rotation )
			};
			var region = obj.AddComponent<MountedAmbientRegion>();
			region.Samples = samples;
			region.EnvironmentSamples = AudioPaths( input.Clips.Where( clip => !StagedNoise( clip ) ) );
			region.Size = UnityCoordinates.Size( box.Size * NVector3.Abs( scale ) );
			region.RandomHeight = input.RandomHeight;
			region.MinimumInterval = input.MinInterval;
			region.MaximumInterval = input.MaxInterval;
			BindWeather( obj, scene.WeatherEvents.Hierarchy( owner ) & scene.WeatherEvents.Hierarchy( box.Object ) );
		}
	}
}
