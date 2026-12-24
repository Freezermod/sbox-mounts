using Sandbox;
using Sandbox.Audio;
using System;
using System.Collections.Generic;

namespace UnityMount.Phasmophobia;

public sealed class MountedAudioZone
{
	[Property] public Vector3 Center { get; set; }
	[Property] public Vector3 HalfSize { get; set; }
	[Property] public Rotation Rotation { get; set; }
	[Property] public int Snapshot { get; set; }
	[Property] public float Duration { get; set; }
	[Property] public bool Priority { get; set; }

	public Vector3 OffsetToBox( Vector3 listener )
	{
		var p = Rotation.Inverse * (listener - Center);
		var nearest = Vector3.Min( HalfSize, Vector3.Max( -HalfSize, p ) );
		return Rotation * (nearest - p);
	}

	public float DistanceSquared( Vector3 listener ) => OffsetToBox( listener ).LengthSquared;
	public bool Contains( Vector3 listener ) => DistanceSquared( listener ) == 0;
}

public sealed class MountedReverbZone
{
	[Property] public Vector3 Center { get; set; }
	[Property] public int Snapshot { get; set; } = -1;
	[Property] public float Inner { get; set; }
	[Property] public float Outer { get; set; }
	[Property] public float Send { get; set; }

	public float Level( Vector3 listener )
	{
		var distance = listener.Distance( Center );
		if ( distance <= Inner ) return Send;
		if ( distance >= Outer ) return 0;
		return Send * (Outer - distance) / (Outer - Inner);
	}
}

public sealed class MountedAudioBus
{
	[Property] public string Name { get; set; }
	[Property] public float[] Gain { get; set; }
	[Property] public float[] Cutoff { get; set; }
	internal Mixer Output;
	internal LowPassProcessor Filter;
}

// Separate child mixers affect only handles routed here by this mount.
public sealed class MountedAmbience : Component
{
	[ConVar( "phasmophobia_room_audio", Help = "Use the map's listener zones, mixer levels and low-pass filters for environmental loops and supported interactions." )]
	public static bool RoomAudio { get; set; } = true;

	[ConVar( "phasmophobia_room_reverb", Min = 0, Max = 3, Help = "Reverb send for mounted spatial sounds inside Unity reverb zones." )]
	public static float ReverbScale { get; set; } = 1;
	[Property] public List<MountedReverbZone> Reverbs { get; set; } = [];
	public float ReverbLevel { get; private set; }
	Mixer spatial;

	internal Mixer Spatial()
	{
		if ( Reverbs.Count == 0 || !Active || Application.IsHeadless ) return null;
		if ( spatial is null )
		{
			spatial = Mixer.Master.AddChild();
			spatial.Name = "Phasmophobia spatial sounds";
		}
		spatial.Reverb = ReverbLevel;
		return spatial;
	}

	[Property] public List<MountedAudioZone> Zones { get; set; } = [];
	[Property] public List<MountedAudioZone> Transitions { get; set; } = [];
	float fadeRemaining;
	[Property] public List<MountedAudioBus> Buses { get; set; } = [];
	[Property] public int Outside { get; set; }
	[Property] public string[] Snapshots { get; set; }
	public int Current { get; private set; } = -1;

	internal Mixer Route( int index )
	{
		if ( (uint)index >= Buses.Count || !Active || Application.IsHeadless ) return null;
		var bus = Buses[index];
		if ( bus.Output is null )
		{
			bus.Output = Mixer.Master.AddChild();
			bus.Output.Name = $"Phasmophobia {bus.Name}";
			bus.Filter = new LowPassProcessor { Resonance = 0.707f };
			bus.Output.AddProcessor( bus.Filter );
			UpdateBus( bus, 1 );
		}
		return bus.Output;
	}

	protected override void OnUpdate()
	{
		if ( Application.IsHeadless || !Scene.Camera.IsValid() ) return;
		var listener = WorldTransform.PointToLocal( Scene.Camera.WorldPosition );
		// ChangeMixer triggers act on the listener only. They must never
		// reassign a wall switch or other stationary source to another bus.
		MountedAudioZone transition = null;
		foreach ( var zone in Transitions )
		{
			if ( !zone.Contains( listener ) ) continue;
			transition = zone;
			break;
		}
		var next = transition?.Snapshot ?? ListenerSnapshot( listener );
		if ( transition is null && next == Outside && Current >= 0 && Current != Outside &&
			EnclosedByFloor( listener, Current ) )
			next = Current;
		if ( next != Current )
		{
			fadeRemaining = transition?.Duration ?? -1;
			Current = next;
		}
		var amount = 1 - MathF.Exp( -Time.Delta * 6 );
		var wet = 0f;
		if ( RoomAudio && float.IsFinite( ReverbScale ) )
		{
			// Overlapping spheres frequently describe the same room.
			foreach ( var zone in Reverbs ) wet = Math.Max( wet, zone.Level( listener ) );
			wet = Math.Clamp( wet * ReverbScale, 0, 1 );
		}
		ReverbLevel += (wet - ReverbLevel) * amount;
		if ( spatial is not null ) spatial.Reverb = ReverbLevel;
		if ( fadeRemaining >= 0 )
		{
			amount = fadeRemaining <= Time.Delta ? 1 : Time.Delta / fadeRemaining;
			fadeRemaining = fadeRemaining <= Time.Delta ? -1 : fadeRemaining - Time.Delta;
		}
		foreach ( var bus in Buses )
			if ( bus.Output is not null ) UpdateBus( bus, amount );
	}

