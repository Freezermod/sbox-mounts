using System;

namespace Quake;

[Hide]
public sealed class CampaignLoadout : Component
{
	internal static bool IsMultiplayer => Application.IsHeadless || Connection.All.Count > 1;

	private const string Setting = "quake.player_arrival";
	[ConVar( Setting )] private static string Arrival { get; set; } = "";
	[Property] public FlagMatch FlagMatch { get; set; }
	[Property] public MatchMode Mode { get; set; }
	[Property] public string Backpack { get; set; }
	[Property] public bool NightmareHealth { get; set; }
	[Property] public bool Rerelease { get; set; }
	[Property] public bool UsesStockArsenal { get; set; }
	[Property] public bool UsesCapacityUpgrades { get; set; }
	[Property] public Mods.Copper.CampaignDifficulty CopperDifficulty { get; set; }
	[Property] public Mods.MachineGames.CoopSpawns CoopSpawns { get; set; }
	[Property] public string[] Weapons { get; set; }
	[Property] public BaseAmmoResource[] AmmoPools { get; set; }

	private sealed record PlayerState( float Health, Armor.Tier Grade, int Armor, int Guns, int Equipped, int[] Ammo, int HealthFlags = 0, Dictionary<string, int> AmmoFlags = null );
	private sealed record Handoff( string Destination, Dictionary<long, PlayerState> Players );
	private Dictionary<long, PlayerState> arrivals;
	private readonly HashSet<BaseInventoryComponent> equipped = [];
	private TimeUntil nextCheck;

	protected override void OnStart()
	{
		if ( !Networking.IsHost || LevelTransition.MapRoot( this ) is null ) return;
		var json = LaunchArguments.GameSettings?.GetValueOrDefault( Setting ) ?? Arrival;
		LaunchArguments.GameSettings?.Remove( Setting );
		Arrival = "";
		if ( string.IsNullOrEmpty( json ) ) return;
		if ( Json.TryDeserialize<Handoff>( json, out var handoff ) && handoff is not null
			&& string.Equals( handoff.Destination, LaunchArguments.Map, StringComparison.OrdinalIgnoreCase ) )
			arrivals = handoff.Players;
	}

	internal void CarryTo( string destination, bool newGamePlus )
	{
		var states = new Dictionary<long, PlayerState>();
		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
		{
			var inventory = player.GetComponentInChildren<BaseInventoryComponent>();
			if ( !inventory.IsValid() || Vitals( player ) is not { Health: > 0 } vitals ) continue;
			if ( newGamePlus )
			{
				var ammo = new int[AmmoPools.Length];
				if ( ammo.Length > 0 ) ammo[0] = 25;
				states[Owner( player )] = new( 50, default, 0, 3, 1, ammo );
				continue;
			}
			var armor = player.GetComponent<Armor>();
			int guns = 0, selected = -1;
			foreach ( var item in inventory.Items.OfType<Weapon>() )
			{
				int index = Array.FindIndex( Weapons, path => Matches( item, path ) );
				if ( index < 0 ) continue;
				guns |= 1 << index;
				if ( item == inventory.ActiveItem ) selected = index;
			}
			states[Owner( player )] = new( Math.Clamp( vitals.Health, NightmareHealth ? 25 : 50, DamageRules.HealthLimit( vitals ) ), armor?.Grade ?? default,
				armor?.Points ?? 0, guns, selected, AmmoPools.Select( inventory.GetAmmo ).ToArray(), player.GetComponent<Mods.Mg3.HealthUpgrades>()?.Flags ?? 0,
				inventory.GetComponent<Mods.Mg3.AmmoUpgrades>()?.Flags.ToDictionary( p => p.Key, p => p.Value ) );
		}
		if ( states.Count == 0 ) return;
		LaunchArguments.GameSettings ??= new();
		LaunchArguments.GameSettings[Setting] = Json.Serialize( new Handoff( destination, states ) );
	}

	internal int PartyWeapons()
	{
		int mask = 0;
		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
		{
			if ( player.GetComponentInChildren<BaseInventoryComponent>() is not { } inventory ) continue;
			foreach ( var gun in inventory.Items.OfType<Weapon>() )
			{
				int index = Array.FindIndex( Weapons, path => Matches( gun, path ) );
				if ( index is >= 0 and < 8 ) mask |= 1 << index;
			}
		}
		return mask;
	}

