using Sandbox;

namespace UnityMount.Phasmophobia;

public sealed class MountedEquipment : BaseCombatWeapon
{
	[Property] public Light Beam { get; set; }
	[Sync] public bool Lit { get; set; }

	public override void PrimaryAttack()
	{
		if ( Beam.IsValid() && !IsProxy ) Lit = !Lit;
	}

	public override void SecondaryAttack() { }

	protected override void OnEnabled()
	{
		base.OnEnabled();
		UpdatePickup();
	}

	protected override void OnParentChanged( GameObject oldParent, GameObject newParent )
	{
		base.OnParentChanged( oldParent, newParent );
		UpdatePickup();
	}

	void UpdatePickup()
	{
		if ( GetComponent<ModelRenderer>( true ) is { } renderer ) renderer.Enabled = !IsHeld;
	}

	protected override bool OnDrop()
	{
		var player = Owner;
		if ( !player.IsValid() ) return base.OnDrop();
		var eye = player.EyeTransform;
		if ( !base.OnDrop() ) return false;
		WorldPosition = eye.Position;
		if ( GetComponent<Rigidbody>( true ) is { } body )
		{
			body.MotionEnabled = true;
			body.Velocity = player.Velocity + eye.Forward * 100;
		}
		return true;
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( !Beam.IsValid() ) return;
		Beam.Enabled = IsActive && Lit;
		if ( !Beam.Enabled ) return;
		var aim = AimRay;
		Beam.WorldRotation = Rotation.LookAt( aim.Forward );
		Beam.WorldPosition = aim.Position + aim.Forward * (Beam is SpotLight ? 3 : 12);
	}

	protected override void OnDisabled()
	{
		if ( Beam.IsValid() ) Beam.Enabled = false;
		base.OnDisabled();
	}
}
