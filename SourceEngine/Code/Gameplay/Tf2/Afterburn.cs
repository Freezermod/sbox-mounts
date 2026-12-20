namespace Source1.Tf2;

/// <summary>Flames and flares refresh the same burn without stacking damage or resetting the tick.</summary>
[Hide]
public sealed class Afterburn : Component
{
	[Sync( SyncFlags.FromHost )] TimeUntil Expires { get; set; }
	internal bool Burning => Expires > 0;
	TimeUntil _nextTick;
	float _damage;
	GameObject _attacker, _weapon, _flames;

	internal void Extinguish() => Expires = 0;

	internal static void Ignite( GameObject victim, BaseCombatWeapon weapon, float seconds, float damage = 4 )
	{
		if ( !Networking.IsHost || !weapon.IsValid() || !Npcs.IsCharacter( victim ) || Npcs.HealthOf( victim ) is not { Health: > 0 } ) return;
		var burn = victim.GetComponent<Afterburn>();
		if ( !burn.IsValid() )
		{
			burn = victim.AddComponent<Afterburn>();
			victim.Network.Refresh( burn );
		}
		if ( !burn.Burning ) burn._nextTick = 0.5f;
		if ( burn.Expires < seconds ) burn.Expires = seconds;
		burn._damage = damage;
		burn._attacker = weapon.Holder?.GameObject;
		burn._weapon = weapon.GameObject;
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || Expires <= 0 || _nextTick > 0 ) return;
		if ( Npcs.HealthOf( GameObject ) is not { Health: > 0 } health || SourceWaterMap.IsUnderwater( Scene, Npcs.CapturePoint( GameObject ) ) )
		{
			Extinguish();
			return;
		}
		_nextTick = 0.5f;
		var hit = new DamageInfo( _damage, _attacker.IsValid() ? _attacker : null, _weapon.IsValid() ? _weapon : null ) { Position = WorldPosition };
		hit.Tags.Add( "burn" );
		hit.Tags.Add( "afterburn" );
		health.OnDamage( hit );
	}

	protected override void OnUpdate()
	{
		if ( Application.IsDedicatedServer || _flames.IsValid() == Burning ) return;
		if ( !Burning ) { StopFlames(); return; }
		var victim = GetComponent<Character>();
		var renderer = victim?.Renderer ?? GetComponent<PlayerController>()?.Renderer ?? GetComponentInChildren<SkinnedModelRenderer>();
		if ( renderer.IsValid() )
			_flames = MountedEffects.Attach( victim is { Blue: true } ? "burningplayer_blue" : "burningplayer_red", renderer.GameObject, "tf2" );
	}

	protected override void OnDisabled() => StopFlames();

	void StopFlames()
	{
		if ( _flames.IsValid() ) ITemporaryEffect.DisableLoopingEffects( _flames );
		_flames = null;
	}
}