	// A gap between room boxes is not an exterior transition. Retain the
	// last mix only where the same floor surrounds the listener. Compare
	// bearings relative to the first box so rotated seams work as well.
	bool EnclosedByFloor( Vector3 listener, int snapshot )
	{
		var hasTransition = false;
		foreach ( var trigger in Transitions )
			if ( trigger.Snapshot == snapshot ) { hasTransition = true; break; }
		if ( !hasTransition ) return false;
		foreach ( var zone in Zones )
			if ( zone.Priority && zone.Contains( listener ) ) return false;
		Vector3 first = default;
		float low = 0, high = 0;
		foreach ( var zone in Zones )
		{
			if ( zone.Priority || zone.Snapshot != snapshot ) continue;
			var d = zone.OffsetToBox( listener );
			if ( Math.Abs( d.z ) > 0.001f ) continue;
			if ( first == default )
			{
				first = d;
				continue;
			}
			var angle = MathF.Atan2( first.x * d.y - first.y * d.x, first.x * d.x + first.y * d.y );
			low = Math.Min( low, angle );
			high = Math.Max( high, angle );
			if ( high - low > MathF.PI ) return true;
		}
		return false;
	}

	internal int ListenerSnapshot( Vector3 listener )
	{
		var chosen = Outside;
		var smallest = float.MaxValue;
		var priority = false;
		// Adjacent room colliders can stop at opposite faces of a door
		// frame. Bridge short gaps only when rooms flank the listener.
		const float reach = 0.2f * Resources.UnityCoordinates.UnitsPerMeter;
		var nearest = reach * reach;
		MountedAudioZone edge = null;
		foreach ( var zone in Zones )
		{
			if ( priority && !zone.Priority ) continue;
			var distance = zone.DistanceSquared( listener );
			if ( distance > 0 )
			{
				if ( !zone.Priority && distance < nearest )
				{
					nearest = distance;
					edge = zone;
				}
				continue;
			}
			var half = zone.HalfSize;
			var volume = half.x * half.y * half.z;
			if ( priority == zone.Priority && volume >= smallest ) continue;
			priority = zone.Priority;
			smallest = volume;
			chosen = zone.Snapshot;
		}

		if ( smallest < float.MaxValue ) return chosen;
		// Stair flights can have room-owned acoustic spheres between
		// floor colliders. Explicit room and exterior boxes always win.
		var best = 1f;
		foreach ( var reverb in Reverbs )
		{
			if ( reverb.Snapshot < 0 || reverb.Outer <= 0 ) continue;
			var fraction = (listener - reverb.Center).LengthSquared / (reverb.Outer * reverb.Outer);
			if ( fraction >= best ) continue;
			best = fraction;
			chosen = reverb.Snapshot;
		}
		if ( best < 1 || edge is null ) return chosen;
		var offset = edge.OffsetToBox( listener );
		foreach ( var zone in Zones )
		{
			if ( zone.Priority || zone == edge ) continue;
			var other = zone.OffsetToBox( listener );
			if ( other.LengthSquared <= reach * reach && Vector3.Dot( offset, other ) < 0 ) return edge.Snapshot;
		}
		return Outside;
	}

	void UpdateBus( MountedAudioBus bus, float amount )
	{
		var index = Current < 0 ? Outside : Current;
		var gain = RoomAudio ? bus.Gain[index] : 1;
		var cutoff = RoomAudio ? bus.Cutoff[index] : 22000;
		if ( Reverbs.Count > 0 ) bus.Output.Reverb = ReverbLevel;
		bus.Output.Volume += (gain - bus.Output.Volume) * amount;
		bus.Filter.Frequency += (cutoff - bus.Filter.Frequency) * amount;
	}

	protected override void OnDisabled()
	{
		spatial?.Destroy();
		spatial = null;
		ReverbLevel = 0;
		foreach ( var bus in Buses )
		{
			bus.Output?.Destroy();
			bus.Output = null;
			bus.Filter = null;
		}
	}
}
