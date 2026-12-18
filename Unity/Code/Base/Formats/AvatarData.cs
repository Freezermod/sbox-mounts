namespace Unity;

/// <summary>
/// The objects of a skeleton that animations move. People's also has how their muscles turn it, so that they can share animations
/// whatever their size. Everything here is in Unity's space.
/// </summary>
internal sealed class AvatarData
{
	/// <summary>In the order that Unity stores them. Each left part has its right part after it.</summary>
	enum Part
	{
		Hips, LeftUpperLeg, RightUpperLeg, LeftLowerLeg, RightLowerLeg, LeftFoot, RightFoot,
		Spine, Chest, UpperChest, Neck, Head,
		LeftShoulder, RightShoulder, LeftUpperArm, RightUpperArm, LeftLowerArm, RightLowerArm, LeftHand, RightHand,
		LeftToes, RightToes, LeftEye, RightEye, Jaw
	}

	/// <summary>How a part turns. Its own X axis runs along the bone once <see cref="After"/> is applied.</summary>
	readonly record struct Joint( Rotation Before, Rotation After, Vector3 Sign, Vector3 Min, Vector3 Max, float Length );

	readonly record struct Node( int Parent, int Joint );

	const int Twist = 0, Side = 1, Bend = 2;
	const int RootPosition = 7, RootRotation = 10, FirstMuscle = 42;

	static readonly (Part Part, int Axis)[] leg = [(Part.LeftUpperLeg, Bend), (Part.LeftUpperLeg, Side), (Part.LeftUpperLeg, Twist),
		(Part.LeftLowerLeg, Bend), (Part.LeftLowerLeg, Twist), (Part.LeftFoot, Bend), (Part.LeftFoot, Side), (Part.LeftToes, Bend)];
	static readonly (Part Part, int Axis)[] arm = [(Part.LeftShoulder, Bend), (Part.LeftShoulder, Side),
		(Part.LeftUpperArm, Bend), (Part.LeftUpperArm, Side), (Part.LeftUpperArm, Twist),
		(Part.LeftLowerArm, Bend), (Part.LeftLowerArm, Twist), (Part.LeftHand, Bend), (Part.LeftHand, Side)];

	/// <summary>What each muscle turns, in the order of the curves that animate them.</summary>
	static readonly (Part Part, int Axis)[] muscles = [
		.. new[] { Part.Spine, Part.Chest, Part.UpperChest, Part.Neck, Part.Head }.SelectMany( p => new[] { (p, Bend), (p, Side), (p, Twist) } ),
		(Part.LeftEye, Bend), (Part.LeftEye, Side), (Part.RightEye, Bend), (Part.RightEye, Side), (Part.Jaw, Bend), (Part.Jaw, Side),
		.. leg, .. leg.Select( m => (m.Part + 1, m.Axis) ), .. arm, .. arm.Select( m => (m.Part + 1, m.Axis) )];

	/// <summary>The checksums of the paths of all objects in the skeleton.</summary>
	public uint[] Paths { get; }
	public bool IsHuman { get; }

	/// <summary>The same for the parts of a person's body, with their indices in <see cref="Pose"/>. The first one is the hips.</summary>
	public (uint Path, int Index)[] Body { get; } = [];

	readonly Node[] nodes;
	readonly Joint[] joints;
	readonly Transform[] rest;
	readonly int[] parts;
	readonly float[] masses;
	readonly float scale;
	readonly Vector3 hipsCenter;

