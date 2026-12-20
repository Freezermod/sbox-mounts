namespace Source1.Tf2;

/// <summary>Load on primary, then fire the whole clip on release. Holding past capacity overloads the launcher.</summary>
[Title( "Beggar's Bazooka" )]
[Category( "Team Fortress 2" )]
public sealed class BeggarsBazooka : Launcher
{
	enum Phase { Idle, Loading, Overloading, Volley, Spent }
	const float InsertTime = 1.05f;
	Phase _phase;
	TimeUntil _nextMisfire;
	bool _resumeLoop;

	protected override void OnAdded( BaseInventoryComponent inventory )
	{
		if ( !WasDropped )
		{
			StartingAmmo = Clip1;
			Clip1 = 0;
		}
		base.OnAdded( inventory );
	}

	// Only the owner reads input. The host runs the normal incremental reload for that owner.
	protected override bool WantsReload() => _phase == Phase.Loading;
	public override bool CanReload() => (IsProxy || WantsReload()) && base.CanReload();

	protected override void OnReloadStarted()
	{
		// After the last overloaded rocket, TF2 continues the loop without another draw.
		ReloadTime = InsertTime;
		ReloadStartTime = _resumeLoop ? InsertTime : 0.65f;
		if ( !_resumeLoop ) base.OnReloadStarted();
		_resumeLoop = false;
	}

	protected override void OnReloadInserted()
	{
		// The view model plays its own cue at the authored point in dh_reload_loop.
		WeaponModel?.OnIncrementalReload();
		if ( WeaponModel is not Source1.ViewModel ) Sounds.PlayWeaponSound( this, "reload_world" );
	}

	protected override void OnReloadFinished()
	{
		// At capacity TF2 keeps the insert animation going until release, without a closing sequence.
		if ( WeaponModel is Source1.ViewModel && _phase is (Phase.Loading or Phase.Overloading) && Clip1 > 0 ) return;
		base.OnReloadFinished();
	}

	protected override bool WantsPrimaryAttack() => _phase == Phase.Volley && Clip1 > 0;
	public override bool CanPrimaryAttack() => (!IsHeld || WantsPrimaryAttack()) && base.CanPrimaryAttack();

	protected override void Think()
	{
		base.Think();
		var held = Input.Down( "attack1" );
		if ( _phase == Phase.Spent && !held ) _phase = Phase.Idle;
		if ( _phase == Phase.Idle )
		{
			if ( !held || IsDeploying || NextPrimaryFire > 0 ) return;
			if ( Clip1 == 0 && Ammo1 == 0 )
			{
				DryFire();
				_phase = Phase.Spent;
				return;
			}

			// A holstered clip stays loaded, but still waits for a deliberate trigger release.
			_phase = Phase.Loading;
		}
		if ( _phase is not (Phase.Loading or Phase.Overloading) || Clip1 <= 0 ) return;

		// A quick tap still finishes loading the first rocket before firing.
		if ( !held )
		{
			_phase = Phase.Volley;
			return;
		}
		if ( _phase == Phase.Loading )
		{
			if ( Clip1 < ClipMaxSize && Ammo1 > 0 ) return;
			_phase = Phase.Overloading;
			_nextMisfire = InsertTime;
		}
		if ( _nextMisfire > 0 || !TakePrimaryAmmo( 1 ) ) return;

		_nextMisfire = InsertTime;
		if ( Clip1 == 0 ) _phase = Ammo1 > 0 ? Phase.Loading : Phase.Spent;
		Misfire( AimRay );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	void Misfire( Ray ray )
	{
		if ( !IsActive || !HasOwner ) return;
		MisfireEffects( Clip1 == 0, Ammo1 > 0 );
		LaunchedRound.Fire( this, ray, Round, Ballistics.Damage, 0 ).Detonate();
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void MisfireEffects( bool empty, bool hasReserve )
	{
		_resumeLoop = empty && hasReserve;
		OnReloadInserted();
		if ( empty && !hasReserve ) base.OnReloadFinished();
	}

	public override void PrimaryAttack()
	{
		if ( IsHeld && _phase != Phase.Volley ) return;
		base.PrimaryAttack();
		if ( Clip1 == 0 ) _phase = Phase.Idle;
	}

	protected override void OnHolstered()
	{
		_phase = Phase.Idle;
		_resumeLoop = false;
		base.OnHolstered();
	}

	protected override void OnDisabled()
	{
		_phase = Phase.Idle;
		_resumeLoop = false;
		base.OnDisabled();
	}
}
