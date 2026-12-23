using System;

namespace Source1;

/// <summary>
/// Projectile shared by HL2's weapon and NPC projectiles. Swept projectiles are simulated by the
/// host along the true aim path from the eye; physical ones (<see cref="Physical"/>) are rigid
/// bodies. Every client draws the model starting at the muzzle it sees and converging on that
/// path, as Source weapons spawn at the shoot position.
/// </summary>
[Alias( "Source1.SourceProjectile", "SourceProjectile" )]
public abstract partial class Projectile : Component
{
	public enum Kinds { Bolt, Rocket, Grenade, ContactGrenade, EnergyBall, Bugbait, HeGrenade, Flashbang, SmokeGrenade, DodSmoke, DodFrag, BgtBolt, BgtRocket, BgtDart, BgtFlare, BgtRemoteMine, BgtMolotov, BgtGlue, BgtSheep, BgtRoboRat, BgtPowder, BgtFlame, L4dPipeBomb, L4dMolotov, Custom, CsgoMolotov, CsgoIncendiary, CsgoDecoy, CsgoSnowball, CsgoSensor }

	const float ConvergeTime = 0.15f;
	[Property] public string MountName { get; set; }
	[Property] public string ModelPath { get; set; }
	[Property] public string TrailParticle { get; set; }
	[Property] public float Damage { get; set; }
	[Property] public float Radius { get; set; }
	[Property] public BaseCombatWeapon Weapon { get; set; }
	[Property] public GameObject Attacker { get; set; }
	[Property, Sync( SyncFlags.FromHost )] protected string LaunchAttachment { get; private set; }
	[Property] internal GameObject LaunchIgnoreRoot { get; set; }
	internal bool UnderwaterBlast { get; private set; }
	public Vector3 Velocity { get; set; }
	protected virtual float Gravity => 0;
	protected virtual float Lifetime => 10;
	protected virtual float TraceRadius => 3;
	protected virtual float MaxSpeedPerAxis => 3500;
	protected virtual GameObject FlightIgnoreRoot => LaunchIgnoreRoot ?? Attacker;
	protected virtual bool CanCollide => true;
	/// <summary>Half-size of the default collision box for a rigid-body projectile.</summary>
	protected virtual float? Physical => null;
	/// <summary>False for projectiles Source draws entirely in code, such as the combine ball.</summary>
	protected virtual bool DrawModel => true;
	protected virtual bool HostOnly => false;
	protected virtual string InitialModelPath => ModelPath;
	protected TimeSince Age;
	internal float FlightAge { get => Age; set => Age = value; }
	protected GameObject Visual { get; private set; }
	protected SkinnedModelRenderer Renderer { get; private set; }
	Vector3 _visualOffset;
	GameObject _trail;
	bool _trailAttached;

	static (TypeDescription Type, WeaponProjectileAttribute Attribute) Definition( Kinds kind ) =>
		Game.TypeLibrary.GetTypesWithAttribute<WeaponProjectileAttribute>().FirstOrDefault( x => x.Attribute.Kind == kind );

	public static Kinds? ForAmmo( string ammo ) => ammo is null ? null : Game.TypeLibrary.GetTypesWithAttribute<WeaponProjectileAttribute>()
		.FirstOrDefault( x => x.Attribute.Ammo == ammo ).Attribute?.Kind;

	public static string ModelFor( Kinds? kind ) => kind.HasValue ? Definition( kind.Value ).Attribute?.Model : null;

	/// <summary>Spawns a weapon's projectile on the host.</summary>
	public static Projectile Launch( BaseCombatWeapon weapon, Kinds kind, Vector3 origin, Vector3 velocity, float damage, float radius, string model = null )
	{
		var attacker = weapon is Weapon source ? source.AttackInstigator : weapon.Holder?.GameObject ?? weapon.GameObject.Root;
		return Launch( weapon, attacker, kind, origin, velocity, damage, radius, model );
	}

