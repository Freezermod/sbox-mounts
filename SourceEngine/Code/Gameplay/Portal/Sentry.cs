using System;
using Sandbox.Npcs;

namespace Source1.Portal;

/// <summary>Targets and fires from the animated barrels of a physics prop.</summary>
[Title( "Aperture Sentry Turret" )]
public sealed partial class Sentry : Component, Component.IDamageable
{
	const float Range = 1500;
	enum Mode { Idle, Deploy, Track, Search, Retire, Tipping, Shutdown, Disabled }
	[Property] public SkinnedModelRenderer Renderer { get; set; }
	[Sync( SyncFlags.FromHost )] Mode State { get; set; }
	[Sync( SyncFlags.FromHost )] Angles Aim { get; set; }

	readonly AnimationPlayer _animation = new();
	SourceModelPoseLayerData _pitch, _yaw;
	static readonly (string, bool)[] Clips =
	[
		("idle", true), ("deploy", false), ("idlealert", true), ("fire", false), ("fire2", false),
		("retract", false), ("idle_eye_off", true)
	];
	TimeSince _elapsed;
	TimeUntil _nextShot, _thrashEnd, _nextComplaint, _nextScan;
	GameObject _target;
	float _searchSpeed, _damage = 3;
	bool _bottom;
	string _mount;

	protected override async void OnStart()
	{
		_mount = MountContent.Of( GameObject );
		_searchSpeed = Game.Random.Float( 1, 1.4f );
		if ( Networking.IsHost )
			_damage = (await SkillData.Read( _mount )).Get( "sk_npc_dmg_pistol", 3 );
	}

	protected override void OnUpdate()
	{
		if ( !_animation.Ensure( Renderer, Clips ) || Renderer.GetAttachment( "eyes" ) is not { } eye ) return;
		if ( _yaw is null )
		{
			var poses = Renderer.Model.GetData<SourceModelPoseLayerData[]>();
			_pitch = poses?.FirstOrDefault( x => x.Parameter == "aim_pitch" );
			_yaw = poses?.FirstOrDefault( x => x.Parameter == "aim_yaw" );
		}
		if ( Networking.IsHost ) UpdateGun( eye );
		Animate( eye );
	}

	void Enter( Mode next )
	{
		if ( next == State ) return;
		State = next;
		_elapsed = 0;
		Aim = default;
		if ( next == Mode.Tipping )
		{
			_thrashEnd = Game.Random.Float( 2, 2.5f );
			_nextShot = 0;
		}
	}

	GameObject FindTarget( Vector3 eye )
	{
		GameObject best = null;
		var nearest = Range * Range;
		void Consider( GameObject candidate )
		{
			var delta = candidate.WorldPosition - WorldPosition;
			if ( delta.LengthSquared >= nearest || WorldRotation.Forward.Dot( delta.Normal ) < 0.4f ) return;
			var sight = Scene.Trace.Ray( eye, Npcs.CapturePoint( candidate ) )
				.IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger" ).Run();
			if ( sight.Hit && sight.GameObject != candidate && !sight.GameObject.IsDescendant( candidate ) ) return;
			best = candidate;
			nearest = delta.LengthSquared;
		}

		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
			if ( BaseNpc.IsLiveTarget( player.GameObject ) ) Consider( player.GameObject );
		foreach ( var npc in Scene.GetSystem<NpcSystem>().Npcs )
			if ( npc.Health > 0 && npc.Faction is Factions.Ally or Factions.Citizen or Factions.Monster )
				Consider( npc.GameObject );
		return best;
	}

