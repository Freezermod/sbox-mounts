using System;

namespace Source1;

/// <summary>Keeps particles near the authored quadratic path as they travel between two control points.</summary>
[Category( "Source 1" )]
public sealed class SourceParticlePathConstraint : ParticleController
{
	[Property] public float TravelTime { get; set; }
	[Property] public float Midpoint { get; set; }
	[Property] public float Bulge { get; set; }
	[Property] public int BulgeControl { get; set; }
	[Property] public float Minimum { get; set; }
	[Property] public Vector3 Radii { get; set; }
	[Property] public bool EmitFromEnd { get; set; }
	[Property] public bool Continuous { get; set; }
	internal GameObject Start { get; set; }
	internal GameObject End { get; set; }
	int _created;

	protected override void OnParticleCreated( Particle particle )
	{
		_created++;
		// The initial position determines which side of the path the constraint pulls toward.
		if ( !EmitFromEnd || !End.IsValid() || !Start.IsValid() ) return;
		var offset = End.WorldPosition - Start.WorldPosition;
		particle.StartPosition += offset;
		particle.Position += offset;
	}

	protected override void OnAfterStep( float delta )
	{
		var created = _created;
		_created = 0;
		if ( delta <= 0 || !Start.IsValid() || !End.IsValid() ) return;
		var a = Start.WorldPosition;
		var b = End.WorldPosition;
		var direction = BulgeControl == 2 ? End.WorldRotation.Forward : Start.WorldRotation.Forward;
		var mid = SourceParticleMath.PathMidpoint( a, b, Midpoint, Bulge, BulgeControl, direction );
		// Source timestamps continuous emissions evenly within the step. Giving them all
		// the same age would bunch several sprites together at each point on the path.
		var interval = Continuous && created > 0 ? delta / created : 0;
		foreach ( var particle in ParticleEffect.Particles )
		{
			if ( interval > 0 && particle.Frame == 1 ) particle.Age = --created * interval;
			var t = Math.Clamp( particle.Age / Math.Max( TravelTime, 0.001f ), 0, 1 );
			var u = 1 - t;
			var center = a * (u * u) + mid * (2 * u * t) + b * (t * t);
			var radius = Radii.x * (u * u) + Radii.y * (2 * u * t) + Radii.z * (t * t);
			var offset = particle.Position - center;
			var correction = offset.Normal * Math.Clamp( offset.Length, Minimum, Math.Max( Minimum, radius ) ) - offset;
			particle.Position += correction;
			particle.Velocity += correction / delta;
		}
	}
}
