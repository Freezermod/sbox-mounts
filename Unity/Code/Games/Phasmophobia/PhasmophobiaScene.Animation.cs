using Sandbox;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityMount.Formats;
using UnityMount.Resources;
using NMatrix = System.Numerics.Matrix4x4;
using NQuaternion = System.Numerics.Quaternion;
using NVector3 = System.Numerics.Vector3;

namespace UnityMount.Phasmophobia;

internal sealed partial class PhasmophobiaScene
{
	sealed partial class SceneBuilder
	{
		sealed record Rig( MountedFixtureAnimation Player, UnityTransformAnimation Clip,
			Dictionary<long, UnityTransformAnimation.Binding[]> Bindings, Rig Closing = null );
		sealed record FixtureBone( GameObject Object, NMatrix Inverse, UnityGeometry Geometry, MountedFixtureTrack Track );

		readonly Dictionary<long, Rig> rigs = [];
		readonly Dictionary<long, long> boneOwners = [];
		readonly Dictionary<long, FixtureBone> fixtureBones = [];

		// Simple one-layer Unity controllers store a list of transitions per
		// state followed by AnyState transitions. Ignore unsupported blend trees.
		static (float Blend, bool Sequence) ReadTransitions( Asset controller )
		{
			using var r = controller.Open();
			r.SkipBlob();
			r.Skip( 4 );
			if ( r.ReadInt32() != 1 ) return default;
			r.Skip( 40 );
			if ( r.ReadInt32() != 1 ) return default;
			var states = r.ReadInt32();
			if ( states is < 1 or > 3 ) return default;
			float blend = 0;
			var startsIdle = false;
			var links = 0;
			for ( var state = 0; state <= states; state++ )
			{
				var count = r.ReadInt32();
				if ( count is < 0 or > 8 ) return default;
				for ( var i = 0; i < count; i++ )
				{
					var conditions = r.ReadInt32();
					if ( conditions is < 0 or > 8 ) return default;
					r.Skip( conditions * 16 );
					var destination = r.ReadInt32();
					if ( destination < 0 || destination >= states ) return default;
					r.Skip( 12 );
					var duration = r.ReadSingle();
					r.Skip( 9 ); // Offset, exit time, use exit time
					var seconds = r.ReadBoolean();
					r.Skip( 10 );
					if ( states == 3 && destination == (state + 1) % states && state < states &&
						(state == 2 ? conditions == 0 : conditions > 0) ) links |= 1 << state;
					if ( conditions == 0 ) continue;
					if ( seconds && duration is > 0 and <= 2 ) blend = duration;
				}
				if ( state == states ) break;
				if ( r.ReadInt32() != 1 ) return default;
				var motion = r.ReadInt32();
				if ( motion is not (-1 or 0) ) return default;
				if ( state == 0 ) startsIdle = motion == -1;
				r.Skip( motion < 0 ? 48 : 116 );
				if ( r.BaseStream.Position + 4 > controller.Entry.Offset + controller.Entry.Size ) return default;
			}
			return (blend, startsIdle && links == 7);
		}

