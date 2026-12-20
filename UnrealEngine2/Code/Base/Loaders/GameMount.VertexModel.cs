using Sandbox;
using Sandbox.Animation;
using Sandbox.Mounting;
using System;
using System.Linq;
using UnrealEngine2.Formats;

namespace UnrealEngine2.Base;

public abstract partial class GameMount
{
	sealed class VertexModel( string file, UnrealPackage package, UnrealPackage.Export export ) : ResourceLoader<GameMount>
	{
		UnrealAnimation.Sequence[] sequences;
		int frameCount;

		protected override ResourceLoader ResolveChild( string name, out ResourceType type )
		{
			if ( name.Equals( "skeleton.skel", StringComparison.OrdinalIgnoreCase ) )
			{
				type = ResourceType.AnimationSkeleton;
				return new AnimationResource();
			}
			if ( name.EndsWith( ".anim", StringComparison.OrdinalIgnoreCase ) )
			{
				type = ResourceType.AnimationClip;
				return new AnimationResource( name[..^5] );
			}
			if ( name.EndsWith( ".ag", StringComparison.OrdinalIgnoreCase ) )
			{
				type = ResourceType.AnimationGraph;
				return new LoopingClipGraph( null, name[..^3] );
			}
			type = default;
			return null;
		}

		sealed class AnimationResource( string name = null ) : ResourceLoader<GameMount>
		{
			protected override object Load()
			{
				var parent = (VertexModel)Parent;
				if ( Model.Load( parent.Path ) is not { IsError: false } ) return null;
				if ( name is null )
				{
					var rig = new SkeletonBuilder().AddBone( "root", Transform.Zero );
					if ( parent.frameCount > 1 )
						rig.AddMorphChannels( Enumerable.Range( 1, parent.frameCount - 1 ).Select( i => $"frame_{i}" ).ToArray() );
					return rig.Create( Path );
				}

				var sequence = Array.Find( parent.sequences, s => s.Name.Equals( name, StringComparison.OrdinalIgnoreCase ) );
				if ( sequence is null ) return null;
				var clip = new ClipBuilder { Skeleton = Skeleton.Load( $"{parent.Path}/skeleton.skel" ), FrameRate = sequence.Rate };
				var weights = new float[sequence.Frames];
				for ( int i = 0; i < weights.Length; i++ )
				{
					int frame = sequence.FirstFrame + i;
					if ( frame == 0 ) continue;
					weights[i] = 1;
					clip.AddMorphTrack( $"frame_{frame}", weights );
					weights[i] = 0;
				}
				if ( clip.FrameCount == 0 ) clip.AddFrame( new[] { Transform.Zero } );
				return clip.Create( Path );
			}
		}

		protected override object Load()
		{
			using var stream = Host.files.OpenRead( file );
			var source = UnrealVertexMesh.Read( stream, package, export );
			sequences = source.Sequences;
			frameCount = source.Positions.Length / source.VerticesPerFrame;
			var builder = Model.Builder.WithName( Path );

			var owner = System.IO.Path.GetFileNameWithoutExtension( file );
			const float degrees = 360f / 65536;
			var basis = Rotation.From( -source.Rotation.Pitch * degrees, -source.Rotation.Yaw * degrees, source.Rotation.Roll * degrees );
			float units = Host.UnitsToInches;
			Vector3 Position( int i ) => basis * ToEngine( (source.Positions[i] - source.Origin) * source.Scale ) * units;
			Vector3 Normal( int i )
			{
				uint n = source.Normals[i];
				var normal = new Vector3( (n & 1023) - 512f, ((n >> 10) & 1023) - 512f, ((n >> 20) & 1023) - 512f );
				return basis * ToEngine( normal / source.Scale ).Normal;
			}

			var bounds = BBox.FromPositionAndSize( Position( 0 ), 0 );
			foreach ( var section in source.Faces.GroupBy( face => face.MaterialSlot ) )
			{
				var slot = source.Materials[section.Key].TextureSlot;
				var mesh = new Mesh( Host.LoadMaterial( package, source.Textures[slot], owner ) );
				int[] indices = new int[section.Count() * 3];
				int index = 0;
				foreach ( var face in section )
				{
					indices[index++] = face.A;
					indices[index++] = face.B;
					indices[index++] = face.C;
				}

				var vertices = new SkinVertex[source.Wedges.Length];

				for ( int i = 0; i < vertices.Length; i++ )
				{
					var wedge = source.Wedges[i];
					vertices[i] = new SkinVertex { Position = Position( wedge.Point ), Uv = wedge.Uv, Weights = new( 255, 0, 0, 0 ) };
					(vertices[i].Normal, vertices[i].Tangent) = VertexFrame( Normal( wedge.Point ) );
					bounds = bounds.AddPoint( vertices[i].Position );
				}
				mesh.CreateVertexBuffer<SkinVertex>( vertices.Length, vertices );
				mesh.CreateIndexBuffer( indices.Length, indices );

				// Frame zero is the base mesh. Each subsequent shape is relative to it.
				var deltas = new MorphDelta[vertices.Length];
				for ( int offset = source.VerticesPerFrame; offset < source.Positions.Length; offset += source.VerticesPerFrame )
				{
					for ( int i = 0; i < vertices.Length; i++ )
					{
						int point = offset + source.Wedges[i].Point;
						var position = Position( point );
						deltas[i] = new( i, position - vertices[i].Position, Normal( point ) - vertices[i].Normal );
						bounds = bounds.AddPoint( position );
					}
					mesh.AddMorph( $"frame_{offset / source.VerticesPerFrame}", deltas );
				}
				mesh.Bounds = bounds;
				builder.AddMesh( mesh );
			}
			builder.AddBone( "root", Vector3.Zero, Rotation.Identity, bounds );
			return builder.Create();
		}
	}
}