	private static long Owner( PlayerController player ) => player.Network.Owner?.SteamId.Value ?? 0;
	internal static IDamageable Vitals( PlayerController player ) =>
		player.GetComponents<IDamageable>().FirstOrDefault( target => target.MaxHealth > 0 );

	internal static void SetMaximumHealth( IDamageable health, float maximum )
	{
		if ( health.MaxHealth == maximum ) return;
		var property = TypeLibrary.GetType( health.GetType() )?.GetProperty( nameof( health.MaxHealth ) );
		if ( property is { CanWrite: true } ) property.SetValue( health, maximum );
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || nextCheck > 0 ) return;
		nextCheck = 0.25f;
		if ( LevelTransition.MapRoot( this, requireLoaded: true ) is null ) return;
		if ( CoopSpawns.IsValid() ) CoopSpawns.Refresh();
		equipped.RemoveWhere( inventory => !inventory.IsValid() );
		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
		{
			var inventory = player.GetComponentInChildren<BaseInventoryComponent>();
			if ( !inventory.IsValid() || !equipped.Add( inventory ) ) continue;
			PlayerState state = null;
			arrivals?.Remove( Owner( player ), out state );
			if ( FlagMatch.IsValid() ) FlagMatch.SpawnPlayer( player );
			Equip( player, inventory, state );
		}
	}

	private void Equip( PlayerController player, BaseInventoryComponent inventory, PlayerState state )
	{
		if ( NightmareHealth && Vitals( player ) is { } health )
		{
			SetMaximumHealth( health, 50 );
			health.Health = Math.Min( health.Health, 50 );
		}
		if ( UsesStockArsenal ) inventory.GetOrAddComponent<StockArsenal>().Loadout = this;
		if ( CopperDifficulty.IsValid() )
		{
			CopperDifficulty.ApplyHealth( player );
			CopperDifficulty.Keys?.Restore( player );
		}
		// The first two entries in the Quake arsenal are the axe and shotgun.
		if ( UsesCapacityUpgrades )
		{
			var upgrades = inventory.GetOrAddComponent<Mods.Mg3.AmmoUpgrades>();
			upgrades.Configure( AmmoPools );
			if ( state?.AmmoFlags is { } flags )
				foreach ( var (key, value) in flags ) upgrades.Flags[key] = value;
			player.GetOrAddComponent<Mods.Mg3.HealthUpgrades>().Flags = state?.HealthFlags ?? 0;
			if ( state is null && Vitals( player ) is { } initial ) initial.Health = System.Math.Min( initial.Health, DamageRules.HealthLimit( initial ) );
		}
		int checkpoint = CoopSpawns.IsValid() ? CoopSpawns.Weapons : 0;
		int guns = (state?.Guns ?? 3) | checkpoint;
		BaseInventoryItem selected = null;
		for ( int i = 0; i < Weapons.Length; i++ )
		{
			if ( (guns & (1 << i)) == 0 || Weapons[i] is not { } path ) continue;
			var item = inventory.Items.FirstOrDefault( item => Matches( item, path ) ) ?? inventory.Pickup( path );
			if ( i == (state?.Equipped ?? 1) ) selected = item;
		}
		for ( int i = 0; i < AmmoPools.Length; i++ )
		{
			var pool = AmmoPools[i];
			if ( pool is null ) continue;
			int reserve = state?.Ammo is { } ammo && i < ammo.Length ? ammo[i] : inventory.GetAmmo( pool );
			if ( checkpoint != 0 )
			{
				if ( i == 1 && (guns & 24) != 0 ) reserve = 30;
				if ( i == 2 && (guns & 96) != 0 ) reserve = 4;
				if ( i == 3 && (guns & 128) != 0 ) reserve = 12;
			}
			inventory.SetAmmo( pool, Math.Clamp( reserve, i == 0 ? 25 : 0, Ammo.Limit( inventory, pool ) ) );
		}
		if ( state is not null && Vitals( player ) is { } vitals )
		{
			vitals.Health = Math.Clamp( state.Health, NightmareHealth ? 25 : 50, DamageRules.HealthLimit( vitals ) );
			if ( state.Armor > 0 ) player.GetOrAddComponent<Armor>().Equip( state.Grade, state.Armor, CopperDifficulty.IsValid() ? 500 : 200 );
		}
		if ( selected.IsValid() ) inventory.Switch( selected );
	}

	private static bool Matches( BaseInventoryItem item, string path ) =>
		path is not null && string.Equals( item.GameObject.PrefabInstanceSource, path, StringComparison.OrdinalIgnoreCase );
}