		void PrepareFixtureAnimations()
		{
			var reveals = ReadReveals();
			// The pressable and animator frequently live on different objects.
			var linked = host.Effects.Where( e => e.Value.Animator != 0 && controls.ContainsKey( e.Key ) )
				.ToLookup( e => e.Value.Animator, e => e.Key );
			ILookup<long, long> children = null;
			foreach ( var (id, reference) in scene.Animators )
			{
				var group = WeatherModelGroup( id );
				if ( (!group.IsValid() && !scene.World( id ).Active) || !scene.Nodes.TryGetValue( id, out var node ) ) continue;

				if ( placedProps.ContainsKey( objects.MovableOwner( id ) ) ) continue;
				var train = node.Name == "Train Set And Table Track A";
				var controlId = train ? FindTrainControl( id ) : id;
				if ( !controls.ContainsKey( controlId ) && linked[id].Count() == 1 ) controlId = linked[id].First();
				var control = controls.GetValueOrDefault( controlId );
				var triggered = !control.IsValid() && !group.IsValid() && reveals.ContainsKey( id );
				// A momentary control may live above its animated child.
				if ( !triggered && !control.IsValid() && !group.IsValid() && objects.MovableOwner( id ) == 0 &&
					ControlFor( controls, scene.Parent( id ) ) is { Toggle: false } parent )
					control = parent;
				var ambient = !triggered && !control.IsValid() && scene.EnabledAnimators.Contains( id ) &&
					objects.Role( id ) == ObjectRole.World && objects.MovableOwner( id ) == 0;
				if ( (!triggered && !ambient && !control.IsValid()) || Content.Resolve( scene.File, reference, UnityClass.AnimatorController ) is not { } controller ) continue;

				var pulse = control.IsValid() && !control.Toggle;
				UnityTransformAnimation closing = null;
				UnityTransformAnimation clip;
				var transitions = (Blend: 0f, Sequence: false);
				try
				{
					if ( control.IsValid() ) transitions = ReadTransitions( controller );
					using var reader = controller.File.Open();
					if ( ambient )
					{
						// A single clip can still be gated by a second idle state.
						// Only autoplay one-layer, one-state controllers without transitions.
						var entry = controller.Entry;
						if ( entry.Size < 96 ) continue;
						reader.At( entry );
						reader.SkipBlob();
						reader.Skip( 4 ); // Controller size
						if ( reader.ReadInt32() != 1 ) continue;
						reader.Skip( 40 ); // Unity 6 layer
						if ( reader.ReadInt32() != 1 || reader.ReadInt32() != 1 || reader.ReadInt32() != 0 ) continue;
						reader.BaseStream.Position = entry.Offset + entry.Size - 32;
						if ( reader.ReadInt32() != 1 ||
							Content.Resolve( controller.File, reader.Reference(), UnityClass.AnimationClip ) is not { } motion ) continue;
						clip = UnityTransformAnimation.Read( motion );
						if ( !clip.Loop ) continue;
					}
					else if ( triggered )
					{
						var entry = controller.Entry;
						if ( entry.Size < 44 ) continue;
						reader.BaseStream.Position = entry.Offset + entry.Size - 44;
						if ( reader.ReadInt32() != 2 ||
							Content.Resolve( controller.File, reader.Reference(), UnityClass.AnimationClip ) is not { } first ||
							Content.Resolve( controller.File, reader.Reference(), UnityClass.AnimationClip ) is not { } second ) continue;
						clip = UnityTransformAnimation.Read( first );
						closing = UnityTransformAnimation.Read( second );
						if ( clip.Loop == closing.Loop ) continue;
						if ( clip.Loop ) (clip, closing) = (closing, clip);
					}
					else
					{
						// Unity 6 stores the clip array just before the controller's
						// final 16 bytes. Resolve its references, including external files.
						var entry = controller.Entry;
						if ( entry.Size < 32 ) continue;
						reader.BaseStream.Position = entry.Offset + entry.Size - 32;
						if ( reader.ReadInt32() == 1 )
						{
							if ( Content.Resolve( controller.File, reader.Reference(), UnityClass.AnimationClip ) is not { } motion ) continue;
							clip = UnityTransformAnimation.Read( motion );
							// One-shot interactions return to rest. Toggle controls
							// start and stop cyclic tracks at the current phase.
							if ( pulse == clip.Loop || (pulse && !clip.EndsAtStart()) ) continue;
						}
						else
						{
							if ( pulse || entry.Size < 44 ) continue;
							reader.BaseStream.Position = entry.Offset + entry.Size - 44;
							if ( reader.ReadInt32() != 2 ||
								Content.Resolve( controller.File, reader.Reference(), UnityClass.AnimationClip ) is not { } open ||
								Content.Resolve( controller.File, reader.Reference(), UnityClass.AnimationClip ) is not { } close ) continue;
							static string Name( Asset asset )
							{
								using var input = asset.Open();
								return input.Text();
							}
							static bool Pair( string a, string b ) =>
								(a.EndsWith( " open", StringComparison.OrdinalIgnoreCase ) &&
									b.Equals( a[..^5] + " close", StringComparison.OrdinalIgnoreCase )) ||
								(b.Contains( " Reverse ", StringComparison.OrdinalIgnoreCase ) &&
									b.Replace( " Reverse ", " ", StringComparison.OrdinalIgnoreCase ).Equals( a, StringComparison.OrdinalIgnoreCase ));
							var firstName = Name( open );
							var secondName = Name( close );
							// The first track plays when switched off, the second when switched on.
							if ( secondName.Equals( firstName + " Close", StringComparison.OrdinalIgnoreCase ) ||
								transitions.Sequence ||
								Pair( secondName, firstName ) ) (open, close) = (close, open);
							else if ( !Pair( firstName, secondName ) ) continue;
							clip = UnityTransformAnimation.Read( open );
							closing = UnityTransformAnimation.Read( close );
						}
					}
				}
				catch ( Exception error ) when ( error is IOException or InvalidDataException )
				{
					Log.Warning( $"Could not read animation for {node.Name}: {error.Message}" );
					continue;
				}

				children ??= scene.Nodes.Keys.ToLookup( scene.Parent );
				var ids = new Dictionary<uint, long>();
				FindPaths( id, "" );
				Dictionary<long, UnityTransformAnimation.Binding[]> Bind( UnityTransformAnimation motion ) => motion.Bindings.Where( x => ids.ContainsKey( x.Path ) )
					.GroupBy( x => ids[x.Path] ).ToDictionary( x => x.Key, x => x.ToArray() );
				var bindings = Bind( clip );
				if ( bindings.Count == 0 ) continue;

				var reverse = closing is null ? null : Bind( closing );
				// A one-shot may animate extra parts that return to rest.
				if ( reverse != null && !bindings.Keys.ToHashSet().SetEquals( reverse.Keys ) )
				{
					if ( !closing.EndsAtStart() || !bindings.Keys.All( reverse.ContainsKey ) ) continue;
					foreach ( var bone in reverse.Keys ) bindings.TryAdd( bone, [] );
				}
				var animation = new GameObject( group ?? root, false, $"{node.Name} animation" );
				var player = animation.AddComponent<MountedFixtureAnimation>();
				if ( triggered ) BindReveal( player, reveals[id] );
				player.Control = control;
				player.Autoplay = ambient;
				player.Loop = !triggered && closing is null && clip.Loop;
				var join = player.Loop && !clip.EndsAtStart();
				player.Duration = join ? clip.Duration * (clip.Intervals + 1) / clip.Intervals : clip.Duration;
				player.CloseDuration = closing?.Duration ?? 0;
				player.BlendTime = transitions.Blend;
				player.Sequence = transitions.Sequence && closing != null;
				var rig = new Rig( player, clip, bindings, reverse is null ? null : new Rig( player, closing, reverse ) );
				foreach ( var animated in bindings.Keys ) rigs[animated] = rig;
				animation.Enabled = true;

				if ( train && control.IsValid() )
				{
					var engine = bindings.Keys.FirstOrDefault( bone => scene.Nodes[bone].Name == "center_bogey" );
					if ( engine != 0 )
					{
						// The three switches share a panel. Their clicks stay on the panel,
						// while the bell, whistle and steam follow the locomotive.
						control.AudioAnchor = AnimatedBone( engine )?.Object;
						var panel = scene.Parent( controlId );
						foreach ( var (button, other) in controls )
							if ( other.Action is "Whistle" or "Steam" && scene.Parent( button ) == panel )
								other.AudioAnchor = control.AudioAnchor;
					}
				}

				void FindPaths( long owner, string path )
				{
					ids[PathHash( path )] = owner;
					foreach ( var child in children[owner] )
					{
						var name = scene.Nodes[child].Name;
						FindPaths( child, path.Length == 0 ? name : $"{path}/{name}" );
					}
				}
			}
		}