	internal static Projectile Launch( BaseCombatWeapon weapon, GameObject attacker, Kinds kind, Vector3 origin, Vector3 velocity, float damage, float radius, string model = null, Rotation? rotation = null, Vector3? spin = null, string trail = null )
	{
		var (type, definition) = Definition( kind );
		if ( type is null ) return null;
		return Spawn( type, attacker, MountContent.OfWeapon( weapon ), origin, velocity, damage, radius, model ?? definition.Model,
			trail, weapon, rotation ?? (definition.Upright ? Rotation.Identity : null), spin );
	}

	/// <summary>Spawns and networks a projectile on the host. Its velocity supplies the default orientation.</summary>
	public static T Spawn<T>( GameObject attacker, string mount, Vector3 origin, Vector3 velocity, float damage, float radius, string model,
		string trail = null, BaseCombatWeapon weapon = null, Rotation? rotation = null ) where T : Projectile, new()
		=> Spawn<T>( attacker, mount, origin, velocity, damage, radius, model, trail, weapon, rotation, null );

	internal static T Spawn<T>( GameObject attacker, string mount, Vector3 origin, Vector3 velocity, float damage, float radius, string model,
		string trail, BaseCombatWeapon weapon, Rotation? rotation, Vector3? spin, string launchAttachment = null ) where T : Projectile, new()
		=> (T)Spawn( Game.TypeLibrary.GetType<T>(), attacker, mount, origin, velocity, damage, radius, model, trail, weapon, rotation, spin, launchAttachment );

	static Projectile Spawn( TypeDescription type, GameObject attacker, string mount, Vector3 origin, Vector3 velocity, float damage, float radius,
		string model, string trail, BaseCombatWeapon weapon, Rotation? rotation, Vector3? spin, string launchAttachment = null )
	{
		var go = new GameObject( false, type.Name );
		go.Tags.Add( "projectile" );
		go.Tags.Add( "removable" );
		go.WorldPosition = origin;
		go.WorldRotation = rotation ?? Rotation.LookAt( velocity );
		var projectile = (Projectile)go.Components.Create( type );
		projectile.MountName = mount;
		projectile.ModelPath = model;
		projectile.TrailParticle = trail ?? projectile.TrailParticle;
		projectile.Damage = damage;
		projectile.Radius = radius;
		projectile.Weapon = weapon;
		projectile.LaunchAttachment = launchAttachment;
		projectile.Attacker = attacker;
		// A seat's shooter can be outside the launcher hierarchy, which the projectile still needs to clear.
		projectile.LaunchIgnoreRoot = weapon.IsValid() ? weapon.Holder?.GameObject ?? weapon.GameObject.Root : attacker;
		projectile.Velocity = velocity;
		if ( projectile.Physical is { } extent )
		{
			projectile.CreateCollider( extent );
			var body = go.AddComponent<Rigidbody>();
			body.EnhancedCcd = true;
			body.Velocity = velocity;
			body.AngularVelocity = spin ?? projectile.Spin;
			if ( weapon.IsValid() ) go.AddComponent<PhysicsFilter>().Body = weapon.GameObject;
		}
		if ( projectile.HostOnly ) go.NetworkMode = NetworkMode.Never;
		go.Enabled = true;
		if ( !projectile.HostOnly ) go.NetworkSpawn();
		return projectile;
	}

	protected virtual Collider CreateCollider( float halfSize )
	{
		var box = GameObject.AddComponent<BoxCollider>();
		box.Scale = Vector3.One * halfSize * 2;
		return box;
	}

	/// <summary>The spin a physical projectile is launched with.</summary>
	protected virtual Vector3 Spin => Vector3.Zero;

	/// <summary>The muzzle this machine shows for the weapon, where the viewmodel draws it.</summary>
	public static Vector3 LaunchOrigin( BaseCombatWeapon weapon )
	{
		var model = weapon.WeaponModel;
		if ( !model.IsValid() ) return weapon.WorldPosition;
		if ( model is ViewModel view ) return view.WorldMuzzlePosition;
		if ( model.MuzzleGameObject.IsValid() ) return model.MuzzleGameObject.WorldPosition;
		return TailAttachment( model.Renderer ) is { } first ? model.Renderer.WorldTransform.PointToWorld( first ) : model.WorldPosition;
	}