	void UpdateGun( Transform muzzle )
	{
		if ( State == Mode.Disabled ) return;
		if ( State == Mode.Shutdown )
		{
			if ( _elapsed >= _animation.ClipDuration( "retract" ) ) Enter( Mode.Disabled );
			return;
		}

		if ( WorldRotation.Up.Dot( Vector3.Up ) < 0.5f )
		{
			Enter( Mode.Tipping );
			if ( _thrashEnd <= 0 ) Enter( Mode.Shutdown );
			else if ( _nextShot <= 0 )
			{
				Fire( muzzle.Rotation, false );
				Aim = new( Game.Random.Float( -60, 60 ), Game.Random.Float( -60, 60 ), 0 );
				_nextShot = 0.05f;
			}
			return;
		}

		if ( State == Mode.Tipping ) Enter( Mode.Search );
		if ( _nextScan <= 0 )
		{
			_target = FindTarget( muzzle.Position );
			_nextScan = 0.1f;
		}
		var target = _target;
		if ( State == Mode.Idle )
		{
			if ( target.IsValid() ) Enter( Mode.Deploy );
			return;
		}
		if ( State == Mode.Retire )
		{
			if ( _elapsed >= _animation.ClipDuration( "retract" ) ) Enter( Mode.Idle );
			return;
		}
		if ( State == Mode.Deploy && _elapsed < _animation.ClipDuration( "deploy" ) ) return;

		if ( !target.IsValid() )
		{
			Enter( Mode.Search );
			var t = _elapsed * _searchSpeed;
			Aim = new( MathF.Sin( t * 1.5f ) * 20, MathF.Sin( t * 2.5f ) * 20, 0 );
			if ( _elapsed > 5 ) Enter( Mode.Retire );
			return;
		}

		var delta = Npcs.CapturePoint( target ) - muzzle.Position;
		if ( State != Mode.Track )
		{
			Enter( Mode.Track );
			_nextShot = 2.5f * delta.LengthSquared / (Range * Range);
		}
		Aim = Rotation.LookAt( WorldRotation.Inverse * delta ).Angles();
		if ( _nextShot > 0 ) return;

		var forward = muzzle.Rotation.Forward;
		var close = delta.Length < 60;
		var dot = forward.Dot( delta.Normal );
		const float cos10 = 0.9848078f;
		if ( dot < (close ? 0.7071068f : cos10) ) return;
		if ( close && forward.WithZ( 0 ).Normal.Dot( delta.WithZ( 0 ).Normal ) < cos10 ) return;
		Fire( dot < cos10 ? muzzle.Rotation : Rotation.LookAt( delta ), Npcs.IsPlayer( target ) );
		_nextShot = 0.1f;
	}

	static readonly string[] Barrels = ["LFT_Gun1_Muzzle", "RT_Gun1_Muzzle", "LFT_Gun2_Muzzle", "RT_Gun2_Muzzle"];
	static readonly TagSet BulletTags = new( ["bullet"] );

	void Fire( Rotation aim, bool player )
	{
		var pair = _bottom ? 2 : 0;
		_bottom = !_bottom;
		var left = Shoot( pair );
		var right = Shoot( pair + 1 );
		PresentVolley( pair, left, right );

		BaseCombatWeapon.ShotEffect Shoot( int index )
		{
			if ( Renderer.GetAttachment( Barrels[index] ) is not { } muzzle ) return default;
			var start = muzzle.Position;
			// The model origin is at the feet and can settle slightly inside the ground.
			var center = WorldTransform.PointToWorld( Renderer.Model.Bounds.Center );
			if ( Scene.Trace.Ray( center, start ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger" ).Run().Hit ) return default;
			// Source's four-degree cone and floor turret impulse scale.
			var spread = BulletWeapon.SampleSpreadDisk() * (player ? 0.0349f : 0.0698f);
			var direction = (aim.Forward + aim.Right * spread.x + aim.Up * spread.y).Normal;
			var trace = Scene.Trace.Ray( start, start + direction * 16384 ).IgnoreGameObjectHierarchy( GameObject )
				.WithCollisionRules( "bullet" ).WithoutTags( "playercontroller" ).UseHitboxes().Run();
			var damage = State == Mode.Track && Npcs.IsPlayer( trace.GameObject ) ? _damage * 3 : _damage;
			BaseCombatWeapon.ShootBullet( trace, damage, 667.973f * 0.4f * DamageForce.PushScale, GameObject, GameObject, BulletTags );
			return new( trace.EndPosition, trace.Hit, trace.Normal, trace.GameObject, trace.Surface, start );
		}
	}

	public void OnDamage( in DamageInfo damage )
	{
		if ( !Networking.IsHost || _nextComplaint > 0 || State is Mode.Disabled or Mode.Shutdown ) return;
		if ( !damage.Tags.Has( "bullet" ) || Npcs.IsPlayer( damage.Attacker ) ) return;
		_nextComplaint = 3;
		Complain();
	}

	protected override void OnDestroy() => _animation.Dispose();
}
