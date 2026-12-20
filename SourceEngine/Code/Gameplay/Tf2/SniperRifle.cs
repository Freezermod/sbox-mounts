using System;

namespace Source1.Tf2;

/// <summary>TF rifles keep the scope up briefly after a shot, then cycle the bolt and resume aiming.</summary>
[Category( "Team Fortress 2" )]
public sealed class SniperRifle : Gun, PlayerController.IEvents
{
	string Rifle => (Setup.Data as WeaponData)?.Item.Name;
	bool Classic => Rifle == "classic";
	internal bool Scoped => IsZoomed;

	internal bool ReadyToSnipe()
	{
		if ( _unzoom.HasValue && _unzoom > 0 ) return false;
		if ( _unzoom.HasValue ) LowerScope();
		if ( !IsZoomed && NextPrimaryFire <= 0 ) SetZoom( 1 );
		return IsZoomed && _aimTime > 0.65f;
	}

	internal void LowerScope()
	{
		_unzoom = null;
		SetZoom( 0 );
	}
	bool ShowScope => IsZoomed && HasOwner && !Owner.ThirdPerson;
	TimeSince _aimTime;
	float _lookScale = 1;
	TimeSince? _charging;
	TimeUntil? _unzoom, _rezoom;
	Texture _quadrant;

	float Charge
	{
		get
		{
			if ( Classic ) return _charging is { } time ? ((float)time / 3f).Clamp( 0, 1 ) : 0;
			if ( !IsZoomed || _unzoom.HasValue ) return 0;
			var speed = Rifle switch { "sydney_sleeper" => 1.25f, "bazaar_bargain" => 0.5f, _ => 1 };
			return ((_aimTime - 0.3f) * speed / 3f).Clamp( 0, 1 );
		}
	}

	public override bool CanPrimaryAttack() => !_charging.HasValue && (IsZoomed || Rifle != "machina") && base.CanPrimaryAttack();

	public override void PrimaryAttack()
	{
		if ( Classic && HasOwner && Input.Down( "attack1" ) )
		{
			_charging = (TimeSince)0;
			return;
		}

		Fire();
	}

	void Fire()
	{
		base.PrimaryAttack();
		if ( Classic ) return;
		if ( IsZoomed ) _unzoom = (TimeUntil)0.5f;
		else SetNextSecondaryFire( PrimaryDelay );
	}

	protected override SceneTraceResult[] TraceVolley( int count, Vector2 spread )
	{
		var charge = Charge;
		var damage = Math.Max( Ballistics.Damage, 150 * charge );
		if ( charge >= 1 && Rifle == "machina" ) damage *= 1.15f;
		var hit = BulletTrace( AimRay, Ballistics.Range, Ballistics.Radius ).Run();
		if ( hit.Hit )
		{
			var headshot = hit.Hitbox?.Tags.Has( DamageTags.Headshot ) == true
				&& (Classic ? charge >= 1 : IsZoomed && _aimTime >= 0.2f);
			if ( headshot ) damage *= Rifle == "sydney_sleeper" ? 1.35f : 3;
			else if ( Rifle == "hitmans_heatmaker" ) damage *= 0.8f;
			else if ( Classic ) damage *= 0.9f;

			// Sandbox doubles tagged head hits. The rifle already applied its own critical multiplier.
			ShootBullet( hit, damage, Ballistics.Force, hitboxTags: false );
			if ( Networking.IsHost && IsZoomed && Rifle == "sydney_sleeper" && hit.GameObject.IsValid() && LaunchedRound.Character( hit.GameObject ) is { } target )
				target.GetOrAddComponent<JarCoating>().Apply( Payload.Jarate, this, 2 + charge * 3 );
		}
		return [hit];
	}

	public override void SecondaryAttack()
	{
		if ( _unzoom.HasValue || _rezoom.HasValue )
		{
			_unzoom = _rezoom = null;
			SetZoom( 0 );
			return;
		}
		base.SecondaryAttack();
	}

	protected override void SetZoom( int level )
	{
		if ( IsZoomed == (level > 0) ) return;
		base.SetZoom( level );
		_aimTime = 0;
		if ( level > 0 && !Classic ) DelayPrimaryFire( 0.1f );
	}

	protected override void ApplyZoom( CameraComponent camera, ref CameraView view )
	{
		var t = ((float)_aimTime / 0.1f).Clamp( 0, 1 );
		var fraction = t * t * (3 - 2 * t);
		(_, _lookScale) = Zoom.Apply( camera, ref view, IsZoomed ? fraction : 1 - fraction );
	}

	void PlayerController.IEvents.OnEyeAngles( ref Angles input )
	{
		if ( IsActive ) input *= _lookScale;
	}

	protected override void Think()
	{
		base.Think();
		if ( _charging.HasValue && !Input.Down( "attack1" ) )
		{
			if ( Owner.IsOnGround )
			{
				Fire();
				SetNextPrimaryFire( PrimaryDelay );
			}
			_charging = null;
		}
		if ( _unzoom <= 0 )
		{
			_unzoom = null;
			SetZoom( 0 );
			if ( HasPrimaryAmmo() ) _rezoom = (TimeUntil)0.9f;
		}
		else if ( _rezoom <= 0 )
		{
			_rezoom = null;
			if ( HasPrimaryAmmo() ) SetZoom( 1 );
		}
	}

	protected override void OnHolstered()
	{
		_unzoom = _rezoom = null;
		_charging = null;
		_lookScale = 1;
		base.OnHolstered();
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( ViewModel.IsValid() ) ViewModel.Tags.Set( "sniper_scoped", ShowScope );
	}

	public override void DrawCrosshair( Painter painter, Vector2 center )
	{
		if ( !ShowScope ) base.DrawCrosshair( painter, center );
	}

	public override void DrawHud( Painter painter, Vector2 crosshair )
	{
		base.DrawHud( painter, crosshair );
		if ( !ShowScope ) return;
		var size = painter.Bounds.Size;
		var center = size * 0.5f;
		var width = size.y * (2f / 3f);
		using var scope = painter.Scope();
		painter.Stroke = Stroke.None;
		painter.Fill = Color.Black;
		if ( center.x > width )
		{
			painter.Rect( new Rect( 0, 0, center.x - width + 1, size.y ) );
			painter.Rect( new Rect( center.x + width - 1, 0, center.x - width + 1, size.y ) );
		}

		// The four authored materials mirror the same top-left texture.
		_quadrant ??= MountedEffects.SpriteTexture( "hud/scope_sniper_ul_dx80", "tf2" );
		if ( _quadrant.IsValid() )
		{
			for ( var x = -1; x <= 1; x += 2 )
			for ( var y = -1; y <= 1; y += 2 )
			{
				using var tile = painter.Scope();
				painter.Translate( center );
				painter.Scale( x, y );
				painter.Texture( _quadrant, new Rect( -width, -center.y, width, center.y ) );
			}
		}
		else painter.Ring( center, center.y * 0.9f, size.Length );
		painter.Rect( new Rect( center.x, 0, 1, size.y ) );
		painter.Rect( new Rect( 0, center.y, size.x, 1 ) );
		ChargeMeter.Draw( painter, center, Charge, Charge >= 1 );
	}
}
