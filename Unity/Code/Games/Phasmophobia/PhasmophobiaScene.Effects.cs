using Sandbox;
using Sandbox.Mounting;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityMount.Formats;
using UnityMount.Resources;
using NMatrix = System.Numerics.Matrix4x4;
using NVector3 = System.Numerics.Vector3;

namespace UnityMount.Phasmophobia;

public sealed partial class PhasmophobiaMount
{
	readonly Dictionary<int, Dictionary<long, PhasmophobiaEffect>> controls = [];
	internal Dictionary<long, PhasmophobiaEffect> Controls( int index ) => controls.GetValueOrDefault( index ) ?? [];

	void RegisterControls( MountContext context, int index, UnityScene scene )
	{
		controls[index] = PhasmophobiaEffect.Read( Content, scene );
		foreach ( var input in controls[index].Values )
		{
			foreach ( var clip in input.On.Concat( input.Off ).Concat( input.Accent ).Concat( input.AccentOff ) ) RegisterSound( context, clip, false );
			foreach ( var clip in input.Completion?.Clips ?? [] ) RegisterSound( context, clip, false );
			foreach ( var clip in input.Amplified?.Clips ?? [] ) RegisterSound( context, clip, false );
			foreach ( var clip in input.Processed?.Clips ?? [] ) RegisterSound( context, clip, false );
			foreach ( var loop in input.Loops ) RegisterSound( context, loop, !input.FinitePlayback );
		}
	}
}

internal sealed partial class PhasmophobiaScene
{
	sealed partial class SceneBuilder
	{
		readonly Dictionary<long, UnityGeometry> ornaments = [];
		readonly Dictionary<long, MountedInteraction> controls = [];
		readonly Dictionary<long, MountedInteraction> visualControls = [];
		readonly Dictionary<long, MountedInteraction> generatorEngines = [];

