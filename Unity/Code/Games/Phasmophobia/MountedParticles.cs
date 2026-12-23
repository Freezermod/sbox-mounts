using Sandbox;
using System;
using System.Linq;

namespace UnityMount.Phasmophobia;

public sealed class MountedParticleBurst
{
	public float Time { get; set; }
	public ParticleFloat Count { get; set; }
	public int Cycles { get; set; }
	public float Interval { get; set; }
	public float Chance { get; set; }
}

public sealed class MountedParticles : Component
{
	[Property] public MountedInteraction Control { get; set; }
	[Property] public PointLight Flame { get; set; }
	[Property] public ParticleEffect Effect { get; set; }
	[Property] public ParticleSpriteRenderer SpriteRenderer { get; set; }
	[Property] public string[] Frames { get; set; } = [];
	[Property] public float FramesPerSecond { get; set; }
	[Property] public float Duration { get; set; }
	[Property] public float Delay { get; set; }
	[Property] public ParticleFloat Rate { get; set; }
	[Property] public ParticleFloat Speed { get; set; }
	[Property] public MountedParticleBurst[] Bursts { get; set; } = [];
	[Property] public int Shape { get; set; }
	[Property] public Vector3 Extents { get; set; } = Vector3.One;
	[Property] public float Radius { get; set; }
	[Property] public float Thickness { get; set; }
	[Property] public float ConeAngle { get; set; }
	[Property] public float ConeLength { get; set; }
	[Property] public Vector3 Turbulence { get; set; }
	[Property] public Vector3 Wander { get; set; }
	[Property] public float NoiseFrequency { get; set; }
	[Property] public int Octaves { get; set; } = 1;
	[Property] public float OctaveMultiplier { get; set; }
	[Property] public float OctaveScale { get; set; }

	float time;
	float emission;
	float cycleSeed;
	float noiseTime;
	readonly Action<Particle, float> drift;

	public MountedParticles() => drift = Drift;

	protected override void OnEnabled()
	{
		if ( !Effect.IsValid() || Application.IsHeadless ) return;
		time = -Math.Max( Delay, 0 ) - 0.0001f;
		emission = 0;
		cycleSeed = Random.Shared.NextSingle();
		Effect.OnPreStep += Advance;
		if ( Turbulence.LengthSquared > 0 ) Effect.OnStep += drift;
	}

	protected override void OnStart()
	{
		if ( Application.IsHeadless || !SpriteRenderer.IsValid() ) return;
		var textures = Frames.Select( path => Texture.Load( path ) ).Where( item => item.IsValid() && !item.IsError ).ToArray();
		if ( textures.Length == 0 )
		{
			Enabled = false;
			return;
		}
		SpriteRenderer.Sprite = textures.Length == 1 ? Sprite.FromTexture( textures[0] )
			: Sprite.FromTextures( textures, Math.Clamp( FramesPerSecond, 1, 60 ) );
	}

	protected override void OnDisabled()
	{
		if ( !Effect.IsValid() ) return;
		Effect.OnPreStep -= Advance;
		Effect.OnStep -= drift;
	}

	protected override void OnUpdate()
	{
		if ( !Flame.IsValid() ) return;
		var burning = Control.IsValid() && Control.ActiveEffect;
		if ( !burning && Flame.Enabled && Effect.IsValid() ) Effect.Clear();
		Flame.Enabled = burning;
	}

	void Advance( float elapsed )
	{
		if ( Duration <= 0 || elapsed <= 0 ) return;
		if ( Control.IsValid() && !Control.ActiveEffect )
		{
			time = -Math.Max( Delay, 0 ) - 0.0001f;
			emission = 0;
			return;
		}
		noiseTime = elapsed;
		var end = time + elapsed;
		if ( end > Duration )
		{
			EmitBetween( time, Duration );
			time = -0.0001f;
			end %= Duration;
			cycleSeed = Random.Shared.NextSingle();
		}
		EmitBetween( time, end );
		time = end;
	}

	void EmitBetween( float start, float end )
	{
		if ( end < 0 ) return;
		var delta = Math.Clamp( end / Duration, 0, 1 );
		emission += Math.Max( 0, Rate.Evaluate( delta, cycleSeed ) ) * (end - Math.Max( 0, start ));
		var count = (int)emission;
		emission -= count;

		foreach ( var burst in Bursts )
		{
			var interval = Math.Max( burst.Interval, 0.01f );
			var first = Math.Max( 0, (int)MathF.Floor( (start - burst.Time) / interval ) + 1 );
			var last = (int)MathF.Floor( (end - burst.Time) / interval );
			if ( burst.Cycles > 0 ) last = Math.Min( last, burst.Cycles - 1 );
			for ( var i = first; i <= last; i++ )
				if ( Random.Shared.NextSingle() < burst.Chance )
					count += (int)Math.Max( burst.Count.Evaluate( delta, Random.Shared.NextSingle() ), 0 );
		}

		count = Math.Min( count, Effect.MaxParticles - Effect.ParticleCount );
		for ( var i = 0; i < count; i++ ) Emit( delta );
	}

