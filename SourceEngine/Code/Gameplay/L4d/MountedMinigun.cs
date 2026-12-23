using System;

namespace Source1.L4d;

[Title( "Mounted Minigun" ), Category( "Left 4 Dead" )]
public sealed class MountedMinigun : BaseChair, IMapOutputs
{
	[Property] public string MountName { get; set; }
	[Property] public bool Rotary { get; set; } = true;
	[Property] public bool PulsePropDamage { get; set; }
	[Property] public SkinnedModelRenderer Renderer { get; set; }
	[Property] public Sandbox.Animation.Graph OperatorPose { get; set; }
	[Property] public bool StartDisabled { get; set; }
	[Property] public Doo OnFireStart { get; set; }
	[Property] public Doo OnFireStop { get; set; }

	void IMapOutputs.Wire( Func<string, bool, Doo> output )
	{
		OnFireStart = output( "OnFireStart", true );
		OnFireStop = output( "OnFireStop", true );
	}

	readonly AnimationPlayer _animation = new();
	static readonly (string, bool)[] Sequences = [("idle", true)];
	static readonly TagSet BulletTags = new( [DamageTags.Bullet] );
	public enum MotorState { Idle, Winding, Firing, Overheated }
	[Sync( SyncFlags.FromHost )] MotorState Motor { get; set; }
	MotorState _presented;
	SkinnedModelRenderer _operatorBody;
	SoundHandle _sound;
	GameObject _flash, _casings, _smoke;
	GameObject _barrel;
	Rotation _barrelRest;
	float _barrelAngle;
	PlayerController _triggerOwner;
	bool _sentTrigger;
	float _speed;
	[Sync( SyncFlags.FromHost ), Change( nameof( OnHeatChanged ) )] float Heat { get; set; }
	bool _overheated;
	TimeUntil _nextShot;
	int _shotsUntilPropPulse;

	[Entities.Definitions]
	public static IEnumerable<EntityDefinition> Definitions()
	{
		yield return MountedGun( "l4d", "minigun", "Mounted Minigun", "models/w_models/weapons/w_minigun.mdl" );
		yield return MountedGun( "l4d2", "minigun", "Mounted Minigun", "models/w_models/weapons/w_minigun.mdl", pulsePropDamage: true );
		yield return MountedGun( "l4d2", "mounted_machine_gun", "Mounted .50 Cal", "models/w_models/weapons/50cal.mdl" );
	}

	static EntityDefinition MountedGun( string mount, string name, string title, string model, bool pulsePropDamage = false ) =>
		new( mount, EntityKind.Building, name, title, model, "idle" )
		{
			Build = p =>
			{
				p.Root.NetworkMode = NetworkMode.Object;
				p.AddModel( p.Root );
				p.Renderer.CreateAttachments = true;
				p.Renderer.CreateBoneObjects = true;
				p.Model.Collider = p.Root.AddComponent<ModelCollider>();
				p.Model.Collider.GameObject.Tags.Add( "weapon" );
				// Both retail emplacements use the same entity hull, independent of the tripod model's physics.
				var useBounds = p.Root.AddComponent<BoxCollider>();
				useBounds.IsTrigger = true;
				useBounds.Center = Vector3.Up * 25;
				useBounds.Scale = new Vector3( 20, 20, 50 );
				var gun = p.Root.AddComponent<MountedMinigun>();
				gun.Renderer = p.Renderer;
				gun.MountName = mount;
				gun.Rotary = name == "minigun";
				gun.PulsePropDamage = pulsePropDamage;
				gun.OperatorPose = Sandbox.Animation.Graph.Load( $"mount://{mount}/animations/holds/minigun.ag" );
				gun.SeatPosition = new GameObject( p.Root, true, "Operator" ) { LocalPosition = Vector3.Backward * 36 };
				gun.SitPose = AnimatorSitPose.Standing;
				gun.TooltipTitle = $"Use {title}";
				gun.PitchRange = new Vector2( -30, 30 );
				gun.YawRange = new Vector2( -90, 90 );
			}
		};

	public override bool CanEnter( PlayerController player ) => !StartDisabled && base.CanEnter( player );