		void ConnectControls()
		{
			var shapes = scene.Colliders.Where( x => x.Mesh.Id == 0 ).ToLookup( x => x.Object );
			var effects = host.Effects;
			string Path( Asset clip, bool loop ) => $"mount://{host.Host.Ident}/{AudioLoader.ResourcePath( clip, loop )}.vsnd";
			foreach ( var (id, input) in effects )
			{
				if ( input.Tracker != 0 || switches.ContainsKey( id ) || soundControls.Contains( id ) || DoorOwner( id ) != 0 ) continue;
				var world = scene.World( id ).Matrix;
				var movable = placedProps.TryGetValue( objects.MovableOwner( id ), out var obj );
				var center = Vector3.Zero;
				BoxCollider aimTarget = null;
				if ( movable && input.Action is "Turn" or "Tilt" or "Swing" ) continue;
				if ( !movable )
				{
					obj = new GameObject( root, false, scene.Nodes[id].Name )
					{
						LocalPosition = UnityCoordinates.Position( world.Translation ),
						LocalRotation = UnityCoordinates.Orientation( scene.WorldRotation( id ) )
					};
					// Preserve compound physics. Expand only the interaction target
					// slightly so it wins traces against the original static surface.
					var boxes = shapes[id].Where( x => x.Kind == UnityClass.BoxCollider ).ToArray();
					foreach ( var shape in boxes.DefaultIfEmpty() )
					{
						// The minimum control depth can push a breaker through its closed cabinet door.
						var box = AddControlCollider( obj, id, [shape], exact: input.Breaker );
						if ( boxes.Length == 0 && input.Action == "Swing" )
						{
							box.Center = Vector3.Up * (scene.Nodes[id].Name == "Hanging Plant" ? -24 : 18);
							box.Scale = new Vector3( 16, 16, 24 );
						}
						box.Scale += Vector3.One * 0.35f;
						center = box.Center;
						if ( input.Action == "Honk" ) aimTarget = box;
					}
				}
				if ( obj.GetComponent<MountedInteraction>().IsValid() ) continue;
				var control = obj.AddComponent<MountedInteraction>();
				control.Center = center;
				control.AimTarget = aimTarget;
				control.Action = input.Action;
				control.Sequential = input.Sequential;
				if ( input.Completion is { } completion )
				{
					control.CompletionSamples = completion.Clips.Select( x => Path( x, false ) ).ToArray();
					control.CompletionEmitter = Emitter( obj, completion.Source );
				}
				control.AccentSamples = input.Accent.Select( x => Path( x, false ) ).ToArray();
				control.AccentOff = input.AccentOff.Select( x => Path( x, false ) ).ToArray();
				control.ExplicitBanks = input.ExplicitBanks;
				control.SampleEmitter = Emitter( obj, input.SampleSource, input.SampleVolume );
				if ( input.Amplified is { } amp )
				{
					control.AmpSamples = amp.Clips.Select( x => Path( x, false ) ).ToArray();
					control.AmpEmitter = Emitter( obj, amp.Source, amp.Volume );
				}
				if ( input.Processed is { } pedal )
				{
					control.PedalSamples = pedal.Clips.Select( x => Path( x, false ) ).ToArray();
					control.PedalEmitter = Emitter( obj, pedal.Source, pedal.Volume );
				}
				control.AccentEmitter = Emitter( obj, input.AccentSource );
				control.LoopEmitter = Emitter( obj, input.LoopSource );
				// Some faucets serialize only a stop bank and a water emitter.
				// With no click target, use that same outlet as a spatial fallback.
				if ( input.ExplicitBanks && input.SampleSource == 0 && input.On.Length == 0 && input.Off.Length > 0 )
					control.SampleEmitter = control.LoopEmitter;
				control.OnSamples = input.On.Select( x => Path( x, false ) ).ToArray();
				control.OffSamples = input.Off.Select( x => Path( x, false ) ).ToArray();
				control.StartDelay = input.StartDelay;
				control.StopDelay = input.StopDelay;
				control.Loops = input.Loops.Select( x => Path( x, !input.FinitePlayback ) ).ToArray();
				if ( input.Duration > 0 ) control.PlayTimes = input.Loops.Select( _ => input.Duration ).ToArray();
				else if ( input.FinitePlayback )
					control.PlayTimes = input.Loops.Select( x => UnityAudio.ReadClip( x ).Duration / Math.Max( 0.01f, Math.Abs( control.LoopEmitter?.Pitch ?? 1 ) ) ).ToArray();
				if ( input.Action == "Blind" ) (control.OnSamples, control.OffSamples) = (control.OffSamples, control.OnSamples);
				control.Toggle = scene.Sinks.ContainsKey( id ) || input.Action is "Turn" or "Tilt" or "Laptop" or "Vise" || input.Breaker || input.Off.Length > 0 || input.Loops.Length > 0;
				// Momentary controls can still alternate sound banks on successive presses.
				var momentary = input.Action is "Dial" or "Play" or "Honk" ||
					(input.Action == "Use" && (input.Animator == 0 || input.TriggerAnimation) && input.Visuals.Length == 0);
				if ( input.Action is "Whistle" or "Steam" || (input.ExplicitBanks && input.Loops.Length == 0 && momentary) )
					control.Toggle = false;
				// A small root collider can mark just the pivot. Route solid
				// child shapes to their static control, even when it animates.
				control.CompoundTarget = !movable && (input.Action == "Play" || input.AmplifierTarget != 0 ||
					(input.ExplicitBanks && input.Action == "Use" && input.Visuals.Length == 0));
				controls[id] = control;
				if ( input.ShakeObject != 0 ) generatorEngines[input.ShakeObject] = control;
				if ( movable && props.BellButtons.TryGetValue( id, out var button ) && ReadMesh( button.Mesh ) is { } mesh )
				{
					var geometry = new UnityGeometry();
					for ( var slot = 0; slot < mesh.Parts.Length; slot++ )
					{
						var material = button.Materials.Length == 0 ? null : button.Materials[Math.Min( slot, button.Materials.Length - 1 )];
						geometry.AddVisual( mesh, mesh.Parts[slot], Surfaces.Material( material, renderingLayers: button.RenderingLayers, receiver: button.Receiver ), button.Transform, default );
					}
					if ( geometry.HasGeometry )
					{
						var plunger = new GameObject( obj, false, "Bell button" );
						Attach( plunger, geometry, $"bell_{id}", false );
						var motion = plunger.AddComponent<MountedMovingPart>();
						motion.Motion = FixtureMotion.Button;
						motion.Control = control;
						motion.Axis = Vector3.Up;
						plunger.Enabled = true;
					}
				}
				if ( input.Action is "Turn" or "Tilt" or "Swing" )
				{
					var shape = shapes[id].OrderByDescending( c => c.Size.LengthSquared() ).FirstOrDefault();
					var size = shape.Size;
					var axis = size.Z <= Math.Min( size.X, size.Y ) ? NVector3.UnitZ :
						size.X < size.Y ? NVector3.UnitX : NVector3.UnitY;
					var part = obj.AddComponent<MountedMovingPart>();
					part.Control = control;
					part.Swing = input.Action == "Swing";
					if ( part.Swing ) axis = NVector3.UnitX;
					part.Angle = input.Action == "Turn" ? 180 : 14;
					part.Axis = UnityCoordinates.Direction( NVector3.Transform( axis, scene.WorldRotation( id ) ) ).Normal;
					part.RestRotation = obj.LocalRotation;
					foreach ( var box in obj.GetComponents<BoxCollider>() ) box.Static = false;
					soundControls.Add( id );
					ornaments[id] = new UnityGeometry();
				}
				foreach ( var target in input.Visuals )
				{
					visualControls[target] = control;
					if ( !scene.Nodes[target].Name.StartsWith( "Point Light", StringComparison.Ordinal ) ) continue;
					var source = scene.Lights.Values.FirstOrDefault( light => light.Object == target );
					if ( source.Range <= 0 ) continue;
					var lamp = new GameObject( obj, true, "Device glow" )
					{
						WorldPosition = UnityCoordinates.Position( scene.World( target ).Matrix.Translation )
					};
					var glow = lamp.AddComponent<PointLight>();
					glow.Radius = source.Range * UnityCoordinates.UnitsPerMeter;
					glow.LightColor = LightTint( source.Color );
					glow.Intensity = source.Intensity;
					glow.Enabled = false;
					control.Glow = glow;
				}
				if ( input.Breaker ) ConnectBreaker( id, control );
				obj.Enabled = true;
			}
			foreach ( var (id, control) in controls )
			{
				var input = effects[id];
				if ( controls.TryGetValue( input.AmplifierTarget, out var instrument ) )
				{
					control.Toggle = true;
					instrument.Amplifier = control;
					// An instrument controller can own a source physically inside a
					// separate amplifier. Attach it to the nearest of the two props.
					void BindOutput( MountedEmitter emitter )
					{
						if ( emitter is null ) return;
						var position = instrument.WorldTransform.PointToWorld( emitter.Center );
						if ( position.Distance( control.WorldPosition ) >= position.Distance( instrument.WorldPosition ) ) return;
						emitter.Anchor = control;
						emitter.Center = control.WorldTransform.PointToLocal( position );
					}
					BindOutput( instrument.AmpEmitter );
					BindOutput( instrument.PedalEmitter );
					instrument.Supply = breakers.Keys.Select( key => controls.GetValueOrDefault( key ) ).FirstOrDefault( x => x.IsValid() );
				}
				if ( controls.TryGetValue( input.PedalTarget, out instrument ) )
				{
					control.Toggle = true;
					instrument.Pedal = control;
				}
			}
			ConnectGarage( effects );
		}