	void Emit( float delta )
	{
		var (offset, direction) = Spawn();
		var particle = Effect.Emit( WorldTransform.PointToWorld( offset ), delta );
		particle.Velocity += WorldRotation * direction * Speed.Evaluate( delta, Random.Shared.NextSingle() );
	}

	(Vector3 Offset, Vector3 Direction) Spawn()
	{
		if ( Shape < 0 ) return (Vector3.Zero, Vector3.Forward);
		if ( Shape is 5 or 15 or 16 or 18 )
		{
			var point = new Vector3( Fraction(), Fraction(), Fraction() );
			if ( Shape == 18 ) point.x = 0;
			if ( Shape is 15 or 16 )
			{
				var face = Random.Shared.Next( 3 );
				point[face] = point[face] < 0 ? -0.5f : 0.5f;
			}
			return (point * Extents, Vector3.Forward);
		}

		var angle = Random.Shared.NextSingle() * MathF.Tau;
		var plane = new Vector3( 0, MathF.Cos( angle ), MathF.Sin( angle ) );
		var ring = float.Lerp( Math.Clamp( 1 - Thickness, 0, 1 ), 1, MathF.Sqrt( Random.Shared.NextSingle() ) );
		if ( Shape == 12 ) return (Vector3.Left * Fraction() * 2 * Radius * Extents, Vector3.Forward);
		if ( Shape is 10 or 11 ) return (plane * Radius * ring * Extents, plane);
		if ( Shape is 4 or 7 or 8 or 9 )
		{
			var spread = ConeAngle * MathF.PI / 180 * ring;
			var direction = plane * MathF.Sin( spread ) + Vector3.Forward * MathF.Cos( spread );
			var offset = plane * Radius * ring;
			if ( Shape is 8 or 9 ) offset += direction * ConeLength * Random.Shared.NextSingle();
			return (offset * Extents, direction);
		}

		var axial = Random.Shared.NextSingle() * 2 - 1;
		if ( Shape is 2 or 3 ) axial = Math.Abs( axial );
		var radial = plane * MathF.Sqrt( 1 - axial * axial ) + Vector3.Forward * axial;
		var shell = float.Lerp( Math.Clamp( 1 - Thickness, 0, 1 ), 1, MathF.Pow( Random.Shared.NextSingle(), 1f / 3 ) );
		return (radial * Radius * shell * Extents, radial);
	}

	void Drift( Particle particle, float _ )
	{
		// Noise strength is displacement in metres. Integrating it as
		// velocity made high-frequency emitters almost stationary.
		var seed = particle.Rand( 791, 100 ) * MathF.Tau;
		// Approximate spatial noise with smooth motion. Compress high
		// spatial frequencies when converting them to temporal oscillations.
		var rate = MathF.Sqrt( NoiseFrequency ) * MathF.Tau;
		Vector3 Offset( float age )
		{
			var t = age * rate;
			var weight = 1f;
			var sum = Vector3.Zero;
			for ( var octave = 0; octave < Octaves; octave++ )
			{
				sum += new Vector3( MathF.Sin( t + seed ), MathF.Sin( 1.16f * t + 3 * seed ),
					MathF.Sin( 0.81f * t - 2 * seed ) ) * weight;
				weight *= OctaveMultiplier;
				t *= OctaveScale;
			}
			return sum;
		}
		Vector3 Path( float age )
		{
			var motion = Offset( age ) * Turbulence;
			if ( Wander.LengthSquared == 0 ) return motion;
			// Ease away from the emission point, with a slower changing heading
			// under the high-frequency flutter. Keep displacement bounded.
			var t = age * rate / NoiseFrequency;
			var turn = t + seed + 0.5f * MathF.Sin( t * 0.7f + seed );
			return motion + new Vector3( MathF.Cos( turn ), MathF.Sin( turn ), MathF.Sin( t * 0.61f - seed ) )
				* Wander * Math.Min( t, 1 );
		}
		var age = particle.Age;
		particle.Position += Path( age ) - Path( Math.Max( 0, age - noiseTime ) );
	}

	static float Fraction() => Random.Shared.NextSingle() - 0.5f;
}
