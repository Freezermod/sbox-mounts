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

		void PrepareFixtureAnimations()
		{
			var reveals = ReadReveals();
			foreach ( var (id, reference) in scene.Animators )
			{
				var group = WeatherModelGroup( id );
				if ( (!group.IsValid() && !scene.World( id ).Active) || !scene.Nodes.TryGetValue( id, out var node ) ) continue;

				var train = node.Name == "Train Set And Table Track A";
				var vise = node.Name.StartsWith( "Lighthouse-Maintenance-Room-Vice", StringComparison.Ordinal );
				var controlId = train ? FindTrainControl( id ) : id;
				var control = controls.GetValueOrDefault( controlId );
				var triggered = !control.IsValid() && !group.IsValid() && reveals.ContainsKey( id );
				var ambient = !triggered && !control.IsValid() && scene.EnabledAnimators.Contains( id ) &&
					objects.Role( id ) == ObjectRole.World && objects.MovableOwner( id ) == 0;
				if ( (!triggered && !ambient && !control.IsValid()) || Content.Resolve( scene.File, reference, UnityClass.AnimatorController ) is not { } controller ) continue;

				var clipName = train ? "TRAIN_EXPORT_ARMATURE|Action" : vise ? "Vice TGL" : node.Name;
				UnityTransformAnimation closing = null;
				UnityTransformAnimation clip;
				try
				{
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
					else if ( !train && !vise )
					{
						// Unity 6 stores the clip reference array before the controller's
						// final 16 bytes. Only bind unambiguous two-state interactables.
						var entry = controller.File.Objects[controller.Id];
						if ( !control.Toggle || entry.Size < 44 ) continue;
						reader.BaseStream.Position = entry.Offset + entry.Size - 44;
						if ( reader.ReadInt32() != 2 ) continue;
						var first = Content.Resolve( controller.File, reader.Reference(), UnityClass.AnimationClip );
						var second = Content.Resolve( controller.File, reader.Reference(), UnityClass.AnimationClip );
						if ( first is not { } open || second is not { } close ) continue;
						static string Name( Asset asset )
						{
							using var input = asset.Open();
							return input.Text();
						}
						if ( Name( open ).EndsWith( " close", StringComparison.OrdinalIgnoreCase ) ) (open, close) = (close, open);
						if ( !Name( open ).EndsWith( " open", StringComparison.OrdinalIgnoreCase ) ||
							!Name( close ).EndsWith( " close", StringComparison.OrdinalIgnoreCase ) ) continue;
						clip = UnityTransformAnimation.Read( open );
						closing = UnityTransformAnimation.Read( close );
					}
					else
					{
						var pair = controller.File.Objects.FirstOrDefault( pair =>
						{
							if ( pair.Value.Class != UnityClass.AnimationClip ) return false;
							reader.At( pair.Value );
							return reader.Text() == clipName;
						} );
						if ( pair.Key == 0 ) continue;
						clip = UnityTransformAnimation.Read( new Asset( controller.File, pair.Key ) );
					}
				}
				catch ( Exception error ) when ( error is IOException or InvalidDataException )
				{
					Log.Warning( $"Could not read {clipName}: {error.Message}" );
					continue;
				}

				var children = scene.Nodes.Keys.ToLookup( scene.Parent );
				var ids = new Dictionary<uint, long>();
				FindPaths( id, "" );
				Dictionary<long, UnityTransformAnimation.Binding[]> Bind( UnityTransformAnimation motion ) => motion.Bindings.Where( x => ids.ContainsKey( x.Path ) )
					.GroupBy( x => ids[x.Path] ).ToDictionary( x => x.Key, x => x.ToArray() );
				var bindings = Bind( clip );
				if ( bindings.Count == 0 ) continue;

				var reverse = closing is null ? null : Bind( closing );
				if ( reverse != null && !bindings.Keys.ToHashSet().SetEquals( reverse.Keys ) ) continue;
				var animation = new GameObject( group ?? root, false, $"{node.Name} animation" );
				var player = animation.AddComponent<MountedFixtureAnimation>();
				if ( triggered ) BindReveal( player, reveals[id] );
				player.Control = control;
				player.Duration = train ? clip.Duration * (clip.Intervals + 1) / clip.Intervals : clip.Duration;
				player.Autoplay = ambient;
				player.Loop = train || player.Autoplay;
				player.CloseDuration = closing?.Duration ?? 0;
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
			(track.Positions, track.Rotations) = Bake( rig, rig.Player.Loop );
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

			if ( rig.Player.Loop )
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
		var step = Time.Delta / (Closing ? CloseDuration : Duration);
		// The vise clip opens the jaw. Idle uses the open endpoint, and the
		// tightening control traverses the same motion in reverse.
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
	bool second;

	protected override void OnEnabled()
	{
		last = -1;
		OnUpdate();
	}

	protected override void OnUpdate()
	{
		if ( !Player.IsValid() || Positions.Length < 2 || Rotations.Length != Positions.Length ) return;
		if ( last == Player.Progress && second == Player.SecondTrack ) return;
		last = Player.Progress;
		second = Player.SecondTrack && ClosingPositions.Length >= 2 && ClosingRotations.Length == ClosingPositions.Length;
		var positions = second ? ClosingPositions : Positions;
		var rotations = second ? ClosingRotations : Rotations;
		var frame = (second && Player.Closing ? 1 - last : last) * (positions.Length - 1);
		var i = Math.Min( (int)frame, positions.Length - 2 );
		LocalPosition = Vector3.Lerp( positions[i], positions[i + 1], frame - i );
		LocalRotation = Rotation.Slerp( rotations[i], rotations[i + 1], frame - i );
	}
}
