namespace Quake;

public class Launcher : Weapon
{
	[Property] public bool Grenade { get; set; }
	[Property] public Model Missile { get; set; }
	[Property] public string ExplosionSound { get; set; }
	[Property] public string ExplosionSprite { get; set; }
	[Property] public string BounceSound { get; set; }
	private TimeUntil nextShot;

	public override bool CanSecondaryAttack() => false;
	public override void PrimaryAttack() => Launch( AimRay.Forward );

	[Rpc.Host( NetFlags.OwnerOnly )]
	private void Launch( Vector3 direction )
	{
		if ( !IsActive || !Attacker.IsValid() || nextShot > 0 || !(direction.LengthSquared is > 0.99f and < 1.01f) ) return;
		if ( Missile is not { IsError: false } || !TakePrimaryAmmo( 1 ) ) return;
		nextShot = PrimaryDelay;
		var rotation = Rotation.LookAt( direction );
		var origin = Holder is PlayerController player ? player.WorldPosition + Vector3.Up * 24 : AimRay.Position - Vector3.Up * 16;
		FireVolley( origin, rotation );
		ReportShot( 2 );
	}

	protected virtual void FireVolley( Vector3 origin, Rotation rotation )
	{
		var direction = rotation.Forward;
		var velocity = direction * 600 + rotation.Up * 200;
		if ( Grenade && direction.z != 0 )
			velocity += rotation.Right * Game.Random.Float( -10, 10 ) + rotation.Up * Game.Random.Float( -10, 10 );
		if ( Grenade ) rotation = Rotation.LookAt( velocity );
		else origin += Vector3.Up * 16 + direction * 8;
		SpawnProjectile( Attacker, origin, rotation, velocity, 120 );
	}

	protected LauncherProjectile SpawnProjectile( GameObject attacker, Vector3 position, Rotation rotation, Vector3 velocity, float damage, Model model = null )
	{
		var go = new GameObject( false, Grenade ? "Grenade" : "Rocket" )
		{
			WorldPosition = position,
			WorldRotation = rotation
		};
		go.Tags.Add( "projectile" );
		go.AddComponent<TrailModelRenderer>().Model = model ?? Missile;
		var shot = CreateProjectile( go );
		shot.Attacker = attacker;
		shot.BlastDamage = damage;
		shot.Launcher = this;
		shot.Grenade = Grenade;
		shot.ExplosionSound = ExplosionSound;
		shot.ExplosionSprite = ExplosionSprite;
		shot.BounceSound = BounceSound;
		shot.StartFlight( velocity );
		return shot;
	}

	protected virtual LauncherProjectile CreateProjectile( GameObject go ) => go.AddComponent<LauncherProjectile>();
}

[Hide]
public class LauncherProjectile : Component, Component.ICollisionListener
{
	internal GameObject Attacker;
	internal Launcher Launcher;
	internal bool Grenade;
	internal float BlastDamage;
	internal float Speed = 1000, Lifetime = 5;
	internal float Fuse = 2.5f;
	internal string ExplosionSound, ExplosionSprite, BounceSound;
	private TimeSince age = 0;
	private bool exploded;


	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || exploded ) return;
		if ( Grenade )
		{
			if ( age >= Fuse ) OnFuse();
			return;
		}
		if ( age >= Lifetime ) { Expire(); return; }
		var hit = ProjectileTrace.Move( this, WorldRotation.Forward, Speed * Time.Delta, Attacker, ignoreProjectiles: true );
		if ( !hit.Hit && !hit.StartedSolid ) return;
		if ( hit.Surface?.HasTag( "sky" ) == true ) { GameObject.Destroy(); return; }
		var target = hit.GameObject?.GetComponentInParent<IDamageable>();
		var position = WorldPosition - WorldRotation.Forward * 0.5f;
		if ( target is Component actor )
		{
			float damage = DirectDamage( actor );
			Blast.PushPlayer( actor.GetComponent<PlayerController>(), position, DamageRules.FromAttacker( damage, Attacker ) );
			target.OnDamage( new DamageInfo( damage, Attacker.IsValid() ? Attacker : GameObject,
				Launcher.IsValid() ? Launcher.GameObject : GameObject ) { Origin = position, Position = hit.HitPosition, Tags = ["explosion"] } );
		}
		OnRocketImpact( position, target );
	}

	void ICollisionListener.OnCollisionStart( Collision hit )
	{
		if ( !Networking.IsHost || !Grenade || exploded ) return;
		OnGrenadeContact( hit );
	}

	protected virtual void OnGrenadeContact( Collision hit )
	{
		if ( hit.Other.GameObject.GetComponentInParent<IDamageable>() is { Health: > 0 } )
			Explode( WorldPosition );
		else if ( BounceSound is not null && hit.Contact.Speed.LengthSquared > 1 )
			MapAudio.Play( BounceSound, WorldPosition );
	}

	internal void StartFlight( Vector3 velocity )
	{
		var go = GameObject;
		if ( Grenade )
		{
			var hull = go.AddComponent<SphereCollider>();
			hull.Radius = 1;
			hull.Elasticity = 0.5f;
			var body = go.AddComponent<Rigidbody>();
			body.EnhancedCcd = true;
			body.EnableImpactDamage = false;
			body.CollisionEventsEnabled = true;
			body.LinearDamping = 0;
			body.AngularDamping = 0;
			if ( go.Scene.PhysicsWorld.Gravity.z < 0 ) body.GravityScale = -800 / go.Scene.PhysicsWorld.Gravity.z;
			body.Velocity = velocity;
			body.AngularVelocity = new Vector3( 300 ) * (System.MathF.PI / 180);
			go.AddComponent<PhysicsFilter>().Body = Attacker;
		}
		go.Enabled = true;
		if ( Networking.IsActive ) go.NetworkSpawn();
	}

	protected virtual void OnFuse() => Explode( WorldPosition );
	protected virtual void OnRocketImpact( Vector3 position, IDamageable target ) => Explode( position, target );
	protected virtual float DirectDamage( Component actor ) => Blast.ScaleDamage( actor, Game.Random.Float( 100, 120 ) );
	protected virtual void Expire() => GameObject.Destroy();

	protected virtual void ShowExplosion( Vector3 position )
	{
		Blast.Show( ExplosionSprite, position, flash: true );
	}

	protected void Explode( Vector3 position, IDamageable ignore = null )
	{
		exploded = true;
		Blast.Damage( Launcher.IsValid() ? Launcher : this, Attacker.IsValid() ? Attacker : GameObject, position, BlastDamage, ignore );
		var effectOrigin = Grenade ? position : WorldPosition - WorldRotation.Forward * 8;
		if ( ExplosionSound is not null ) MapAudio.Play( ExplosionSound, effectOrigin );
		ShowExplosion( effectOrigin );
		GameObject.Destroy();
	}
}
