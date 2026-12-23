namespace Source1.JabroniBrawl;

public sealed class PumpShotgun : BulletWeapon
{
	internal const float AlternateDelay = 0.6f;
	internal const float ReloadSpeed = 1.15f;
	const float SpreadCone = 0.04362f;
	const float AlternateSpreadScale = 0.5f;
	const int AlternateShells = 3;
	const int AlternateReflections = 7;
	bool _requiresPump;
	bool _firingAlternate;
	int? _reloadStopAfter;
	TimeUntil _nextRicochetVolley;

	public PumpShotgun()
	{
		FiresUnderwater = false;
		PunchPitch = new( -4.8f, -3 );
		PunchYaw = new( -6, 6 );
		TracerFrequency = 1;
	}

	internal override bool AutomaticPump => false;
	protected override bool UseSpreadDisk => true;
	public override Vector2 CurrentSpread => SpreadDegrees( SpreadCone * (_firingAlternate ? AlternateSpreadScale : 1) );

	public override bool CanPrimaryAttack() => !IsDeploying && (_requiresPump
		? !IsReloading && NextPrimaryFire <= 0
		: base.CanPrimaryAttack());
	public override bool HasSecondaryAmmo() => Clip1 >= AlternateShells;
	public override bool CanSecondaryAttack() => !IsDeploying && !IsReloading && NextSecondaryFire <= 0
		&& (HasSecondaryAmmo() || CanReload());

	protected override void OnControl()
	{
		if ( !IsReloading )
		{
			base.OnControl();
			return;
		}

		if ( Input.Pressed( "attack1" ) || Input.Pressed( "attack2" ) ) _reloadStopAfter ??= Clip1;
		if ( _reloadStopAfter is { } shells && Clip1 > shells )
		{
			_reloadStopAfter = null;
			CancelReload();
		}
	}

	public override void PrimaryAttack()
	{
		if ( TryPump() ) return;
		var shells = Clip1;
		base.PrimaryAttack();
		_requiresPump = Clip1 < shells;
	}

	public override void SecondaryAttack()
	{
		if ( !HasSecondaryAmmo() )
		{
			Reload();
			return;
		}
		if ( TryPump() || BlockSubmergedShot( blockBothTriggers: true ) || !TakePrimaryAmmo( AlternateShells ) ) return;

		_requiresPump = true;
		SetNextFire( SecondaryDelay );
		_firingAlternate = true;
		try { AlternateEffects( FireVolley( Ballistics.Pellets ) ); }
		finally { _firingAlternate = false; }
		DoRecoil();
	}

	bool TryPump()
	{
		if ( !_requiresPump ) return false;
		_requiresPump = false;
		var duration = WeaponClips.Duration( Setup.ViewModel, "pump" );
		SetNextFire( duration > 0 ? duration : 20f / 30f );
		PumpEffects();
		return true;
	}

	protected override void OnEquipped()
	{
		_requiresPump = false;
		base.OnEquipped();
	}

	protected override void OnReloadFinished()
	{
		_reloadStopAfter = null;
		_requiresPump = false;
		var duration = WeaponClips.Duration( Setup.ViewModel, "reload3" );
		SetNextFire( (duration > 0 ? duration : 37f / 30f) / ReloadSpeed );
		base.OnReloadFinished();
	}

	protected override SceneTraceResult[] TraceVolley( int count, Vector2 spread )
	{
		var hits = base.TraceVolley( count, spread );
		if ( _firingAlternate )
			ReflectPellets( hits.Where( hit => RicochetBullet.CanReflect( hit ) ).Select( hit => hit.Direction ).ToArray() );
		return hits;
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	void ReflectPellets( Vector3[] directions )
	{
		if ( !IsActive || _nextRicochetVolley > 0 || !HasOwner
			|| directions is not { Length: > 0 } || directions.Length > Ballistics.Pellets ) return;
		_nextRicochetVolley = SecondaryDelay;
		var aim = AimRay;
		foreach ( var direction in directions )
		{
			var forward = direction.Normal;
			if ( !(forward.Dot( aim.Forward ) > 0.995f) ) continue;
			var contact = Scene.Trace.Ray( new Ray( aim.Position, forward ), Ballistics.Range )
				.IgnoreGameObjectHierarchy( AimIgnoreRoot ).AsBullet().Run();
			if ( !RicochetBullet.CanReflect( contact ) ) continue;

			var reflected = forward - 2 * forward.Dot( contact.Normal ) * contact.Normal;
			var start = contact.HitPosition + contact.Normal * 0.5f;
			var bullet = Projectile.Spawn<RicochetBullet>( Attacker, Mount.GameId, start,
				reflected * RicochetBullet.Speed, Ballistics.Damage, 0, null, weapon: this );
			if ( !bullet.IsValid() ) continue;
			bullet.FlightTime = (Ballistics.Range - aim.Position.Distance( contact.HitPosition )) / RicochetBullet.Speed;
			bullet.ReflectionsLeft = AlternateReflections - 1;
			RicochetBullet.PlayReflectionSound( contact.HitPosition );
		}
	}
}
