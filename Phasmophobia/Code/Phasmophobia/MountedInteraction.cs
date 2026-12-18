using Sandbox;
using System;

namespace UnityMount.Phasmophobia;

public sealed class MountedInteraction : Component, Component.IPressable
{
	[Property] public PointLight Glow { get; set; }
	[Property] public ModelRenderer Screen { get; set; }
	[Property] public string Action { get; set; }
	[Property] public string[] OnSamples { get; set; } = [];
	[Property] public string[] OffSamples { get; set; } = [];
	[Property] public string[] Loops { get; set; } = [];
	[Property] public bool Toggle { get; set; }
	[Property] public Vector3 Center { get; set; }
	[Property, Sync] public bool Running { get; set; }
	[Sync] public int Variant { get; set; }
	float nextPress;
	SoundHandle sound;
	bool started;
	internal float BurstUntil { get; private set; }
	internal bool ActiveEffect => Running || Time.Now < BurstUntil;

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e )
	{
		var title = Toggle ? (Running ? "Turn off" : "Turn on") : Action;
		if ( Action == "Blind" ) title = Running ? "Lower blind" : "Raise blind";
		else if ( Action == "Garage" ) title = Running ? "Close garage" : "Open garage";
		else if ( Action is "Turn" or "Tilt" ) title = Running ? "Straighten" : Action;
		else if ( Toggle && Action != "Use" ) title += " " + Action.ToLowerInvariant();
		return new( title, "touch_app", null );
	}

	bool IPressable.Press( IPressable.Event e )
	{
		Use();
		return true;
	}

	[Rpc.Host]
	void Use()
	{
		if ( Time.Now < nextPress ) return;
		nextPress = Time.Now + (Action == "Flush" ? 3 : 0.2f);
		if ( Toggle )
		{
			if ( !Running && Loops.Length > 0 ) Variant = Random.Shared.Next( Loops.Length );
			Running = !Running;
		}
		Play( !Toggle || Running );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void Play( bool on )
	{
		if ( !Toggle ) BurstUntil = Time.Now + 0.8f;
		var samples = on || OffSamples.Length == 0 ? OnSamples : OffSamples;
		MountedAudio.PlayVariant( samples, WorldTransform.PointToWorld( Center ), 0.5f, 450 );
	}

	protected override void OnUpdate()
	{
		if ( Glow.IsValid() ) Glow.Enabled = ActiveEffect;
		if ( Screen.IsValid() ) Screen.Attributes.Set( "UnityFixtureEmission", Running ? 1f : 0f );
		if ( !Running || Loops.Length == 0 )
		{
			if ( started ) Stop();
			return;
		}
		const float LoopVolume = 0.38f;
		var position = WorldTransform.PointToWorld( Center );
		if ( !started )
		{
			started = true;
			sound = MountedAudio.Play( Loops[Math.Clamp( Variant, 0, Loops.Length - 1 )], position, LoopVolume, 1, 1, 500 );
		}
		if ( sound.IsValid() )
		{
			sound.Position = position;
			sound.Volume = MountedAudio.MixVolume( LoopVolume );
		}
	}

	protected override void OnDisabled() => Stop();

	void Stop()
	{
		sound?.Stop( 0.08f );
		sound = null;
		started = false;
	}
}

public sealed class MountedMovingPart : Component
{
	[Property] public MountedInteraction Control { get; set; }
	[Property] public Vector3 Axis { get; set; }
	[Property] public Vector3 Rest { get; set; }
	[Property] public float Angle { get; set; }
	[Property] public Rotation RestRotation { get; set; } = Rotation.Identity;
	[Property] public bool Swing { get; set; }
	[Property] public bool Blind { get; set; }
	[Property] public bool Handle { get; set; }
	[Property] public bool Tray { get; set; }
	[Property] public bool Pendulum { get; set; }
	float amount;
	float phase;

	protected override void OnUpdate()
	{
		if ( Swing )
		{
			if ( Control.IsValid() && Control.ActiveEffect ) phase = 0;
			if ( phase >= 1 && amount <= 0 ) return;
			phase += Time.Delta;
			amount = Control.IsValid() && Control.ActiveEffect ? 1 : Math.Max( 0, amount - Time.Delta * 0.65f );
			LocalRotation = Rotation.FromAxis( Axis, 7 * amount * MathF.Sin( Time.Now * 5 ) ) * RestRotation;
			return;
		}
		var active = Control.IsValid() && Control.Running;
		if ( !active && amount == 0 ) return;
		amount = Math.Clamp( amount + (active ? 1 : -1) * Time.Delta * (Tray ? 4 : 1.5f), 0, 1 );
		if ( Blind ) LocalScale = Vector3.One.WithZ( 1 - amount * 0.86f );
		else if ( Handle ) LocalPosition = Rest + Vector3.Up * (amount * 26);
		else if ( Angle != 0 ) LocalRotation = Rotation.FromAxis( Axis, Angle * amount ) * RestRotation;
		else if ( Tray ) LocalPosition = Rest + Axis * (amount * 9);
		else if ( Pendulum )
		{
			phase += Time.Delta * MathF.PI;
			LocalRotation = Rotation.FromAxis( Axis, 26 * amount * MathF.Sin( phase ) );
		}
		else LocalRotation = Rotation.FromAxis( Axis, 900 * amount * Time.Delta ) * LocalRotation;
	}
}

// Each section follows the same overhead rail. Its upper and lower ends
// straddle the bend for half a metre before the panel lies flat.
public sealed class MountedGaragePanel : Component, Component.IPressable
{
	[Property] public MountedInteraction Remote { get; set; }
	[Property] public Vector3 Rest { get; set; }
	[Property] public Vector3 Inward { get; set; }
	[Property] public float Clearance { get; set; }
	[Property] public float Travel { get; set; }
	[Property] public string[] Move { get; set; } = [];
	[Property] public string[] Close { get; set; } = [];
	float distance;
	bool opening;

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) =>
		Remote.IsValid() ? ((IPressable)Remote).GetTooltip( e ) : null;

	bool IPressable.Press( IPressable.Event e ) => Remote.IsValid() && ((IPressable)Remote).Press( e );

	protected override void OnUpdate()
	{
		if ( !Remote.IsValid() ) return;
		if ( opening != Remote.Running )
		{
			opening = Remote.Running;
			MountedAudio.PlayVariant( Move, WorldPosition, 0.48f, 650 );
		}
		if ( distance == (opening ? Travel : 0) ) return;
		distance = Math.Clamp( distance + (opening ? 1 : -1) * Travel * Time.Delta / 3, 0, Travel );
		var bend = Math.Max( 0, distance - Clearance );
		var axis = Vector3.Cross( Vector3.Up, Inward );
		LocalRotation = Rotation.FromAxis( axis, 90 * Math.Clamp( bend / (Travel * 0.235f), 0, 1 ) );
		LocalPosition = Rest + Vector3.Up * (distance - bend) + Inward * bend;
		if ( distance == 0 ) MountedAudio.PlayVariant( Close, WorldPosition, 0.5f, 650 );
	}
}
