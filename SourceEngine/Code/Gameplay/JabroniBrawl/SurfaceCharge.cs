namespace Source1.JabroniBrawl;

/// <summary>A shootable charge that keeps its pose relative to the surface it is attached to.</summary>
public abstract class SurfaceCharge : Projectile, Component.IDamageable
{
	[Sync( SyncFlags.FromHost )] public bool Attached { get; private set; }
	GameObject _support;
	Transform _localPose;
	bool _spent;

	public float Health { get; set; } = 1;
	public float MaxHealth => 1;
	protected abstract float HullSize { get; }
	protected virtual bool BlocksMovement => true;
	protected abstract string BlastSound { get; }
	protected internal override BlastMode Blast => BlastMode.Traced;
	protected override float Lifetime => float.PositiveInfinity;
	protected override Rotation NextRotation() => WorldRotation;
	internal override SceneTrace FlightHull( SceneTrace trace ) => trace.Size( Vector3.One * HullSize );

	protected override void OnStart()
	{
		base.OnStart();
		if ( !Networking.IsHost ) return;
		var collider = GameObject.AddComponent<BoxCollider>();
		collider.Scale = Vector3.One * HullSize;
		collider.Static = true;
		collider.IsTrigger = !BlocksMovement;
		GameObject.Network.Refresh( collider );
	}

	protected void Attach( SceneTraceResult hit, float offset )
	{
		var pose = SnapToContact( hit, offset );
		_support = hit.GameObject;
		if ( _support.IsValid() ) _localPose = _support.WorldTransform.ToLocal( pose );
		Attached = true;
	}

	protected override bool Simulate()
	{
		if ( _spent ) return false;
		if ( !Attached ) return true;
		if ( _support.IsValid() )
		{
			WorldTransform = _support.WorldTransform.ToWorld( _localPose );
			return false;
		}
		if ( _support is null ) return false;

		Attached = false;
		_support = null;
		return true;
	}

	internal void Detonate()
	{
		if ( !Networking.IsHost || _spent || !IsValid ) return;
		_spent = true;
		var normal = Attached ? WorldRotation * ContactAxis : Vector3.Up;
		var hit = Scene.Trace.Ray( WorldPosition + normal * 8, WorldPosition - normal * 32 )
			.IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "projectile", "trigger" ).Run();
		if ( hit.Hit && !hit.StartedSolid )
		{
			WorldPosition = hit.EndPosition + hit.Normal * 0.6f;
			Scorch( hit.GameObject, WeaponEffects.DecalTransform( hit.GameObject, hit.HitPosition, hit.Normal ), MountName, large: true );
		}
		Explode( particle: "jb_explosion_base", sound: BlastSound );
	}

	public void OnDamage( in DamageInfo damage )
	{
		if ( damage.Damage > 0 ) Detonate();
	}
}