		// The controller uses the same clip forwards and backwards. Only
		// bind the shared motion when it contains all of the panel paths.
		Rig GarageMotion( long animator, long[] panels )
		{
			if ( !scene.Animators.TryGetValue( animator, out var reference ) ||
				Content.Resolve( scene.File, reference, UnityClass.AnimatorController ) is not { } controller ) return null;
			try
			{
				using var reader = controller.Open();
				var entry = controller.Entry;
				if ( entry.Size < 68 ) return null;
				reader.BaseStream.Position = entry.Offset + entry.Size - 68;
				if ( reader.ReadInt32() != 4 ) return null;
				var forward = reader.Reference();
				if ( reader.Reference() != forward ||
					Content.Resolve( controller.File, forward, UnityClass.AnimationClip ) is not { } asset ) return null;
				var clip = UnityTransformAnimation.Read( asset );
				var bindings = panels.ToDictionary( id => id, id =>
					clip.Bindings.Where( b => b.Path == PathHash( scene.Nodes[id].Name ) ).ToArray() );
				if ( clip.Duration <= 0 || clip.Intervals < 1 ||
					bindings.Values.Any( tracks => !tracks.Any( t => t.Property == 1 ) || !tracks.Any( t => t.Property == 2 ) ) ) return null;
				return new( null, clip, bindings );
			}
			catch ( Exception e ) when ( e is IOException or InvalidDataException )
			{
				Log.Warning( $"Could not load garage travel: {e.Message}" );
				return null;
			}
		}

