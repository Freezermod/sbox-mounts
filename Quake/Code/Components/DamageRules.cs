namespace Quake;

internal interface IHealthCapacity
{
	float Maximum { get; }
}

internal sealed partial class DamageRules( Scene scene ) : GameObjectSystem<DamageRules>( scene ), Component.IDamageable.IEvents
{
	internal LevelTransition Intermission { get; set; }

	internal static float HealthLimit( Component.IDamageable target ) =>
		(target as Component)?.GetComponent<IHealthCapacity>()?.Maximum ?? target.MaxHealth;

	internal static bool IsDead( PlayerController player ) =>
		player.GetComponents<Component.IDamageable>().Any( target => target.MaxHealth > 0 && target.Health <= 0 );

	internal static float FromAttacker( float damage, GameObject attacker ) =>
		attacker.IsValid() && attacker.GetComponent<QuadDamage>()?.Effective == true ? damage * 4 : damage;

	void Component.IDamageable.IEvents.OnDamaging( Component.IDamageable.DamageEvent hit )
	{
		if ( !Networking.IsHost || hit.Cancelled || hit.AcceptedDamage <= 0 || !hit.Victim.IsValid() ) return;
		// The receiving body can add physics damage to an attack with its own contact damage.
		if ( hit.DamageInfo.Tags.Has( "impact" ) && hit.DamageInfo.Weapon.IsValid()
			&& (hit.DamageInfo.Weapon.GetComponent<Spawn>() is { IsLeaping: true }
				|| hit.DamageInfo.Weapon.GetComponent<LeapContact>() is { InFlight: true }
				|| hit.DamageInfo.Weapon.GetComponent<LauncherProjectile>() is { Grenade: true }
				|| hit.DamageInfo.Weapon.GetComponent<LavaContact>().IsValid()) )
		{
			hit.Cancelled = true;
			return;
		}
		if ( Intermission.IsValid() && Intermission.Active && hit.Victim.GetComponent<PlayerController>().IsValid() )
		{
			hit.Cancelled = true;
			return;
		}
		bool shielded = hit.Victim.GetComponent<Mods.Rogue.PowerShield>() is { Effective: true } powerShield && powerShield.Protect( hit );
		hit.AcceptedDamage = FromAttacker( hit.AcceptedDamage, hit.Instigator );
		if ( hit.Victim.GetComponent<Mods.Hipnotic.EmpathyShield>() is { Effective: true } shield ) shield.Reflect( hit );
		bool copper = hit.Victim.GetComponent<Mods.Copper.PlayerHealth>().IsValid();
		var protection = hit.Victim.GetComponent<Pentagram>();
		if ( copper && protection is { Effective: true } )
		{
			protection.Block( hit );
			return;
		}
		hit.Victim.GetComponent<Armor>()?.Absorb( hit, copper );
		if ( copper ) hit.AcceptedDamage = System.MathF.Max( 0, System.MathF.Floor( hit.AcceptedDamage ) );
		else if ( shielded || hit.DamageInfo.Tags.Has( "quake_blast" ) ) hit.AcceptedDamage = System.MathF.Ceiling( hit.AcceptedDamage );
		if ( protection is { Effective: true } ) protection.Block( hit );
	}

	void Component.IDamageable.IEvents.OnDying( Component.IDamageable.DyingEvent death )
	{
		if ( !Networking.IsHost || !death.Victim.IsValid() ) return;
		if ( death.Victim.GetComponentInChildren<BaseInventoryComponent>() is { ActiveItem: Weapon held } inventory
			&& inventory.GetComponent<StockArsenal>() is { } arsenal )
			arsenal.RememberDyingWeapon( held );
	}

	void Component.IDamageable.IEvents.OnDied( Component.IDamageable.DeathEvent death )
	{
		if ( !Networking.IsHost || !death.Victim.IsValid() ) return;
		if ( death.Victim.GetComponent<PlayerController>() is { } player )
		{
			var match = Scene.GetAllComponents<LevelTransition>().FirstOrDefault( level => level.Deathmatch && LevelTransition.MapRoot( level ) is not null );
			if ( death.Victim.GetComponentInChildren<BaseInventoryComponent>( true ) is { } inventory
				&& inventory.GetComponent<StockArsenal>( true ) is { Loadout.IsValid: true } arsenal )
				PlayerBackpack.Drop( arsenal.Loadout, inventory, inventory.ActiveItem as Weapon ?? arsenal.DyingWeapon, death.Victim.WorldPosition );
			death.Victim.GetComponent<Mods.Copper.PlayerHealth>()?.Difficulty?.Keys?.OnPlayerDeath( player );
			match?.ScoreDeath( death.Victim, death.Instigator );
		}
		foreach ( var effect in death.Victim.GetComponents<Powerup>() ) effect.Remove();
	}
}
