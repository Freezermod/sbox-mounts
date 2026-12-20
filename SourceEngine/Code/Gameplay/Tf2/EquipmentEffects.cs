using System;

namespace Source1.Tf2;

/// <summary>Timed effects stay with the recipient when either player changes weapons.</summary>
[Hide]
public sealed class EquipmentEffects : Component, Component.IDamageable.IEvents
{
	[Sync( SyncFlags.FromHost )] TimeUntil Banner { get; set; }
	[Sync( SyncFlags.FromHost )] TimeUntil Haste { get; set; }
	TimeUntil _offense, _defense, _leech, _dodge, _cola, _marked, _steak, _chocolate;
	float _extraHealth;
	Vector2? _speeds;
	GameObject _aura;

	internal static void Apply( PlayerController player, Tool tool, string item )
	{
		var effect = player.GetComponent<EquipmentEffects>();
		var first = !effect.IsValid();
		if ( first ) effect = player.AddComponent<EquipmentEffects>();
		var point = player.WorldPosition + Vector3.Up * 42;
		switch ( tool )
		{
			case Tool.Lunch:
				effect.Eat( item );
				Equipment.Play( "Heavy.SandwichEat", point, "healthgained_red_large" );
				break;
			case Tool.Drink:
				if ( item == "crit_a_cola" ) effect._cola = 8;
				else effect._dodge = 8;
				Equipment.Play( "Scout.DodgeCanDrink", point, "bonk_text" );
				break;
			case Tool.Banner:
				effect.Banner = 10;
				if ( item == "concheror" )
				{
					effect._leech = 10;
					if ( effect.Haste < 10 ) effect.Haste = 10;
				}
				else if ( item == "battalions_backup" ) effect._defense = 10;
				else effect._offense = 10;
				Equipment.Play( "Weapon_BuffBanner.BuffOn", point );
				break;
		}
		if ( first ) player.GameObject.Network.Refresh( effect );
	}

	void Eat( string item )
	{
		switch ( item )
		{
			case "buffalo_steak_sandvich":
				_steak = Haste = 16;
				break;
			case "dalokohs_bar":
			case "fishcake":
				// Sandbox exposes max health as read-only. Absorb the temporary bonus before normal health.
				_chocolate = 30;
				_extraHealth = 50;
				Heal( 100 );
				break;
			default:
				Heal( item == "second_banana" ? 200 : 300 );
				break;
		}
	}

	void Heal( float amount )
	{
		if ( Npcs.HealthOf( GameObject ) is { Health: > 0 } health && health.Health < health.MaxHealth )
			health.Health = Math.Min( health.MaxHealth, health.Health + amount );
	}

	void IDamageable.IEvents.OnDamaging( IDamageable.DamageEvent hit )
	{
		if ( !Networking.IsHost || hit.AcceptedDamage <= 0 ) return;
		if ( hit.Instigator == GameObject && hit.Victim != GameObject )
		{
			if ( _cola > 0 ) _marked = 5;
			if ( _offense > 0 || _cola > 0 || _steak > 0 ) hit.AcceptedDamage *= 1.35f;
		}
		if ( hit.Victim != GameObject ) return;
		if ( _dodge > 0 )
		{
			hit.Cancelled = true;
			return;
		}
		if ( _defense > 0 ) hit.AcceptedDamage *= hit.Instigator?.GetComponent<SentryGun>() is not null ? 0.5f : 0.65f;
		if ( _marked > 0 ) hit.AcceptedDamage *= 1.35f;
		if ( _steak > 0 ) hit.AcceptedDamage *= 1.2f;
		if ( _chocolate > 0 && _extraHealth > 0 )
		{
			var absorbed = Math.Min( hit.AcceptedDamage, _extraHealth );
			_extraHealth -= absorbed;
			hit.AcceptedDamage -= absorbed;
		}
	}

	void IDamageable.IEvents.OnDamaged( IDamageable.DamageEvent hit )
	{
		if ( Networking.IsHost && _leech > 0 && hit.Instigator == GameObject && hit.Victim != GameObject && hit.AcceptedDamage > 0 )
			Heal( hit.AcceptedDamage * 0.35f );
	}

	void IDamageable.IEvents.OnDied( IDamageable.DeathEvent death )
	{
		if ( !Networking.IsHost || death.Victim != GameObject ) return;
		_offense = _defense = _leech = _dodge = _cola = _marked = _steak = _chocolate = 0;
		Banner = Haste = 0;
	}

	protected override void OnUpdate()
	{
		if ( Haste > 0 && !_speeds.HasValue && GetComponent<PlayerController>() is { } player )
		{
			_speeds = new Vector2( player.WalkSpeed, player.RunSpeed );
			player.WalkSpeed *= 1.3f;
			player.RunSpeed *= 1.3f;
		}
		else if ( Haste <= 0 && _speeds.HasValue ) RestoreSpeed();

		if ( Application.IsDedicatedServer ) return;
		if ( Banner > 0 && !_aura.IsValid() ) _aura = MountedEffects.Attach( "soldierbuff_red_buffed", GameObject, "tf2" );
		else if ( Banner <= 0 && _aura.IsValid() )
		{
			ITemporaryEffect.DisableLoopingEffects( _aura );
			_aura = null;
			if ( Sounds.Sound( "Weapon_BuffBanner.BuffOff", "tf2" ) is { } sound ) GameObject.PlaySound( sound );
		}
	}

	protected override void OnDisabled()
	{
		if ( _aura.IsValid() ) _aura.Destroy();
		RestoreSpeed();
	}

	void RestoreSpeed()
	{
		if ( _speeds is { } speeds && GetComponent<PlayerController>() is { } player )
		{
			if ( player.WalkSpeed == speeds.x * 1.3f ) player.WalkSpeed = speeds.x;
			if ( player.RunSpeed == speeds.y * 1.3f ) player.RunSpeed = speeds.y;
		}
		_speeds = null;
	}
}
