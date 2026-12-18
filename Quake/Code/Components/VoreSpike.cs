namespace Quake;

public sealed class VoreSpike : MonsterAttack
{
	[Property] public Model Model { get; set; }
	[Property] public float HomingSpeed { get; set; } = 250;
	[Property] public string ExplosionSound { get; set; }
	[Property] public string ExplosionSprite { get; set; }

	internal void Release( GameObject owner, GameObject target )
	{
		if ( Model is not { IsError: false } ) return;
		var delta = target.WorldPosition - owner.WorldPosition;
		var go = new GameObject( false, "Homing spike" ) { WorldPosition = owner.WorldPosition + Vector3.Up * 34 };
		go.Tags.Add( "projectile" );
		go.AddComponent<TrailModelRenderer>().Model = Model;
		var spike = go.AddComponent<HomingSpike>();
		spike.Init( owner, target, delta, HomingSpeed, ExplosionSound, ExplosionSprite );
		go.Enabled = true;
		if ( Networking.IsActive ) go.NetworkSpawn();
	}
}

[Hide]
public sealed class HomingSpike : Component
{
	private GameObject owner, target;
	private IDamageable victim;
	private Vector3 velocity;
	private float homingSpeed;
	private TimeUntil turn;
	private string sound, sprite;

	internal void Init( GameObject owner, GameObject target, Vector3 delta, float homingSpeed, string sound, string sprite )
	{
		this.owner = owner;
		this.target = target;
		this.homingSpeed = homingSpeed;
		this.sound = sound;
		this.sprite = sprite;
		victim = target.GetComponentInParent<IDamageable>();
		velocity = (delta + Vector3.Up * 10).Normal * 400;
		turn = System.MathF.Max( 0.1f, delta.Length * 0.002f );
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost ) return;
		if ( turn <= 0 )
		{
			if ( !target.IsValid() || victim is not Component actor || !actor.IsValid() || victim.Health < 1 )
			{
				GameObject.Destroy();
				return;
			}
			velocity = (target.WorldPosition + Vector3.Up * 34 - WorldPosition).Normal * homingSpeed;
			turn = 0.2f;
		}
		var trace = Scene.Trace.Ray( WorldPosition, WorldPosition + velocity * Time.Delta ).WithoutTags( "trigger", "projectile" ).UseHitboxes();
		if ( owner.IsValid() ) trace = trace.IgnoreGameObjectHierarchy( owner );
		var hit = trace.Run();
		WorldPosition = hit.EndPosition;
		WorldRotation *= Rotation.From( new Angles( 300, 300, 300 ) * Time.Delta );
		if ( !hit.Hit && !hit.StartedSolid ) return;
		if ( hit.GameObject?.GetComponentInParent<Zombie>() is IDamageable zombie )
			zombie.OnDamage( new DamageInfo( 110, GameObject, GameObject ) { Origin = WorldPosition, Position = WorldPosition } );
		Blast.Damage( this, owner.IsValid() ? owner : GameObject, WorldPosition, 40 );
		if ( sound is not null ) MapAudio.Play( sound, WorldPosition );
		Blast.Show( sprite, WorldPosition, flash: true );
		GameObject.Destroy();
	}
}
