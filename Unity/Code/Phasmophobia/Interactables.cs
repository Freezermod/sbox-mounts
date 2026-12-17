using Sandbox;
using System;
using System.Linq;

namespace UnityMount.Phasmophobia;

public sealed class MountedDoor : Component, Component.IPressable
{
	[Property] public Rotation ClosedRotation { get; set; }
	[Property] public Vector3 Axis { get; set; } = Vector3.Up;
	[Property] public float MinimumAngle { get; set; }
	[Property] public float MaximumAngle { get; set; } = 90;
	[Property] public Vector3 PanelCenter { get; set; }
	[Property] public string[] OpenSamples { get; set; } = [];
	[Property] public string[] CloseSamples { get; set; } = [];
	[Property] public float CloseVolume { get; set; } = 0.4f;
	[Property] public MountedMovementSound MovementSound { get; set; }
	[Sync] public float SwingAngle { get; private set; }
	[Property] public Vector3 ClosedPosition { get; set; }
	[Property] public Vector3 Travel { get; set; }
	[Sync] public bool Extended { get; private set; }
	public bool IsOpen => Extended || SwingAngle != 0;

	const float SettleAngle = 0.35f;
	bool movedFromFrame;

	protected override void OnUpdate()
	{
		if ( Travel.LengthSquared > 0 )
		{
			var end = Extended ? ClosedPosition + Travel : ClosedPosition;
			var delta = end - LocalPosition;
			var step = Math.Min( delta.Length, Math.Min( 60, Travel.Length * 2.5f ) * Time.Delta );
			LocalPosition = step >= delta.Length ? end : LocalPosition + delta.Normal * step;
			UpdateAudio( step / Math.Max( Time.Delta, 0.001f ) / 60, LocalPosition != ClosedPosition );
			return;
		}
		var target = ClosedRotation * Rotation.FromAxis( Axis, SwingAngle );
		var previous = LocalRotation;
		var next = previous.Distance( target ) <= SettleAngle
			? target : Rotation.Slerp( previous, target, 1 - MathF.Exp( -12 * Time.Delta ) );
		LocalRotation = next;

		var speed = previous.Distance( next ) / Math.Max( Time.Delta, 0.001f );
		UpdateAudio( (speed - 10) / 210, next.Distance( ClosedRotation ) > SettleAngle );
	}

	void UpdateAudio( float speed, bool displaced )
	{
		var position = WorldTransform.PointToWorld( PanelCenter );
		if ( MovementSound.IsValid() )
			MovementSound.UpdateSound( speed, position );

		if ( displaced )
			movedFromFrame = true;
		else if ( !IsOpen && movedFromFrame )
		{
			movedFromFrame = false;
			MountedAudio.PlayVariant( CloseSamples, position, CloseVolume, 550 );
		}
	}

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) => new( IsOpen ? "Close" : "Open", "door_front", null );

	bool IPressable.Press( IPressable.Event e )
	{
		Toggle( e.Source.WorldPosition );
		return true;
	}

	[Rpc.Host]
	void Toggle( Vector3 userPosition )
	{
		if ( Travel.LengthSquared > 0 )
		{
			Extended = !Extended;
			if ( Extended ) PlayOpenSound();
			return;
		}
		if ( IsOpen )
		{
			SwingAngle = 0;
			return;
		}
		if ( MinimumAngle >= -1 || MaximumAngle <= 1 )
		{
			SwingAngle = MathF.Abs( MinimumAngle ) > MaximumAngle ? MinimumAngle : MaximumAngle;
			PlayOpenSound();
			return;
		}

		var closed = (GameObject.Parent?.WorldRotation ?? Rotation.Identity) * ClosedRotation;
		var panel = WorldPosition + closed * PanelCenter;
		var positiveSwing = closed * Vector3.Cross( Axis, PanelCenter );
		SwingAngle = Vector3.Dot( positiveSwing, panel - userPosition ) >= 0 ? MaximumAngle : MinimumAngle;
		PlayOpenSound();
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void PlayOpenSound() =>
		MountedAudio.PlayVariant( OpenSamples, WorldTransform.PointToWorld( PanelCenter ), 0.4f, 550 );
}

public sealed class MountedLight : Component
{
	[Property] public Light Source { get; set; }
	[Sync] public bool IsOn { get; set; }

	[Property] public MountedInteraction Breaker { get; set; }
	internal bool Powered => IsOn && (!Breaker.IsValid() || Breaker.Running);
	internal bool NeedsUpdate => Source.IsValid() && Source.Enabled != Powered;
}

public sealed class MountedCallBell : Component, Component.IPressable
{
	[Property] public string[] Samples { get; set; } = [];
	float nextRing;

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) => new( "Ring bell", "notifications", null );

	bool IPressable.Press( IPressable.Event e )
	{
		Ring();
		return true;
	}

	[Rpc.Host]
	void Ring()
	{
		if ( Time.Now < nextRing ) return;
		nextRing = Time.Now + 0.2f;
		PlayRing();
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void PlayRing() => MountedAudio.PlayVariant( Samples, WorldPosition, 0.6f, 500 );
}

public sealed class MountedFlush : Component, Component.IPressable
{
	[Property] public string[] Samples { get; set; } = [];
	float nextFlush;

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) => new( "Flush", "water_drop", null );

	bool IPressable.Press( IPressable.Event e )
	{
		if ( Samples.Length == 0 ) return false;
		Flush();
		return true;
	}

	[Rpc.Host]
	void Flush()
	{
		if ( Time.Now < nextFlush ) return;
		nextFlush = Time.Now + 3;
		PlayFlush();
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void PlayFlush()
	{
		var center = GetComponent<BoxCollider>()?.Center ?? Vector3.Zero;
		MountedAudio.PlayVariant( Samples, WorldTransform.PointToWorld( center ), 0.55f, 400 );
	}
}

