using Sandbox.Rendering;
using Sandbox.Npcs;

namespace Source1.Bgt;

public sealed class MakeUpKit : ThrownWeapon
{
	protected override Projectile.Kinds Kind => Projectile.Kinds.BgtPowder;
}

[WeaponProjectile( Projectile.Kinds.BgtPowder, Model = "models/weapons/w_models/w_compact.mdl" )]
public sealed class PowderCompact : ThrownProjectile, Component.ICollisionListener
{
	protected override float Lifetime => 3;
	bool _opened;

	public void OnCollisionStart( Collision collision )
	{
		if ( !Networking.IsHost || collision.Other.GameObject.Root == LaunchIgnoreRoot?.Root ) return;
		var point = collision.Contact.Point;
		var normal = collision.Contact.Normal;
		if ( normal.Dot( WorldPosition - point ) < 0 ) normal = -normal;
		Open( point + normal, normal, collision.Other.GameObject );
	}

	protected override void Expire() => Open( WorldPosition, Vector3.Up, null );

	void Open( Vector3 point, Vector3 normal, GameObject surface )
	{
		if ( _opened ) return;
		_opened = true;
		var go = new GameObject( false, "Make-Up Kit powder" );
		go.NetworkMode = NetworkMode.Never;
		go.WorldPosition = point;
		var box = go.AddComponent<BoxCollider>();
		box.IsTrigger = true;
		box.Center = Vector3.Up * 8;
		box.Scale = new Vector3( 2 * Radius, 2 * Radius, 16 );
		var cloud = go.AddComponent<PowderCloud>();
		cloud.Thrower = Attacker;
		cloud.Radius = Radius;
		go.Enabled = true;
		Burst( point, surface, surface.IsValid() ? WeaponEffects.DecalTransform( surface, point, normal ) : default );
		GameObject.Destroy();
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	static void Burst( Vector3 point, GameObject surface, Transform local )
	{
		if ( Application.IsDedicatedServer ) return;
		MountedEffects.Spawn( "flour_floor", new Transform( point ), "bgt" );
		if ( Sounds.Sound( "Weapon_MakeUpKit.Powder", "bgt" ) is { } sound ) Sound.Play( sound, point );
		if ( surface.IsValid() )
			WeaponEffects.PlaceDecal( GameObject.GetPrefab( "mount://bgt/decals/bgt_flour.prefab" ), surface, local );
	}
}

[Hide]
public sealed class PowderCloud : Component, Component.ITriggerListener
{
	[Property] public GameObject Thrower { get; set; }
	[Property] public float Radius { get; set; }
	readonly HashSet<GameObject> _covered = new();
	TimeUntil _expires;

	protected override void OnStart()
	{
		_expires = PowderBlindness.Duration;
		foreach ( var obj in Scene.FindInPhysics( new Sphere( WorldPosition, Radius ) ) ) Blind( obj );
	}

	void ITriggerListener.OnTriggerEnter( GameObject other ) => Blind( other );

	void Blind( GameObject other )
	{
		if ( !other.IsValid() ) return;
		var player = other.GetComponentInParent<PlayerController>();
		var actor = other.GetComponentInParent<BaseNpc>();
		var target = player?.GameObject ?? actor?.GameObject;
		if ( !target.IsValid() || target == Thrower || _covered.Contains( target ) ) return;
		if ( Scene.Trace.Ray( WorldPosition + Vector3.Up * 4, player?.EyePosition ?? actor.EyePosition )
			.IgnoreGameObjectHierarchy( target ).WithoutTags( "projectile", "trigger" ).Run().Hit ) return;
		_covered.Add( target );
		var blindness = target.GetComponent<PowderBlindness>();
		if ( blindness.IsValid() ) blindness.Refresh();
		else
		{
			blindness = target.AddComponent<PowderBlindness>();
			blindness.Refresh();
			target.Network.Refresh( blindness );
		}
	}

	protected override void OnFixedUpdate()
	{
		if ( _expires <= 0 ) GameObject.Destroy();
	}
}

[Hide]
public sealed class PowderBlindness : Component
{
	internal const float Duration = 5;
	[Sync( SyncFlags.FromHost )] TimeUntil ClearAt { get; set; }
	CommandList _overlay;
	CameraComponent _camera;
	GameObject _dust;

	float? _previousSightRange;

	internal void Refresh()
	{
		ClearAt = Duration;
		if ( GetComponent<BaseNpc>()?.Senses is not { } senses ) return;
		_previousSightRange ??= senses.SightRange;
		senses.SightRange = 0;
	}

	protected override void OnUpdate()
	{
		if ( ClearAt <= 0 )
		{
			if ( _previousSightRange.HasValue || _dust.IsValid() || _camera.IsValid() ) StopEffects();
			return;
		}
		if ( Application.IsDedicatedServer ) return;
		var player = GetComponent<PlayerController>();
		if ( !_dust.IsValid() )
		{
			var actor = GetComponent<BaseNpc>();
			var eyes = (player?.Renderer ?? actor?.Renderer)?.GetAttachmentObject( "eyes" );
			_dust = eyes.IsValid() ? MountedEffects.Attach( "flour_head", eyes, "bgt" ) :
				MountedEffects.Attach( "flour_head", GameObject, "bgt", new Transform( WorldTransform.PointToLocal( player?.EyePosition ?? actor.EyePosition ) ) );
		}
		if ( player is not { IsProxy: false, UseCameraControls: true } || !Scene.Camera.IsValid() || _camera == Scene.Camera ) return;
		_camera?.RemoveCommandList( _overlay );
		_camera = Scene.Camera;
		if ( _overlay is null )
		{
			_overlay = new CommandList( "Make-Up Kit blindness" );
			_overlay.Blit( ScreenOverlay( Material.Load( "mount://bgt/materials/effects/blinded.vmt.vmat" ) ) );
		}
		_camera.AddCommandList( _overlay, Stage.AfterPostProcess, 0 );
	}

	protected override void OnDisabled() => StopEffects();

	// The UnlitTwoTexture material blitted over the screen: unlittwotexture.shader draws in the world, so its overlay form
	// takes the material's textures, tint and blending
	static Material ScreenOverlay( Material source )
	{
		var material = Material.FromShader( "shaders/source1/unlittwotexture_overlay.shader" );
		foreach ( var feature in new[] { "F_TRANSLUCENT", "F_ADDITIVE_BLEND", "F_SOURCE_ALPHA_BLEND" } )
			material.SetFeature( feature, source.GetFeature( feature ) );
		foreach ( var texture in new[] { "g_tColor", "g_tTexture2" } )
			material.Set( texture, source.GetTexture( texture ) ?? Texture.White );
		foreach ( var vector in new[] { "g_vSourceColorTint", "g_vSourceBaseTransformU", "g_vSourceBaseTransformV", "g_vSourceTexture2TransformU",
			"g_vSourceTexture2TransformV", "g_vSourceBaseScroll", "g_vSourceTexture2Scroll" } )
			material.Set( vector, (Vector3)source.GetVector4( vector ) );
		material.Set( "g_flSourceAlpha", source.GetVector4( "g_flSourceAlpha" ).x );
		return material;
	}

	void StopEffects()
	{
		if ( _previousSightRange is { } range && GetComponent<BaseNpc>()?.Senses is { SightRange: 0 } senses )
			senses.SightRange = range;
		_previousSightRange = null;
		if ( _camera.IsValid() ) _camera.RemoveCommandList( _overlay );
		_camera = null;
		_dust?.Destroy();
		_dust = null;
	}
}
