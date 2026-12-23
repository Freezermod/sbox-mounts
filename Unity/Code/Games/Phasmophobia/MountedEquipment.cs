using Sandbox;
using System;

namespace UnityMount.Phasmophobia;

public sealed class MountedEquipment : BaseCombatWeapon
{
	[ConVar( "phasmophobia_flashlight_self_shadow", Help = "Keep the local first-person body shadow while using a mounted light." )]
	public static bool SelfShadow { get; set; }

	[ConVar( "phasmophobia_flashlight_offset", Min = 0, Max = 1, Help = "First-person light origin from eye (0) to held emitter (1)." )]
	public static float FlashlightOffset { get; set; } = 1;

	[Property] public Vector3 Emitter { get; set; }
	[Property] public Rotation Direction { get; set; }
	[Property] public Light Beam { get; set; }
	[Property] public string StartSample { get; set; }
	[Property] public string StopSample { get; set; }
	[Property] public float GlowDuration { get; set; }
	internal bool OnRack { get; set; }
	[Sync] public TimeUntil GlowRemaining { get; set; }
	[Sync] public bool Lit { get; set; }

	public override void PrimaryAttack()
	{
		if ( !Beam.IsValid() || IsProxy || !IsActive ) return;
		var shake = GlowDuration > 0 && Lit;
		if ( GlowDuration > 0 )
		{
			GlowRemaining = GlowDuration;
			Lit = true;
		}
		else Lit = !Lit;
		PlayAction( Lit && !shake );
	}

	TimeSince action = 10;
	TimeSince draw;
	bool shaking;
	float step;
	float movement;
	PlayerController shadowOwner;

	[Rpc.Broadcast]
	void PlayAction( bool start )
	{
		action = 0;
		shaking = !start && GlowDuration > 0;
		MountedAudio.Play( start ? StartSample : StopSample, Owner.IsValid() ? Owner.EyePosition : WorldPosition,
			0.1f, 1, IsProxy ? 1 : 0, 400 );
	}

	protected override void PlaceViewModel( CameraComponent camera, in CameraView view )
	{
		base.PlaceViewModel( camera, view );
		if ( !ViewModel.IsValid() || !Beam.IsValid() ) return;
		if ( Owner.IsValid() && ViewModel.GetComponent<BaseWeaponModel>()?.Renderer is { IsValid: true } viewRenderer )
			viewRenderer.RenderOptions.Overlay = !Owner.ThirdPerson;
		// Pivot around the imported right-hand target. The held meshes have
		// no desktop arm rig, so add a short draw and switch motion locally.
		var raise = Math.Clamp( 1 - (float)draw / Math.Max( DeployTime, 0.01f ), 0, 1 );
		var t = Math.Clamp( (float)action / (shaking ? 0.65f : 0.19f), 0, 1 );
		var press = MathF.Sin( t * MathF.PI ) * (shaking ? 6 * MathF.Sin( t * 6 * MathF.PI ) : 1 );
		var pitch = 24 * raise * raise + 3 * press;
		var sway = new Vector3( 0, MathF.Sin( step ) * 0.16f, MathF.Sin( step * 2 ) * 0.11f ) * movement;
		ViewModel.WorldPosition += ViewModel.WorldRotation * (sway + new Vector3( -raise, 0, -4 * raise * raise - 0.15f * press ));
		ViewModel.WorldRotation *= Rotation.FromPitch( pitch );
	}

	public override void SecondaryAttack() { }

	protected override void OnEnabled()
	{
		base.OnEnabled();
		draw = 0;
		UpdatePickup();
	}

	protected override void OnParentChanged( GameObject oldParent, GameObject newParent )
	{
		base.OnParentChanged( oldParent, newParent );
		UpdatePickup();
	}

	void UpdatePickup()
	{
		if ( IsHeld ) OnRack = false;
		if ( GetComponent<ModelRenderer>( true ) is { } renderer ) renderer.Enabled = !IsHeld;
	}

