using System;
using Sandbox.Npcs;

namespace Source1.Tf2;

/// <summary>Drives the same inventory and weapons as a player. The host decides where to move, aim and pull the trigger.</summary>
[Title( "TF2 Mercenary" )]
[Category( "Team Fortress 2" )]
public sealed partial class Mercenary : CreatureBehaviour
{
	[Property] public string Primary { get; set; }
	[Property] public string Secondary { get; set; }
	[Property] public string CloseWeapon { get; set; }
	[Property] public bool Giant { get; set; }
	[RequireComponent] public BaseNpcInventory Inventory { get; set; }

	const int Main = 0, Sidearm = 1, Close = 2;
	int DefaultSlot => Primary is null ? Sidearm : Main;
	Weapon Active => Inventory.IsValid() ? Inventory.ActiveItem as Weapon : null;
	Character Actor => (Character)Npc;

	GameObject _focus;
	Vector3 _aimPoint;
	TimeUntil _react, _repath, _dodge;
	TimeUntil _scanBuildings;
	Building _building;
	float _strafe;
	TimeSince _lastContact;

	protected override void OnStart()
	{
		if ( Networking.IsHost ) Equip( DefaultSlot );
	}

	protected override void OnDestroy()
	{
		if ( Networking.IsHost && _sentry.IsValid() ) _sentry.GameObject.Destroy();
	}

	// The NPC can become its own ragdoll. Remove the loadout before the body is handed to physics.
	internal void Retire()
	{
		var held = Active;
		foreach ( var item in Inventory.Items.ToArray() )
			if ( item != held ) item.GameObject.Destroy();

		if ( held.IsValid() )
		{
			ReleaseTrigger();
			if ( held is Melee || Giant ) Inventory.Remove( held );
			else
			{
				held.WorldPosition = Vector3.Lerp( Npc.EyePosition, held.GetMuzzleTransform().Position, 0.5f );
				Inventory.Drop( held );
			}
		}
		Inventory.Destroy();
		Destroy();
	}

	void Equip( int slot )
	{
		if ( Inventory.ActiveItem?.Slot == slot ) return;
		var name = slot switch { Main => Primary, Sidearm => Secondary, _ => CloseWeapon };
		var item = Inventory.GetSlot( slot ) ?? Inventory.Pickup( $"mount://tf2/entities/weapons/{name}.prefab", slot );
		if ( !item.IsValid() ) return;
		Inventory.Switch( item );
		_wasDeployed = _wasReloading = false;
		_nextGesture = 0;
	}

	int ChooseWeapon( GameObject enemy, float range )
	{
		if ( Giant ) return DefaultSlot;
		if ( Primary is null )
		{
			// The Spy closes for a backstab when the victim is looking away.
			var behind = enemy.WorldRotation.Forward.Dot( (enemy.WorldPosition - WorldPosition).Normal ) > 0;
			return range < (behind ? 180 : 58) ? Close : Sidearm;
		}

		if ( Primary == "sniperrifle" && range < 350 ) return range < 65 ? Close : Sidearm;
		if ( Primary == "flamethrower" && range > (Active is FlameThrower ? 350 : 275) ) return Sidearm;
		if ( Primary == "rocketlauncher" && range < 180 ) return Sidearm;
		if ( Primary == "grenadelauncher" && range < 105 ) return Close;
		if ( Primary is "scattergun" or "shotgun_primary" && range > 750 ) return Sidearm;
		return Main;
	}

