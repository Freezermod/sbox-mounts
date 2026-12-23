namespace Source1.JabroniBrawl;

public sealed class Revolver : BulletWeapon
{
	internal const string SpinClip = "spin";
	const float SpreadCone = 0.002f;
	TimeUntil _nextRicochet;

	protected override bool UseSpreadDisk => true;
	public override Vector2 CurrentSpread => SpreadDegrees( SpreadCone ) * SpreadScale;

	public override bool HasSecondaryAmmo() => true;
	public override bool CanSecondaryAttack() => !IsDeploying && NextSecondaryFire <= 0;

	public override void SecondaryAttack()
	{
		if ( IsReloading ) CancelReload();
		if ( Setup.ViewModel.IsValid() )
			SetNextFire( WeaponClips.Duration( Setup.ViewModel, SpinClip ) );
		SpinEffects();
	}

	[Rpc.Broadcast( NetFlags.OwnerOnly )]
	void SpinEffects()
	{
		(WeaponModel as ViewModel)?.OnSecondaryWindup();
		Sounds.PlayWeaponSound( this, "special1" );
	}

	protected override SceneTraceResult[] TraceVolley( int count, Vector2 spread )
	{
		var hits = base.TraceVolley( count, spread );
		if ( hits.Length > 0 && hits[0] is { Hit: true, StartedSolid: false } hit && !hit.HasTag( "source1_sky" ) )
			BounceBullet( hit.Direction );
		return hits;
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	void BounceBullet( Vector3 direction )
	{
		if ( !IsActive || _nextRicochet > 0 || Holder?.GameObject is not { IsValid: true } ) return;
		direction = direction.Normal;
		var aim = AimRay;
		if ( !(direction.Dot( aim.Forward ) > 0.99f) ) return;

		// Use the holder's shot origin and have the host find the surface before reflecting.
		_nextRicochet = PrimaryDelay;
		var contact = Scene.Trace.Ray( new Ray( aim.Position, direction ), Ballistics.Range )
			.IgnoreGameObjectHierarchy( AimIgnoreRoot ).AsBullet().Run();
		if ( !contact.Hit || contact.StartedSolid || contact.HasTag( "source1_sky" ) ) return;

		var reflected = direction - 2 * direction.Dot( contact.Normal ) * contact.Normal;
		var start = contact.HitPosition + contact.Normal * 0.5f;
		var bullet = Projectile.Spawn<RicochetBullet>( Attacker, Mount.GameId, start,
			reflected * RicochetBullet.Speed, Ballistics.Damage, 0, null, weapon: this );
		if ( bullet.IsValid() )
			bullet.FlightTime = (Ballistics.Range - aim.Position.Distance( contact.HitPosition )) / RicochetBullet.Speed;
		RicochetBullet.PlayReflectionSound( contact.HitPosition );
	}
}
