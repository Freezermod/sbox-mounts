using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UnityMount.Formats;

// The same StoreItem family id connects pooled copies to the loadout in each truck.
internal static class UnityEquipment
{
	public readonly record struct Key( int Family, int Tier );
	public readonly record struct Item( Key Key, string Name, long Root, string Script, long Grip, Asset? On, Asset? Off, float Duration );
	public readonly record struct Socket( Key Key, int Index, long Root, long Attach );

	static (Key Key, string Name)? Store( Workspace content, SerializedFile file, ObjectRef reference )
	{
		if ( content.Resolve( file, reference, UnityClass.MonoBehaviour ) is not { } asset || asset.Entry.Size < 40 ) return null;
		using var reader = asset.Open();
		reader.Skip( 16 );
		if ( content.ScriptName( asset.File, reader.Reference() ) != "StoreItem" ) return null;
		reader.SkipBlob();
		var key = new Key( reader.ReadInt32(), reader.ReadInt32() + 1 );
		var name = reader.Text();
		return key.Family >= 0 && key.Tier is >= 1 and <= 3 && name.Length > 0 ? (key, name) : null;
	}

	public static IEnumerable<Socket> Sockets( Workspace content, UnityScene scene )
	{
		foreach ( var spawner in scene.Behaviours.Values )
		{
			if ( spawner.Type != "ItemSpawner" || !scene.World( spawner.Object ).Active ) continue;
			using var reader = spawner.Open();
			var count = reader.Count( 20 );
			for ( var i = 0; i < count; i++ )
			{
				reader.SkipBlob();
				var slots = reader.References();
				if ( Store( content, scene.File, reader.Reference() ) is not { } store ) continue;
				for ( var index = 0; index < slots.Length; index++ )
				{
					var slot = slots[index];
					if ( slot.File != 0 || scene.Behaviours.GetValueOrDefault( slot.Id ) is not { Type: "PCSocket" } pc ) continue;
					using var socket = pc.Open();
					foreach ( var entry in socket.References() )
					{
						if ( entry.File != 0 || scene.Behaviours.GetValueOrDefault( entry.Id ) is not { Type: "TierSocket", Data.Length: >= 60 } tier ) continue;
						using var level = tier.Open();
						level.Skip( 16 );
						var number = level.ReadInt32() + 1;
						level.Skip( 28 );
						var attach = scene.TransformOwner( level.Reference() );
						if ( attach != 0 && number is >= 1 and <= 3 )
							yield return new( new( store.Key.Family, number ), index, tier.Object, attach );
					}
				}
			}
		}
	}

	// StoreItem features follow the three localized strings, pricing and icons.
	static float Duration( Asset asset )
	{
		using var reader = asset.Open();
		reader.Skip( 28 );
		reader.SkipBlob();
		reader.Skip( 8 );
		for ( var i = 0; i < 3; i++ ) reader.SkipBlob();
		reader.Skip( 60 );
		var count = reader.Count( 32 );
		for ( var i = 0; i < count; i++ )
		{
			reader.Skip( 4 );
			var name = reader.Text();
			reader.Skip( 16 );
			var value = reader.ReadSingle();
			reader.Skip( 4 );
			if ( name == "EquipmentFeature_Duration_Seconds" && value is > 0 and <= 3600 ) return value;
		}
		return 0;
	}

	static long RightGrip( Workspace content, UnityScene scene, ObjectRef[] components )
	{
		foreach ( var component in components )
		{
			if ( content.Resolve( scene.File, component, UnityClass.MonoBehaviour ) is not { } asset || asset.Entry.Size < 92 ) continue;
			using var reader = asset.Open();
			reader.Skip( 16 );
			if ( content.ScriptName( scene.File, reader.Reference() ) != "VRGrabbable" ) continue;
			// The two hand targets are in the fixed tail, after the variable grab list.
			reader.BaseStream.Position = asset.Entry.Offset + asset.Entry.Size - 60;
			return scene.TransformOwner( reader.Reference() );
		}
		return 0;
	}

	public static IEnumerable<Item> Items( Workspace content, UnityScene scene )
	{
		var file = scene.File;
		var seen = new HashSet<Key>();
		using var reader = file.Open();
		foreach ( var id in scene.Nodes.Keys )
		{
			if ( !scene.IsGrabbable( id ) || scene.Nodes.GetValueOrDefault( scene.Parent( id ) ).Name != "ObjectPooler" ) continue;
			reader.At( file.Objects[id] );
			var components = reader.References();
			foreach ( var component in components )
			{
				if ( content.Resolve( file, component, UnityClass.MonoBehaviour ) is not { } script || script.Entry.Size < 340 ) continue;
				reader.At( script.Entry );
				reader.Skip( 16 );
				var type = content.ScriptName( file, reader.Reference() );
				reader.SkipBlob();
				var end = script.Entry.Offset + script.Entry.Size;
				// The shared equipment block contains variable-length arrays. Match
				// an aligned external PPtr by its resolved script, never by asset id.
				for ( var offset = reader.BaseStream.Position; offset + 12 <= end; offset += 4 )
				{
					reader.BaseStream.Position = offset;
					var reference = reader.Reference();
					if ( reference.File <= 0 || Store( content, file, reference ) is not { } item ) continue;
					if ( !seen.Add( item.Key ) ) break;
					var grip = 0L;
					Asset? on = null, off = null;
					var duration = 0f;
					if ( type is "Torch" or "Glowstick" )
					{
						grip = RightGrip( content, scene, components );
						// Audio fields follow the common equipment data. Glowstick
						// stores its shake sound separately beside its animator.
						Asset? Clip( int delta )
						{
							if ( offset + delta + 12 > end ) return null;
							reader.BaseStream.Position = offset + delta;
							return content.Resolve( file, reader.Reference(), UnityClass.AudioClip );
						}
						// Optional references precede the pair. Validate the two
						// resolved clip types rather than assuming an array length.
						for ( var start = 252; start <= 300; start += 12 )
						{
							if ( Clip( start ) is not { } first ) continue;
							var second = Clip( start + (type == "Glowstick" ? 268 : 12) );
							if ( second is null ) continue;
							(on, off) = (first, second);
							break;
						}
						if ( type == "Glowstick" && content.Resolve( file, reference, UnityClass.MonoBehaviour ) is { } store )
							duration = Duration( store );
					}
					yield return new( item.Key, item.Name, id, type, grip, on, off, duration );
					break;
				}
			}
		}
	}
}