	public override bool Think( GameObject target )
	{
		if ( Npc.Renderer.GetComponent<ModelPhysics>().IsValid() )
		{
			ReleaseTrigger();
			return true;
		}

		var (focus, slot) = SelectAction( target );
		if ( focus != _focus )
		{
			_focus = focus;
			_react = Game.Random.Float( 0.15f, 0.35f );
			_repath = 0;
			_dodge = 0;
		}

		if ( !focus.IsValid() )
		{
			Npc.Animation.ClearLookTarget();
			ReleaseTrigger();
			if ( _lastContact > 1 && Active is { } weapon && weapon.CanReload() ) weapon.Reload();
			return false;
		}

		_lastContact = 0;
		var distance = WorldPosition.Distance( focus.WorldPosition );
		Equip( slot );
		var gun = Active;
		if ( !gun.IsValid() ) return true;

		_aimPoint = AimPoint( focus, gun );
		Npc.Animation.SetLookTarget( _aimPoint );
		Move( focus, gun, distance );

		var forward = (_aimPoint - Npc.EyePosition).WithZ( 0 ).Normal;
		if ( !forward.IsNearZeroLength )
			WorldRotation = Rotation.Slerp( WorldRotation, Rotation.LookAt( forward ), Math.Min( Time.Delta * 10, 1 ) );

		var range = gun switch
		{
			Melee => 72,
			FlameThrower => 350,
			MediGun beam => beam.Ballistics.Range,
			Launcher { Round: Payload.Rocket } => 3000,
			_ => float.MaxValue
		};
		if ( distance > range || _react > 0 || WorldRotation.Forward.Dot( forward ) < 0.93f || gun.IsDeploying
			|| gun is not (MediGun or Melee) && gun.CanPrimaryAttack() && !ClearShot( gun, focus ) )
		{
			ReleaseTrigger();
			return true;
		}

		if ( gun is SniperRifle rifle && !rifle.ReadyToSnipe() ) return true;
		if ( gun is MediGun med && med.Charge >= 1 && (Npc.Health < Npc.MaxHealth * 0.5f || Npcs.HealthOf( focus ) is { } hp && hp.Health < hp.MaxHealth * 0.5f) )
			med.FireSecondary();

		if ( !gun.IsReloading && gun.HasPrimaryAmmo() )
			gun.FirePrimary();

		return true;
	}

	void ReleaseTrigger()
	{
		switch ( Active )
		{
			case Minigun gun: gun.ReleaseTrigger(); break;
			case FlameThrower flame: flame.StopFlames(); break;
			case MediGun med: med.StopHealing(); break;
			case SniperRifle rifle: rifle.LowerScope(); break;
		}
	}

	(GameObject Focus, int Slot) SelectAction( GameObject enemy )
	{
		if ( Secondary is "medigun" or "quick_fix" )
		{
			var patient = FindPatient();
			if ( patient.IsValid() || Giant ) return (patient, Sidearm);
		}
		if ( !enemy.IsValid() ) enemy = EnemyBuilding();
		if ( enemy.IsValid() ) return (enemy, ChooseWeapon( enemy, WorldPosition.Distance( enemy.WorldPosition ) ));
		if ( CloseWeapon == "wrench" && MaintainSentry() ) return (_sentry.GameObject, Close);
		return (null, DefaultSlot);
	}

	GameObject FindPatient()
	{
		if ( Active is MediGun med && med.Patient.IsValid() && BaseNpc.IsLiveTarget( med.Patient ) ) return med.Patient;
		return Npc.Senses.FindNearestVisible( Disposition.Friendly );
	}

	// Buildings are damageable props, so the NPC senses layer doesn't include them.
	GameObject EnemyBuilding()
	{
		if ( _scanBuildings <= 0 )
		{
			_scanBuildings = 0.25f;
			_building = null;
			var nearest = Npc.Senses.SightRange;
			foreach ( var building in Scene.GetAllComponents<Building>() )
			{
				if ( building.Blue == Actor.Blue || building.Health <= 0 ) continue;
				var distance = Npc.EyePosition.Distance( building.EyePosition );
				if ( distance >= nearest || Scene.Trace.Ray( Npc.EyePosition, building.EyePosition )
					.IgnoreGameObjectHierarchy( GameObject ).IgnoreGameObjectHierarchy( building.GameObject )
					.WithoutTags( "trigger", "projectile" ).Run().Hit ) continue;
				_building = building;
				nearest = distance;
			}
		}
		return _building.IsValid() && _building.Health > 0 ? _building.GameObject : null;
	}

