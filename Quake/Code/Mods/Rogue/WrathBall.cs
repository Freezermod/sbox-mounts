namespace Quake.Mods.Rogue;

[Hide]
public sealed class WrathBall : Component
{
	private GameObject owner, target;
	private Vector3 velocity;
	private float speed;
	private TimeUntil steer;
	private string sound, explosion;

	internal static void Launch( Wrath caster, GameObject target, Vector3 start, Vector3 direction )
	{
		if ( caster.Ball is not { IsError: false } ) return;
		var go = new GameObject( false, "Wrath ball" ) { WorldPosition = start };
		go.Tags.Add( "projectile" );
		go.AddComponent<TrailModelRenderer>().Model = caster.Ball;
		var ball = go.AddComponent<WrathBall>();
		ball.owner = caster.GameObject;
		ball.target = target;
		ball.velocity = direction * 400;
		ball.speed = caster.Level.IsValid() && caster.Level.Skill == Skill.Nightmare ? 550 : 400;
		ball.sound = caster.ImpactSound;
		ball.explosion = caster.Explosion;
		ball.steer = 0.1f;
		go.Enabled = true;
		if ( Networking.IsActive ) go.NetworkSpawn();
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost ) return;
		if ( steer <= 0 )
		{
			if ( !target.IsValid() || target.GetComponentInParent<IDamageable>() is not { Health: >= 1 } )
			{
				GameObject.Destroy();
				return;
			}
			var eye = target.GetComponent<PlayerController>()?.EyePosition ?? target.GetComponent<Sandbox.Npcs.BaseNpc>()?.EyePosition ?? target.WorldPosition;
			velocity = (eye - WorldPosition).Normal * speed;
			steer = 0.1f;
		}
		WorldRotation *= Rotation.From( new Angles( 300, 300, 300 ) * Time.Delta );
		var hit = ProjectileTrace.Move( this, velocity.Normal, velocity.Length * Time.Delta, owner, true );
		if ( !hit.Hit && !hit.StartedSolid ) return;
		if ( hit.GameObject?.GetComponentInParent<Wrath>() is null )
		{
			if ( hit.GameObject?.GetComponentInParent<Zombie>() is IDamageable zombie )
				zombie.OnDamage( new DamageInfo( 110, GameObject, GameObject ) { Origin = WorldPosition, Position = WorldPosition } );
			Blast.Damage( this, owner.IsValid() ? owner : GameObject, WorldPosition, 20 );
			if ( sound is not null ) MapAudio.Play( sound, WorldPosition );
			Blast.Show( explosion, WorldPosition, flash: true );
		}
		GameObject.Destroy();
	}
}
