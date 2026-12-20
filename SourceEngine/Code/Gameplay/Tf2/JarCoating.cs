using System;

namespace Source1.Tf2;

/// <summary>Thrown liquids affect subsequent hits on the splashed character.</summary>
[Hide]
public sealed class JarCoating : Component, Component.IDamageable.IEvents
{
	Payload _liquid;
	TimeUntil _expires;
	BaseCombatWeapon _weapon;

	internal static void Splash( LaunchedRound shot, Payload liquid, HashSet<GameObject> affected )
	{
		foreach ( var hit in shot.Scene.FindInPhysics( new Sphere( shot.WorldPosition, 200 ) ) )
		{
			var actor = LaunchedRound.Character( hit );
			if ( !actor.IsValid() || affected.Contains( actor ) ) continue;
			if ( shot.Scene.Trace.Ray( shot.WorldPosition, Npcs.CapturePoint( actor ) ).WithTag( "world" ).Run().Hit ) continue;
			affected.Add( actor );
			if ( shot.Friendly( actor ) )
				actor.GetComponent<Afterburn>()?.Extinguish();
			else
				actor.GetOrAddComponent<JarCoating>().Apply( liquid, shot.Weapon );
		}
	}

	internal void Apply( Payload liquid, BaseCombatWeapon weapon, float duration = 10 )
	{
		_liquid = liquid;
		_weapon = weapon;
		_expires = duration;
	}

	void IDamageable.IEvents.OnDamaging( IDamageable.DamageEvent hit )
	{
		if ( Networking.IsHost && hit.Victim == GameObject && _liquid == Payload.Jarate && _expires > 0 )
			hit.AcceptedDamage *= 1.35f;
	}

	void IDamageable.IEvents.OnDamaged( IDamageable.DamageEvent hit )
	{
		if ( !Networking.IsHost || hit.Victim != GameObject || hit.AcceptedDamage <= 0 || _expires <= 0 ) return;
		if ( _liquid == Payload.Milk && hit.Instigator != GameObject && Npcs.HealthOf( hit.Instigator ) is { Health: > 0 } health )
			health.Health = Math.Min( health.MaxHealth, health.Health + hit.AcceptedDamage * 0.6f );
		if ( _liquid == Payload.Gas )
		{
			_expires = 0;
			Afterburn.Ignite( GameObject, _weapon, 10 );
		}
	}

	protected override void OnFixedUpdate()
	{
		if ( _expires <= 0 ) Destroy();
	}
}

/// <summary>The Flying Guillotine and Wrap Assassin cause five seconds of bleeding.</summary>
[Hide]
public sealed class Bleeding : Component
{
	TimeUntil _next;
	int _ticks;
	GameObject _attacker, _weapon;

	internal void StartBleeding( GameObject attacker, BaseCombatWeapon weapon )
	{
		if ( _ticks == 0 ) _next = 0.5f;
		_ticks = 10;
		_attacker = attacker;
		_weapon = weapon.IsValid() ? weapon.GameObject : null;
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _next > 0 ) return;
		if ( _ticks > 0 && Npcs.HealthOf( GameObject ) is { Health: > 0 } health )
		{
			_next = 0.5f;
			health.OnDamage( new DamageInfo( 4, _attacker.IsValid() ? _attacker : null, _weapon.IsValid() ? _weapon : null )
				{ Position = WorldPosition, Tags = { "bleed" } } );
			if ( --_ticks > 0 ) return;
		}
		Destroy();
	}
}