	public override void UpdatePlayerAnimator( PlayerController controller, SkinnedModelRenderer renderer )
	{
		base.UpdatePlayerAnimator( controller, renderer );
		if ( OperatorPose is not { IsValid: true, IsError: false } || renderer.Model?.ResourcePath != "models/citizen_human/human.vmdl" ) return;

		if ( !renderer.SceneModel.IsValid() ) return;
		if ( _operatorBody != renderer ) ReleaseOperator();
		_operatorBody = renderer;
		// Only override the live pose. Late joiners must receive the player's normal graph in their snapshot.
		if ( renderer.SceneModel.Animation.Graph != OperatorPose ) renderer.SceneModel.Animation.Graph = OperatorPose;
		var parameters = renderer.Animation.Parameters;
		if ( Renderer.GetAttachment( "Hand_L" ) is { } left ) parameters.TrySet( "ik.hand_left", renderer.WorldTransform.ToLocal( left ) );
		if ( Renderer.GetAttachment( "Hand_R" ) is { } right ) parameters.TrySet( "ik.hand_right", renderer.WorldTransform.ToLocal( right ) );
	}

	void ReleaseOperator()
	{
		if ( _operatorBody.IsValid() && _operatorBody.SceneModel.IsValid() && _operatorBody.SceneModel.Animation.Graph == OperatorPose )
			_operatorBody.SceneModel.Animation.Graph = _operatorBody.Animation.Graph;
		_operatorBody = null;
	}

	public override Transform CalculateEyeTransform( PlayerController player )
	{
		var eye = base.CalculateEyeTransform( player );
		return eye.WithPosition( eye.Position + WorldRotation.Up * (player.BodyHeight - player.EyeDistanceFromTop) );
	}

	protected override void OnUpdate()
	{
		var operatorPlayer = GetOccupant();
		if ( _operatorBody.IsValid() && operatorPlayer?.Renderer != _operatorBody ) ReleaseOperator();
		var pressed = operatorPlayer.IsValid() && !operatorPlayer.IsProxy && !Application.IsDedicatedServer && Input.Down( "attack1" );
		if ( pressed != _sentTrigger )
		{
			_sentTrigger = pressed;
			if ( operatorPlayer.IsValid() && !operatorPlayer.IsProxy ) SetTrigger( operatorPlayer, pressed );
		}
		if ( !Application.IsDedicatedServer && Motor != _presented )
		{
			_sound?.Stop();
			var cue = Motor switch { MotorState.Winding => "SpinUp", MotorState.Firing => "Fire", _ => "SpinDown" };
			if ( Rotary && (_presented != MotorState.Overheated || Motor != MotorState.Idle) && Sounds.Sound( "Minigun." + cue, MountName ) is { } sound )
				_sound = GameObject.PlaySound( sound );
			StopEmission();
			if ( Rotary && Motor == MotorState.Firing )
			{
				_flash = Attach( "weapon_muzzle_flash_minigun", "muzzle_flash" );
				_casings = Attach( "weapon_shell_casing_minigun", "Shell" );
			}
			else if ( Motor == MotorState.Overheated )
			{
				_smoke = Attach( "minigun_overheat_smoke", "muzzle_flash" );
			}
			_presented = Motor;
		}
		if ( !_animation.Ensure( Renderer, Sequences, "idle" ) ) return;
		if ( operatorPlayer.IsValid() )
		{
			var aim = operatorPlayer.EyeAngles.Normal;
			_animation.SetPoseParameter( "MiniGun_Horizontal", aim.yaw.Clamp( YawRange.x, YawRange.y ) );
			_animation.SetPoseParameter( "MiniGun_Vertical", aim.pitch.Clamp( PitchRange.x, PitchRange.y ) );
		}
		_animation.Tick();
		if ( !Rotary ) return;
		if ( !Networking.IsHost ) _speed = SpinSpeed( Motor is MotorState.Winding or MotorState.Firing, Time.Delta );
		if ( !_barrel.IsValid() )
		{
			_barrel = Renderer.GetBoneObject( "ValveBiped.Barrels" );
			if ( !_barrel.IsValid() ) return;
			_barrelRest = _barrel.LocalRotation;
			_barrel.Flags |= GameObjectFlags.ProceduralBone;
		}
		// Spin in parent space so the animated pitch and yaw also move the axle this frame.
		_barrelAngle = (_barrelAngle + _speed.RadianToDegree() * Time.Delta) % 360;
		_barrel.LocalRotation = _barrelRest * Rotation.FromYaw( _barrelAngle );
	}

	void OnHeatChanged( float previous, float heat )
	{
		if ( !Application.IsDedicatedServer && Renderer.IsValid() ) Renderer.Attributes.Set( "SourceEntityHeat", heat );
	}

	float SpinSpeed( bool powered, float dt ) => _speed.Approach( powered ? 15 : 0, (powered ? 15 : 4) * dt );

