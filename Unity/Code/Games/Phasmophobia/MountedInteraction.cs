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
	[Property] public string[] AccentOff { get; set; } = [];
	[Property] public bool ExplicitBanks { get; set; }
	[Property] public bool Sequential { get; set; }
	[Property] public MountedEmitter SampleEmitter { get; set; }
	[Property] public MountedEmitter AccentEmitter { get; set; }
	[Property] public MountedEmitter LoopEmitter { get; set; }
	[Property] public MountedInteraction Amplifier { get; set; }
	[Property] public MountedInteraction Pedal { get; set; }
	[Property] public MountedInteraction Supply { get; set; }
	[Property] public string[] AmpSamples { get; set; } = [];
	[Property] public string[] PedalSamples { get; set; } = [];
	[Property] public MountedEmitter AmpEmitter { get; set; }
	[Property] public MountedEmitter PedalEmitter { get; set; }
	[Property] public bool Toggle { get; set; }
	[Property] public Vector3 Center { get; set; }
	[Property, Sync] public bool Running { get; set; }
	[Sync] public int Variant { get; set; }
	[Property] public float StartDelay { get; set; }
	[Property] public float StopDelay { get; set; }
	[Property] public BoxCollider AimTarget { get; set; }
	internal bool CompoundTarget { get; set; }
	[Property] public float MotionDuration { get; set; }
	[Property] public string[] CompletionSamples { get; set; } = [];
	[Property] public MountedEmitter CompletionEmitter { get; set; }
	internal int Retrigger { get; private set; }
	SoundHandle sample, accentSound, secondarySound;
	[Property] public float[] PlayTimes { get; set; } = [];
	float nextPress, finishAt, startAt;
	bool pendingPower, alternate;
	float powerAt;
	float? leverTravel;
	float retryAt;
	int nextNote;
	SoundHandle sound;
	bool started;
	internal TimeSince SincePress { get; private set; } = 1000;
	internal bool ActiveEffect => Running || (!Toggle && SincePress < 0.8f);

	// Compound player collision can surround a small interaction volume.
	// Continue the original use ray through that shell to the local box.
	bool AimedAt( IPressable.Event e )
	{
		if ( MotionDuration > 0 && SincePress < MotionDuration ) return false;
		if ( !AimTarget.IsValid() ) return true;
		var aim = e.Ray;
		if ( !aim.HasValue && e.Source is PlayerController player )
			aim = new Ray( player.EyeTransform.Position, player.EyeTransform.Rotation.Forward );
		if ( aim is not { } ray ) return false;
		var half = AimTarget.Scale * 0.5f;
		var origin = WorldTransform.PointToLocal( ray.Position ) - AimTarget.Center;
		var direction = WorldRotation.Inverse * ray.Forward.Normal;
		return new BBox( -half, half ).Trace( new Ray( origin, direction ), 128, out _ );
	}

	bool IPressable.CanPress( IPressable.Event e ) => AimedAt( e );

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e )
	{
		if ( !AimedAt( e ) ) return null;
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
		if ( !AimedAt( e ) ) return false;
		Use();
		return true;
	}

	string[] Accents( bool on ) => on || (!Toggle && AccentOff.Length == 0) ? AccentSamples : AccentOff;

	[Rpc.Host]
	void Use()
	{
		if ( Time.Now < nextPress || pendingPower || SincePress < MotionDuration ) return;
		var delay = Running ? StopDelay : StartDelay;
		nextPress = Time.Now + delay;
		if ( PowerLever.IsValid() )
		{
			pendingPower = true;
			powerAt = Time.Now + 0.16f;
			nextPress = powerAt + 0.16f;
			Play( !Running, 0, -1, 0 );
			return;
		}
		if ( Toggle )
		{
			if ( !Running && Loops.Length > 0 ) Variant = Random.Shared.Next( Loops.Length );
			Running = !Running;
			finishAt = Running && (uint)Variant < PlayTimes.Length ? Time.Now + delay + PlayTimes[Variant] : 0;
		}
		var on = Toggle ? Running : !alternate;
		if ( !Toggle && ExplicitBanks && OffSamples.Length > 0 ) alternate = !alternate;
		var count = on || (!ExplicitBanks && OffSamples.Length == 0) ? OnSamples.Length : OffSamples.Length;
		// Pick the note on the host. All listeners hear the same performance.
		var index = count == 0 ? -1 : Sequential ? nextNote : Random.Shared.Next( count );
		if ( Sequential && count > 0 ) nextNote = (nextNote + 1) % count;
		var accents = Accents( on );
		var powered = Amplifier.IsValid() && Amplifier.Running && (!Supply.IsValid() || Supply.Running);
		var output = !powered ? 0 : Pedal.IsValid() && Pedal.Running ? 2 : 1;
		Play( on, index, accents.Length > 0 ? Random.Shared.Next( accents.Length ) : -1, output );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void Play( bool on, int index, int accent, int output )
	{
		SincePress = 0;
		Retrigger++;
		if ( on ) startAt = Time.Now + StartDelay;
		else if ( Toggle && started ) Stop();
		var samples = on || (!ExplicitBanks && OffSamples.Length == 0) ? OnSamples : OffSamples;
		var position = WorldTransform.PointToWorld( Center );
		sample?.Stop();
		accentSound?.Stop();
		secondarySound?.Stop();
		if ( (uint)index < samples.Length )
			sample = SampleEmitter is null
				? MountedAudio.Play( samples[index], position, 0.5f, 1, 1, Action == "Play" ? 750 : 450 )
				: SampleEmitter.Play( this, samples[index], 0.5f );

		if ( output != 0 )
		{
			var pedal = output == 2 && (uint)index < PedalSamples.Length;
			var clips = pedal ? PedalSamples : AmpSamples;
			var emitter = pedal ? PedalEmitter : AmpEmitter;
			if ( (uint)index < clips.Length && emitter is not null )
				secondarySound = emitter.Play( this, clips[index], 0.5f );
		}

		var accents = Accents( on );
		if ( (uint)accent < accents.Length )
		{
			Vector3? anchor = AudioAnchor.IsValid() ? AudioAnchor.WorldPosition : null;
			accentSound = AccentEmitter is null
				? MountedAudio.Play( accents[accent], anchor ?? position, 0.55f, 1, 1, 650 )
				: AccentEmitter.Play( this, accents[accent], 0.55f, anchor );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void Complete( int index )
	{
		if ( (uint)index >= CompletionSamples.Length ) return;
		Stop();
		sample = CompletionEmitter?.Play( this, CompletionSamples[index], 0.5f );
	}

	protected override void OnUpdate()
	{
		if ( PowerLever.IsValid() )
		{
			if ( pendingPower && Time.Now >= powerAt )
			{
				pendingPower = false;
				Running = !Running;
			}
			var target = Running != pendingPower ? 1f : 0f;
			var previous = leverTravel ?? target;
			if ( leverTravel != target )
			{
				// A short, reversible throw with exact stops at the imported poses.
				var step = Time.Delta / 0.16f;
				var t = Math.Clamp( target, previous - step, previous + step );
				leverTravel = t;
				PowerLever.LocalRotation = Rotation.Slerp( PowerOff, PowerOn, t * t * (3 - 2 * t) );
			}
		}
		if ( AudioAnchor.IsValid() && accentSound.IsValid() && accentSound.IsPlaying ) accentSound.Position = AudioAnchor.WorldPosition;
		if ( Glow.IsValid() ) Glow.Enabled = ActiveEffect;
		if ( Screen.IsValid() ) Screen.Attributes.Set( "UnityFixtureEmission", Running ? 1f : 0f );
		if ( Running && finishAt > 0 && Time.Now >= finishAt )
		{
			Running = false;
			finishAt = 0;
			if ( CompletionSamples.Length > 0 ) Complete( Random.Shared.Next( CompletionSamples.Length ) );
		}
		if ( !Running || Loops.Length == 0 || Time.Now < startAt )
		{
			if ( started ) Stop();
			return;
		}
		var volume = Action == "Record player" ? 0.4f : 0.38f;
		var position = AudioAnchor.IsValid() ? AudioAnchor.WorldPosition : WorldTransform.PointToWorld( LoopEmitter?.Center ?? Center );
		if ( !sound.IsValid() || !sound.IsPlaying )
		{
			if ( Time.Now < retryAt || Application.IsHeadless || (started && PlayTimes.Length > 0) ) return;
			retryAt = Time.Now + 1;
			started = true;
			var path = Loops[Math.Clamp( Variant, 0, Loops.Length - 1 )];
			sound = LoopEmitter is null ? MountedAudio.Play( path, position, volume, 1, 1, 500 )
				: LoopEmitter.Play( this, path, volume, position );
		}
		if ( sound.IsValid() )
		{
			sound.Position = position;
			sound.Volume = MountedAudio.MixVolume( volume, sound.SoundFile );
		}
	}

	protected override void OnDisabled()
	{
		sample?.Stop();
		accentSound?.Stop();
		secondarySound?.Stop();
		Stop();
	}

	void Stop()
	{
		sound?.Stop( 0.08f );
		sound = null;
		retryAt = 0;
		started = false;
	}
}

public enum FixtureMotion { None, Button = 2, Record, Tonearm, Jaw, Screw, Minute, Hour, Generator }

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
		if ( Motion == FixtureMotion.Button )
		{
			if ( !Control.IsValid() ) return;
			LocalPosition = Rest - Axis * (0.2f * MathF.Sin( Math.Min( 1, Control.SincePress / 0.16f ) * MathF.PI ));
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

// The controller plays the same panel tracks forwards and backwards.
public sealed class MountedGaragePanel : Component, Component.IPressable
{
	[Property] public MountedInteraction Remote { get; set; }
	[Property] public MountedEmitter Emitter { get; set; }
	[Property] public string[] Move { get; set; } = [];
	[Property] public string[] Close { get; set; } = [];
	[Property] public Vector3[] Positions { get; set; } = [];
	[Property] public Rotation[] Rotations { get; set; } = [];
	bool moving, opening;
	SoundHandle motor;

	protected override void OnDisabled()
	{
		motor?.Stop();
		motor = null;
	}

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) =>
		Remote.IsValid() ? ((IPressable)Remote).GetTooltip( e ) : null;

	bool IPressable.Press( IPressable.Event e ) => Remote.IsValid() && ((IPressable)Remote).Press( e );

	protected override void OnUpdate()
	{
		if ( !Remote.IsValid() ) return;
		if ( opening != Remote.Running )
		{
			opening = Remote.Running;
			moving = true;
			motor?.Stop();
			motor = MountedEmitter.PlayVariant( this, Emitter, Move, WorldPosition, 0.48f, 650 );
		}
		if ( !moving || Positions.Length < 2 || Remote.MotionDuration <= 0 ) return;
		var fraction = Math.Clamp( Remote.SincePress / Remote.MotionDuration, 0, 1 );
		var frame = (Positions.Length - 1) * (opening ? fraction : 1 - fraction);
		var left = Math.Min( (int)frame, Positions.Length - 2 );
		LocalPosition = Vector3.Lerp( Positions[left], Positions[left + 1], frame - left );
		LocalRotation = Rotation.Slerp( Rotations[left], Rotations[left + 1], frame - left );
		if ( motor.IsValid() ) motor.Position = WorldTransform.PointToWorld( Emitter?.Center ?? Vector3.Zero );
		if ( fraction < 1 ) return;
		moving = false;
		motor?.Stop( 0.04f );
		motor = null;
		if ( !opening ) MountedEmitter.PlayVariant( this, Emitter, Close, WorldPosition, 0.5f, 650 );
	}
}

// Keep player movement blocked while resolving use against the original
// surface behind the invisible player hull. A closed door still wins the ray.
public sealed class MountedPlayerBlocker : Component, Component.IPressable
{
	IPressable Target( IPressable.Event e )
	{
		if ( e.Source is not PlayerController player ) return null;
		var eye = player.EyeTransform;
		var ray = e.Ray ?? new Ray( eye.Position, eye.Rotation.Forward );
		var hit = Scene.Trace.Ray( ray, player.ReachLength * player.WorldScale.z )
			.IgnoreGameObjectHierarchy( GameObject ).IgnoreGameObjectHierarchy( player.GameObject )
			.WithoutTags( "trigger" ).Run();
		if ( !hit.GameObject.IsValid() ) return null;
		return hit.GameObject.GetComponent<MountedInteraction>() as IPressable ??
			hit.GameObject.GetComponent<Sandbox.Mapping.Door>();
	}

	bool IPressable.CanPress( IPressable.Event e ) => Target( e )?.CanPress( e ) == true;
	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) => Target( e )?.GetTooltip( e );
	bool IPressable.Press( IPressable.Event e ) => Target( e )?.Press( e ) == true;
}
