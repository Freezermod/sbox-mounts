using System;
using Sandbox.Npcs;

namespace Source1.Tf2;

public sealed partial class Mercenary : BaseCombatWeapon.IEvents
{
	// TF2's items_game.txt overrides anim_slot for the Demoman's two stock launchers.
	internal static string AnimationSlot( string weapon, string slot ) => weapon switch
	{
		"grenadelauncher" => "SECONDARY",
		"pipebomblauncher" => "PRIMARY",
		_ => slot
	};

	record Stance( string Stand, string Run, string Fire, string Reload, string Insert, string Finish );
	readonly Stance[] _stances = new Stance[3];
	Stance _deployed;
	string _windUp, _windDown, _backstab;
	bool _wasDeployed, _wasReloading;
	int _clip;
	TimeUntil _nextGesture;
	float _pitch, _yaw;

	bool Deployed => Active is Minigun { Deployed: true } or FlameThrower { Deployed: true } or SniperRifle { Scoped: true };
	Stance Current => Deployed && _deployed is not null ? _deployed : _stances[Active?.Slot ?? DefaultSlot];

	protected override void OnConfigure( Model model, ModelSequences sequences )
	{
		string GestureFor( string activity ) => FindGesture( model, sequences, $"ACT_MP_{activity}" );
		Stance Resolve( string slot ) => new(
			sequences.FindActivity( $"ACT_MP_STAND_{slot}" ),
			sequences.FindActivity( $"ACT_MP_RUN_{slot}" ),
			GestureFor( $"ATTACK_STAND_{slot}" ),
			GestureFor( $"RELOAD_STAND_{slot}" ),
			GestureFor( $"RELOAD_STAND_{slot}_LOOP" ),
			GestureFor( $"RELOAD_STAND_{slot}_END" ) );

		if ( Primary is not null ) _stances[Main] = Resolve( AnimationSlot( Primary, "PRIMARY" ) );
		if ( Secondary is not null ) _stances[Sidearm] = Resolve( AnimationSlot( Secondary, "SECONDARY" ) );
		_stances[Close] = Resolve( "MELEE" );
		_backstab = CloseWeapon == "knife" ? GestureFor( "ATTACK_STAND_MELEE_SECONDARY" ) : null;
		_windUp = GestureFor( "ATTACK_STAND_PREFIRE" );
		_windDown = GestureFor( "ATTACK_STAND_POSTFIRE" );
		if ( _stances[Main] is { } main && sequences.FindActivity( "ACT_MP_DEPLOYED_IDLE" ) is { } idle )
			_deployed = main with
			{
				Stand = idle,
				Run = sequences.FindActivity( "ACT_MP_DEPLOYED_PRIMARY", main.Run ),
				Fire = GestureFor( "ATTACK_STAND_PRIMARY_DEPLOYED" ) ?? main.Fire
			};
	}

	IEnumerable<Stance> Stances => _stances.Append( _deployed ).Where( x => x is not null );
	public override IEnumerable<(string Name, bool Loop)> AnimationChoices =>
		Stances.SelectMany( x => new[] { x.Stand, x.Run } ).Where( x => x is not null ).Select( x => (x, true) );

	public override IEnumerable<string> GestureChoices =>
		Stances.SelectMany( x => new[] { x.Fire, x.Reload, x.Insert, x.Finish } ).Append( _windUp ).Append( _windDown ).Append( _backstab );

	public override string TranslateActivity( string activity ) => activity switch
	{
		"ACT_IDLE" => Current?.Stand,
		"ACT_WALK" or "ACT_RUN" => Current?.Run,
		_ => null
	};

	void BaseCombatWeapon.IEvents.OnWeaponEvent( BaseCombatWeapon weapon, string name )
	{
		if ( !Networking.IsHost || name != WeaponEvents.Attack || weapon != Active ) return;
		if ( weapon is Minigun && _nextGesture > 0 ) return;
		var attack = weapon is Melee { IsBackstab: true } && _backstab is not null ? _backstab : Current?.Fire;
		PlayGesture( attack );
		_nextGesture = Duration( attack, 0 );
	}

	protected override void OnUpdate()
	{
		if ( !Npc.IsValid() || !Npc.Renderer.IsValid() || Active is not { } weapon ) return;
		if ( weapon.WorldModel.IsValid() && weapon.WorldModel.GetComponentInChildren<SkinnedModelRenderer>( true ) is { } renderer
			&& renderer.BoneMergeTarget != Npc.Renderer )
		{
			weapon.WorldModel.Parent = Npc.Renderer.GameObject;
			weapon.WorldModel.LocalTransform = global::Transform.Zero;
			renderer.BoneMergeTarget = Npc.Renderer;
			if ( Actor.Blue ) renderer.MaterialGroup = "Skin 1";
		}

		if ( !Networking.IsHost || Current is not { } stance ) return;
		if ( !NpcConVars.Enabled || Npc.PhysicsCarrier.IsValid() ) ReleaseTrigger();
		var deployed = Deployed || weapon is MediGun { Healing: true };
		if ( deployed != _wasDeployed )
		{
			_wasDeployed = deployed;
			PlayGesture( deployed ? _windUp : _windDown );
			_nextGesture = Duration( deployed ? _windUp : _windDown, 0 );
		}
		else if ( deployed && weapon is FlameThrower or MediGun && _nextGesture <= 0 )
		{
			PlayGesture( stance.Fire );
			_nextGesture = Duration( stance.Fire, 0.5f );
		}

		var reloading = weapon is Gun gun ? gun.ReloadGestureActive : weapon.IsReloading;
		if ( reloading != _wasReloading ) PlayGesture( reloading ? stance.Reload : stance.Finish );
		else if ( reloading && weapon.Clip1 > _clip ) PlayGesture( stance.Insert );
		_wasReloading = reloading;
		_clip = weapon.Clip1;
	}

	internal void AimPose( AnimationPlayer player )
	{
		// Both the idle and the run sequence carry a class-specific additive aim matrix.
		var looking = Npc.Animation.IsLooking;
		var angles = looking ? Rotation.LookAt( Npc.Animation.CalculateLookPosition() - Npc.EyePosition ).Angles() : default;
		var blend = Math.Min( 1, Time.Delta * 12 );
		_pitch = MathX.Lerp( _pitch, angles.pitch, blend );
		_yaw = MathX.Lerp( _yaw, looking ? Angles.NormalizeAngle( angles.yaw - WorldRotation.Yaw() ) : 0, blend );
		// TF's aim matrix uses the opposite sign to eye pitch and eye yaw relative to the feet.
		player.SetPoseParameter( "body_pitch", -_pitch );
		player.SetPoseParameter( "body_yaw", -_yaw );
	}
}
