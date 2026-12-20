using System;

namespace Source1.Tf2;

[Category( "Team Fortress 2" )]
public class Gun : BulletWeapon
{
	// TF2 mercenaries animate each shell as the weapon loads it.
	protected override bool TimeNpcReloadFromAnimation => false;
	public override bool CanReload() => (!NpcControlled || NextPrimaryFire <= 0) && base.CanReload();

	float? _reloadStart;
	TimeUntil _firstInsert;
	internal bool ReloadGestureActive => IsReloading && (_reloadStart is null || _firstInsert <= 0);

	protected override void OnReloadStarted()
	{
		// TF_RELOAD_START opens the weapon. TF_RELOADING then starts the third-person
		// gesture and loads the first shell after one insert cycle.
		if ( Networking.IsHost && NpcControlled && IncrementalReloading )
		{
			_reloadStart = ReloadStartTime;
			_firstInsert = ReloadStartTime;
			ReloadStartTime += ReloadTime;
		}
		base.OnReloadStarted();
	}

	protected override void OnReloadFinished()
	{
		if ( _reloadStart is { } start )
		{
			ReloadStartTime = start;
			_reloadStart = null;
		}
		base.OnReloadFinished();
	}

	internal override bool UseDefaultMuzzleFlash => !string.IsNullOrEmpty( MuzzleFlashParticle );
	internal override string WorldMuzzleAttachment => "muzzle";
	internal override bool PerPelletTracers => true;

	internal GameObject MuzzleEffectAnchor => WeaponModel is ViewModel view ? view.MuzzleEffectAnchor : WeaponModel?.MuzzleGameObject;

	// Pump, bolt and scattergun actions eject brass at the animation event.
	internal override string BrassForEvent( SourceModelSequenceData.Event e ) =>
		e.Id == 6002 ? (Setup.Data as WeaponData)?.Brass : null;

	protected override void OnShootImpact( in ShotEffect shot )
	{
		if ( !shot.Hit || Application.IsDedicatedServer ) return;
		if ( !Character.TryImpact( shot, GetShotDirection( shot ), Ballistics.Damage ) ) base.OnShootImpact( shot );
	}

	protected override void DrawTracer( Vector3 start, Vector3 end )
	{
		if ( Setup.Data is not WeaponData { Tracer: { Length: > 0 } tracer } ) return;
		if ( Holder is Character { Blue: true } ) tracer = tracer.Replace( "_red", "_blue" );
		if ( WeaponModel is ViewModel view ) view.QueueParticle( tracer, view.MuzzleAttachment, end );
		else if ( WeaponModel?.MuzzleGameObject is { } muzzle )
			MountedEffects.Spawn( tracer, muzzle.WorldTransform, "tf2", end );
	}
}

/// <summary>The Widowmaker spends metal directly and recovers it on damage.</summary>
[Category( "Team Fortress 2" )]
public sealed class Widowmaker : Gun, Component.IDamageable.IEvents
{
	protected override int PrimaryAmmoPerShot => 30;
	public override bool HasPrimaryAmmo() => !IsHeld || Ammo1 >= PrimaryAmmoPerShot;

	void IDamageable.IEvents.OnDamaged( IDamageable.DamageEvent hit )
	{
		if ( !Networking.IsHost || hit.DamageInfo.Weapon != GameObject || hit.AcceptedDamage <= 0 ) return;
		Holder?.GameObject?.GetComponent<BaseInventoryComponent>()?.GiveAmmo( PrimaryAmmoType, (int)MathF.Round( hit.AcceptedDamage ) );
	}
}
