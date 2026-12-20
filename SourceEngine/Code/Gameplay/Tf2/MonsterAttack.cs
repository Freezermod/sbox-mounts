using System;
using Sandbox.Npcs;

namespace Source1.Tf2;

/// <summary>Timed attacks for Halloween and map bosses. The creature still handles pursuit and locomotion.</summary>
[Title( "TF2 Monster Attack" )]
[Category( "Team Fortress 2" )]
public sealed class MonsterAttack : CreatureBehaviour
{
	public enum Style { Skeleton, Horsemann, Merasmus, Monoculus, Fists, Krampus }
	[Property] public Style Attack { get; set; }
	[Sync( SyncFlags.FromHost )] string ActionClip { get; set; }
	public override string Animation => ActionClip;

	string[] _swings;
	string _throw;
	GameObject _victim;
	TimeUntil _next, _hit, _finish, _spell, _bomb;
	TimeUntil? _swingSound;
	enum Strike { Melee, Zap, Bomb, Rocket }
	Strike _strike;
	int _rockets;

	protected override void OnConfigure( Model model, ModelSequences sequences )
	{
		var activity = Attack == Style.Horsemann ? "ACT_MP_ATTACK_STAND_ITEM1" : "ACT_MP_ATTACK_STAND_MELEE";
		_swings = Attack == Style.Krampus ? ["krampus_attack"] : sequences.All
			.Where( s => s.Activity == activity && model.AnimationClips().ContainsKey( s.Name ) ).Select( s => s.Name ).ToArray();
		if ( Attack == Style.Merasmus ) _throw = FindGesture( model, sequences, "ACT_MP_ATTACK_STAND_ITEM1" );
	}

	public override IEnumerable<(string Name, bool Loop)> AnimationChoices => Attack switch
	{
		Style.Monoculus => [("firing1", false), ("firing3", false)],
		Style.Merasmus => [("zap_attack", false)],
		_ => []
	};
	public override IEnumerable<string> GestureChoices => _swings.Append( _throw );

	public override bool Think( GameObject target )
	{
		if ( _swingSound <= 0 )
		{
			_swingSound = null;
			PlaySound( "Weapon_PickAxe.Swing" );
		}
		if ( _finish <= 0 ) ActionClip = null;
		if ( _victim.IsValid() && _hit <= 0 )
		{
			Resolve( _victim );
			if ( _strike == Strike.Rocket && --_rockets > 0 ) _hit = 0.3f;
			else _victim = null;
		}
		if ( !target.IsValid() || _next > 0 || _victim.IsValid() ) return false;

		var distance = WorldPosition.Distance( target.WorldPosition );
		var forward = (target.WorldPosition - WorldPosition).WithZ( 0 ).Normal;
		if ( !forward.IsNearZeroLength ) WorldRotation = Rotation.LookAt( forward );

		if ( Attack == Style.Monoculus )
		{
			var angry = Npc.Health < Npc.MaxHealth / 3;
			_rockets = angry ? 3 : 1;
			Begin( target, Strike.Rocket, angry ? "firing3" : "firing1", angry ? 0.25f : 0.5f, 2 );
		}
		else if ( Attack == Style.Merasmus && distance < 600 && _spell <= 0 )
		{
			_spell = Game.Random.Float( 3, 4 );
			PlaySound( "Halloween.MerasmusCastFireSpell" );
			Begin( target, Strike.Zap, "zap_attack", 1.3f, Duration( "zap_attack", 2.67f ) );
		}
		else if ( distance <= Npc.AttackRange && _swings.Length > 0 )
		{
			var swing = Game.Random.FromArray( _swings );
			if ( Attack == Style.Horsemann ) PlaySound( "Halloween.HeadlessBossAttack" );
			if ( Attack == Style.Krampus ) _swingSound = (TimeUntil)(18 / 66f);
			PlayGesture( swing );
			var delay = Attack == Style.Merasmus ? Duration( swing, 0.77f ) * 0.5f : Npc.AttackDelay;
			Begin( target, Strike.Melee, null, delay, Attack == Style.Skeleton ? Game.Random.Float( 0.8f, 1.2f ) : Npc.AttackInterval );
		}
		else if ( Attack == Style.Merasmus && _bomb <= 0 )
		{
			_bomb = Game.Random.Float( 2, 3 );
			PlayGesture( _throw );
			Begin( target, Strike.Bomb, null, 0.25f, Duration( _throw, 0.8f ) );
		}
		return false;
	}

	void Begin( GameObject target, Strike strike, string clip, float delay, float interval )
	{
		_victim = target;
		_strike = strike;
		ActionClip = clip;
		_finish = Duration( clip, 0 );
		_hit = delay;
		_next = interval;
	}

