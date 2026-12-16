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
		foreach ( var audio in scene.AudioSources.Values )
			if ( audio is { Autoplay: true, Loop: true } && audio.Clip.Id != 0 && PhasmophobiaScene.IsAmbientLoop( scene, objects, audio.Object ) )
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
			if ( !scene.World( behaviour.Object ).Active || objects.Role( behaviour.Object ) != ObjectRole.World ) continue;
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
					case "HingeDoor":
					case "ClothDoor":
						var door = UnityAudio.ReadDoor( behaviour.Data );
						foreach ( var clip in door.Open.Concat( door.Close ) ) RegisterClip( context, scene.File, clip, false );
						if ( door.LoopSource.File == 0 && scene.AudioSources.TryGetValue( door.LoopSource.Id, out var moving ) )
							RegisterClip( context, scene.File, moving.Clip, true );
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
		var path = AudioLoader.ResourcePath( clip, loop );
		if ( registeredAudio.Add( path ) )
			context.Add( ResourceType.Sound, path, new AudioLoader( clip, loop ) );
	}
}

internal sealed partial class PhasmophobiaScene
{
	internal static bool IsAmbientLoop( UnityScene scene, PhasmophobiaObjects objects, long owner )
	{
		if ( !scene.World( owner ).Active || objects.Role( owner ) != ObjectRole.World ) return false;
		for ( var node = owner; node != 0; node = scene.Parent( node ) )
		{
			// These emitters are controlled by the game's weather state. The
			// mounted base scene has no rain controller.
			if ( scene.Nodes[node].Name.StartsWith( "Window_Rain", StringComparison.Ordinal ) ) return false;
		}
		return true;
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
				var audio = UnityAudio.ReadDoor( behaviour.Data );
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
			movement.Volume = MountedAudio.MixVolume( input.Volume );
			movement.Pitch = input.Pitch;
			movement.Distance = Math.Max( 1, input.MaxDistance * UnityCoordinates.UnitsPerMeter );
			movement.MinimumDistance = Math.Clamp( input.MinDistance * UnityCoordinates.UnitsPerMeter, 0, movement.Distance );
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

		void BuildAudio()
		{
			foreach ( var (id, input) in scene.AudioSources )
			{
				var controlled = fixtureAudio.TryGetValue( id, out var fixture );
				if ( !controlled && (input.Clip.Id == 0 || !input.Autoplay || !input.Loop || doorLoopSources.Contains( id ) ||
					!IsAmbientLoop( scene, objects, input.Object )) ) continue;
				if ( AudioPath( controlled ? fixture.Clip : input.Clip, loop: true ) is not { } sample ) continue;

				var obj = new GameObject( root, false, scene.Nodes[input.Object].Name )
				{
					LocalPosition = UnityCoordinates.Position( scene.World( input.Object ).Matrix.Translation )
				};
				var ambient = obj.AddComponent<MountedAmbientLoop>();
				ambient.Sample = sample;
				ambient.Power = fixture.Power;
				ambient.Volume = MountedAudio.MixVolume( controlled ? fixture.Volume : input.Volume );
				ambient.Pitch = input.Pitch;
				ambient.Blend = input.Blend;
				ambient.Distance = Math.Max( 1, input.MaxDistance * UnityCoordinates.UnitsPerMeter );
				ambient.MinimumDistance = Math.Clamp( input.MinDistance * UnityCoordinates.UnitsPerMeter, 0, ambient.Distance );
				if ( oceanElevation is { } seaLevel && scene.Nodes[input.Object].Name.StartsWith( "Ocean Loop", StringComparison.OrdinalIgnoreCase ) )
					ConfigureSurf( obj, ambient, input.Volume, seaLevel );
				else if ( input.Rolloff == 1 )
				{
					var rampStart = ambient.MinimumDistance / ambient.Distance;
					ambient.Falloff = new Curve( new Curve.Frame[]
					{
						new( rampStart, 1 ) { Mode = Curve.HandleMode.Linear },
						new( 1, 0 ) { Mode = Curve.HandleMode.Linear }
					} );
					ambient.UseCurve = true;
				}
				else if ( input.Rolloff == 2 && input.Attenuation.Length > 1 )
				{
					var frames = input.Attenuation
						.Where( key => float.IsFinite( key.Time ) && float.IsFinite( key.Value ) &&
							float.IsFinite( key.InSlope ) && float.IsFinite( key.OutSlope ) )
						.Select( key => new Curve.Frame( key.Time, Math.Clamp( key.Value, 0, 1 ), -key.InSlope, key.OutSlope ) )
						.ToArray();
					if ( frames.Length > 1 )
					{
						ambient.Falloff = new Curve( frames );
						ambient.UseCurve = true;
					}
				}
				obj.Enabled = true;
			}

			foreach ( var behaviour in scene.Behaviours.Values )
			{
				if ( behaviour.Type != "HouseAmbientSoundController" || !scene.World( behaviour.Object ).Active ||
					objects.Role( behaviour.Object ) != ObjectRole.World ) continue;
				try
				{
					if ( UnityAudio.ReadRegion( behaviour.Data ) is { } region ) BuildAmbientRegion( behaviour.Object, region );
				}
				catch ( Exception error ) when ( error is IOException or InvalidDataException )
				{
					Log.Warning( $"Could not read a Phasmophobia ambient sound volume. {error.Message}" );
				}
			}
		}

		static void ConfigureSurf( GameObject obj, MountedAmbientLoop ambient, float sourceVolume, float seaLevel )
		{
			// The Phasmophobia ocean emitters use a 20 m curve and very low gain.
			// Match a shore ambience in s&box over the walkable cliffs and cove.
			obj.LocalPosition = obj.LocalPosition.WithZ( Math.Max( obj.LocalPosition.z, seaLevel ) );
			ambient.Volume = Math.Min( 0.2f, sourceVolume * 8 );
			ambient.Distance *= 7;
			ambient.UseCurve = true;
			ambient.Falloff = new Curve(
				new Curve.Frame( 0.2f, 1 ) { Mode = Curve.HandleMode.Linear },
				new Curve.Frame( 0.55f, 0.4f ) { Mode = Curve.HandleMode.Linear },
				new Curve.Frame( 1, 0 ) { Mode = Curve.HandleMode.Linear } );
		}

		void BuildAmbientRegion( long owner, UnityAudio.Region input )
		{
			var samples = AudioPaths( input.Clips );
			if ( samples.Length == 0 || !scene.BoxColliders.TryGetValue( input.Box.Id, out var box ) ||
				!scene.World( box.Object ).Active ) return;

			var world = scene.World( box.Object ).Matrix;
			if ( !System.Numerics.Matrix4x4.Decompose( world, out var scale, out var rotation, out _ ) ) return;
			var obj = new GameObject( root, false, scene.Nodes[owner].Name )
			{
				LocalPosition = UnityCoordinates.Position( NVector3.Transform( box.Center, world ) ),
				LocalRotation = UnityCoordinates.Orientation( rotation )
			};
			var region = obj.AddComponent<MountedAmbientRegion>();
			region.Samples = samples;
			region.Size = UnityCoordinates.Size( box.Size * NVector3.Abs( scale ) );
			region.RandomHeight = input.RandomHeight;
			region.MinimumInterval = input.MinInterval;
			region.MaximumInterval = input.MaxInterval;
			obj.Enabled = true;
		}
	}
}