		long FindTrainControl( long animator )
		{
			foreach ( var input in scene.Behaviours.Values )
			{
				if ( input.Type != "InteractEffects2" || !scene.Nodes[input.Object].Name.StartsWith( "Model Train Controller", StringComparison.Ordinal ) ||
					!controls.TryGetValue( input.Object, out var control ) || control.Action != "Train" ) continue;
				using var reader = scene.File.Open();
				for ( var i = 0; i <= input.Data.Length - 12; i += 4 )
				{
					var field = input.Data.AsSpan( i, 12 );
					if ( BinaryPrimitives.ReadInt32LittleEndian( field ) == 0 &&
						scene.File.Objects.TryGetValue( BinaryPrimitives.ReadInt64LittleEndian( field[4..] ), out var target ) &&
						target.Class == UnityClass.Animator )
					{
						reader.At( target );
						if ( reader.Reference().Id == animator ) return input.Object;
					}
				}
			}
			return 0;
		}

		static uint PathHash( string path )
		{
			// Animator bindings use the CRC32 of the path relative to the animator object.
			var crc = uint.MaxValue;
			foreach ( var value in Encoding.UTF8.GetBytes( path ) )
			{
				crc ^= value;
				for ( var bit = 0; bit < 8; bit++ ) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xEDB88320u);
			}
			return ~crc;
		}

		long FixtureBoneOwner( long objectId )
		{
			if ( objectId == 0 ) return 0;
			if ( boneOwners.TryGetValue( objectId, out var existing ) ) return existing;
			return boneOwners[objectId] = rigs.ContainsKey( objectId )
				? objectId : FixtureBoneOwner( scene.Parent( objectId ) );
		}

