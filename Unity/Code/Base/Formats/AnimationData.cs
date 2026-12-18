
namespace Unity;

/// <summary>An animation clip, as curves that each drive one object's position, rotation or scale.</summary>
internal sealed class AnimationData
{
	public enum Target
	{
		Position = 1,
		Rotation = 2,
		Scale = 3,
		Euler = 4
	}

	/// <summary>
	/// A property, as the checksum of its object's path below the animator, and the first of its curves. Euler angles also have the
	/// order in which to turn around the axes.
	/// </summary>
	public readonly record struct Binding( uint Path, Target Target, int Curve, string Order );

	static readonly string[] orders = ["XYZ", "XZY", "YZX", "YXZ", "ZXY", "ZYX"];

	/// <summary>A cubic that starts at a time and runs until the curve's next key.</summary>
	readonly record struct Key( float Time, float A, float B, float C, float D );

	public string Name { get; }
	public float SampleRate { get; }
	public float Start { get; }
	public float Stop { get; }
	public bool IsLooping { get; }

	/// <summary>Whether the game moves the character along with the root bone, rather than the bone away from the character.</summary>
	public bool MovesObject { get; }

	/// <summary>The same for turning around.</summary>
	public bool TurnsObject { get; }

	/// <summary>Whether a person starts where and facing the way they were made, rather than at the character's own place.</summary>
	public bool KeepsPosition { get; }
	public bool KeepsFacing { get; }

	/// <summary>Whether it moves the muscles of any person, rather than the bones of one skeleton.</summary>
	public bool IsHumanoid { get; }
	public bool IsMirrored { get; }
	public List<Binding> Bindings { get; } = [];

	readonly Dictionary<uint, int> muscles = [];
	readonly Key[][] streamed;
	readonly float[] dense;
	readonly int denseCurves, denseFrames;
	readonly float denseRate, denseStart;
	readonly float[] constant;

	public AnimationData( ObjectRef asset )
	{
		var reader = asset.Open();
		Name = reader.String();
		reader.Skip( 4 ); // flags

		// Clips for the older animation component keep all their curves in these lists instead.
		for ( int i = 0; i < 7; i++ )
			if ( reader.Count() != 0 )
				throw new NotSupportedException( $"Animation {Name} is a legacy clip." );
		SampleRate = reader.Single();
		reader.Skip( 4 + 24 + 4 ); // wrap mode, bounds, size

		const int transform = 40;
		reader.Skip( transform + 28 ); // pose that additive clips are relative to
		reader.SkipArray( 64 );
		for ( int i = 0; i < 2; i++ )
		{
			reader.Skip( transform );
			reader.Skip( reader.Count( 4 ) * 4 + 16 );
		}
		reader.SkipArray( 4 );
		reader.SkipArray( 12 );
		reader.Skip( transform * 4 + 12 ); // root and feet at the ends, speed

		var stream = reader.Array( reader.UInt32 );
		streamed = ReadStreamed( stream, reader.Int32() );
		denseFrames = reader.Int32();
		denseCurves = reader.Int32();
		denseRate = reader.Single();
		denseStart = reader.Single();
		dense = reader.Array( reader.Single );
		constant = reader.Array( reader.Single );
		Start = reader.Single();
		Stop = reader.Single();
		reader.Skip( 16 ); // root offsets
		reader.SkipArray( 4 ); // muscle curve indices
		reader.SkipArray( 8 ); // value differences
		reader.SkipArray( 4 ); // reference pose
		IsMirrored = reader.Bool();
		IsLooping = reader.Bool();
		reader.Skip( 1 );
		TurnsObject = !reader.Bool();
		reader.Skip( 1 );
		bool keepsTravel = reader.Bool();
		reader.Skip( 1 );
		KeepsFacing = reader.Bool();
		reader.Skip( 1 );
		KeepsPosition = reader.Bool();
		reader.Skip( 1 );
		reader.Align();

		int curve = 0;
		for ( int i = reader.Count( 24 ); i > 0; i-- )
		{
			uint path = reader.UInt32(), attribute = reader.UInt32();
			reader.Skip( 12 );
			var type = (ClassId)reader.Int32();
			const int muscle = 8, rootPosition = 7, leftFoot = 14;
			int custom = reader.Byte();
			if ( custom == muscle && type == ClassId.Animator )
			{
				muscles[attribute] = curve;
				if ( attribute >= leftFoot ) IsHumanoid = true;
				else if ( attribute >= rootPosition ) MovesObject = !keepsTravel;
			}
			reader.Align();
			if ( type == ClassId.Transform )
			{
				Bindings.Add( new( path, (Target)attribute, curve, orders[custom % orders.Length] ) );
				curve += (Target)attribute == Target.Rotation ? 4 : 3;
			}
			else
				curve++;
		}
	}

	static Key[][] ReadStreamed( ReadOnlySpan<uint> data, int curveCount )
	{
		static float Single( uint value ) => BitConverter.UInt32BitsToSingle( value );

		var curves = new List<Key>[curveCount];
		for ( int i = 0; i < curves.Length; i++ ) curves[i] = [];
		while ( data.Length >= 2 )
		{
			float time = Single( data[0] );
			int keys = (int)data[1];
			data = data[2..];
			for ( int i = 0; i < keys; i++, data = data[5..] )
				curves[(int)data[0]].Add( new( time, Single( data[1] ), Single( data[2] ), Single( data[3] ), Single( data[4] ) ) );
		}
		return Array.ConvertAll( curves, c => c.ToArray() );
	}

	public float Evaluate( int curve, float time )
	{
		if ( curve < streamed.Length )
		{
			var keys = streamed[curve];
			if ( keys.Length == 0 ) return 0;
			int low = 0, high = keys.Length - 1;
			while ( low < high )
			{
				int middle = (low + high + 1) / 2;
				if ( keys[middle].Time <= time ) low = middle;
				else high = middle - 1;
			}
			var key = keys[low];
			// The first keys start infinitely early, and hold their value.
			float t = float.IsFinite( key.Time ) ? time - key.Time : 0;
			return ((key.A * t + key.B) * t + key.C) * t + key.D;
		}

		curve -= streamed.Length;
		if ( curve < denseCurves )
		{
			float frame = Math.Clamp( (time - denseStart) * denseRate, 0, denseFrames - 1 );
			int first = (int)frame, second = Math.Min( first + 1, denseFrames - 1 );
			return MathX.Lerp( dense[first * denseCurves + curve], dense[second * denseCurves + curve], frame - first );
		}
		return constant[curve - denseCurves];
	}

	/// <summary>Muscles, and what else people's clips animate, are at 0 where a clip has no curve for them.</summary>
	public float Muscle( int index, float time ) => muscles.TryGetValue( (uint)index, out int curve ) ? Evaluate( curve, time ) : 0;

	public Vector3 EvaluateVector( int curve, float time ) =>
		new( Evaluate( curve, time ), Evaluate( curve + 1, time ), Evaluate( curve + 2, time ) );

	public Rotation EvaluateRotation( int curve, float time ) =>
		new Rotation( Evaluate( curve, time ), Evaluate( curve + 1, time ), Evaluate( curve + 2, time ), Evaluate( curve + 3, time ) ).Normal;
}