	// Seeing a target over cover doesn't mean the weapon has cleared it. Never fire through a teammate.
	bool ClearShot( Weapon gun, GameObject target )
	{
		var muzzle = gun.GetMuzzleTransform().Position;
		if ( Scene.Trace.Ray( Npc.EyePosition, muzzle ).IgnoreGameObjectHierarchy( GameObject ).IgnoreGameObjectHierarchy( target )
			.WithoutTags( "trigger", "projectile" ).Run().Hit ) return false;
		var hit = Scene.Trace.Ray( muzzle, _aimPoint ).IgnoreGameObjectHierarchy( GameObject )
			.IgnoreGameObjectHierarchy( target ).WithoutTags( "trigger", "projectile" ).Run();
		return !hit.Hit || hit.GameObject.IsValid() && Npc.GetDisposition( hit.GameObject ) == Disposition.Hostile;
	}

	Vector3 AimPoint( GameObject target, Weapon gun )
	{
		if ( target.GetComponent<Building>() is { } building ) return building.EyePosition;
		var eye = BaseNpc.CalculateEyePosition( target );
		if ( gun is SniperRifle ) return eye;
		var point = Vector3.Lerp( target.WorldPosition, eye, 0.7f );
		if ( gun is not Launcher launcher ) return point;

		// Hit the ground behind a grounded victim with the rocket's splash. Aim at the body over cover.
		if ( launcher.Round == Payload.Rocket )
		{
			var feet = target.WorldPosition + Vector3.Up * 6;
			if ( !Scene.Trace.Ray( Npc.EyePosition, feet ).IgnoreGameObjectHierarchy( GameObject )
				.IgnoreGameObjectHierarchy( target ).WithoutTags( "trigger" ).Run().Hit ) point = feet;
		}
		return LaunchedRound.LeadTarget( launcher, point, target.GetComponent<Rigidbody>()?.Velocity ?? default );
	}

	internal Ray Aim( BaseCombatWeapon weapon )
	{
		var muzzle = weapon.GetMuzzleTransform();
		var origin = weapon is Melee ? Npc.EyePosition : muzzle.Position;
		return new Ray( origin, _focus.IsValid() ? (_aimPoint - origin).Normal : WorldRotation.Forward );
	}

	void Move( GameObject focus, Weapon gun, float distance )
	{
		if ( _repath > 0 || Npc.IsAirborne ) return;
		_repath = 0.2f;
		var desired = gun switch
		{
			Melee when _sentry.IsValid() && focus == _sentry.GameObject => 56f,
			Melee => 48f,
			FlameThrower => 100,
			MediGun => 220,
			SniperRifle => float.MaxValue,
			Launcher { Round: Payload.Rocket } when !Actor.IsRobot => 1250,
			_ => 500
		};
		var speed = gun is Minigun { Deployed: true } ? Math.Min( Npc.MoveSpeed, 110 ) : Npc.MoveSpeed;
		if ( distance > desired )
		{
			// Slow down over the last stride so a melee user doesn't run into the target at full speed.
			if ( gun is Melee ) speed = Math.Min( speed, Math.Max( 60, (distance - desired) * 4 ) );
			Npc.Movement.MoveTo( focus.WorldPosition, desired * 0.85f, speed, focus );
			return;
		}
		if ( gun is SniperRifle or MediGun or Melee || Actor.IsRobot )
		{
			Npc.Movement.Stop();
			return;
		}
		if ( _dodge <= 0 )
		{
			_dodge = Game.Random.Float( 0.45f, 1.1f );
			_strafe = Game.Random.Int( -1, 1 );
		}
		if ( _strafe == 0 ) Npc.Movement.Stop();
		else Npc.Movement.MoveTo( WorldPosition + WorldRotation.Right * _strafe * 140, 16, speed, focus );
	}
}
