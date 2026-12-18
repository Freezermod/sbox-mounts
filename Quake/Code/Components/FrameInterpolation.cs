using Sandbox.Animation;

namespace Quake;

internal struct FrameInterpolation
{
	private Graph graph;
	private int frame;
	private TimeSince changed;
	private bool blending;

	internal static Graph BuildGraph( Clip clip, string path, bool stepped = false )
	{
		var graph = new GraphBuilder().WithSkeleton( clip.Skeleton );
		int last = System.Math.Max( 1, clip.FrameCount - 1 );
		var frame = graph.FloatParameter( "frame", 0, last );
		var previous = stepped ? default : graph.FloatParameter( "previousFrame", 0, last );
		var weight = stepped ? default : graph.FloatParameter( "previousWeight", 0, 1 );
		var current = graph.Pose( clip, graph.Divide( frame, last ) );
		if ( stepped ) return graph.Create( current, path );
		var from = graph.Pose( clip, graph.Divide( previous, last ) );
		return graph.Create( graph.Blend( current, from, weight ), path );
	}

	internal void SetGraph( SkinnedModelRenderer renderer, Graph next )
	{
		if ( renderer.Animation.Graph == next ) return;
		renderer.Animation.Graph = next;
		this = default;
	}

	internal void Show( SkinnedModelRenderer renderer, int next )
	{
		if ( !renderer.IsValid() || renderer.Animation.Graph is not { } active ) return;
		var parameters = renderer.Animation.Parameters;
		if ( graph != active )
		{
			graph = active;
			frame = 0;
			blending = false;
			parameters.TrySet( "previousWeight", 0f );
			parameters.TrySet( "frame", 0f );
		}
		if ( next != frame )
		{
			blending = parameters.TrySet( "previousFrame", (float)frame );
			parameters.TrySet( "frame", (float)next );
			frame = next;
			changed = 0;
		}
		if ( !blending ) return;
		float weight = System.Math.Clamp( 1f - changed * 10f, 0f, 1f );
		parameters.TrySet( "previousWeight", weight );
		blending = weight > 0;
	}
}
