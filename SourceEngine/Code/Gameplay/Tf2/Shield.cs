using System;

namespace Source1.Tf2;

/// <summary>Pair the wearable shield with a sword so the Demoman can swing during a charge.</summary>
[Category( "Team Fortress 2" )]
public sealed class Shield : Melee
{
	[Property] public string ShieldModel { get; set; }
	[Sync( SyncFlags.FromHost )] TimeUntil ReadyAt { get; set; }
	TimeUntil _charge, _bash;
	Vector3 _direction;
	float Cooldown => Variant == "splendid_screen" ? 8 : 12;

	protected override void CreateViewModel()
	{
		if ( ViewModel.IsValid() ) return;
		base.CreateViewModel();
		if ( ViewModel?.GetComponentInChildren<BaseWeaponModel>()?.Renderer is { } arms )
			Attach( arms.GameObject, arms );
	}

	protected override void CreateWorldModel()
	{
		base.CreateWorldModel();
		if ( WorldModel.IsValid() ) ArmWearable.Fit( Attach( WorldModel, null ), HolderRenderer );
	}

	GameObject Attach( GameObject parent, SkinnedModelRenderer arms )
	{
		var go = new GameObject( parent, false, "Shield" );
		go.NetworkMode = NetworkMode.Never;
		var renderer = go.AddComponent<SkinnedModelRenderer>();
		renderer.UseAnimGraph = false;
		if ( arms.IsValid() )
		{
			renderer.BoneMergeTarget = arms;
			renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
			renderer.RenderOptions.Game = arms.RenderOptions.Game;
			renderer.RenderOptions.Overlay = arms.RenderOptions.Overlay;
		}
		else renderer.CreateBoneObjects = true;
		var model = go.AddComponent<MountedModel>();
		model.MountName = "tf2";
		model.ModelPath = ShieldModel;
		model.Renderer = renderer;
		go.Enabled = true;
		return go;
	}

	public override void DrawHud( Painter painter, Vector2 crosshair )
	{
		base.DrawHud( painter, crosshair );
		if ( ReadyAt > 0 ) ChargeMeter.Draw( painter, crosshair, 1 - (float)ReadyAt / Cooldown, false );
	}

	protected override bool WantsSecondaryAttack() => Input.Pressed( "attack2" );
	public override bool HasSecondaryAmmo() => true;
	public override bool CanSecondaryAttack() => HasOwner && !IsDeploying && ReadyAt <= 0 && NextSecondaryFire <= 0;

	public override void SecondaryAttack()
	{
		_direction = AimRay.Forward.WithZ( 0 ).Normal;
		_charge = 1.5f;
		StartCharge();
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	void StartCharge()
	{
		if ( !HasOwner || !IsActive || ReadyAt > 0 ) return;
		ReadyAt = Cooldown;
		_bash = 1.5f;
		Owner.GetComponent<Afterburn>()?.Extinguish();
		Equipment.Play( "DemoCharge.Charging", Owner.WorldPosition );
	}

	protected override void Think()
	{
		base.Think();
		if ( !HasOwner || !Owner.Body.IsValid() ) return;
		var body = Owner.Body;
		if ( _charge > 0 )
		{
			if ( Variant == "tide_turner" ) _direction = AimRay.Forward.WithZ( 0 ).Normal;
			// Source ground movement accelerates at ten times max speed, with four units of friction.
			var speed = Math.Max( 0, Vector3.Dot( body.Velocity, _direction ) );
			speed = Math.Min( 750, speed + (7500 - 4 * speed) * Time.Delta );
			body.Velocity = (_direction * speed).WithZ( body.Velocity.z );
		}
	}

	protected override void OnFixedUpdate()
	{
		base.OnFixedUpdate();
		if ( !Networking.IsHost || _bash <= 0 || !HasOwner || Inventory?.ActiveItem != this ) return;
		var start = Owner.WorldPosition + Vector3.Up * 35;
		var hit = Scene.Trace.Ray( start, start + Owner.EyeAngles.Forward.WithZ( 0 ).Normal * 48 ).Radius( 16 )
			.IgnoreGameObjectHierarchy( Owner.GameObject ).WithoutTags( "trigger" ).Run();
		if ( !hit.Hit ) return;
		_bash = 0;
		var target = hit.GameObject?.GetComponentInParent<IDamageable>();
		var damage = Variant == "splendid_screen" ? 85 : 50;
		target?.OnDamage( new DamageInfo( damage, Owner.GameObject, GameObject ) { Position = hit.EndPosition, Origin = start } );
		Equipment.Play( target is null ? "DemoCharge.HitWorld" : "DemoCharge.HitFlesh", hit.EndPosition );
		StopCharge();
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void StopCharge() => _charge = 0;

	protected override void OnHolstered()
	{
		_charge = _bash = 0;
		base.OnHolstered();
	}
}
