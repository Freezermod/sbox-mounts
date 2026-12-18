using Sandbox.Animation;

namespace Quake.Mods.Rogue;

public sealed class Dragon : Component, Component.IDamageable
{
	[Property] public SkinnedModelRenderer Renderer { get; set; }
	[Property] public Graph Rest { get; set; }
	[Property] public Graph Flight { get; set; }
	[Property] public Graph Tail { get; set; }
	[Property] public Graph[] BreathFrames { get; set; }
	[Property] public Model Fireball { get; set; }
	[Property] public Model Arc { get; set; }
	[Property] public string ArcSound { get; set; }
	[Property] public Model Plasma { get; set; }
	[Property] public Color32[] FireColors { get; set; }
	[Property] public Color32[] PlasmaColors { get; set; }
	[Property] public string AttackSound { get; set; }
	[Property] public string FireImpact { get; set; }
	[Property] public string PlasmaImpact { get; set; }
	[Property] public string PlasmaFlight { get; set; }
	[Property] public Graph Death { get; set; }
	[Property] public string DeathSound { get; set; }
	[Property] public Vector3[] Route { get; set; }
	[Property] public int LoopTo { get; set; } = -1;
	[Property] public bool Triggered { get; set; }
	[Property] public LevelTransition Level { get; set; }
	[Property] public Doo OnDeathFinished { get; set; }
	[Property] public float MaxHealth { get; set; } = 4000;
	[Property, Sync( SyncFlags.FromHost )] public float Health { get; set; } = 4000;
	[Sync( SyncFlags.FromHost )] private bool Flying { get; set; }
	[Sync( SyncFlags.FromHost )] private bool Slashing { get; set; }
	[Sync( SyncFlags.FromHost )] private int BreathFrame { get; set; }
	[Sync( SyncFlags.FromHost )] private TimeSince attackTime { get; set; }
	private TimeSince flightTime;
	private TimeUntil nextAttack;
	private PlayerController target;
	private Vector3? lastSeen;
	private bool FreeFlight => !Level.IsValid() && Route is not { Length: > 0 };
	private int corner;
	private TimeSince deathTime;
	private Vector3 fallVelocity;
	private static readonly BBox Hull = new( new Vector3( -32, -32, 0 ), new Vector3( 32, 32, 88 ) );

	protected override void OnStart()
	{
		if ( Networking.IsHost && !Triggered ) Activate();
	}

	public void Activate()
	{
		if ( !Networking.IsHost || Health <= 0 || Flying ) return;
		Flying = true;
		flightTime = 0;
	}

