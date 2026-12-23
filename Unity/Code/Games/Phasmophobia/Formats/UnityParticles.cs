using System;
using System.IO;
using System.Linq;
using NVector3 = System.Numerics.Vector3;
using NVector4 = System.Numerics.Vector4;

namespace UnityMount.Formats;

internal static class UnityParticles
{
	internal readonly record struct Key( float Time, float Value, float InSlope, float OutSlope );
	internal readonly record struct Range( float Min, float Max, Key[] Keys = null )
	{
		public float Mean => (Min + Max) * 0.5f;
	}
	internal readonly record struct ColorKey( float Time, NVector4 Value );
	internal readonly record struct Shape( int Type, NVector3 Offset, NVector3 Rotation, NVector3 Scale,
		float Radius, float Thickness, float Angle, float Length );
	internal readonly record struct Burst( float Time, Range Count, int Cycles, float Interval, float Chance );
	internal readonly record struct Sheet( int Columns, int Rows, float FramesPerSecond, int FirstFrame, int FrameCount );
	internal sealed record Source( long Object, float Duration, float Speed, float Delay, bool Prewarm, bool Autoplay, int Limit,
		Range Lifetime, Range StartSpeed, Range StartSize, Range StartRoll, NVector4 Tint, float Gravity,
		Shape Shape, Range Rate, Burst[] Bursts, Range? Size, Range? Spin, ColorKey[] Color, Sheet Sheet,
		NVector3 Velocity, bool WorldVelocity, NVector3 Turbulence, float Frequency, bool Damping, int Octaves, float OctaveMultiplier, float OctaveScale, int ScalingMode );

	internal static Source Read( byte[] bytes, bool controlled = false )
	{
		using var reader = new UnityReader( new MemoryStream( bytes, writable: false ) );
		var owner = reader.Reference().Id;
		var duration = reader.ReadSingle();
		var speed = reader.ReadSingle();
		reader.Skip( 24 ); // Stop/culling modes, ring buffer and emitter velocity mode
		var loop = reader.ReadBoolean();
		var prewarm = reader.ReadBoolean();
		var awake = reader.ReadBoolean();
		if ( (!controlled && (!awake || !loop)) || !float.IsFinite( duration ) || duration <= 0 || !float.IsFinite( speed ) || speed <= 0 )
			return null;
		reader.Skip( 2 ); // Time source and seed mode
		reader.Align();
		var delay = ReadRange( reader ).Mean;
		reader.Skip( 16 ); // Simulation space and custom transform
		var scalingMode = reader.ReadInt32();
		reader.Skip( 8 ); // Seed and InitialModule flag

		var lifetime = ReadRange( reader );
		var startSpeed = ReadRange( reader );
		var tint = ReadColors( reader )[0].Value;
		var startSize = ReadRange( reader );
		SkipRanges( reader, 4 ); // Y/Z size and X/Y rotation
		var startRoll = ReadRange( reader );
		reader.Skip( 8 ); // Rotation sign and gravity source
		var limit = reader.ReadInt32();
		reader.Skip( 16 ); // Emitter velocity and 3D size/rotation flags
		var gravity = ReadRange( reader ).Mean;
		var shape = ReadShape( reader );

		var emission = Flag( reader );
		var rate = ReadRange( reader );
		SkipRange( reader ); // Emission per unit of travel
		var burstCount = reader.ReadInt32();
		var storedBursts = reader.Count( 56 );
		var bursts = new Burst[storedBursts];
		for ( var i = 0; i < storedBursts; i++ )
			bursts[i] = new( reader.ReadSingle(), ReadRange( reader ), reader.ReadInt32(), reader.ReadSingle(), reader.ReadSingle() );
		if ( !emission || limit <= 0 ) return null;

		var useSize = Flag( reader );
		var size = ReadRange( reader );
		SkipRanges( reader, 2 ); // Y/Z size
		reader.Skip( 4 ); // Separate axes
		var useSpin = Flag( reader );
		SkipRanges( reader, 2 ); // X/Y spin
		var spin = ReadRange( reader );
		reader.Skip( 4 );

		var useColor = Flag( reader );
		var colors = ReadColors( reader );
		var sheet = ReadSheet( reader, lifetime.Mean );
		var useVelocity = Flag( reader );
		var drift = ReadVectorRange( reader );
		SkipRanges( reader, 8 ); // Orbital axes and offsets, radial velocity and speed multiplier
		var worldVelocity = Flag( reader );

		reader.Skip( 8 ); // Inherit velocity
		SkipRange( reader );
		reader.Skip( 4 ); // Lifetime by speed
		SkipRange( reader );
		reader.Skip( 12 ); // Speed range, followed by ForceModule flag
		SkipRanges( reader, 3 );
		reader.Skip( 8 ); // Force settings and ExternalForcesModule flag
		SkipRange( reader );
		reader.Skip( 8 ); // Influence filter and mask
		reader.SkipArray( 12 );
		reader.Skip( 4 ); // ClampVelocity flag
		SkipRanges( reader, 4 );
		reader.Skip( 8 ); // Clamp settings
		SkipRange( reader ); // Drag

		var useNoise = Flag( reader );
		var turbulence = ReadVectorRange( reader );
		if ( !Flag( reader ) ) turbulence = new NVector3( turbulence.X );
		var frequency = reader.ReadSingle();
		var damping = Flag( reader );
		var octaves = reader.ReadInt32();
		var multiplier = reader.ReadSingle();
		var scale = reader.ReadSingle();
		if ( !float.IsFinite( frequency + multiplier + scale ) )
		{
			useNoise = false;
			multiplier = 0;
			scale = 1;
		}
		return new( owner, duration, speed, delay, prewarm, awake && loop, limit, lifetime, startSpeed, startSize, startRoll, tint, gravity,
			shape, rate, bursts.Take( Math.Clamp( burstCount, 0, bursts.Length ) ).ToArray(), useSize ? size : null,
			useSpin ? spin : null, useColor ? colors : [], sheet, useVelocity ? drift : NVector3.Zero, worldVelocity,
			useNoise ? turbulence : NVector3.Zero, useNoise ? frequency : 1, damping, Math.Clamp( octaves, 1, 4 ),
			Math.Clamp( multiplier, 0, 1 ), Math.Clamp( scale, 1, 4 ), scalingMode );
	}