	void Resolve( GameObject victim )
	{
		var point = Npcs.CapturePoint( victim );
		switch ( _strike )
		{
			case Strike.Rocket:
				var eye = Npcs.CapturePoint( GameObject );
				Projectile.Spawn<SentryRocket>( GameObject, "tf2", eye, (point - eye).Normal * (ActionClip == "firing3" ? 1100 : 330),
					50, 146, "models/props_halloween/eyeball_projectile.mdl", "rockettrail_underwater" );
				PlaySound( "Weapon_RPG.SingleCrit" );
				break;
			case Strike.Bomb:
				var hand = Npc.Renderer.GetAttachment( "effect_hand_R" )?.Position ?? Npc.EyePosition;
				var velocity = (point - hand).Normal * Game.Random.Float( 1500, 2000 ) + Vector3.Up * 200;
				Projectile.Spawn<WizardBomb>( GameObject, "tf2", hand, velocity, 50, 300, "models/props_lakeside_event/bomb_temp.mdl" );
				LaunchedRound.Effect( hand, "merasmus_shoot" );
				break;
			case Strike.Zap:
				var staff = Npc.Renderer.GetAttachment( "effect_staff" )?.Position ?? Npc.EyePosition;
				var count = 0;
				foreach ( var enemy in Npc.Senses.VisibleHostiles.ToArray() )
				{
					if ( !enemy.IsValid() || Npcs.HealthOf( enemy ) is not { Health: > 0 } health ) continue;
					var center = Npcs.CapturePoint( enemy );
					var range = staff.Distance( center );
					if ( range > 600 ) continue;
					Zap( staff, center );
					health.OnDamage( new DamageInfo( range.Remap( 0, 600, 50, 20 ), GameObject, GameObject )
						{ Origin = staff, Position = center, Tags = { "shock" } } );
					if ( ++count == 6 ) break;
				}
				if ( count > 0 ) PlaySound( "Halloween.Merasmus_Spell" );
				break;
			case Strike.Melee:
				if ( Attack == Style.Krampus )
				{
					Sweep();
					break;
				}
				if ( Npcs.HealthOf( victim ) is not { Health: > 0 } target ) return;
				var offset = victim.WorldPosition - WorldPosition;
				if ( offset.Length > Npc.AttackRange || WorldRotation.Forward.Dot( offset.Normal ) < 0
					|| Scene.Trace.Ray( Npc.EyePosition, point ).IgnoreGameObjectHierarchy( GameObject )
						.IgnoreGameObjectHierarchy( victim ).WithoutTags( "trigger" ).Run().Hit ) return;
				var damage = Attack == Style.Horsemann ? target.MaxHealth * 0.8f : Npc.AttackDamage;
				target.OnDamage( new DamageInfo( damage, GameObject, GameObject )
					{ Origin = Npc.EyePosition, Position = point, Tags = { DamageTags.Melee } } );
				if ( Attack == Style.Horsemann ) PlaySound( "Halloween.HeadlessBossAxeHitFlesh" );
				break;
		}
	}

	// Krampus's attack.nut hits the whole forward arc, including anyone standing right at his feet.
	void Sweep()
	{
		foreach ( var enemy in Npc.Senses.VisibleHostiles.ToArray() )
		{
			if ( Npcs.HealthOf( enemy ) is not { Health: > 0 } health ) continue;
			var offset = enemy.WorldPosition - WorldPosition;
			var flat = offset.WithZ( 0 );
			if ( flat.Length > Npc.AttackRange || offset.z is < -150 or > 200 ) continue;
			if ( flat.Length > 50 && WorldRotation.Forward.Dot( flat.Normal ) < 0.65f ) continue;
			var healed = health.Health * 2 > health.MaxHealth * 0.33f && Scene.GetAllComponents<MediGun>().Any( gun => gun.Patient == enemy );
			var damage = health.MaxHealth * 0.33f * (healed ? 0.7f : 0.4f) * 3;
			var point = Npcs.CapturePoint( enemy );
			health.OnDamage( new DamageInfo( damage, GameObject, GameObject )
				{ Origin = Npc.EyePosition, Position = point, Tags = { DamageTags.Melee } } );
			Npcs.Knockback( enemy, (flat.Normal + Vector3.Up) * 300 );
			LaunchedRound.Effect( point, null, "Wood.Break" );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	static void Zap( Vector3 start, Vector3 end )
	{
		if ( !Application.IsDedicatedServer ) MountedEffects.Spawn( "merasmus_zap", new Transform( start ), "tf2", end );
	}
}

public sealed class WizardBomb : Projectile
{
	protected override float Gravity => 800;
	protected override float Lifetime => 2;
	protected internal override BlastMode Blast => BlastMode.Traced;
	protected override void Hit( SceneTraceResult tr ) => Reflect( tr, 0.45f );
	protected override void Expire() => Explode( particle: "ExplosionCore_Wall" );
}
