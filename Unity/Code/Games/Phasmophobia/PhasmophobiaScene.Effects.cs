using Sandbox;
using Sandbox.Mounting;
using System;
using System.Collections.Generic;
using System.Linq;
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
			foreach ( var clip in input.On.Concat( input.Off ).Concat( input.Accent ) ) RegisterSound( context, clip, false );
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
				if ( scene.Nodes[id].Name == "Garage Door EDG" || switches.ContainsKey( id ) || soundControls.Contains( id ) || DoorOwner( id ) != 0 ) continue;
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
						var box = AddControlCollider( obj, id, [shape] );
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
				control.AccentSamples = input.Accent.Select( x => Path( x, false ) ).ToArray();
				control.LoopCenter = center;
				if ( input.Loops.Length > 0 && scene.AudioSources.TryGetValue( input.LoopSource, out var sourceAudio ) )
				{
					var origin = UnityCoordinates.Position( scene.World( sourceAudio.Object ).Matrix.Translation );
					control.LoopCenter = obj.WorldTransform.PointToLocal( root.WorldTransform.PointToWorld( origin ) );
					control.LoopPitch = sourceAudio.Pitch;
					control.LoopDistance = Math.Max( 1, sourceAudio.MaxDistance * UnityCoordinates.UnitsPerMeter );
					if ( SourceCurve( sourceAudio ) is { } curve )
					{
						control.LoopCurve = curve;
						control.UseLoopCurve = true;
					}
				}
				control.OnSamples = input.On.Select( x => Path( x, false ) ).ToArray();
				control.OffSamples = input.Off.Select( x => Path( x, false ) ).ToArray();
				control.StartDelay = input.StartDelay;
				control.StopDelay = input.StopDelay;
				control.Loops = input.Loops.Select( x => Path( x, !input.FinitePlayback ) ).ToArray();
				if ( input.FinitePlayback )
					control.PlayTimes = input.Loops.Select( x => UnityAudio.ReadClip( x ).Duration / Math.Max( 0.01f, Math.Abs( control.LoopPitch ) ) ).ToArray();
				if ( input.Action == "Blind" ) (control.OnSamples, control.OffSamples) = (control.OffSamples, control.OnSamples);
				control.Toggle = scene.Sinks.ContainsKey( id ) || input.Action is "Turn" or "Tilt" or "Laptop" or "Vise" || input.Breaker || input.Off.Length > 0 || input.Loops.Length > 0;
				if ( input.Action is "Whistle" or "Steam" ) control.Toggle = false;
				controls[id] = control;
				if ( input.ShakeObject != 0 ) generatorEngines[input.ShakeObject] = control;
				if ( movable && props.BellButtons.TryGetValue( id, out var button ) && ReadMesh( button.Mesh ) is { } mesh )
				{
					var geometry = new UnityGeometry();
					for ( var slot = 0; slot < mesh.Parts.Length; slot++ )
					{
						var material = button.Materials.Length == 0 ? null : button.Materials[Math.Min( slot, button.Materials.Length - 1 )];
						geometry.AddVisual( mesh, mesh.Parts[slot], Surfaces.Material( material, renderingLayers: button.RenderingLayers ), button.Transform, default );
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
			ConnectGarage( effects );
		}

		void ConnectGarage( Dictionary<long, PhasmophobiaEffect> effects )
		{
			var remote = controls.FirstOrDefault( x => scene.Nodes[x.Key].Name == "Garage Door Remote" ).Value;
			if ( remote is null ) return;
			foreach ( var input in scene.Behaviours.Values )
			{
				if ( input.Type != "GarageDoorAnimator" || !effects.TryGetValue( input.Object, out var clips ) ) continue;
				var panels = scene.Nodes.Where( pair => pair.Value.Name is "Panel_01" or "Panel_02" or "Panel_03" or "Panel_04" )
					.Where( pair => scene.Parent( scene.Parent( scene.Parent( pair.Key ) ) ) == input.Object ).ToArray();
				if ( panels.Length != 4 ) continue;
				remote.Toggle = true;
				remote.Action = "Garage";
				var height = UnityCoordinates.Position( scene.World( input.Object ).Matrix.Translation ).z + 2.08f * UnityCoordinates.UnitsPerMeter;
				foreach ( var (id, node) in panels )
				{
					var matrix = scene.World( id ).Matrix;
					var obj = new GameObject( root, false, node.Name ) { LocalPosition = UnityCoordinates.Position( matrix.Translation ) };
					var panel = obj.AddComponent<MountedGaragePanel>();
					panel.Remote = remote;
					panel.Rest = obj.LocalPosition;
					panel.Travel = 2.12f * UnityCoordinates.UnitsPerMeter;
					panel.Clearance = height - panel.Rest.z;
					panel.Inward = UnityCoordinates.Direction( NVector3.Transform( -NVector3.UnitZ, scene.WorldRotation( id ) ) );
					if ( node.Name == "Panel_04" )
					{
						string Path( Asset clip ) => $"mount://{host.Host.Ident}/{AudioLoader.ResourcePath( clip, false )}.vsnd";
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