	/// <summary>
	/// Source attaches projectile trails to the model's first attachment (the rocket's tail).
	/// Model space, keeping the flight frame rather than the bone's rolled frame.
	/// </summary>
	protected static Vector3? TailAttachment( SkinnedModelRenderer renderer ) =>
		renderer?.Model?.Attachments.All.FirstOrDefault()?.WorldTransform.Position;

	protected override void OnStart()
	{
		Age = 0;
		if ( Application.IsDedicatedServer || string.IsNullOrWhiteSpace( ModelPath ) ) return;
		Visual = new GameObject( GameObject, false, "Visual" );
		Visual.NetworkMode = NetworkMode.Never;
		if ( DrawModel )
		{
			Renderer = Visual.AddComponent<SkinnedModelRenderer>();
			var loader = Visual.AddComponent<MountedModel>();
			loader.Renderer = Renderer;
			loader.MountName = MountName;
			loader.ModelPath = InitialModelPath;
		}
		Visual.Enabled = true;
		if ( Weapon.IsValid() ) _visualOffset = VisualLaunchOrigin() - WorldPosition;
		UpdateVisual();
	}

	protected virtual Vector3 VisualLaunchOrigin() => LaunchOrigin( Weapon );

	protected override void OnUpdate()
	{
		if ( !Visual.IsValid() ) return;
		UpdateVisual();
		if ( _trailAttached || !Renderer.IsValid() || !Renderer.Model.IsValid() || !Renderer.Enabled ) return;
		_trailAttached = true;
		AttachTrail( TailAttachment( Renderer ) ?? Vector3.Zero );
	}

	void UpdateVisual()
	{
		var blend = MathF.Max( 0, 1 - Age / ConvergeTime );
		Visual.WorldPosition = WorldPosition + _visualOffset * blend;
	}

	/// <summary>Called once the model has loaded, with its tail in model space.</summary>
	protected virtual void AttachTrail( Vector3 tail )
	{
		if ( string.IsNullOrWhiteSpace( TrailParticle ) ) return;
		_trail = MountedEffects.Attach( TrailParticle, Visual ?? GameObject, MountName, new Transform( tail ) );
	}

