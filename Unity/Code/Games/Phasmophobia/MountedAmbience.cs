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
	[Property] public bool Priority { get; set; }

	public bool Contains( Vector3 listener )
	{
		var p = Rotation.Inverse * (listener - Center);
		return Math.Abs( p.x ) <= HalfSize.x && Math.Abs( p.y ) <= HalfSize.y && Math.Abs( p.z ) <= HalfSize.z;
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
	[ConVar( "phasmophobia_room_audio", Help = "Use the map's listener zones, mixer levels and low-pass filters for environmental loops." )]
	public static bool RoomAudio { get; set; } = true;

	[Property] public List<MountedAudioZone> Zones { get; set; } = [];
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
		Current = Outside;
		var smallest = float.MaxValue;
		var priority = false;
		foreach ( var zone in Zones )
		{
			if ( priority && !zone.Priority || !zone.Contains( listener ) ) continue;
			var half = zone.HalfSize;
			var volume = half.x * half.y * half.z;
			if ( priority == zone.Priority && volume >= smallest ) continue;
			priority = zone.Priority;
			smallest = volume;
			Current = zone.Snapshot;
		}

		var amount = 1 - MathF.Exp( -Time.Delta * 6 );
		foreach ( var bus in Buses )
			if ( bus.Output is not null ) UpdateBus( bus, amount );
	}

	void UpdateBus( MountedAudioBus bus, float amount )
	{
		var index = Current < 0 ? Outside : Current;
		var gain = RoomAudio ? bus.Gain[index] : 1;
		var cutoff = RoomAudio ? bus.Cutoff[index] : 22000;
		bus.Output.Volume += (gain - bus.Output.Volume) * amount;
		bus.Filter.Frequency += (cutoff - bus.Filter.Frequency) * amount;
	}

	protected override void OnDisabled()
	{
		foreach ( var bus in Buses )
		{
			bus.Output?.Destroy();
			bus.Output = null;
			bus.Filter = null;
		}
	}
}