	public AvatarData( ObjectRef asset )
	{
		var reader = asset.Open();
		reader.SkipBytes();
		reader.Skip( 4 ); // size
		reader.SkipArray( 8 ); // skeleton nodes
		Paths = reader.Array( reader.UInt32 );
		reader.SkipArray( 76 ); // joint axes
		reader.SkipArray( 40 ); // pose
		reader.SkipArray( 40 ); // default pose
		reader.SkipArray( 4 ); // names

		var root = Transform( reader );
		(nodes, var paths, joints) = Skeleton( reader );
		rest = reader.Array( () => Transform( reader ) );
		for ( int i = 0; i < 2; i++ ) reader.SkipArray( 4 ); // fingers
		parts = reader.Array( reader.Int32 );
		masses = reader.Array( reader.Single );
		scale = reader.Single();

		IsHuman = parts.Length > (int)Part.Jaw && parts[(int)Part.Hips] >= 0;
		if ( !IsHuman ) return;
		Body = [.. parts.Where( p => p >= 0 ).Select( p => (paths[p], p) )];

		// The hips' own centre isn't along a bone. It's where it makes the whole body balance at the point that the avatar has.
		var world = World( rest );
		var hips = world[parts[0]];
		hipsCenter = hips.Rotation.Inverse * ((root.Position - LimbCenter( world )) / masses[0] - hips.Position);
	}

	static (Node[] Nodes, uint[] Paths, Joint[] Joints) Skeleton( ObjectReader reader ) => (
		reader.Array( () => new Node( reader.Int32(), reader.Int32() ) ),
		reader.Array( reader.UInt32 ),
		reader.Array( () =>
		{
			var joint = new Joint( reader.Quaternion(), reader.Quaternion(), reader.Vector3(), reader.Vector3(), reader.Vector3(), reader.Single() );
			reader.Skip( 4 ); // type
			return joint;
		} ));

	static Transform Transform( ObjectReader reader ) => new( reader.Vector3(), reader.Quaternion(), reader.Vector3() );

	/// <summary>Places the body like a clip does. The result is relative to each object's parent. Only the hips also move.</summary>
	public Transform[] Pose( AnimationData clip, float time )
	{
		var angles = new Vector3[parts.Length];
		for ( int i = 0; i < muscles.Length; i++ )
		{
			var (part, axis) = muscles[i];
			float value = clip.Muscle( FirstMuscle + i, time );
			if ( clip.IsMirrored )
			{
				if ( Opposite( part ) == part && axis != Bend ) value = -value;
				part = Opposite( part );
			}
			angles[(int)part][axis] = value;
		}

		var pose = rest.ToArray();
		for ( int i = 1; i < parts.Length; i++ )
		{
			if ( parts[i] < 0 || nodes[parts[i]].Joint < 0 ) continue;
			var joint = joints[nodes[parts[i]].Joint];
			// Each muscle goes from -1 to 1, with the resting pose at 0.
			var half = new Vector3();
			for ( int axis = 0; axis < 3; axis++ )
			{
				float value = angles[i][axis];
				half[axis] = MathF.Tan( value * (value < 0 ? -joint.Min[axis] : joint.Max[axis]) * joint.Sign[axis] / 2 );
			}
			var turn = new Rotation( 0, half.y, half.z, 1 ).Normal * new Rotation( half.x, 0, 0, 1 ).Normal;
			pose[parts[i]].Rotation = joint.Before * turn * joint.After.Inverse;
		}

		// Clips place the body's centre and direction, so the hips go where those end up right.
		var world = World( pose );
		var hips = world[parts[0]];
		var center = LimbCenter( world ) + masses[0] * (hips.Position + hips.Rotation * hipsCenter);
		var (position, rotation) = Root( clip, time );
		rotation *= Direction( world ).Inverse;
		var moved = new Transform( position + rotation * (hips.Position - center), rotation * hips.Rotation );
		int parent = nodes[parts[0]].Parent;
		pose[parts[0]] = parent < 0 ? moved : world[parent].ToLocal( moved );
		return pose;
	}