	protected override void OnUpdate()
	{
		if ( !Renderer.IsValid() ) return;
		var graph = Health <= 0 ? Death : Slashing ? Tail : Flying ? Flight : Rest;
		if ( Health > 0 && BreathFrame > 0 )
			graph = BreathFrames[BreathFrame - 1 + System.Math.Clamp( (int)(attackTime * 10), 0, BreathFrame == 16 ? 3 : 2 )];
		if ( Renderer.Animation.Graph != graph ) Renderer.Animation.Graph = graph;
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost ) return;
		if ( Health <= 0 )
		{
			if ( deathTime >= 2 )
			{
				RunDoo( OnDeathFinished );
				GameObject.Destroy();
				return;
			}
			fallVelocity += Vector3.Down * (800 * Time.Delta);
			var hit = Scene.Trace.Box( Hull, WorldPosition, WorldPosition + fallVelocity * Time.Delta )
				.WithTag( "world" ).WithoutTags( "trigger" ).Run();
			WorldPosition = hit.EndPosition;
			if ( hit.Hit ) fallVelocity = Vector3.Zero;
			return;
		}
		if ( !Flying ) return;
		UpdateAttack();
		float step = (Slashing ? 120 : 170) * Time.Delta;
		if ( FreeFlight && lastSeen is { } goal )
		{
			var move = (goal - WorldPosition).ClampLength( step );
			move.z = System.Math.Clamp( move.z, -50 * Time.Delta, 50 * Time.Delta );
			var hit = Scene.Trace.Box( Hull, WorldPosition, WorldPosition + move )
				.IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger" ).Run();
			WorldPosition = hit.EndPosition;
			if ( hit.Hit || WorldPosition.AlmostEqual( goal ) ) lastSeen = null;
			return;
		}
		if ( Route is not { Length: > 0 } || corner < 0 ) return;
		var delta = Route[corner] - Renderer.WorldPosition;
		if ( delta.Length <= 16 )
		{
			corner = corner + 1 == Route.Length ? LoopTo : corner + 1;
			return;
		}
		WorldPosition += delta.ClampLength( step );
		WorldRotation = Rotation.Slerp( WorldRotation, Rotation.LookAt( delta.Normal ), 4 * Time.Delta );
	}

	private void UpdateAttack()
	{
		if ( BreathFrame > 0 )
		{
			if ( target.IsValid() && attackTime >= 0.1f )
			{
				Fire( target );
				target = null;
			}
			if ( attackTime >= (BreathFrame == 16 ? 0.4f : 0.3f) )
			{
				BreathFrame = 0;
				nextAttack = Game.Random.Float( 4, 6 ) - (int)(Level.IsValid() ? Level.Skill : Skill.Normal);
			}
			return;
		}
		if ( Slashing )
		{
			if ( target.IsValid() && attackTime >= 0.9f )
			{
				var delta = target.WorldPosition - WorldPosition;
				if ( delta.Length < 250 && Visible( target ) && target.GetComponent<IDamageable>() is { Health: > 0 } victim )
				{
					var player = target;
					victim.OnDamage( new DamageInfo( 30, GameObject, GameObject ) { Origin = Renderer.WorldPosition, Position = player.WorldPosition } );
					KnockBack( player, (delta.Normal * 500).WithZ( 350 ) );
				}
				target = null;
				nextAttack = Game.Random.Float( 4, 6 ) - (int)(Level.IsValid() ? Level.Skill : Skill.Normal);
			}
			if ( attackTime >= 1.3f ) Slashing = false;
			return;
		}
		if ( nextAttack > 0 ) return;
		nextAttack = 0.1f;
		foreach ( var player in Scene.GetAll<PlayerController>() )
		{
			if ( !player.Active || player.GetComponent<IDamageable>() is not { Health: > 0 } ) continue;
			var delta = player.WorldPosition - WorldPosition;
			if ( !FreeFlight && WorldRotation.Forward.Dot( delta.Normal ) <= 0.3f ) continue;
			if ( delta.IsNearlyZero() || !Visible( player ) ) continue;
			if ( FreeFlight )
			{
				lastSeen = player.WorldPosition;
				WorldRotation = WorldRotation.SlerpTo( Rotation.LookAt( delta.Normal ), 0.35f );
				if ( WorldRotation.Forward.Dot( delta.Normal ) <= 0.3f ) break;
			}
			target = player;
			attackTime = 0;
			if ( delta.Length < 350 ) Slashing = true;
			else BreathFrame = 1 + 3 * ((int)(flightTime * 10) % 13 / 2 % 6);
			break;
		}
	}

	private void Fire( PlayerController player )
	{
		int skill = (int)(Level.IsValid() ? Level.Skill : Skill.Normal);
		bool plasma = Game.Random.Float() > 0.66f;
		int count = plasma ? (skill > 1 ? 2 : 1) : 1 + (int)System.MathF.Round( Game.Random.Float() * skill );
		var origin = Renderer.WorldPosition + WorldRotation.Forward * 112 + WorldRotation.Up * 32;
		var direction = (player.WorldPosition + Vector3.Up * 24 - origin).Normal;
		if ( AttackSound is not null ) MapAudio.Play( AttackSound, Renderer.WorldPosition );
		for ( int i = 0; i < count; i++ )
			EnergyShot.Launch( this, plasma, origin, direction + Rotation.LookAt( direction ).Right * Game.Random.Float( -0.125f, 0.125f ) );
	}

	private bool Visible( PlayerController player ) => !Scene.Trace.Ray( Renderer.WorldPosition, player.WorldPosition + Vector3.Up * 24 )
		.IgnoreGameObjectHierarchy( GameObject ).IgnoreGameObjectHierarchy( player.GameObject ).WithoutTags( "trigger" ).Run().Hit;

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void KnockBack( PlayerController player, Vector3 velocity )
	{
		if ( player.IsValid() && !player.IsProxy && player.Body.IsValid() ) player.Body.Velocity = velocity;
	}

	void IDamageable.OnDamage( in DamageInfo hit )
	{
		if ( !Networking.IsHost || Health <= 0 || hit.Damage <= 0 ) return;
		Health = System.MathF.Max( 0, Health - DamageRules.FromAttacker( hit.Damage, hit.Attacker ) );
		if ( Health > 0 ) return;
		deathTime = 0;
		fallVelocity = WorldRotation.Forward * 300 + Vector3.Up * 40;
		if ( Level.IsValid() ) Level.MonsterKilled();
		if ( DeathSound is not null ) MapAudio.Play( DeathSound, WorldPosition );
	}
}