		FixtureBone AnimatedBone( long objectId, bool interactiveOnly = false )
		{
			var id = FixtureBoneOwner( objectId );
			if ( id == 0 || (interactiveOnly && rigs[id].Player.Autoplay) ) return null;
			if ( fixtureBones.TryGetValue( id, out var existing ) ) return existing;

			var rig = rigs[id];
			var (world, _) = scene.World( id );
			var orientation = scene.WorldRotation( id );
			var pose = NMatrix.CreateFromQuaternion( orientation ) * NMatrix.CreateTranslation( world.Translation );
			NMatrix.Invert( pose, out var inverse );

			var target = new GameObject( rig.Player.Autoplay ? rig.Player.GameObject : root, false, scene.Nodes[id].Name )
			{
				LocalPosition = UnityCoordinates.Position( world.Translation ),
				LocalRotation = UnityCoordinates.Orientation( orientation )
			};
			var track = target.AddComponent<MountedFixtureTrack>();
			track.Player = rig.Player;
			var join = rig.Player.Loop && rig.Player.Duration > rig.Clip.Duration;
			(track.Positions, track.Rotations) = Bake( rig, join );
			if ( rig.Closing is { } close )
				(track.ClosingPositions, track.ClosingRotations) = Bake( close, false );

			(Vector3[], Rotation[]) Bake( Rig motion, bool loop )
			{
				var clip = motion.Clip;
				var positions = new Vector3[clip.Intervals + (loop ? 2 : 1)];
				var rotations = new Rotation[positions.Length];
				for ( var frame = 0; frame <= clip.Intervals; frame++ )
				{
					var baked = FixturePose( motion, id, clip.Duration * frame / clip.Intervals );
					NMatrix.Decompose( baked, out _, out var rotation, out var position );
					positions[frame] = UnityCoordinates.Position( position );
					rotations[frame] = UnityCoordinates.Orientation( rotation );
				}
				return (positions, rotations);
			}

			if ( join )
			{
				// Blend from the final authored frame to the first frame at the loop seam.
				track.Positions[^1] = track.Positions[0];
				track.Rotations[^1] = track.Rotations[0];
			}

			return fixtureBones[id] = new( target, inverse, new(), track );
		}

		NMatrix FixturePose( Rig rig, long id, float time )
		{
			if ( !scene.Placements.TryGetValue( id, out var placement ) ) return NMatrix.Identity;
			var local = placement.Local;
			if ( rig.Bindings.TryGetValue( id, out var bindings ) )
			{
				NMatrix.Decompose( local, out var scale, out var rotation, out var position );
				foreach ( var binding in bindings )
				{
					var channel = binding.Track;
					var values = new NVector3( rig.Clip.Sample( channel, time ), rig.Clip.Sample( channel + 1, time ),
						rig.Clip.Sample( channel + 2, time ) );
					switch ( binding.Property )
					{
						case 1: position = values; break;
						case 2: rotation = NQuaternion.Normalize( new( values, rig.Clip.Sample( channel + 3, time ) ) ); break;
						case 3: scale = values; break;
						case 4: rotation = UnityCoordinates.Euler( values ); break;
					}
				}
				local = NMatrix.CreateScale( scale ) * NMatrix.CreateFromQuaternion( rotation ) * NMatrix.CreateTranslation( position );
			}
			return local * FixturePose( rig, scene.Parent( id ), time );
		}

		bool TryPlaceAnimatedFixture( UnityScene.Renderer renderer, ObjectRef reference, NMatrix world )
		{
			if ( AnimatedBone( renderer.Object ) is not { } bone ) return false;
			PlaceRenderer( renderer, reference, (renderer.PartCount > 0 ? NMatrix.Identity : world) * bone.Inverse, bone.Geometry, true );
			return true;
		}

		void AttachFixtureAnimations()
		{
			foreach ( var (id, bone) in fixtureBones )
			{
				if ( bone.Geometry.HasGeometry ) Attach( bone.Object, bone.Geometry, $"animated_{id}", false );
				AlignWaterReveal( bone.Track, bone.Geometry );
				bone.Object.Enabled = true;
			}
		}
	}
}

public sealed class MountedFixtureAnimation : Component
{
	[Property] public MountedInteraction Control { get; set; }
	[Property] public float Duration { get; set; }
	[Property] public float CloseDuration { get; set; }
	[Property] public GameObject RevealVolume { get; set; }
	[Property] public Vector3 HalfSize { get; set; }
	[Property] public MountedParticles StopEmitter { get; set; }
	bool revealed, floating;
	internal bool Closing => CloseDuration > 0 && Control.IsValid() && Control.Running;
	[Property] public float BlendTime { get; set; }
	[Property] public bool Sequence { get; set; }
	internal bool SecondTrack => floating || Closing;
	[Property] public bool Autoplay { get; set; }
	[Property] public bool Loop { get; set; }
	internal float Progress { get; private set; }

