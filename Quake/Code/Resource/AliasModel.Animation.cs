using Sandbox.Animation;
using System;

namespace Quake;

partial class AliasModel
{
	private readonly record struct Pose( string Name, float Duration, int Frame );
	private Pose[] animation;
	// View models include flashes in the mesh. Interpolating stretches them across adjacent frames.
	private bool StepAnimation => file.StartsWith( "progs/v_", StringComparison.OrdinalIgnoreCase )
		|| file.ToLowerInvariant() is "progs/flame.mdl" or "progs/flame2.mdl"
		or "progs/braztall.mdl" or "progs/brazshrt.mdl" or "progs/longtrch.mdl" or "progs/flame_pyre.mdl"
		or "progs/h2stuff/newfire.mdl" or "progs/ropex.mdl";
	internal static string Channel( int index ) => $"pose_{index}";

	protected override ResourceLoader ResolveChild( string name, out ResourceType type )
	{
		switch ( System.IO.Path.GetExtension( name ).ToLowerInvariant() )
		{
			case ".vmat" when name == "translucent.vmat":
				type = ResourceType.Material;
				return new SkinMaterial( 0, translucent: true );
			case ".vtex" when name == "translucent.vtex":
				type = ResourceType.Texture;
				return new SkinTexture( game, file, 0, translucent: true );
			case ".vmat" when int.TryParse( System.IO.Path.GetFileNameWithoutExtension( name.AsSpan() ), out int skin ) && skin >= 0:
				type = ResourceType.Material;
				return new SkinMaterial( skin );
			case ".vtex" when int.TryParse( System.IO.Path.GetFileNameWithoutExtension( name.AsSpan() ), out int skin ) && skin >= 0:
				type = ResourceType.Texture;
				return new SkinTexture( game, file, skin );
			case ".skel" when name.Equals( "skeleton.skel", StringComparison.OrdinalIgnoreCase ):
				type = ResourceType.AnimationSkeleton;
				return new Rig();
			case ".ag":
				type = ResourceType.AnimationGraph;
				return new Playback( name[..^3] );
			case ".anim":
				type = ResourceType.AnimationClip;
				return new Sequence( name[..^5] );
			default:
				type = default;
				return null;
		}
	}

	private sealed class Playback( string sequence ) : ResourceLoader<GameMount>
	{
		protected override object Load()
		{
			bool weapon = sequence.EndsWith( ".weapon", StringComparison.OrdinalIgnoreCase );
			bool frames = sequence.EndsWith( ".frames", StringComparison.OrdinalIgnoreCase );
			var name = weapon ? sequence[..^7] + ".loop" : frames ? sequence[..^7] : sequence;
			var clip = Clip.Load( $"{Parent.Path}/{name}.anim" );
			if ( !clip.IsValid() ) return null;
			if ( frames ) return FrameInterpolation.BuildGraph( clip, Path, ((AliasModel)Parent).StepAnimation );
			var graph = new GraphBuilder().WithSkeleton( clip.Skeleton );
			if ( weapon )
			{
				var fire = graph.BoolParameter( "b_attack" );
				var states = graph.StateMachine();
				var idle = states.AddState( graph.ReferencePose() );
				var shot = states.AddState( graph.Clip( clip, new() { ResetTime = fire, SampleRootMotion = false, Looping = false } ) );
				states.SetDefaultState( idle );
				states.AddTransition( idle, shot, fire, new GraphBuilder.TransitionSettings { Duration = 0 } );
				states.AddTransition( shot, idle, states.Completed( shot ), new GraphBuilder.TransitionSettings { Duration = 0 } );
				return graph.Create( states, Path );
			}
			bool loop = sequence.EndsWith( ".loop", StringComparison.OrdinalIgnoreCase );
			return graph.Create( graph.Clip( clip, new() { Looping = loop, SampleRootMotion = false } ), Path );
		}
	}

	private sealed class Rig : ResourceLoader<GameMount>
	{
		protected override object Load()
		{
			var parent = (AliasModel)Parent;
			if ( Model.Load( parent.Path ) is not { IsError: false } ) return null;
			var rig = new SkeletonBuilder().AddBone( "root", Transform.Zero );
			if ( parent.animation.Length > 1 )
				rig.AddMorphChannels( Enumerable.Range( 1, parent.animation.Length - 1 ).Select( Channel ).ToArray() );
			return rig.Create( Path );
		}
	}

