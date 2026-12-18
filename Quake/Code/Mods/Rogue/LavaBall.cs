namespace Quake.Mods.Rogue;

[Hide]
public sealed class LavaBall : Component
{
	internal GameObject Owner;
	internal Vector3 Velocity;
	internal string Explosion;

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost ) return;
		var step = (Velocity + Vector3.Down * (400 * Time.Delta)) * Time.Delta;
		Velocity += Vector3.Down * (800 * Time.Delta);
		WorldRotation *= Rotation.From( new Angles( 200, 100, 300 ) * Time.Delta );
		var hit = ProjectileTrace.Move( this, step.Normal, step.Length, Owner, true );
		if ( !hit.Hit && !hit.StartedSolid ) return;
		if ( hit.Surface?.HasTag( "sky" ) != true )
		{
			var attacker = Owner.IsValid() ? Owner : GameObject;
			var direct = hit.GameObject?.GetComponentInParent<IDamageable>();
			direct?.OnDamage( new DamageInfo( direct is Shambler ? 20 : 40, attacker, GameObject )
				{ Origin = hit.StartPosition, Position = WorldPosition } );
			Blast.Damage( this, attacker, WorldPosition, 40, direct );
			Blast.Show( Explosion, WorldPosition - Velocity.Normal * 8, flash: true );
		}
		GameObject.Destroy();
	}
}
