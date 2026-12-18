using Sandbox.Npcs;

namespace Quake.Mods.Hipnotic;

[Hide]
public sealed class SpikeMine : Component, Component.IDamageable
{
	[Property] public SkinnedModelRenderer Visual { get; set; }
	[Property] public LevelTransition Level { get; set; }
	[Property] public Doo OnKilled { get; set; }
	[Property] public string SeekSound { get; set; }
	[Property] public string ExplosionSound { get; set; }
	[Property] public string ExplosionSprite { get; set; }
	private PlayerController target;
	private Vector3 velocity;
	private TimeSince age;
	private TimeUntil search, steer;
	private float health;
	private Skill Difficulty => Level.IsValid() ? Level.Skill : Skill.Normal;

	protected override void OnStart()
	{
		age = 0;
		steer = 0.3f;
		health = Difficulty <= Skill.Normal ? 200 : 400;
	}

	private Rotation Spin => Rotation.From( -50 * age, 100 * age, 150 * age );

	protected override void OnUpdate()
	{
		if ( !Visual.IsValid() ) return;
		Visual.LocalRotation = Spin;
		Visual.Animation.Parameters.TrySet( "frame", (float)((int)(System.MathF.Max( 0, age - 0.1f ) * 5) % 9) );
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || health <= 0 || !Visual.IsValid() ) return;
		if ( steer <= 0 )
		{
			steer = 0.2f;
			if ( search <= 0 )
			{
				search = 1.3f;
				target = FindTarget();
				if ( target.IsValid() && SeekSound is not null ) MapAudio.Play( SeekSound, WorldPosition );
			}
			velocity = Vector3.Zero;
			if ( target.IsValid() )
			{
				var delta = target.WorldPosition + Vector3.Up * 24 - WorldPosition;
				bool inFront = Vector3.Dot( delta.Normal, WorldRotation * Spin.Forward ) > 0.3f;
				velocity = (delta + Vector3.Up * 10).Normal * ((int)Difficulty * 50 + (inFront ? 50 : 150));
			}
		}
		var hit = Scene.Trace.Box( Visual.Model.Bounds, WorldPosition, WorldPosition + velocity * Time.Delta )
			.IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger", "projectile", "spike_mine" ).Run();
		WorldPosition = hit.EndPosition;
		if ( hit.Hit || hit.StartedSolid ) Explode();
	}

	private PlayerController FindTarget()
	{
		if ( NpcConVars.NoTarget ) return null;
		PlayerController closest = null;
		float range = 2000 * 2000;
		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
		{
			var center = player.WorldPosition + Vector3.Up * 24;
			float distance = WorldPosition.DistanceSquared( center );
			if ( distance >= range || player.GetComponent<IDamageable>() is not { Health: > 0 } ) continue;
			if ( Scene.Trace.Ray( WorldPosition, player.EyePosition ).IgnoreGameObjectHierarchy( GameObject )
				.IgnoreGameObjectHierarchy( player.GameObject ).WithoutTags( "trigger", "npc", "player", "projectile", "spike_mine" ).Run().Hit ) continue;
			range = distance;
			closest = player;
		}
		return closest;
	}

	void IDamageable.OnDamage( in DamageInfo hit )
	{
		if ( !Networking.IsHost || health <= 0 || age < 0.2f || hit.Damage <= 0 ) return;
		health -= DamageRules.FromAttacker( hit.Damage, hit.Attacker );
		if ( health <= 0 ) Explode();
	}

	private void Explode()
	{
		health = 0;
		Blast.Damage( this, GameObject, WorldPosition, 110, this );
		if ( ExplosionSound is not null ) MapAudio.Play( ExplosionSound, WorldPosition );
		Blast.Show( ExplosionSprite, WorldPosition, flash: true );
		if ( Level.IsValid() ) Level.MonsterKilled();
		this.RunDoo( OnKilled );
		GameObject.Destroy();
	}
}
