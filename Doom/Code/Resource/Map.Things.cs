using System;
using Doom.Wad;
using Thing = Doom.Wad.Thing;

namespace Doom;

/// <summary>
/// Things: player starts, teleport destinations, and everything else as a sprite playing its
/// spawn animation. Fixed things ride their sector's floor or hang from its ceiling.
/// </summary>
partial class MapLoader
{
	/// <summary>Spawn things for Ultra-Violence by default.</summary>
	protected virtual ThingFlags Skill => ThingFlags.Hard;

	/// <summary>Whether a thing appears. Default follows vanilla single player: its skill, and not multiplayer-only.</summary>
	protected virtual bool ShouldSpawn( Thing thing, ThingType type )
	{
		if ( type.Category is ThingCategory.PlayerStart or ThingCategory.DeathmatchStart ) return true;

		if ( type.Category == ThingCategory.Monster && type.Id is not (72 or 88) && MonsterDefinition.Find( type.Id ) is null
			|| type.Category == ThingCategory.Powerup && !SupplyPickup.HandlesPowerup( type.Id )
			|| type.Category == ThingCategory.Weapon && !Weapon.IsPickup( type.Id )
			|| type.Category == ThingCategory.Ammo && type.Id != 8 && AmmoPools.Pickup( type.Id, Wads.Ammo ) is null )
			return false;

		if ( (thing.Flags & ThingFlags.MultiplayerOnly) != 0 ) return false;
		return (thing.Flags & Skill) != 0;
	}

	private void SpawnThings()
	{
		var table = Host.ThingTable;
		var parent = new GameObject( true, "Things" ) { Parent = Root };

		List<GameObject> targets = [];
		List<SpawnShooter> shooters = [];
		foreach ( var thing in Map.Things )
		{
			if ( !table.TryGetValue( thing.Type, out var type ) && !Wads.Decorations.TryGetValue( thing.Type, out type ) )
				continue;

			if ( !ShouldSpawn( thing, type ) || SpawnThing( thing, type, parent ) is not { } go ) continue;
			if ( type.Id == 87 ) targets.Add( go );
			if ( type.Id == 89 && go.GetComponent<SpawnShooter>() is { } shooter ) shooters.Add( shooter );
		}
		foreach ( var shooter in shooters ) shooter.Targets = targets.ToArray();
	}

	/// <summary>
	/// Places an instance of the thing type's mounted prefab, then sets what depends on where it
	/// stands: riding a movable plane, the sector's light, a teleport destination's tag.
	/// </summary>
	protected virtual GameObject SpawnThing( Thing thing, ThingType type, GameObject parent )
	{
		if ( Host.ThingPrefab( Wads, type.Id ) is not { } path ) return null;

		var prefab = PrefabFile.Load( path );
		if ( prefab is null ) return null;

		int sector = SectorAt( thing.X, thing.Y );
		bool hanging = (type.Flags & ThingTypeFlags.Hanging) != 0;
		bool moving = sector >= 0 && _dynamic[sector];

		float z = sector < 0 ? 0 : hanging ? _sectors[sector].CeilingHeight - type.Height : _sectors[sector].FloorHeight;
		var go = GameObject.Clone( prefab, Transform.Zero, parent );
		if ( !go.IsValid() ) return null;

		// Physics carries loose objects only while they're standing on the platform.
		if ( moving && !go.GetComponent<Rigidbody>().IsValid() )
			go.Parent = Plane( sector, hanging ).Object;

		go.WorldPosition = World( thing.X, thing.Y, z + (hanging ? -thing.Height : thing.Height) );
		// Binary maps place things facing one of eight compass directions.
		go.WorldRotation = Rotation.FromYaw( Map.Format == MapFormat.Udmf ? thing.Angle : thing.Angle / 45 * 45 );
		if ( (thing.Flags & ThingFlags.Ambush) != 0 && go.GetComponent<Monster>() is { } monster )
			monster.Ambush = true;
		if ( go.GetComponent<BossBrain>() is { } brain )
			brain.DestinationMap = ExitDestination( false );
		if ( go.GetComponent<FloorBoss>() is { } boss && bossRules.Any( r => r.Actor == type.Id ) )
		{
			boss.BossFloor = Root.GetOrAddComponent<BossFloor>();
			boss.BossFloor.Rules = bossRules;
			if ( bossRules.Any( r => r.Actor == type.Id && r.Action == SectorAction.Exit ) )
				boss.BossFloor.DestinationMap = ExitDestination( false );
		}

		if ( sector >= 0 && go.Components.TryGet<TeleportDestination>( out var destination ) )
		{
			destination.FogPath = Host.ThingPrefab( Wads, TeleportDestination.Fog.Id );
			destination.FogOffset = 20 * _scale;
			destination.TeleportSound = LoadSound( "DSTELEPT" );
			go.Tags.Add( TeleportDestination.TagFor( _sectors[sector].Tag ) );
		}

		// Things on a moving floor or ceiling need a collider that can follow it.
		if ( moving && go.Components.TryGet<BoxCollider>( out var collider ) )
			collider.Static = false;

		// Full bright frames ignore sector light. Others take the sector's light step, darkened
		// the same way the world shader darkens walls.
		if ( sector >= 0 && (type.Flags & ThingTypeFlags.Bright) == 0 && go.Components.TryGet<SpriteRenderer>( out var renderer ) )
		{
			float light = MathF.Floor( _lights[sector].Max / 16f ) * 16f / 255f;
			SectorTint.Set( renderer, new Color( light * light, light * light, light * light, 1f ) );
		}
		return go;
	}
}