		void ConnectGarage( Dictionary<long, PhasmophobiaEffect> effects )
		{
			foreach ( var (key, remote) in controls )
			{
				if ( !effects.TryGetValue( effects[key].GarageTarget, out var clips ) || clips.Tracker == 0 ) continue;
				// The position tracker identifies the moving edge. Each panel is
				// a direct animation target with its own solid child collider.
				var edge = scene.Parent( clips.Tracker );
				var panels = scene.LayoutColliders.Where( c => !c.Trigger ).Select( c => scene.Parent( c.Object ) )
					.Where( id => id != 0 && scene.Parent( id ) == clips.Animator ).Distinct().ToArray();
				if ( !panels.Contains( edge ) || GarageMotion( clips.Animator, panels ) is not { } motion ) continue;
				remote.Toggle = true;
				remote.Action = "Garage";
				remote.MotionDuration = motion.Clip.Duration;
				foreach ( var id in panels )
				{
					var node = scene.Nodes[id];
					var matrix = scene.World( id ).Matrix;
					var obj = new GameObject( root, false, node.Name ) { LocalPosition = UnityCoordinates.Position( matrix.Translation ) };
					var panel = obj.AddComponent<MountedGaragePanel>();
					panel.Remote = remote;
					var clip = motion.Clip;
					panel.Positions = new Vector3[clip.Intervals + 1];
					panel.Rotations = new Rotation[clip.Intervals + 1];
					var inverse = UnityCoordinates.Orientation( scene.WorldRotation( id ) ).Inverse;
					for ( var frame = 0; frame <= clip.Intervals; frame++ )
					{
						var pose = FixturePose( motion, id, clip.Duration * frame / clip.Intervals );
						NMatrix.Decompose( pose, out _, out var rotation, out var position );
						panel.Positions[frame] = UnityCoordinates.Position( position );
						panel.Rotations[frame] = UnityCoordinates.Orientation( rotation ) * inverse;
					}
					if ( id == edge )
					{
						string Path( Asset clip ) => $"mount://{host.Host.Ident}/{AudioLoader.ResourcePath( clip, false )}.vsnd";
						panel.Emitter = Emitter( obj, clips.SampleSource );
						if ( panel.Emitter is { } emitter )
							emitter.Center = UnityCoordinates.Position( scene.World( clips.Tracker ).Matrix.Translation - matrix.Translation );
						panel.Move = clips.On.Select( Path ).ToArray();
						panel.Close = clips.Off.Select( Path ).ToArray();
					}
					doors[id] = (obj, null, new(), NMatrix.CreateTranslation( -matrix.Translation ));
				}
			}
		}