	protected override void OnUpdate()
	{
		if ( Duration <= 0 ) return;
		if ( RevealVolume.IsValid() )
		{
			if ( !revealed )
			{
				if ( !Scene.Camera.IsValid() ) return;
				// Approximate the local viewer's body with the camera-to-feet segment.
				var eye = RevealVolume.WorldTransform.PointToLocal( Scene.Camera.WorldPosition );
				if ( Math.Abs( eye.x ) > HalfSize.x || Math.Abs( eye.y ) > HalfSize.y ||
					eye.z < -HalfSize.z || eye.z > HalfSize.z + 1.6f * UnityCoordinates.UnitsPerMeter ) return;
				revealed = true;
				if ( StopEmitter.IsValid() ) StopEmitter.Enabled = false;
			}
			if ( CloseDuration <= 0 ) return;
			var elapsed = Time.Delta;
			if ( !floating )
			{
				elapsed += Progress * Duration;
				Progress = elapsed / Duration;
				if ( Progress < 1 ) return;
				elapsed -= Duration;
				floating = true;
				Progress = 0;
			}
			Progress = (Progress + elapsed / CloseDuration) % 1;
			return;
		}
		if ( Autoplay )
		{
			Progress = (Progress + Time.Delta / Duration) % 1;
			return;
		}
		if ( !Control.IsValid() ) return;
		if ( !Control.Toggle || Sequence )
		{
			// Triggered clips always start at frame zero, even if the previous
			// track was interrupted. Reversible toggles retain their phase.
			Progress = Closing ? 1 - Math.Clamp( Control.SincePress / CloseDuration, 0, 1 ) :
				Math.Clamp( Control.SincePress / Duration, 0, 1 );
			return;
		}
		var step = Time.Delta / (Closing ? CloseDuration : Duration);
		// Progress runs from closed to open. Closing tracks run in the opposite direction.
		Progress = Loop ? (Control.Running ? (Progress + step) % 1 : Progress) :
			Math.Clamp( Progress + (Control.Running ? -step : step), 0, 1 );
	}

	protected override void OnEnabled() => Progress = Loop || RevealVolume.IsValid() ? 0 : 1;
}

public sealed class MountedFixtureTrack : Component
{
	[Property] public MountedFixtureAnimation Player { get; set; }
	[Property] public Vector3[] Positions { get; set; } = [];
	[Property] public Rotation[] Rotations { get; set; } = [];
	[Property] public Vector3[] ClosingPositions { get; set; } = [];
	[Property] public Rotation[] ClosingRotations { get; set; } = [];
	float last = -1;
	int trigger;
	Vector3 fromPosition;
	Rotation fromRotation;
	bool blending;
	bool second;

	protected override void OnEnabled()
	{
		last = -1;
		OnUpdate();
	}

	protected override void OnUpdate()
	{
		if ( !Player.IsValid() || Positions.Length < 2 || Rotations.Length != Positions.Length ) return;
		var control = Player.Control;
		if ( control.IsValid() && trigger != control.Retrigger )
		{
			trigger = control.Retrigger;
			blending = Player.BlendTime > 0 && last >= 0;
			fromPosition = LocalPosition;
			fromRotation = LocalRotation;
		}
		if ( !blending && last == Player.Progress && second == Player.SecondTrack ) return;
		last = Player.Progress;
		second = Player.SecondTrack && ClosingPositions.Length >= 2 && ClosingRotations.Length == ClosingPositions.Length;
		var positions = second ? ClosingPositions : Positions;
		var rotations = second ? ClosingRotations : Rotations;
		var frame = (second && Player.Closing ? 1 - last : last) * (positions.Length - 1);
		var i = Math.Min( (int)frame, positions.Length - 2 );
		var position = Vector3.Lerp( positions[i], positions[i + 1], frame - i );
		var rotation = Rotation.Slerp( rotations[i], rotations[i + 1], frame - i );
		if ( blending && control.IsValid() )
		{
			var t = Math.Clamp( control.SincePress / Player.BlendTime, 0, 1 );
			blending = t < 1;
			position = Vector3.Lerp( fromPosition, position, t );
			rotation = Rotation.Slerp( fromRotation, rotation, t );
		}
		LocalPosition = position;
		LocalRotation = rotation;
	}
}
