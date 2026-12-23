namespace Source1.JabroniBrawl;

public sealed class RicochetBullet : Projectile
{
	internal const float Speed = 6800;
	internal float FlightTime { get; set; }
	internal int ReflectionsLeft { get; set; }

	protected override float Lifetime => FlightTime;
	protected override float MaxSpeedPerAxis => Speed;
	protected override GameObject FlightIgnoreRoot => null;

	internal override SceneTrace FlightHull( SceneTrace trace ) =>
		trace.AsBullet();

	protected override void Hit( SceneTraceResult contact )
	{
		if ( !contact.HasTag( "source1_sky" ) )
		{
			DamageVictim( contact, [DamageTags.Bullet], hitboxTags: true );
			PlayImpact( contact, null );
			if ( ReflectionsLeft > 0 && CanReflect( contact ) )
			{
				ReflectionsLeft--;
				Reflect( contact, 1 );
				WorldPosition = contact.EndPosition + contact.Normal * 0.5f;
				PlayReflectionSound( contact.HitPosition );
				return;
			}
		}
		Expire();
	}

	internal static bool CanReflect( in SceneTraceResult contact ) => contact.Hit && !contact.StartedSolid
		&& !contact.HasTag( "source1_sky" ) && contact.GameObject?.GetComponentInParent<PlayerController>() is null
		&& contact.GameObject?.GetComponentInParent<Sandbox.Npcs.BaseNpc>() is null;

	internal static void PlayReflectionSound( Vector3 position )
	{
		if ( Game.Random.Int( 1, 3 ) == 1 ) ReflectionSound( position );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	static void ReflectionSound( Vector3 position )
	{
		if ( Sounds.Sound( "JB.BulletRicochet", Mount.GameId ) is { } sound )
			Sound.Play( sound, position );
	}
}