	protected override void OnDestroy() => MountedEffects.StopEmission( _trail );

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || !Simulate() ) return;
		if ( Age > Lifetime )
		{
			Expire();
			return;
		}
		if ( Physical is not null ) return;
		Steer();
		// Source limits ballistic velocity per axis, before movement and again after gravity.
		var maxVelocity = MaxSpeedPerAxis;
		Velocity = Velocity.Clamp( -maxVelocity, maxVelocity );
		var gravityStep = Vector3.Down * (Gravity * Time.Delta);
		var end = WorldPosition + (Velocity + gravityStep * 0.5f) * Time.Delta;
		Velocity = (Velocity + gravityStep).Clamp( -maxVelocity, maxVelocity );
		WorldRotation = NextRotation();
		if ( !CanCollide )
		{
			WaterImpact.ProjectileCrossing( Scene, WorldPosition, end );
			WorldPosition = end;
			return;
		}

		var trace = Scene.Trace.Ray( WorldPosition, end )
			.IgnoreGameObjectHierarchy( FlightIgnoreRoot ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "projectile", "trigger", "playerclip" ).UseHitboxes();
		var tr = TraceFlight( FlightHull( trace ) );
		WaterImpact.ProjectileCrossing( Scene, WorldPosition, tr.EndPosition );
		WorldPosition = tr.EndPosition;
		if ( tr.Hit ) Hit( tr );
	}

	/// <summary>False once the projectile has stopped flying (a stuck bolt).</summary>
	protected virtual bool Simulate() => true;

	/// <summary>Model-space axis that points away from the surface when attached.</summary>
	protected virtual Vector3 ContactAxis => Vector3.Up;

	protected Transform SnapToContact( SceneTraceResult contact, float offset )
	{
		var position = contact.EndPosition + contact.Normal * offset;
		var rotation = Rotation.LookAt( contact.Normal ) * Rotation.FromToRotation( ContactAxis, Vector3.Forward );
		var pose = new Transform( position, rotation, WorldScale );
		WorldTransform = pose;
		// End the flight interpolation before showing the attached pose.
		Transform.ClearInterpolation();
		Velocity = Vector3.Zero;
		return pose;
	}

	protected SceneTraceResult ConfirmContactFace( SceneTraceResult contact )
	{
		var center = contact.EndPosition;
		var surface = contact.GameObject;
		var box = contact.Collider as BoxCollider;
		if ( !box.IsValid() || box.GameObject != surface ) box = surface?.GetComponent<BoxCollider>();
		if ( box.IsValid() )
		{
			// The swept hull may produce a bevel normal even against the flat face of a box.
			var halfSize = box.Scale * 0.5f;
			var bounds = new BBox( box.Center - halfSize, box.Center + halfSize );
			var point = bounds.ClosestPoint( box.WorldTransform.PointToLocal( center ) );
			var surfacePoint = box.WorldTransform.PointToWorld( point );
			var outward = center - surfacePoint;
			if ( outward.LengthSquared > 0.001f )
			{
				contact.Normal = outward.Normal;
				contact.EndPosition = contact.HitPosition = surfacePoint;
				return contact;
			}
		}

		SceneTraceResult TraceFace( Vector3 start, Vector3 end ) => Scene.Trace.Ray( start, end )
			.IgnoreGameObjectHierarchy( GameObject ).IgnoreGameObjectHierarchy( FlightIgnoreRoot )
			.WithoutTags( "projectile", "trigger", "playerclip" ).UseHitboxes( contact.Collider is null ).Run();
		bool OnSurface( SceneTraceResult result ) => result.Hit && !result.StartedSolid && result.GameObject == surface;

		var face = TraceFace( contact.StartPosition, center + Velocity.Normal * 16 );
		if ( !OnSurface( face ) ) face = TraceFace( center + contact.Normal * 4, center - contact.Normal * 16 );
		return OnSurface( face ) ? face : contact;
	}

	protected virtual Rotation NextRotation() => Velocity.LengthSquared > 1 ? Rotation.LookAt( Velocity ) : WorldRotation;
	protected virtual void Steer() { }
	internal virtual SceneTrace FlightHull( SceneTrace trace ) => trace.Radius( TraceRadius );
	protected virtual SceneTraceResult TraceFlight( SceneTrace trace ) => trace.Run();
	protected virtual void Hit( SceneTraceResult tr ) { }
	protected virtual void Expire() => GameObject.Destroy();

	protected void Reflect( SceneTraceResult tr, float scale )
	{
		Velocity = (Velocity - 2 * Velocity.Dot( tr.Normal ) * tr.Normal) * scale;
		WorldPosition += tr.Normal * TraceRadius;
	}

	protected bool DamageVictim( SceneTraceResult tr, TagSet tags, float impulse = 0, bool hitboxTags = false )
	{
		if ( tr.GameObject?.GetComponentInParent<Component.IDamageable>() is null ) return false;
		BaseCombatWeapon.ShootBullet( tr, Damage, impulse, Attacker, Weapon.IsValid() ? Weapon.GameObject : GameObject, tags, hitboxTags );
		return true;
	}

	protected virtual bool IsBlastUnderwater() => SourceWaterMap.IsUnderwater( Scene, WorldPosition )
		&& SourceWaterMap.IsUnderwater( Scene, WorldPosition + Vector3.Up * 24 );

	protected void Explode( bool playPrefabSound = false, string particle = null, Rotation rotation = default, string sound = null )
	{
		var prefab = MountContent.Prefab( MountName, "explosion" );
		var depth = SourceWaterMap.ExplosionDepth( Scene, WorldPosition ) ?? -1;
		if ( Blast == BlastMode.PropFalloff ) UnderwaterBlast = IsBlastUnderwater();
		var blast = new Explosion
		{
			Source = GameObject,
			Attacker = Attacker,
			Position = WorldPosition,
			Radius = Radius,
			Damage = Damage,
			ForceScale = 1.5f,
			Prefab = prefab
		}.Spawn( playPrefabSound, playPrefabParticle: depth < 0 && particle is null, applyDamage: Blast == BlastMode.PropFalloff );
		if ( Blast != BlastMode.PropFalloff ) ApplyBlast();

		if ( (prefab is not null || particle is not null || sound is not null) && blast.IsValid() )
			ExplosionEffects( WorldPosition, MountName, depth, Damage, particle, rotation, sound );
		GameObject.Destroy();
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	internal static void ExplosionEffects( Vector3 position, string mountName, float depth, float magnitude, string particle = null, Rotation rotation = default, string soundName = null )
	{
		var name = soundName ?? "BaseExplosionEffect.Sound";
		if ( depth >= 0 )
		{
			// Beyond the 512-unit surface trace, Source places the splash at the blast itself.
			var surface = depth <= 512 ? position + Vector3.Up * depth : position;
			if ( !Application.IsDedicatedServer ) WeaponEffects.ExplosionSplash( surface, mountName );
			if ( Sounds.Sound( "Physics.WaterSplash", mountName ) is { } splash ) Sound.Play( splash, surface );
			if ( depth > 128 )
			{
				name = soundName ?? "WaterExplosionEffect.Sound";
				if ( !Application.IsDedicatedServer ) WeaponEffects.DeepWaterCloud( position, mountName, magnitude );
			}
		}
		if ( depth < 0 && particle is not null && !Application.IsDedicatedServer )
			MountedEffects.Spawn( particle, new Transform( position, rotation ), mountName );
		if ( Sounds.Sound( name, mountName ) is { } sound ) Sound.Play( sound, position );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	protected static void Scorch( GameObject target, Transform local, string mount, bool large )
	{
		if ( Application.IsDedicatedServer || !target.IsValid() ) return;
		var group = large ? "scorch" : "smallscorch";
		var prefab = GameObject.GetPrefab( $"mount://{mount}/decals/{mount}_{group}.prefab" );
		WeaponEffects.PlaceDecal( prefab, target, local );
	}

	protected void PlayImpact( SceneTraceResult tr, string sound, bool impactEffect = true, bool surfaceSound = true ) =>
		Impact( new BaseCombatWeapon.ShotEffect( tr.HitPosition, tr.Hit, tr.Normal, tr.GameObject, tr.Surface ), Velocity.Normal, sound, impactEffect, surfaceSound, MountName );

	[Rpc.Broadcast( NetFlags.HostOnly )]
	static void Impact( BaseCombatWeapon.ShotEffect shot, Vector3 direction, string sound, bool impactEffect, bool surfaceSound, string mountName )
	{
		if ( impactEffect && shot.Hit )
		{
			if ( surfaceSound ) BaseCombatWeapon.ImpactEffect( shot, direction );
			else BaseCombatWeapon.ImpactPrefab( shot.HitObject, shot.Surface, shot.HitPosition, shot.Normal, direction );
		}
		if ( Sounds.Sound( sound, mountName ) is { } soundEvent ) Sound.Play( soundEvent, shot.HitPosition );
	}
}

/// <summary>Ballistic projectiles with Source's Euler angular velocity in degrees per second.</summary>
public abstract class TumblingProjectile : Projectile
{
	internal Angles FlightAngles { get; set; }
	protected abstract Angles AngularVelocity { get; }

	protected override Rotation NextRotation()
	{
		FlightAngles += AngularVelocity * Time.Delta;
		return FlightAngles.ToRotation();
	}
}


[AttributeUsage( AttributeTargets.Class, Inherited = false )]
sealed class WeaponProjectileAttribute( Projectile.Kinds kind ) : Attribute
{
	public Projectile.Kinds Kind => kind;
	public string Ammo { get; init; }
	public string Model { get; init; }
	public bool Upright { get; init; }
}
