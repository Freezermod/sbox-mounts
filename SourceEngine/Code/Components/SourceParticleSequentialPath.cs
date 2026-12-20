namespace Source1;

/// <summary>Places particles in sequence or at random along a path between two control points.</summary>
[Category( "Source 1" )]
public sealed class SourceParticleSequentialPath : SourceParticleInitializer, ITargetedEffect
{
	[Property] public Vector3 Start { get; set; }
	[Property] public Vector3 End { get; set; }
	[Property] public bool UseTarget { get; set; }
	[Property] public bool RandomOrder { get; set; }
	[Property] public float Bulge { get; set; }
	[Property] public int BulgeControl { get; set; }
	[Property] public float Midpoint { get; set; } = 0.5f;
	[Property] public float Count { get; set; } = 100;
	[Property] public float Spread { get; set; }
	[Property] public bool Loop { get; set; } = true;

	SceneAnchor? _target;
	float _fraction;
	float _step;

	public void SetTarget( SceneAnchor target )
	{
		if ( UseTarget ) _target = target;
	}

	protected override void OnEnabled()
	{
		base.OnEnabled();
		_fraction = 0;
		_step = Count > 1 ? 1 / (Count - 1) : 0;
	}

	internal override void Initialize( Particle particle )
	{
		var t = RandomOrder ? Game.Random.Float( 0, 1 ) : NextFraction();
		var u = 1 - t;
		var start = WorldPosition + WorldRotation * Start;
		var target = _target?.ToWorld();
		var end = target?.Position ?? WorldPosition + WorldRotation * End;
		var direction = BulgeControl == 2 && target.HasValue ? target.Value.Rotation.Forward : WorldRotation.Forward;
		var mid = SourceParticleMath.PathMidpoint( start, end, Midpoint, Bulge, BulgeControl, direction );
		var position = start * (u * u) + mid * (2 * u * t) + end * (t * t);
		if ( Spread != 0 ) position += Particles.InCube( Spread );
		particle.StartPosition = particle.Position = position;
	}

	float NextFraction()
	{
		if ( _fraction > 1.00000012f || _fraction < 0 )
		{
			if ( Loop ) _fraction -= 1;
			else
			{
				_step = -_step;
				_fraction += 2 * _step;
			}
		}

		var t = _fraction;
		_fraction += _step;
		return t;
	}
}