	protected override bool OnDrop()
	{
		var player = Owner;
		if ( !player.IsValid() ) return base.OnDrop();
		var eye = player.EyeTransform;
		var facing = Rotation.LookAt( eye.Forward );
		if ( !base.OnDrop() ) return false;
		WorldPosition = eye.Position;
		if ( Beam.IsValid() ) WorldRotation = facing * Direction.Inverse;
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
		if ( !IsActive ) draw = 0;
		var held = IsActive && Owner.IsValid();
		var speed = held && Owner.IsOnGround ? Owner.Velocity.WithZ( 0 ).Length : 0;
		movement += (Math.Clamp( speed / 180, 0, 1 ) - movement) * Math.Clamp( Time.Delta * 10, 0, 1 );
		step = (step + speed * Time.Delta * 0.05f) % MathF.Tau;

		var charged = GlowDuration <= 0 || GlowRemaining > 0;
		Beam.Enabled = Lit && charged && (held || !IsHeld);
		// First-person shadows come from a separate body copy. The engine
		// has no per-light exclusion, so restore its previous state on exit.
		var suppress = held && Beam.Enabled && !SelfShadow && !IsProxy && !Owner.ThirdPerson;
		if ( !suppress || Owner != shadowOwner ) RestoreShadow();
		if ( suppress && Owner.CastShadowsInFirstPerson )
		{
			shadowOwner = Owner;
			shadowOwner.CastShadowsInFirstPerson = false;
		}
		if ( !Beam.Enabled ) return;
		if ( !held )
		{
			Beam.LocalPosition = Emitter;
			Beam.LocalRotation = Direction;
		}
		if ( GlowDuration > 0 )
		{
			// Re-shaking restores the activated stick after the initial snap.
			Beam.Intensity = PhasmophobiaScene.LocalLightScale * Math.Clamp( (float)GlowRemaining / (GlowDuration * 0.2f), 0, 1 );
		}
	}

	void RestoreShadow()
	{
		if ( shadowOwner.IsValid() ) shadowOwner.CastShadowsInFirstPerson = true;
		shadowOwner = null;
	}

	protected override void OnPreRender()
	{
		base.OnPreRender();
		if ( !Beam.IsValid() || !IsActive || !Owner.IsValid() ) return;
		// Custom controllers sometimes expose a skeleton without bone
		// GameObjects. In that case the default world model sits at the feet.
		if ( WorldModel.IsValid() && WorldModel.GetComponent<BaseWeaponModel>()?.Renderer is { IsValid: true } worldRenderer && Owner.Renderer is { IsValid: true } body && !body.CreateBoneObjects )
		{
			// Without a bone parent the world mesh also misses the viewer
			// tag that normally hides it behind the first-person model.
			var visible = IsProxy || Owner.ThirdPerson;
			worldRenderer.Enabled = visible;
			if ( visible && body.TryGetBoneTransform( "hold_R", out var hand ) ) WorldModel.WorldTransform = hand;
		}
		if ( !Beam.Enabled ) return;
		var eye = Owner.EyeTransform;
		var aim = AimRay;
		if ( Beam is SpotLight && !IsProxy && !Owner.ThirdPerson && !SelfShadow )
		{
			// Aim at a fixed distance so crossing a doorway never changes aim.
			// Constrain only the origin when the overlay mesh crosses a wall.
			var hand = Vector3.Zero;
			if ( FlashlightOffset > 0 && ViewModel.IsValid() &&
				ViewModel.GetComponent<BaseWeaponModel>()?.Renderer is { IsValid: true } model )
				hand = eye.Rotation * model.LocalTransform.PointToWorld( Emitter ) * FlashlightOffset;
			var origin = eye.Position;
			if ( hand.LengthSquared > 0.001f )
			{
				var trace = Scene.Trace.FromTo( origin, origin + hand ).Radius( 2 )
					.IgnoreGameObjectHierarchy( Owner.GameObject.Root ).Run();
				if ( !trace.StartedSolid ) origin = trace.EndPosition;
			}
			Beam.WorldPosition = origin;
			Beam.WorldRotation = Rotation.LookAt( aim.Forward * 120 - hand );
			return;
		}

		// Project world-space lights from the hand. Maintain horizontal
		// clearance when pitching down so the source never enters the torso.
		var facing = Rotation.FromYaw( eye.Rotation.Yaw() );
		var reach = Owner.BodyRadius + 3;
		var horizontal = Math.Max( 0, Vector3.Dot( aim.Forward, facing.Forward ) );
		var offset = aim.Forward * reach + facing.Forward * (reach * (1 - horizontal)) + facing.Right * 4;
		var wall = Scene.Trace.FromTo( eye.Position, eye.Position + offset ).Radius( 2 )
			.IgnoreGameObjectHierarchy( Owner.GameObject.Root ).Run();
		var position = wall.StartedSolid ? eye.Position : wall.EndPosition;
		Beam.WorldPosition = position;
		if ( Beam is SpotLight )
		{
			var hit = Scene.Trace.Ray( aim, 600 ).IgnoreGameObjectHierarchy( Owner.GameObject.Root ).Run();
			var target = aim.Position + aim.Forward * Math.Max( hit.Distance, Vector3.DistanceBetween( aim.Position, position ) + 12 );
			Beam.WorldRotation = Rotation.LookAt( target - position );
		}
	}

	protected override void OnDisabled()
	{
		RestoreShadow();
		if ( Beam.IsValid() ) Beam.Enabled = false;
		base.OnDisabled();
	}
}