	/// <summary>Where the body's centre is and which way it faces, without the part of the movement that moves the whole character.</summary>
	(Vector3 Position, Rotation Rotation) Root( AnimationData clip, float time )
	{
		var (position, rotation) = Read( time );
		var (startPosition, startRotation) = Read( clip.Start );
		float yaw = Yaw( rotation ), startYaw = Yaw( startRotation );
		// What moves the character is taken away, up to where the clip starts. Clips that aren't kept where they were made start at 0.
		float turn = (clip.TurnsObject ? yaw - startYaw : 0) + (clip.KeepsFacing ? 0 : startYaw);
		var ground = (clip.MovesObject ? position - startPosition : default) + (clip.KeepsPosition ? default : startPosition);
		var back = Around( -turn );
		return (back * (position - ground.WithY( 0 )), back * rotation);

		(Vector3, Rotation) Read( float at )
		{
			float Curve( int index ) => clip.Muscle( index, at );
			var position = new Vector3( Curve( RootPosition ), Curve( RootPosition + 1 ), Curve( RootPosition + 2 ) );
			var rotation = new Rotation( Curve( RootRotation ), Curve( RootRotation + 1 ), Curve( RootRotation + 2 ), Curve( RootRotation + 3 ) );
			// Clips for only the upper body leave it where it stands.
			if ( rotation.x == 0 && rotation.y == 0 && rotation.z == 0 && rotation.w == 0 ) return (new( 0, scale, 0 ), Rotation.Identity);
			return clip.IsMirrored
				? (new Vector3( -position.x, position.y, position.z ) * scale, new Rotation( rotation.x, -rotation.y, -rotation.z, rotation.w ).Normal)
				: (position * scale, rotation.Normal);
		}
	}

	static float Yaw( Rotation rotation )
	{
		var forward = rotation * new Vector3( 0, 0, 1 );
		return MathF.Atan2( forward.x, forward.z );
	}

	static Rotation Around( float yaw ) => new( 0, MathF.Sin( yaw / 2 ), 0, MathF.Cos( yaw / 2 ) );

	static Part Opposite( Part part ) => part switch
	{
		>= Part.LeftUpperLeg and <= Part.RightFoot => (Part)((((int)part - 1) ^ 1) + 1),
		>= Part.LeftShoulder and <= Part.RightEye => (Part)((int)part ^ 1),
		_ => part
	};

	Transform[] World( Transform[] pose )
	{
		var world = new Transform[pose.Length];
		for ( int i = 0; i < world.Length; i++ ) world[i] = nodes[i].Parent < 0 ? pose[i] : world[nodes[i].Parent].ToWorld( pose[i] );
		return world;
	}

	/// <summary>The sum of where all parts but the hips have their weight, halfway along their bones.</summary>
	Vector3 LimbCenter( Transform[] world )
	{
		var sum = Vector3.Zero;
		for ( int i = 1; i < parts.Length; i++ )
		{
			if ( parts[i] < 0 ) continue;
			var part = world[parts[i]];
			var center = part.Position;
			if ( nodes[parts[i]].Joint is >= 0 and var joint )
				center += part.Rotation * (joints[joint].After * new Vector3( joints[joint].Length / 2, 0, 0 ));
			sum += center * masses[i];
		}
		return sum;
	}

	/// <summary>The body goes up from the legs to the arms, and to the right from the left ones to the right ones.</summary>
	Rotation Direction( Transform[] world )
	{
		Vector3 At( Part part ) => world[parts[(int)part]].Position;
		var up = (At( Part.LeftUpperArm ) + At( Part.RightUpperArm ) - At( Part.LeftUpperLeg ) - At( Part.RightUpperLeg )).Normal;
		var right = At( Part.RightUpperArm ) - At( Part.LeftUpperArm ) + At( Part.RightUpperLeg ) - At( Part.LeftUpperLeg );
		var forward = Vector3.Cross( right, up ).Normal;
		right = Vector3.Cross( up, forward );
		var q = System.Numerics.Quaternion.CreateFromRotationMatrix( new(
			right.x, right.y, right.z, 0,
			up.x, up.y, up.z, 0,
			forward.x, forward.y, forward.z, 0,
			0, 0, 0, 1 ) );
		return new( q.X, q.Y, q.Z, q.W );
	}
}
