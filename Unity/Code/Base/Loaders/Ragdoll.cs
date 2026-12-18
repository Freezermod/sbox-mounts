namespace Unity;

/// <summary>Makes a ragdoll out of a skeleton and the vertices that hang from each of its bones.</summary>
internal static class Ragdoll
{
	/// <summary>Parts smaller than this share of the whole character move along with what they're attached to.</summary>
	const float SmallestLimb = 0.12f;

	/// <summary>In units. Physics can't keep anything smaller still.</summary>
	const float ShortestLimb = 4;
	const float Swing = 35, Twist = 15;

	/// <summary>In kilograms. Limbs that are too light get thrown around by the heavier ones.</summary>
	const float LightestLimb = 0.2f;

	/// <param name="bones">The skeleton, with parents before their children.</param>
	/// <param name="skin">The vertices that follow each bone the most.</param>
	public static void Add( ModelBuilder builder, (string Name, int Parent, Transform Pose)[] bones, List<Vector3>[] skin )
	{
		float smallest = Math.Max( BBox.FromPoints( skin.SelectMany( s => s ) ).Size.Length * SmallestLimb, ShortestLimb );
		for ( int i = bones.Length - 1; i > 0; i-- )
		{
			if ( skin[i].Count == 0 || BBox.FromPoints( skin[i] ).Size.Length >= smallest ) continue;
			skin[bones[i].Parent].AddRange( skin[i] );
			skin[i].Clear();
		}

		// The root is on the ground between their feet. It's no limb, even if something hangs from it.
		if ( skin.Skip( 1 ).Any( s => s.Count > 0 ) ) skin[0].Clear();

		var bodies = new Dictionary<int, int>();
		var surface = Surface.FindByName( "flesh" );
		for ( int i = 0; i < bones.Length; i++ )
		{
			if ( skin[i].Count == 0 ) continue;
			var pose = bones[i].Pose;
			var limb = Fit( [.. skin[i].Select( p => pose.PointToLocal( p ) )] );
			float volume = MathF.PI * limb.Radius * limb.Radius * (limb.CenterA.Distance( limb.CenterB ) + limb.Radius * 4 / 3);
			// Bodies are about as heavy as water.
			float mass = volume / (Space.Scale * Space.Scale * Space.Scale) * 1000;
			var body = builder.AddBody( Math.Max( mass, LightestLimb ), surface, bones[i].Name ).SetBindPose( pose ).SetDamping( 0.1f, 1 );
			if ( limb.CenterA.AlmostEqual( limb.CenterB, 0.01f ) ) body.AddSphere( new( limb.CenterA, limb.Radius ) );
			else body.AddCapsule( limb );
			bodies[i] = bodies.Count;

			int parent = bones[i].Parent;
			while ( parent >= 0 && !bodies.ContainsKey( parent ) ) parent = bones[parent].Parent;
			if ( parent < 0 ) parent = bodies.Keys.First();
			if ( parent == i ) continue;

			// Limbs twist around their own length.
			var along = (limb.CenterA + limb.CenterB) / 2;
			var frame = new Transform( Vector3.Zero, along.IsNearZeroLength ? Rotation.Identity : Rotation.FromToRotation( Vector3.Up, along.Normal ) );
			builder.AddBallJoint( bodies[i], bodies[parent], frame, bones[parent].Pose.ToLocal( pose.ToWorld( frame ) ) )
				.WithSwingLimit( Swing ).WithTwistLimit( -Twist, Twist );
		}
	}

	/// <summary>A capsule along the direction that points are spread out the furthest.</summary>
	static Capsule Fit( Vector3[] points )
	{
		var center = points.Aggregate( Vector3.Zero, ( sum, p ) => sum + p ) / points.Length;
		var axis = new Vector3( 1, 0.9f, 0.8f ).Normal;
		for ( int i = 0; i < 16; i++ )
		{
			var next = points.Aggregate( Vector3.Zero, ( sum, p ) => sum + (p - center) * (p - center).Dot( axis ) );
			if ( next.IsNearZeroLength ) break;
			axis = next.Normal;
		}

		// Ears, whiskers and loose clothes are left out.
		static float Most( IEnumerable<float> values, float share ) => values.Order().ToArray() is var sorted ? sorted[(int)((sorted.Length - 1) * share)] : 0;
		float radius = Math.Max( Most( points.Select( p => ((p - center) - axis * (p - center).Dot( axis )).Length ), 0.6f ), 0.1f );
		float start = Most( points.Select( p => (p - center).Dot( axis ) ), 0.05f ) + radius, end = Most( points.Select( p => (p - center).Dot( axis ) ), 0.95f ) - radius;
		if ( start > end ) start = end = (start + end) / 2;
		return new( center + axis * start, center + axis * end, radius );
	}
}
