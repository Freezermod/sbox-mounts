using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityMount.Formats;
using UnityMount.Resources;
using NMatrix = System.Numerics.Matrix4x4;
using NVector3 = System.Numerics.Vector3;

namespace UnityMount.Phasmophobia;

internal sealed partial class PhasmophobiaScene
{
	sealed partial class SceneBuilder
	{
		readonly record struct Reveal( UnityScene.Collider Box, long StopEmitter );
		readonly Dictionary<long, MountedFixtureAnimation> stopOnReveal = [];

		// Support only a local animator trigger followed by a particle stop.
		// Never dispatch arbitrary UnityEvent method names.
		Dictionary<long, Reveal> ReadReveals()
		{
			var results = new Dictionary<long, Reveal>();
			using var source = scene.File.Open();
			foreach ( var input in scene.Behaviours.Values )
			{
				if ( input.Type != "FixedEventTrigger" || !scene.World( input.Object ).Active ) continue;
				var box = scene.BoxColliders.Values.FirstOrDefault( b => b.Object == input.Object && b.Trigger );
				if ( box.Object == 0 ) continue;
				try
				{
					using var reader = input.Open();
					reader.Skip( 24 ); // Trigger options
					var animator = Target( UnityClass.Animator, "SetTrigger", 5 );
					var particles = Target( UnityClass.ParticleSystem, "Stop", 1 );
					reader.Skip( 8 ); // Trailing trigger settings
					if ( animator == 0 || particles == 0 || reader.BaseStream.Position != reader.BaseStream.Length ||
						scene.Parent( animator ) != input.Object || scene.Parent( particles ) != input.Object ) continue;
					results[animator] = new( box, particles );

					long Target( UnityClass type, string method, int mode )
					{
						if ( reader.ReadInt32() != 1 ) return 0;
						var target = reader.Reference();
						reader.SkipBlob();
						if ( reader.Text() != method || reader.ReadInt32() != mode ) return 0;
						reader.Reference();
						reader.SkipBlob();
						reader.Skip( 8 );
						reader.SkipBlob();
						reader.Skip( 4 );
						if ( reader.ReadInt32() is not (1 or 2) || target.File != 0 ||
							!scene.File.Objects.TryGetValue( target.Id, out var entry ) || entry.Class != type ) return 0;
						source.At( entry );
						return source.Reference().Id;
					}
				}
				catch ( Exception error ) when ( error is IOException or InvalidDataException )
				{
					// Unknown layout. Keep the original resting mesh and emitter.
				}
			}
			return results;
		}

		void BindReveal( MountedFixtureAnimation player, Reveal reveal )
		{
			var box = reveal.Box;
			var world = scene.World( box.Object ).Matrix;
			NMatrix.Decompose( world, out var scale, out var rotation, out _ );
			var trigger = new GameObject( root, true, scene.Nodes[box.Object].Name )
			{
				LocalPosition = UnityCoordinates.Position( NVector3.Transform( box.Center, world ) ),
				LocalRotation = UnityCoordinates.Orientation( rotation )
			};
			player.RevealVolume = trigger;
			player.HalfSize = UnityCoordinates.Size( box.Size * NVector3.Abs( scale ) ) * 0.5f;
			stopOnReveal[reveal.StopEmitter] = player;
		}
	}
}