	static Shape ReadShape( UnityReader reader )
	{
		var enabled = Flag( reader );
		var type = reader.ReadInt32();
		var angle = reader.ReadSingle();
		var length = reader.ReadSingle();
		reader.Skip( 12 ); // Box shell thickness
		var thickness = reader.ReadSingle();
		reader.Skip( 4 ); // Donut radius
		var offset = reader.Vector3();
		var rotation = reader.Vector3();
		var scale = reader.Vector3();
		reader.Skip( 20 ); // Placement, mesh material and normal offset, mesh spawn mode/spread
		SkipRange( reader );
		reader.Skip( 63 ); // Five object references and three mesh flags
		reader.Align();
		reader.Skip( 27 ); // Texture reference, clipping settings and texture flags
		reader.Align();
		reader.Skip( 12 ); // Position and direction randomization
		var radius = reader.ReadSingle();
		reader.Skip( 8 ); // Radius distribution and spread
		SkipRange( reader );
		reader.Skip( 12 ); // Arc distribution
		SkipRange( reader );
		return new( enabled ? type : -1, offset, rotation, scale, radius, thickness, angle, length );
	}

	static Sheet ReadSheet( UnityReader reader, float lifetime )
	{
		var enabled = Flag( reader );
		var mode = reader.ReadInt32();
		var timeMode = reader.ReadInt32();
		var fps = reader.ReadSingle();
		SkipRanges( reader, 2 ); // Lifetime and start frame curves
		reader.Skip( 8 ); // Speed range
		var columns = reader.ReadInt32();
		var rows = reader.ReadInt32();
		var animation = reader.ReadInt32();
		var row = reader.ReadInt32();
		var cycles = reader.ReadSingle();
		reader.Skip( 8 ); // UV channel mask and row selection mode
		reader.SkipArray( 12 );
		reader.Skip( 8 ); // UV flip fractions
		if ( !enabled || mode != 0 || columns is < 1 or > 8 || rows is < 1 or > 8 ) return new( 1, 1, 0, 0, 1 );
		var frames = animation == 1 ? columns : columns * rows;
		var first = animation == 1 ? Math.Clamp( row, 0, rows - 1 ) * columns : 0;
		return new( columns, rows, timeMode == 2 ? fps : frames * cycles / Math.Max( lifetime, 0.1f ), first, frames );
	}

