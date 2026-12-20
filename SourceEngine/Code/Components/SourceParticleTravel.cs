namespace Source1;

/// <summary>Sets a particle's velocity and lifetime to travel from its spawn position to control point one.</summary>
[Category( "Source 1" )]
public sealed class SourceParticleTravel : Component, ITargetedEffect
{
	[Property] public float Speed { get; set; } = 1;
	[Property] public float MaxSpeed { get; set; }
	[Property] public float StartOffset { get; set; }
	[Property] public float EndOffset { get; set; }

	public void SetTarget( SceneAnchor target )
	{
		var end = target.Position;
		var effect = GetComponent<ParticleEffect>( true );
		var direction = (end - WorldPosition).Normal;
		end += direction * EndOffset;
		WorldPosition += (end - WorldPosition).Normal * StartOffset;
		var delta = end - WorldPosition;
		var speed = MaxSpeed > Speed ? Game.Random.Float( Speed, MaxSpeed ) : Speed;
		effect.InitialVelocity = delta.Normal * speed;
		// With coincident points there is no trail. A zero lifetime would never advance past age zero.
		effect.Lifetime = delta == Vector3.Zero ? Scene.FixedDelta : delta.Length / speed;
	}
}
