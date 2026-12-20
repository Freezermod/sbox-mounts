using Sandbox;
using System;

namespace UnityMount.Phasmophobia;

public sealed class MountedInteraction : Component, Component.IPressable
{
	[Property] public PointLight Glow { get; set; }
	[Property] public GameObject PowerLever { get; set; }
	[Property] public Rotation PowerOn { get; set; }
	[Property] public Rotation PowerOff { get; set; }
	[Property] public ModelRenderer Screen { get; set; }
	[Property] public string Action { get; set; }
	[Property] public string[] OnSamples { get; set; } = [];
	[Property] public string[] OffSamples { get; set; } = [];
	[Property] public string[] Loops { get; set; } = [];
	[Property] public GameObject AudioAnchor { get; set; }
	[Property] public string[] AccentSamples { get; set; } = [];
	[Property] public bool Sequential { get; set; }
	[Property] public Vector3 LoopCenter { get; set; }
	[Property] public float LoopDistance { get; set; } = 500;
	[Property] public float LoopPitch { get; set; } = 1;
	[Property] public bool UseLoopCurve { get; set; }
	[Property] public Curve LoopCurve { get; set; }
	[Property] public bool Toggle { get; set; }
	[Property] public Vector3 Center { get; set; }
	[Property, Sync] public bool Running { get; set; }
	[Sync] public int Variant { get; set; }
	float nextPress;
	float retryAt;
	int nextNote;
	SoundHandle sound;
	bool started;
	internal float BurstUntil { get; private set; }
	internal bool ActiveEffect => Running || Time.Now < BurstUntil;

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e )
	{
		var title = Toggle ? (Running ? "Turn off" : "Turn on") : Action;
		if ( Action == "Blind" ) title = Running ? "Lower blind" : "Raise blind";
		else if ( Action == "Vise" ) title = Running ? "Loosen vise" : "Tighten vise";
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
		var on = !Toggle || Running;
		var count = on || OffSamples.Length == 0 ? OnSamples.Length : OffSamples.Length;
		// Pick the note on the host. All listeners hear the same performance.
		var index = count == 0 ? -1 : Sequential ? nextNote : Random.Shared.Next( count );
		if ( Sequential && count > 0 ) nextNote = (nextNote + 1) % count;
		Play( on, index, on && AccentSamples.Length > 0 ? Random.Shared.Next( AccentSamples.Length ) : -1 );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void Play( bool on, int index, int accent )
	{
		if ( !Toggle ) BurstUntil = Time.Now + 0.8f;
		var samples = on || OffSamples.Length == 0 ? OnSamples : OffSamples;
		var position = WorldTransform.PointToWorld( Center );
		if ( (uint)index < samples.Length )
			MountedAudio.Play( samples[index], position, 0.5f, 1, 1, Action == "Play" ? 750 : 450 );
		if ( (uint)accent < AccentSamples.Length )
			MountedAudio.Play( AccentSamples[accent], AudioAnchor.IsValid() ? AudioAnchor.WorldPosition : position, 0.55f, 1, 1, 650 );
	}

	protected override void OnUpdate()
	{
		if ( PowerLever.IsValid() )
		{
			var target = Running ? PowerOn : PowerOff;
			PowerLever.LocalRotation = Rotation.Slerp( PowerLever.LocalRotation, target, 1 - MathF.Exp( -28 * Time.Delta ) );
		}
		if ( Glow.IsValid() ) Glow.Enabled = ActiveEffect;
		if ( Screen.IsValid() ) Screen.Attributes.Set( "UnityFixtureEmission", Running ? 1f : 0f );
		if ( !Running || Loops.Length == 0 )
		{
			if ( started ) Stop();
			return;
		}
		var volume = Action == "Record player" ? 0.4f : 0.38f;
		var position = AudioAnchor.IsValid() ? AudioAnchor.WorldPosition : WorldTransform.PointToWorld( LoopCenter );
		if ( !sound.IsValid() || !sound.IsPlaying )
		{
			if ( Time.Now < retryAt || Application.IsHeadless ) return;
			retryAt = Time.Now + 1;
			started = true;
			sound = MountedAudio.Play( Loops[Math.Clamp( Variant, 0, Loops.Length - 1 )], position, volume, LoopPitch, 1, LoopDistance );
			if ( sound.IsValid() && UseLoopCurve ) sound.Falloff = LoopCurve;
		}
		if ( sound.IsValid() )
		{
			sound.Position = position;
			sound.Volume = MountedAudio.MixVolume( volume, sound.SoundFile );
		}
	}

	protected override void OnDisabled() => Stop();

	void Stop()
	{
		sound?.Stop( 0.08f );
		sound = null;
		retryAt = 0;
		started = false;
	}
}

public enum FixtureMotion { None, FogBell, Button, Record, Tonearm, Jaw, Screw, Minute, Hour, Generator }

public sealed class MountedMovingPart : Component
{
	[Property] public FixtureMotion Motion { get; set; }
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

	// Point Hope's Bell swing clip has zero-slope Euler keys at frames
	// 0, 30, 77, 120 and 150. Interpolate each arc independently.
	static float BellAngle( float elapsed )
	{
		static float Arc( float from, float to, float t ) => from + (to - from) * t * t * (3 - 2 * t);
		var frame = elapsed * 60;
		return frame switch
		{
			< 30 => Arc( 0, 55, frame / 30 ),
			< 77 => Arc( 55, -35, (frame - 30) / 47 ),
			< 120 => Arc( -35, 12.283f, (frame - 77) / 43 ),
			< 150 => Arc( 12.283f, 0, (frame - 120) / 30 ),
			_ => 0
		};
	}

	protected override void OnUpdate()
	{
		if ( Motion == FixtureMotion.Generator )
		{
			LocalPosition = Rest;
			if ( Control.IsValid() && Control.Running )
			{
				var time = Time.Now;
				LocalPosition += new Vector3( MathF.Sin( time * 89 ), MathF.Sin( time * 101 ), MathF.Sin( time * 113 ) ) * 0.065f;
			}
			return;
		}
		if ( Motion is FixtureMotion.Minute or FixtureMotion.Hour )
		{
			var period = Motion == FixtureMotion.Minute ? 3600f : 43200f;
			LocalRotation = Rotation.FromAxis( Axis, -360 * (Time.Now % period) / period );
			return;
		}
		if ( Motion is FixtureMotion.FogBell or FixtureMotion.Button )
		{
			if ( !Control.IsValid() || Control.BurstUntil <= 0 ) return;
			var elapsed = Math.Max( 0, Time.Now - Control.BurstUntil + 0.8f );
			if ( Motion == FixtureMotion.Button )
				LocalPosition = Rest - Axis * (0.2f * MathF.Sin( Math.Min( 1, elapsed / 0.16f ) * MathF.PI ));
			else
				LocalRotation = Rotation.FromAxis( Axis, BellAngle( elapsed ) );
			return;
		}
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
		if ( Motion == FixtureMotion.Record ) LocalRotation = Rotation.FromAxis( Axis, -200 * amount * Time.Delta ) * LocalRotation;
		else if ( Motion == FixtureMotion.Tonearm ) LocalRotation = Rotation.FromAxis( Axis, -18 * amount );
		else if ( Blind ) LocalScale = Vector3.One.WithZ( 1 - amount * 0.86f );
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