	private static ReadOnlySpan<char> SequenceName( ReadOnlySpan<char> name )
	{
		int end = name.Length;
		while ( end > 0 && char.IsAsciiDigit( name[end - 1] ) ) end--;
		return end > 0 ? name[..end].TrimEnd( '_' ) : "frame";
	}

	private sealed class Sequence( string name ) : ResourceLoader<GameMount>
	{
		protected override object Load()
		{
			var parent = (AliasModel)Parent;
			var rig = Skeleton.Load( $"{parent.Path}/skeleton.skel" );
			if ( !rig.IsValid() ) return null;
			var poses = parent.animation;
			bool loop = name.EndsWith( ".loop", StringComparison.OrdinalIgnoreCase );
			string action = loop ? name[..^5] : name;
			int frameIndex = -1;
			bool indexedFrame = action.StartsWith( "frame[", StringComparison.Ordinal ) && action.EndsWith( ']' )
				&& int.TryParse( action.AsSpan( 6, action.Length - 7 ), out frameIndex );
			bool Matches( Pose pose )
			{
				if ( indexedFrame ) return pose.Frame == frameIndex;
				var frame = pose.Name.AsSpan();
				// Some models keep the source mesh filename, e.g. spike1.asc through spike9.asc.
				if ( frame.EndsWith( ".asc", StringComparison.OrdinalIgnoreCase ) && !action.EndsWith( ".asc", StringComparison.OrdinalIgnoreCase ) )
					frame = frame[..^4];
				return SequenceName( frame ).Equals( action, StringComparison.OrdinalIgnoreCase );
			}
			int first, end;
			int dash = action.IndexOf( '-' );
			if ( dash > 0 && int.TryParse( action.AsSpan( 0, dash ), out first )
				&& int.TryParse( action.AsSpan( dash + 1 ), out int lastFrame ) )
			{
				if ( first < 0 || lastFrame < first || lastFrame >= poses.Length ) return null;
				end = lastFrame + 1;
			}
			else
			{
				first = Array.FindIndex( poses, Matches );
				if ( first < 0 ) return null;
				end = first + 1;
				while ( end < poses.Length && Matches( poses[end] ) ) end++;
			}

			var ends = new float[end - first];
			float step = poses[first].Duration;
			bool uniform = true;
			for ( int i = 0; i < ends.Length; i++ )
			{
				float duration = poses[first + i].Duration;
				ends[i] = (i == 0 ? 0 : ends[i - 1]) + duration;
				uniform &= MathF.Abs( duration - step ) < 0.0001f;
			}

			int intervals = uniform ? ends.Length : Math.Max( 1, (int)MathF.Round( ends[^1] * 100 ) );
			var clip = new ClipBuilder { Skeleton = rig, FrameRate = intervals / ends[^1], DisableInterpolation = parent.StepAnimation };
			var samples = new (int From, int To, float Blend)[intervals + 1];
			int pose = 0;
			for ( int sample = 0; sample < intervals; sample++ )
			{
				if ( uniform )
				{
					samples[sample] = (sample, sample, 0);
					continue;
				}
				float t = sample / clip.FrameRate;
				while ( pose + 1 < ends.Length && ends[pose] <= t ) pose++;
				int next = pose + 1 < ends.Length ? pose + 1 : loop ? 0 : pose;
				float blend = (t - (pose == 0 ? 0 : ends[pose - 1])) / poses[first + pose].Duration;
				samples[sample] = (pose, next, clip.DisableInterpolation ? 0 : blend);
			}
			int last = loop ? 0 : ends.Length - 1;
			samples[^1] = (last, last, 0);
			var weights = new float[samples.Length];
			for ( int i = 0; i < ends.Length; i++ )
			{
				if ( first + i == 0 ) continue;
				for ( int j = 0; j < samples.Length; j++ )
				{
					var (from, to, blend) = samples[j];
					weights[j] = (from == i ? 1 - blend : 0) + (to == i ? blend : 0);
				}
				clip.AddMorphTrack( Channel( first + i ), weights );
			}
			if ( clip.FrameCount == 0 )
				foreach ( var sample in samples ) clip.AddFrame( new[] { Transform.Zero } );
			return clip.Create( Path );
		}
	}
}
