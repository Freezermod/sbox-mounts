using System;
using System.Collections.Generic;
using System.IO;

namespace UnityMount.Formats;

/// <summary>Transform channels from the streamed, dense and constant tracks in a Unity 6 generic clip.</summary>
internal sealed class UnityTransformAnimation
{
	internal readonly record struct Binding( uint Path, int Property, int Track );
	readonly record struct Key( float Time, float A, float B, float C, float Value )
	{
		public float Evaluate( float time )
		{
			var t = time - Time;
			return ((A * t + B) * t + C) * t + Value;
		}
	}

	readonly List<Key>[] streamed;
	readonly float[] dense, constant;
	readonly int denseTracks, denseFrames;
	readonly float sampleRate, begin;
	public Binding[] Bindings { get; }
	public float Duration { get; }
	public bool Loop { get; }
	public int Intervals { get; }

	UnityTransformAnimation( UnityReader reader, long end )
	{
		reader.Skip( 4 ); // Legacy, compression, quality
		for ( var i = 0; i < 7; i++ )
			if ( reader.ReadInt32() != 0 ) throw new InvalidDataException( "Expected a generic clip with baked curves." );
		var clipRate = reader.ReadSingle();
		reader.Skip( 32 ); // Wrap mode, bounds and muscle-clip size
		// Unity 6 generic clips still carry the fixed HumanPose and root
		// transform block before the animation data.
		reader.Skip( 1260 );
		var words = reader.Count( 4 );
		var streamEnd = reader.BaseStream.Position + 4L * words;
		if ( streamEnd + 24 > end ) throw new InvalidDataException( "Truncated animation curves." );
		reader.BaseStream.Position = streamEnd;
		streamed = new List<Key>[reader.Count( 1 )];
		denseFrames = reader.ReadInt32();
		denseTracks = reader.ReadInt32();
		sampleRate = reader.ReadSingle();
		begin = reader.ReadSingle();
		dense = Floats( reader );
		constant = Floats( reader );
		if ( denseFrames < 0 || denseTracks < 0 || (long)denseFrames * denseTracks != dense.Length )
			throw new InvalidDataException( "Invalid dense animation curves." );
		var start = reader.ReadSingle();
		Duration = reader.ReadSingle() - start;
		if ( Duration is <= 0 or > 120 || !float.IsFinite( Duration ) || !float.IsFinite( clipRate ) )
			throw new InvalidDataException( "Unsupported animation duration." );
		Intervals = Math.Max( 1, (int)MathF.Round( Duration * Math.Clamp( clipRate, 1, 60 ) ) );
		reader.Skip( 16 ); // Orientation, level, cycle offset and angular speed
		reader.SkipArray( 4 ); // Track indices
		reader.SkipArray( 8 ); // Value deltas
		reader.SkipArray( 4 ); // Reference pose
		reader.Skip( 1 ); // Mirror
		Loop = reader.ReadBoolean();
		reader.Skip( 9 ); // Remaining muscle-clip flags
		reader.Align();

		var bindings = new List<Binding>();
		var count = reader.Count( 28 );
		var track = 0;
		for ( var i = 0; i < count; i++ )
		{
			var path = reader.ReadUInt32();
			var property = reader.ReadInt32();
			reader.Reference();
			var type = reader.ReadInt32();
			reader.Skip( 4 );
			var transform = type == (int)UnityClass.Transform && property is >= 1 and <= 4;
			if ( transform ) bindings.Add( new( path, property, track ) );
			track += transform ? property == 2 ? 4 : 3 : 1;
		}
		if ( track != streamed.Length + denseTracks + constant.Length || reader.BaseStream.Position > end )
			throw new InvalidDataException( "Animation bindings do not match the curve data." );
		Bindings = bindings.ToArray();

		reader.BaseStream.Position = streamEnd - 4L * words;
		while ( reader.BaseStream.Position < streamEnd )
		{
			var time = reader.ReadSingle();
			var keys = reader.Count( 20 );
			if ( reader.BaseStream.Position + keys * 20L > streamEnd ) throw new InvalidDataException( "Truncated animation keys." );
			for ( var i = 0; i < keys; i++ )
			{
				var index = reader.ReadInt32();
				var key = new Key( time, reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle() );
				if ( (uint)index >= streamed.Length ) throw new InvalidDataException( "Invalid animation track index." );
				// Unity's start sentinel is far before zero and can overflow the polynomial.
				if ( time >= 0 && float.IsFinite( time ) ) (streamed[index] ??= []).Add( key );
			}
		}
	}

	static float[] Floats( UnityReader reader )
	{
		var values = new float[reader.Count( 4 )];
		for ( var i = 0; i < values.Length; i++ ) values[i] = reader.ReadSingle();
		return values;
	}

	public static UnityTransformAnimation Read( Asset asset )
	{
		using var reader = asset.Open();
		reader.SkipBlob();
		return new( reader, asset.Entry.Offset + asset.Entry.Size );
	}

	// A full Euler revolution lands on the starting pose too. Such loops
	// already contain their closing frame and need no extra interpolation.
	public bool EndsAtStart()
	{
		if ( Bindings.Length == 0 ) return false;
		foreach ( var binding in Bindings )
		{
			if ( binding.Property == 3 ) return false; // Scale is not baked by the fixture player.
			for ( var i = 0; i < (binding.Property == 2 ? 4 : 3); i++ )
			{
				var channel = binding.Track + i;
				var delta = Sample( channel, Duration ) - Sample( channel, 0 );
				if ( binding.Property == 4 ) delta = MathF.IEEERemainder( delta, 360 );
				if ( !float.IsFinite( delta ) || Math.Abs( delta ) > 0.001f ) return false;
			}
		}
		return true;
	}

	public float Sample( int track, float time )
	{
		if ( track < streamed.Length )
		{
			var keys = streamed[track];
			if ( keys is null ) return 0;
			var low = 0;
			var high = keys.Count;
			while ( low + 1 < high )
			{
				var middle = (low + high) / 2;
				if ( keys[middle].Time <= time ) low = middle;
				else high = middle;
			}
			return low == keys.Count - 1 || time <= keys[low].Time ? keys[low].Value : keys[low].Evaluate( time );
		}

		track -= streamed.Length;
		if ( track >= denseTracks ) return constant[track - denseTracks];
		var frame = Math.Clamp( (time - begin) * sampleRate, 0, denseFrames - 1 );
		var first = (int)frame;
		var left = dense[first * denseTracks + track];
		var right = dense[Math.Min( first + 1, denseFrames - 1 ) * denseTracks + track];
		return left + (right - left) * (frame - first);
	}
}