	static ColorKey[] ReadColors( UnityReader reader )
	{
		var mode = reader.ReadUInt16();
		reader.Align();
		var minimum = reader.Vector4();
		var maximum = reader.Vector4();
		var gradient = ReadGradient( reader );
		reader.Skip( 164 ); // Second gradient
		return mode switch
		{
			1 or 3 or 4 when gradient.Length != 0 => gradient,
			2 => [new( 0, (minimum + maximum) * 0.5f )],
			_ => [new( 0, maximum )]
		};
	}

	internal static ColorKey[] ReadGradient( UnityReader reader )
	{
		var values = new NVector4[8];
		var rgb = new float[8];
		var alpha = new float[8];
		for ( var i = 0; i < 8; i++ ) values[i] = reader.Vector4();
		for ( var i = 0; i < 8; i++ ) rgb[i] = reader.ReadUInt16() / 65535f;
		for ( var i = 0; i < 8; i++ ) alpha[i] = reader.ReadUInt16() / 65535f;
		var stepped = reader.ReadByte() == 1;
		reader.Skip( 1 ); // Color space
		var rgbCount = Math.Min( (int)reader.ReadByte(), 8 );
		var alphaCount = Math.Min( (int)reader.ReadByte(), 8 );

		NVector4 Evaluate( float time, float[] times, int count )
		{
			if ( count == 0 ) return NVector4.One;
			for ( var i = 1; i < count; i++ )
			{
				if ( time > times[i] ) continue;
				var delta = times[i] - times[i - 1];
				if ( stepped || delta <= 0 ) return values[i];
				return NVector4.Lerp( values[i - 1], values[i], Math.Clamp( (time - times[i - 1]) / delta, 0, 1 ) );
			}
			return values[count - 1];
		}

		return rgb.Take( rgbCount ).Concat( alpha.Take( alphaCount ) ).Distinct().Order()
			.Select( time =>
			{
				var color = Evaluate( time, rgb, rgbCount );
				color.W = Evaluate( time, alpha, alphaCount ).W;
				return new ColorKey( time, color );
			} ).ToArray();
	}

	static NVector3 ReadVectorRange( UnityReader reader ) =>
		new( ReadRange( reader ).Mean, ReadRange( reader ).Mean, ReadRange( reader ).Mean );

	static Range ReadRange( UnityReader reader )
	{
		var mode = reader.ReadUInt16();
		reader.Align();
		var max = reader.ReadSingle();
		var min = reader.ReadSingle();
		var keys = mode is 1 or 2 ? ReadKeys( reader, max ) : null;
		if ( keys is null ) SkipKeys( reader );
		SkipKeys( reader );
		if ( keys is { Length: > 0 } )
			return new( keys.Min( key => key.Value ), keys.Max( key => key.Value ), keys );
		return mode == 3 ? new( Math.Min( min, max ), Math.Max( min, max ) ) : new( max, max );
	}

	internal static Key[] ReadKeys( UnityReader reader, float multiplier )
	{
		var keys = new Key[reader.Count( 28 )];
		for ( var i = 0; i < keys.Length; i++ )
		{
			keys[i] = new( reader.ReadSingle(), reader.ReadSingle() * multiplier, reader.ReadSingle() * multiplier, reader.ReadSingle() * multiplier );
			reader.Skip( 12 ); // Weighted tangents
		}
		reader.Skip( 12 ); // Infinity modes and rotation order
		return keys;
	}

	internal static void SkipKeys( UnityReader reader )
	{
		reader.SkipArray( 28 );
		reader.Skip( 12 );
	}

	static void SkipRange( UnityReader reader )
	{
		reader.Skip( 12 ); // Curve mode and scalar bounds
		SkipKeys( reader );
		SkipKeys( reader );
	}

	static void SkipRanges( UnityReader reader, int count )
	{
		for ( var i = 0; i < count; i++ ) SkipRange( reader );
	}

	static bool Flag( UnityReader reader )
	{
		var value = reader.ReadBoolean();
		reader.Align();
		return value;
	}
}