		MountedInteraction ControlFor( Dictionary<long, MountedInteraction> lookup, long id )
		{
			for ( var owner = id; owner != 0; owner = scene.Parent( owner ) )
				if ( lookup.TryGetValue( owner, out var control ) ) return control;
			return null;
		}

		bool TryPlaceMovingPart( UnityScene.Renderer renderer, ObjectRef reference, NMatrix world )
		{
			if ( TryPlaceBreakerLever( renderer, reference, world ) ) return true;
			for ( var owner = renderer.Object; owner != 0; owner = scene.Parent( owner ) )
			{
				if ( !ornaments.TryGetValue( owner, out var ornament ) ) continue;
				var basis = NMatrix.CreateFromQuaternion( scene.WorldRotation( owner ) ) *
					NMatrix.CreateTranslation( scene.World( owner ).Matrix.Translation );
				NMatrix.Invert( basis, out var inverse );
				PlaceRenderer( renderer, reference, (renderer.PartCount > 0 ? NMatrix.Identity : world) * inverse, ornament, true );
				return true;
			}
			var name = scene.Nodes[renderer.Object].Name;
			if ( name == "CallBell_LOD0" ) return TryPlaceCallBell( renderer, reference, world );
			var engine = generatorEngines.Count > 0 ? ControlFor( generatorEngines, renderer.Object ) : null;
			var motion = name switch
			{
				"LOD0B" when scene.Nodes.GetValueOrDefault( scene.Parent( scene.Parent( renderer.Object ) ) ).Name == "Bell"
					=> FixtureMotion.Button,
				"Lighthouse-Games-Room-Record-Player-Vinyl" => FixtureMotion.Record,
				"Lighthouse-Games-Room-Record-Player-Arm" => FixtureMotion.Tonearm,
				"Hour_Hand" => FixtureMotion.Hour,
				"Min_Hand" or "Minute_Hand" => FixtureMotion.Minute,
				_ => engine is null ? FixtureMotion.None : FixtureMotion.Generator
			};
			if ( motion == FixtureMotion.None && name is not ("Blades" or "Fans_LOD0" or "Fan" or "Metronome_Arm" or
				"CashRegisterTray_LOD0" or "Blind Hanging" or "Blind Pull Handle" or "Laptop_Screen") ) return false;
			var control = engine ?? ControlFor( controls, renderer.Object );
			if ( control is null && motion is not (FixtureMotion.Hour or FixtureMotion.Minute) ) return false;
			var geometry = new UnityGeometry();
			var local = (renderer.PartCount > 0 ? NMatrix.Identity : scene.World( renderer.Object ).Matrix) * NMatrix.CreateTranslation( -world.Translation );
			PlaceRenderer( renderer, reference, local, geometry, useLocalTransform: true );
			if ( !geometry.HasGeometry ) return false;
			var obj = new GameObject( root, false, name ) { LocalPosition = UnityCoordinates.Position( world.Translation ) };
			Attach( obj, geometry, $"moving_{renderer.Id}", false );
			if ( name == "Laptop_Screen" )
			{
				obj.Enabled = true;
				control.Screen = obj.GetComponent<ModelRenderer>();
				return true;
			}
			var part = obj.AddComponent<MountedMovingPart>();
			part.Control = control;
			part.Rest = obj.LocalPosition;
			part.Tray = name == "CashRegisterTray_LOD0";
			part.Blind = name == "Blind Hanging";
			part.Handle = name == "Blind Pull Handle";
			part.Pendulum = name == "Metronome_Arm";
			part.Motion = motion;
			var axis = motion switch
			{
				FixtureMotion.Record or FixtureMotion.Tonearm or FixtureMotion.Button => NVector3.UnitY,
				_ => name is "Blades" or "Metronome_Arm" ? NVector3.UnitX : NVector3.UnitZ
			};
			axis = NVector3.TransformNormal( axis, world );
			part.Axis = UnityCoordinates.Direction( axis ).Normal;
			obj.Enabled = true;
			return true;
		}
	}
}
