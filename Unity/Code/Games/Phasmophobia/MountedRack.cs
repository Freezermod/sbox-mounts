using Sandbox;
using System.Collections.Generic;

namespace UnityMount.Phasmophobia;

public sealed class MountedSlot
{
	[Property] public string Path { get; set; }
	[Property] public int Tier { get; set; }
	[Property] public int Mixed { get; set; }
	[Property] public Vector3 Position { get; set; }
	[Property] public Rotation Rotation { get; set; }
	[Property] public GameObject Hooks { get; set; }
}

// Scene files are cached across reloads. Stock each live instance, never the template.
public sealed class MountedRack : Component
{
	[Property] public List<MountedSlot> Slots { get; set; } = [];
	readonly List<MountedEquipment> stock = [];
	int applied = -1;

	protected override void OnUpdate()
	{
		var mode = PhasmophobiaMount.TruckEquipment;
		if ( mode is < 0 or > 4 ) mode = 0;
		if ( applied == mode ) return;
		applied = mode;
		ClearStock();
		foreach ( var slot in Slots )
		{
			var active = slot.Tier == (mode == 4 ? slot.Mixed : mode);
			if ( slot.Hooks.IsValid() ) slot.Hooks.Enabled = active;
			if ( !active || (Networking.IsActive && !Networking.IsHost) ) continue;
			var prefab = GameObject.GetPrefab( slot.Path );
			if ( !prefab.IsValid() ) continue;
			var pose = WorldTransform.ToWorld( new Transform( slot.Position, slot.Rotation ) );
			var instance = prefab.Clone( pose );
			instance.GetComponent<Rigidbody>().MotionEnabled = false;
			var item = instance.GetComponent<MountedEquipment>();
			item.OnRack = true;
			stock.Add( item );
			if ( Networking.IsActive ) instance.NetworkSpawn();
		}
	}

	void ClearStock()
	{
		foreach ( var item in stock )
			if ( item.IsValid() && item.OnRack && !item.IsHeld ) item.GameObject.Destroy();
		stock.Clear();
	}

	protected override void OnDestroy() => ClearStock();
}
