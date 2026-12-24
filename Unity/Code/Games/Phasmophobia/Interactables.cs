using Sandbox;
using Door = Sandbox.Mapping.Door;
using System;
using System.Linq;

namespace UnityMount.Phasmophobia;

// Door owns movement, use prompts, locking, networking and map events.
// Listen for motion locally so imported loops still track panel speed.
public sealed class MountedDoorAudio : Component
{
	[Property] public Door Door { get; set; }
	[Property] public Vector3 PanelCenter { get; set; }
	[Property] public string[] OpenSamples { get; set; } = [];
	[Property] public string[] CloseSamples { get; set; } = [];
	[Property] public MountedEmitter Emitter { get; set; }
	[Property] public float CloseVolume { get; set; } = 0.4f;
	[Property] public MountedMovementSound MovementSound { get; set; }

	SoundHandle transient;
	Door.DoorState previous;
	Vector3 lastPosition;
	Rotation lastRotation;

	protected override void OnStart()
	{
		previous = Door.State;
		lastPosition = LocalPosition;
		lastRotation = LocalRotation;
	}

	protected override void OnUpdate()
	{
		if ( !Door.IsValid() ) return;
		var position = WorldTransform.PointToWorld( PanelCenter );
		if ( Door.State != previous )
		{
			if ( Door.State == Door.DoorState.Opening )
				transient = MountedEmitter.PlayVariant( this, Emitter, OpenSamples, position, 0.4f, 550 );
			if ( Door.State == Door.DoorState.Closed && previous == Door.DoorState.Closing )
				transient = MountedEmitter.PlayVariant( this, Emitter, CloseSamples, position, CloseVolume, 550 );
			previous = Door.State;
		}
		if ( transient.IsValid() && transient.IsPlaying )
			transient.Position = WorldTransform.PointToWorld( Emitter?.Center ?? PanelCenter );
		if ( !MovementSound.IsValid() ) return;
		var delta = Math.Max( Time.Delta, 0.001f );
		var speed = Door.Mode == Door.DoorMode.Sliding
			? (LocalPosition - lastPosition).Length / delta / 60
			: (lastRotation.Distance( LocalRotation ) / delta - 10) / 210;
		MovementSound.UpdateSound( speed, position );
		lastPosition = LocalPosition;
		lastRotation = LocalRotation;
	}
}

public sealed class MountedLight : Component
{
	[Property] public Light Source { get; set; }
	[Property, Sync] public bool IsOn { get; set; }

	[Property] public MountedInteraction Breaker { get; set; }
	internal bool Powered => IsOn && (!Breaker.IsValid() || Breaker.Running);
	internal bool NeedsUpdate => Source.IsValid() && Source.Enabled != Powered;
}

public sealed class MountedCallBell : Component, Component.IPressable
{
	[Property] public MountedEmitter Emitter { get; set; }
	[Property] public string[] Samples { get; set; } = [];
	[Property] public GameObject Button { get; set; }
	[Property] public Vector3 Rest { get; set; }
	SoundHandle ring;
	float stroke = 1;

	protected override void OnUpdate()
	{
		if ( stroke >= 1 || !Button.IsValid() ) return;
		stroke = Math.Min( 1, stroke + Time.Delta / 0.16f );
		Button.LocalPosition = Rest - Vector3.Up * (0.16f * MathF.Sin( stroke * MathF.PI ));
	}

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) => new( "Ring bell", "notifications", null );

	bool IPressable.Press( IPressable.Event e )
	{
		Ring();
		return true;
	}

	[Rpc.Host]
	void Ring()
	{
		PlayRing();
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void PlayRing()
	{
		stroke = 0;
		ring?.Stop();
		ring = MountedEmitter.PlayVariant( this, Emitter, Samples, WorldPosition, 0.6f, 500 );
	}
}

public sealed class MountedFlush : Component, Component.IPressable
{
	[Property] public MountedEmitter Emitter { get; set; }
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
		MountedEmitter.PlayVariant( this, Emitter, Samples, WorldTransform.PointToWorld( center ), 0.55f, 400 );
	}
}

public sealed class MountedLightSwitch : Component, Component.IPressable
{
	[Property] public MountedLight[] Lights { get; set; } = [];
	[Property] public MountedEmitter Emitter { get; set; }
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
		if ( Lever.LocalRotation != target ) Lever.LocalRotation = target;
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
		MountedEmitter.PlayVariant( this, Emitter, samples.Length > 0 ? samples : ToggleSamples, WorldPosition, 0.6f, 350 );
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
	[Property] public MountedInteraction Breaker { get; set; }
	[Property] public bool Panel { get; set; }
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
		var on = Panel || Lights.Length == 0 ? Breaker.IsValid() && Breaker.Running : Lights.Any( light => light.IsValid() && light.Powered );
		if ( applied != on )
		{
			if ( Panel ) renderer.Attributes.Set( "UnityPower", on ? 1f : 0f );
			else renderer.Attributes.Set( "UnityFixtureEmission", on ? EmissionStrength : 0f );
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

[Alias( "MountedLightShadows" )]
public sealed class MountedLightControls : Component
{
	[Property] public MountedLight[] Lights { get; set; } = [];

	protected override void OnUpdate()
	{
		foreach ( var light in Lights )
			if ( light.IsValid() && light.NeedsUpdate ) light.Source.Enabled = light.Powered;
	}
}