	[Rpc.Host]
	void SetTrigger( PlayerController player, bool down )
	{
		if ( !player.IsValid() || player != GetOccupant() || Rpc.Caller != Connection.Local && player.Network.Owner != Rpc.Caller ) return;
		_triggerOwner = down ? player : null;
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost ) return;
		if ( !_triggerOwner.IsValid() || _triggerOwner != GetOccupant() ) _triggerOwner = null;
		var powered = _triggerOwner.IsValid() && !_overheated;
		_speed = SpinSpeed( powered, Time.Delta );
		var firing = powered && (!Rotary || _speed >= 15);
		var wasFiring = Motor == MotorState.Firing;
		Motor = _overheated ? MotorState.Overheated : firing ? MotorState.Firing : powered ? MotorState.Winding : MotorState.Idle;
		if ( firing != wasFiring && (firing ? OnFireStart : OnFireStop) is { } output )
			RunDoo( output, context => context.SetArgument( "user", GameObject ) );
		var overheatTime = Rotary ? 20f : 15f;
		var cooldownTime = Rotary ? 3f : 60f;
		Heat = Heat.Approach( firing ? 1 : 0, Time.Delta / (firing ? overheatTime : cooldownTime) );
		if ( Heat >= 1 ) _overheated = true;
		if ( Heat <= 0 ) _overheated = false;
		if ( !firing )
		{
			_nextShot = 0;
			_shotsUntilPropPulse = 0;
			return;
		}
		if ( _nextShot > 0 || Renderer.GetAttachment( "muzzle_flash" ) is not { } muzzle ) return;
		_nextShot = Math.Max( (float)_nextShot, -Time.Delta ) + 60f / (Rotary ? 1500 : 450);
		var spread = Vector3.Random * MathF.Tan( 7f.DegreeToRadian() );
		var direction = muzzle.Rotation * (Vector3.Forward + spread.WithX( 0 )).Normal;
		var hit = Scene.Trace.Ray( muzzle.Position, muzzle.Position + direction * 8192 )
			.IgnoreGameObjectHierarchy( GameObject ).AsBullet().Run();
		var damage = Rotary ? 32 : 50;
		if ( PulsePropDamage )
		{
			// At 1500 RPM the retail rotary applies one 320-damage prop hit per 0.2-second firing think.
			var pulse = _shotsUntilPropPulse == 0;
			_shotsUntilPropPulse = pulse ? 4 : _shotsUntilPropPulse - 1;
			if ( hit.GameObject?.GetComponentInParent<Prop>() is not null )
			{
				if ( !pulse ) return;
				damage = 320;
			}
		}
		BaseCombatWeapon.ShootBullet( hit, damage, DamageForce.FromDamage( damage ), _triggerOwner.GameObject, GameObject, BulletTags );
		ShowImpact( new( hit.EndPosition, hit.Hit, hit.Normal, hit.GameObject, hit.Surface, muzzle.Position ) );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	void ShowImpact( BaseCombatWeapon.ShotEffect shot )
	{
		if ( Application.IsDedicatedServer ) return;
		if ( !Rotary )
		{
			if ( Sounds.Sound( "50cal.Fire", MountName ) is { } sound ) GameObject.PlaySound( sound );
			Attach( "weapon_muzzle_flash_50cal", "muzzle_flash" );
			Attach( "weapon_shell_casing_50cal", "Shell" );
		}
		BaseCombatWeapon.ImpactEffect( shot, (shot.HitPosition - shot.Origin.Value).Normal );
		// The observer may already be displaying a newer aim pose when this shot arrives.
		var muzzle = Renderer.GetAttachment( "muzzle_flash" )?.Position ?? shot.Origin.Value;
		MountedEffects.Spawn( Rotary ? "weapon_tracers" : "weapon_tracers_50cal", new Transform( muzzle ), MountName, shot.HitPosition );
	}

	GameObject Attach( string effect, string attachment ) => Renderer.GetAttachmentObject( attachment ) is { IsValid: true } anchor
		? MountedEffects.Attach( effect, anchor, MountName ) : null;

	void StopEmission()
	{
		if ( _flash.IsValid() ) ITemporaryEffect.DisableLoopingEffects( _flash );
		if ( _casings.IsValid() ) ITemporaryEffect.DisableLoopingEffects( _casings );
		if ( _smoke.IsValid() ) ITemporaryEffect.DisableLoopingEffects( _smoke );
		_flash = _casings = _smoke = null;
	}

	protected override void OnDisabled()
	{
		if ( _barrel.IsValid() )
		{
			_barrel.LocalRotation = _barrelRest;
			_barrel.Flags &= ~GameObjectFlags.ProceduralBone;
		}
		_barrel = null;
		_presented = MotorState.Idle;
		_sentTrigger = false;
		_triggerOwner = null;
		_sound?.Stop();
		StopEmission();
		ReleaseOperator();
	}

	protected override void OnDestroy() => _animation.Dispose();
}