public sealed class MountedLightSwitch : Component, Component.IPressable
{
	[Property] public MountedLight[] Lights { get; set; } = [];
	[Property] public bool IsRemote { get; set; }
	[Property] public string[] ToggleSamples { get; set; } = [];
	[Property] public string[] OnSamples { get; set; } = [];
	[Property] public string[] OffSamples { get; set; } = [];

	[Property] public GameObject Lever { get; set; }
	[Property] public Rotation OffRotation { get; set; }
	[Property] public Rotation OnRotation { get; set; }
	internal Rotation LeverTarget => Lights.Any( light => light.IsValid() && light.IsOn ) ? OnRotation : OffRotation;

	protected override void OnUpdate()
	{
		if ( !Lever.IsValid() ) return;
		var target = LeverTarget;
		Lever.LocalRotation = Lever.LocalRotation.AlmostEqual( target, 0.0001f )
			? target : Rotation.Slerp( Lever.LocalRotation, target, 1 - MathF.Exp( -30 * Time.Delta ) );
	}

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) =>
		IsRemote ? new( "Toggle TV", "tv", null ) : new( "Toggle light", "lightbulb", null );

	bool IPressable.Press( IPressable.Event e )
	{
		if ( Lights.Length == 0 ) return false;
		Toggle();
		return true;
	}

	[Rpc.Host]
	void Toggle()
	{
		var enable = true;
		foreach ( var light in Lights )
			if ( light.IsValid() && light.IsOn ) { enable = false; break; }

		foreach ( var light in Lights )
			if ( light.IsValid() ) light.IsOn = enable;
		PlaySwitchSound( enable );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void PlaySwitchSound( bool enabled )
	{
		var samples = enabled ? OnSamples : OffSamples;
		MountedAudio.PlayVariant( samples.Length > 0 ? samples : ToggleSamples, WorldPosition, 0.6f, 350 );
	}
}

public sealed class MountedFan : Component
{
	[Property] public MountedLight Power { get; set; }
	[Property] public Vector3 Axis { get; set; }
	float speed;

	protected override void OnUpdate()
	{
		var running = Power.IsValid() && Power.Powered;
		if ( !running && speed == 0 ) return;

		// Approximate the motor's spin-up and longer coast to a stop.
		var target = running ? 540f : 0f;
		var step = (running ? 270f : 135f) * Time.Delta;
		speed += Math.Clamp( target - speed, -step, step );
		LocalRotation = Rotation.FromAxis( Axis, speed * Time.Delta ) * LocalRotation;
	}
}

public sealed class MountedLightEmission : Component
{
	[Property] public MountedLight[] Lights { get; set; } = [];
	[Property] public float EmissionStrength { get; set; } = 1;
	[Property] public float ShadeStrength { get; set; }
	[Property] public bool HasTransmission { get; set; }
	bool? applied;
	MountedLight shadeLight;

	protected override void OnDisabled()
	{
		applied = null;
		shadeLight = null;
	}

	protected override void OnEnabled() => ApplyEmission();

	protected override void OnUpdate() => ApplyEmission();

	void ApplyEmission()
	{
		if ( GetComponent<ModelRenderer>() is not { } renderer ) return;
		var on = Lights.Any( light => light.IsValid() && light.Powered );
		if ( applied != on )
		{
			renderer.Attributes.Set( "UnityFixtureEmission", on ? EmissionStrength : 0f );
			applied = on;
		}
		if ( !HasTransmission ) return;

		var bulb = Lights.FirstOrDefault( light => light.IsValid() && light.Powered && light.Source.IsValid() );
		if ( shadeLight == bulb ) return;
		shadeLight = bulb;
		renderer.Attributes.Set( "UnityShadeStrength", ShadeStrength );
		renderer.Attributes.Set( "UnityShadeBulb", bulb.IsValid()
			? new Vector4( bulb.WorldPosition.x, bulb.WorldPosition.y, bulb.WorldPosition.z, Math.Clamp( bulb.Source.Intensity, 0.35f, 2f ) )
			: Vector4.Zero );
		renderer.Attributes.Set( "UnityShadeBulbColor", bulb.IsValid() ? bulb.Source.LightColor : Color.Transparent );
	}
}

public sealed class MountedLightShadows : Component
{
	const int MaxShadowedFixtures = 6;
	[Property] public PointLight[] Fixtures { get; set; } = [];
	[Property] public MountedLight[] Lights { get; set; } = [];

	float nextUpdate;

	protected override void OnUpdate()
	{
		var changed = Lights.Any( light => light.IsValid() && light.NeedsUpdate );
		if ( changed || Time.Now >= nextUpdate )
			UpdateShadows();

		if ( !changed ) return;
		foreach ( var light in Lights )
			if ( light.IsValid() && light.NeedsUpdate ) light.Source.Enabled = light.Powered;
	}

	void UpdateShadows()
	{
		nextUpdate = Time.Now + 0.2f;
		var viewer = Scene.Camera?.WorldPosition ?? WorldPosition;
		// Use the requested switch state so the shadow flag is set before the
		// light is enabled, including when the switch state arrives over the network.
		var nearest = Fixtures.Where( light => light.IsValid() && (light.GetComponent<MountedLight>()?.Powered ?? light.Enabled) )
			.OrderBy( light => Vector3.DistanceBetweenSquared( viewer, light.WorldPosition ) )
			.Take( MaxShadowedFixtures ).ToHashSet();

		// A shadowed point light allocates six shadow faces. Give nearby active lamps
		// priority so switching on the whole house has a bounded rendering cost.
		foreach ( var light in Fixtures )
			if ( light.IsValid() ) light.Shadows = nearest.Contains( light );
	}
}
