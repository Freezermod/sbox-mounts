using System;
using Sandbox.Npcs.Layers;

namespace Source1;

/// <summary>
/// Animates an armed mounted NPC from its model's sequences: the weapon's full-body activities, the layers a player model plays
/// over its legs, flinch and shot gestures, the aim matrix, and the one-shot actions its behaviour starts.
/// </summary>
[Title( "Source NPC Animator" )]
[Category( "Source 1" )]
[Alias( "Source1.SourceNpcAnimator", "SourceNpcAnimator" )]
public class NpcAnimator : Component, BaseCombatWeapon.IEvents
{
	/// <summary>The model event that fills a magazine during a full-body reload.</summary>
	[Property] public int ReloadEvent { get; set; } = AnimEvents.WeaponReload;

	const string MovementLayer = "movement";
	const string UpperLayer = "upper";
	const string MovingUpperLayer = "moving_upper";
	protected const string WeaponActionLayer = "weapon_action";
	protected virtual IReadOnlyList<string> WeaponActions => [];
	protected virtual Angles AimPose( Angles aim ) => aim;
	protected virtual void UpdateWeaponAction( AnimationPlayer player ) { }
	const string ReloadLayer = "reload";

	static readonly string[] ActionActivities = ["ACT_CIT_HEAL", "ACT_COMBINE_BUGBAIT", "ACT_COMBINE_THROW_GRENADE", "ACT_COMBINE_AR2_ALTFIRE", "ACT_MELEE_ATTACK1", "ACT_MELEE_ATTACK_SWING", "ACT_METROPOLICE_DEPLOY_MANHACK", "ACT_ACTIVATE_BATON", "ACT_DEACTIVATE_BATON"];

	CombatNpc _npc;
	protected CombatNpc Npc => _npc.IsValid() ? _npc : _npc = GetComponent<CombatNpc>();
	SkinnedModelRenderer Renderer => Npc?.Renderer;

	NpcWeaponLayers _layers;
	(Model, Model, SourceModelWeaponData, string, string) _resolvedFor;
	ModelSequences _sequences;
	LinkAnimation _link;
	NpcTurn _turn;
	(string, bool)[] _choices = [];
	string _aimYawParameter;
	string _aimPitchParameter;
	int _reloadStance;
	string ReloadClip => _layers?.Reloads[_reloadStance];
	protected virtual string ReloadOverlay( NpcWeaponLayers layers, int stance, BaseCombatWeapon weapon ) => layers.Reloads[stance];
	string _transition;
	AnimationPlayer _animation;
	bool _shotPending;
	bool _wasReloading;
	int _shownAction;
	int _shownGesture;
	float _aimYaw, _aimPitch;

	/// <summary>The reload clip resolved for the current weapon, used to time the NPC reload. Empty for a looped reload, timed by the weapon.</summary>
	public string Reload => _layers?.Clips.Reload ?? (_layers?.ReloadLoops == true ? null : ReloadClip) ?? "";

	/// <summary>How long reloading <paramref name="rounds"/> takes: the reload clip, or one pass of a looped shotgun insert per round. Null without either.</summary>
	public float? ReloadDuration( int rounds )
	{
		var clips = Renderer?.Model?.AnimationClips();
		if ( clips is null )
			return null;

		if ( clips.TryGetValue( Reload, out var reload ) )
			return reload.Duration;

		var loops = _layers?.ReloadLoops == true;
		return loops && clips.TryGetValue( ReloadClip ?? "", out var insert ) ? insert.Duration * Math.Max( rounds, 1 ) : null;
	}

	/// <summary>True while the behaviour's action clip is the one playing.</summary>
	public bool PlayingAction => Npc?.Action is { } action && _animation?.Current == action;

	void BaseCombatWeapon.IEvents.OnWeaponEvent( BaseCombatWeapon weapon, string name )
	{
		if ( !string.Equals( name, WeaponEvents.Attack, StringComparison.OrdinalIgnoreCase ) )
			return;

		_shotPending = true;
	}

	protected override void OnStart()
	{
		if ( Npc?.Animation is { } layer ) layer.Triggered += OnGesture;
		if ( IsProxy && Npc.IsValid() )
		{
			_shownAction = Npc.ActionSerial;
			_shownGesture = Npc.GestureSerial;
		}
	}

	protected virtual NpcWeaponLayers ResolveWeaponLayers( Model model, ModelSequences sequences, BaseCombatWeapon weapon, Model worldModel, NpcWeaponLayers legs ) => legs;

	protected virtual string Standing( NpcActivities clips, bool aiming ) => clips.Standing( aiming );

	protected virtual float MoveYawOffset => 0;

	protected virtual float StanceGroundSpeed( int stance, BaseCombatWeapon weapon ) => 0;

	protected virtual int MovementStance( float speed, float walkSpeed, float runSpeed )
	{
		var threshold = walkSpeed > 1 && runSpeed > walkSpeed ? (walkSpeed + runSpeed) * 0.5f
			: ((Npc.Movement?.WalkSpeed ?? 0) + (Npc.Movement?.RunSpeed ?? 0)) * 0.5f;
		return speed > threshold ? 2 : speed > 10 ? 1 : 0;
	}

	/// <summary>More one-shot clips the NPC's behaviour may play as actions, such as a titan's dodges and melee variants.</summary>
	protected virtual IEnumerable<string> ActionClips( ModelSequences sequences ) => [];
	Model WeaponModel => Npc.Weapon?.WorldModel?.GetComponentInChildren<SkinnedModelRenderer>()?.Model;

	/// <summary>
	/// Resolves the weapon layers once per body model and what the weapon says about how it is held: its model, script and hold.
	/// The HL2 acttable, or a Counter-Strike player model's own layers over its legs.
	/// </summary>
	bool ResolveLayers()
	{
		var model = Renderer.Model;
		var weapon = Npc.Weapon;
		var key = (model, WeaponModel, WeaponSetup.Of( weapon )?.Data, weapon?.HoldType, weapon?.HoldFallback);
		if ( _layers is not null && _resolvedFor == key )
			return false;

		_resolvedFor = key;
		_sequences = ModelSequences.Of( model );
		_link = new LinkAnimation( _sequences );
		var weaponClass = Hl2.ActTable.WeaponClass( _sequences, weapon );
		var acttable = Hl2.ActTable.Resolve( _sequences, weaponClass );
		_layers = ResolveWeaponLayers( model, _sequences, weapon, key.Item2, acttable );
		_reloadStance = 0;
		var aim = _layers.Clips.All.Concat( _layers.Upper ).Select( _sequences.Get ).Where( s => s is not null )
			.SelectMany( s => s.AdditiveLayers.Select( _sequences.Get ).Prepend( s ) ).FirstOrDefault( s => s is { BlendAxes.Length: 2 }
				&& s.BlendAxes.Any( a => a.Parameter.EndsWith( "yaw", StringComparison.OrdinalIgnoreCase ) )
				&& s.BlendAxes.Any( a => a.Parameter.EndsWith( "pitch", StringComparison.OrdinalIgnoreCase ) ) );
		_aimYawParameter = aim?.BlendAxes.FirstOrDefault( a => a.Parameter.EndsWith( "yaw", StringComparison.OrdinalIgnoreCase ) )?.Parameter;
		_aimPitchParameter = aim?.BlendAxes.FirstOrDefault( a => a.Parameter.EndsWith( "pitch", StringComparison.OrdinalIgnoreCase ) )?.Parameter;
		return true;
	}

	/// <summary>A locomotion clip's ground speed at its normal rate; for a grid that starts from standing (Source's 9-way blend), its fastest cell's.</summary>
	float GroundSpeed( string clip ) => _sequences?.Get( clip ) is { } sequence
		? sequence.GroundSpeed > 0 ? _animation.GroundSpeed( sequence ) : sequence.BlendGridSpeeds.DefaultIfEmpty().Max()
		: 0;

	/// <summary>A 9-way grid holds a standing cell, so its pose carries the speed: move_x and move_y run from 0 at rest to 1 at full stride.</summary>
	bool ScalesStride( string clip ) => _sequences?.Get( clip ) is { GroundSpeed: <= 0 } sequence
		&& sequence.BlendGridSpeeds.Any( x => x < 1 ) && sequence.BlendGridSpeeds.Any( x => x > 1 );

	/// <summary>Playback rate that makes a locomotion clip's feet match how fast we actually move.</summary>
	static float MoveRate( float ground, float speed, float fallback, bool scalesStride )
	{
		if ( ground <= 1 )
			return Math.Clamp( speed / fallback, 0.5f, 1.5f );

		// Below full stride a 9-way grid slows by its pose, so only faster movement speeds the clip up.
		return Math.Clamp( speed / ground, scalesStride ? 1 : 0.3f, 2.5f );
	}

	void CreatePlayer()
	{
		_animation = new();
		_turn = new NpcTurn( _sequences );
		_animation.EventFired += OnAnimationEvent;
		_animation.PlaysEventSound = PlaysEventSound;
		_animation.UseBlendGrids = true;
		_animation.TimeControlledOverlays = [WeaponActionLayer];
		_animation.SynchronizedOverlay = UpperLayer;
		_animation.SynchronizedMovementOverlay = MovingUpperLayer;
		_animation.Gestures = _sequences.All.Where( s => s.Delta && s.Activity?.Contains( "FLINCH", StringComparison.Ordinal ) == true ).Select( s => s.Name ).Concat( _layers.Shots.SelectMany( x => x ) ).Where( x => x is not null ).Distinct().ToArray();
		_animation.BoneLocks = _layers.Upper.Concat( _layers.ReloadClips ).Where( x => x is not null ).Distinct()
			.SelectMany( x => _sequences.Get( x ).IkTargets ).Select( t => (t.Bone, t.TargetBone) ).Distinct().ToArray();
		_animation.OverlayLayers = new Dictionary<string, IReadOnlyList<string>>
		{
			[MovementLayer] = _layers.MaskedGait ? [_layers.Clips.Walk, _layers.Clips.Run, _layers.CrouchWalk] : _layers.BlendMovement ? [_layers.Clips.Idle, _layers.Clips.AngryIdle, _layers.Clips.AlertIdle] : [],
			[NpcTurn.Layer] = _turn.Gestures,
			[UpperLayer] = _layers.Upper.Where( (clip, i) => clip is not null && (!_layers.BlendWeaponStances || i is 0 or 3) ).Distinct().ToArray(),
			[MovingUpperLayer] = _layers.BlendWeaponStances ? _layers.Upper.Where( (clip, i) => clip is not null && i is 1 or 2 or 4 ).Distinct().ToArray() : [],
			[WeaponActionLayer] = WeaponActions,
			[ReloadLayer] = _layers.ReloadClips.Where( x => x is not null ).Distinct().ToArray()
		};
		_choices = [.. _layers.Clips.All.Select( x => (x, true) ), .. ActionActivities.Select( x => (_sequences.FindActivity( x ), false) ),
			.. ActionClips( _sequences ).Select( x => (x, false) ), (_layers.CrouchIdle, true), (_layers.CrouchWalk, true), (_layers.Hop, false), .. _link.Choices, .. _turn.Choices,
			.. _sequences.All.Where( s => !s.Delta && s.Activity?.StartsWith( "ACT_FLINCH_", StringComparison.Ordinal ) == true || s.Activity is "ACT_SMALL_FLINCH" or "ACT_BIG_FLINCH" ).Select( s => (s.Name, false) )];
		_choices = [.. _choices, .. (_layers.MaskedGait ? _layers.Upper.Select( x => (x, true) ) : []), .. _sequences.TransitionsTo( _choices.Select( x => x.Item1 ) ).Select( x => (x, false) )];
		_transition = null;
	}

	protected override void OnUpdate()
	{
		var npc = Npc;
		if ( !npc.IsValid() || !Renderer.IsValid() || !Renderer.SceneModel.IsValid() )
			return;

		var weapon = npc.Weapon;
		if ( weapon?.WorldModel.IsValid() == true )
		{
			var weaponRenderer = weapon.WorldModel.GetComponentInChildren<SkinnedModelRenderer>();
			if ( weaponRenderer.IsValid() && weaponRenderer.BoneMergeTarget != Renderer )
			{
				weapon.WorldModel.Parent = Renderer.GameObject;
				weapon.WorldModel.LocalTransform = global::Transform.Zero;
				weaponRenderer.BoneMergeTarget = Renderer;
			}
		}

		if ( ResolveLayers() )
		{
			_animation?.Dispose();
			_animation = null;
		}

		if ( _animation is null )
			CreatePlayer();

		var ready = _animation.Ensure( Renderer, _choices );
		_animation.HideWhilePreparing( npc.GameObject );
		if ( !ready )
			return;

		if ( npc.GestureSerial != _shownGesture )
		{
			_shownGesture = npc.GestureSerial;
			_animation.PlayGesture( npc.Gesture );
		}

		UpdatePoseParameters();

		if ( npc.ActionSerial != _shownAction )
		{
			_shownAction = npc.ActionSerial;
			_animation.Play( npc.Action, restart: true );
		}

		var fullBody = PlayingAction && !_animation.Finished;
		if ( !fullBody && _link.Clip( npc.Animation, _animation, out var restart ) is { } linkClip )
		{
			_animation.Play( linkClip, restart: restart );
			fullBody = true;
		}

		if ( fullBody )
		{
			_animation.StopOverlay( MovementLayer );
			_animation.StopOverlay( UpperLayer );
			_animation.StopOverlay( MovingUpperLayer );
			_animation.StopOverlay( ReloadLayer );
		}
		else
		{
			UpdateLocomotion( npc, weapon );
		}

		UpdateWeaponAction( _animation );
		_animation.Tick();
		_animation.ApplyBoneLocks( UpperLayer, ReloadLayer );
	}

	void UpdateLocomotion( CombatNpc npc, BaseCombatWeapon weapon )
	{
		var clips = _layers.Clips;
		var reloading = weapon?.IsReloading == true;
		if ( reloading && !_wasReloading && _sequences.Get( Reload )?.Events.Any( Sounds.IsSoundEvent ) != true
			&& (Sounds.WeaponSound( weapon, "reload_npc" ) ?? Sounds.WeaponSound( weapon, "reload" )) is { } reloadSound )
			Sound.Play( reloadSound, WorldPosition );
		_wasReloading = reloading;

		var aiming = npc.Animation.WeaponStance == AnimationLayer.WeaponStances.Ready;
		var speed = npc.Animation.MoveVelocity.WithZ( 0 ).Length;
		var walk = clips.Walking( aiming );
		var run = clips.Running( aiming );
		var walkSpeed = GroundSpeed( walk );
		var runSpeed = GroundSpeed( run );
		var gaitIndex = MovementStance( speed, walkSpeed, runSpeed );
		var hopping = _layers.Hop is not null && npc.Animation.Traversal == Sandbox.Engine.Resources.NavMeshLinkType.Jump;
		var crouching = !hopping && npc.Animation.Crouch > 0.5f && _layers.CrouchIdle is not null && _layers.CrouchWalk is not null;
		var moving = !hopping && gaitIndex > 0;
		var running = !crouching && gaitIndex == 2;
		var stance = hopping ? 0 : crouching ? (moving ? 4 : 3) : gaitIndex;
		var gait = crouching ? _layers.CrouchWalk : running ? run : walk;
		// Keep the initial stance's reload clip until the reload finishes.
		if ( !reloading )
			_reloadStance = stance;

		// Moving, already part way through it, or without a full-body reload, the reload stays on the upper body and the legs keep going.
		var upperReload = reloading && ReloadClip is not null && (moving || clips.Reload is null || _animation.OverlayClip( ReloadLayer ) == ReloadClip);
		var reloadTime = weapon is BulletWeapon { NpcReloadAnimationTime: > 0 } mountedWeapon
			? mountedWeapon.NpcReloadAnimationTime
			: MathF.Max( weapon?.ReloadTime ?? 1, 0.1f );
		if ( upperReload && ReloadOverlay( _layers, _reloadStance, weapon ) is { } overlay && Renderer.Model.AnimationClips().TryGetValue( overlay, out var gestureClip ) )
			_animation.PlayOverlay( ReloadLayer, overlay, _layers.ReloadLoops ? 1 : gestureClip.Duration / reloadTime, loop: _layers.ReloadLoops && overlay == ReloadClip );
		else if ( !reloading )
			_animation.StopOverlay( ReloadLayer );

		var shooting = clips.Attack is not null && (_shotPending || _animation.Current == clips.Attack && !_animation.Finished);
		var turn = _turn.Update( npc, _animation, stance == 0 && (_turn.HasGestures || !reloading && !shooting) );
		var name = reloading && !upperReload && !string.IsNullOrEmpty( Reload ) ? Reload
			: hopping ? _layers.Hop
			: moving ? gait
			: crouching ? _layers.CrouchIdle
			: shooting ? clips.Attack
			: turn ?? Standing( clips, aiming );

		var stanceSpeed = StanceGroundSpeed( stance, weapon );
		var scalesStride = moving && ScalesStride( name );
		var ground = crouching ? GroundSpeed( gait ) : running ? runSpeed : walkSpeed;
		if ( moving && name != gait ) ground = GroundSpeed( name );
		var rate = 1f;
		var blendStride = _layers.BlendMovement && moving && name == gait && ground > 1 && !scalesStride;
		if ( name == Reload && Renderer.Model.AnimationClips().TryGetValue( Reload ?? "", out var clip ) )
			rate = clip.Duration / reloadTime;
		else if ( blendStride )
			rate = MathF.Max( 1, speed / ground );
		else if ( moving && stanceSpeed <= 0 )
			rate = MoveRate( ground, speed, (running ? npc.Movement?.RunSpeed : npc.Movement?.WalkSpeed) ?? 0, scalesStride );
		// Shorten a companion's stride by blending its standing pose over the moving legs.
		// Directional grids with a standing cell already handle stride through their pose parameters.
		if ( blendStride )
			_animation.PlayOverlay( MovementLayer, Standing( clips, aiming ), loop: true, fade: false, weight: 1 - speed / (ground * rate) );
		else if ( !_layers.MaskedGait || !moving || name != gait )
			_animation.StopOverlay( MovementLayer );

		if ( _layers.MaskedGait && moving && name == gait )
		{
			_animation.PlayOverlay( MovementLayer, gait, rate, loop: true );
			name = _layers.Upper[stance];
			rate = 1;
		}

		// Attack and reload clips start with the weapon event that drives them.
		if ( name == clips.Attack || name == Reload )
			_transition = null;
		else if ( _transition is null || _animation.Current != _transition || _animation.Finished )
			_transition = _animation.Current == name ? null : _sequences.Transition( _animation.Current, name );
		if ( _transition is not null )
			_animation.Play( _transition );
		else
			_animation.Play( name, rate, restart: name == clips.Attack && _shotPending );

		// Source's 9-way blend: move_x and move_y are the walk direction in the body's frame, scaled by speed over the grid's full stride.
		var facing = _layers.BlendWeaponStances ? Rotation.FromYaw( WorldRotation.Yaw() + _aimYaw ) : WorldRotation;
		var local = facing.Inverse * npc.Animation.MoveVelocity.WithZ( 0 );
		var stride = stanceSpeed > 0 ? 1 / stanceSpeed : moving && scalesStride ? MathF.Min( 1, speed / ground ) / speed : 0;
		_animation.SetPoseParameter( "move_x", local.x * stride );
		_animation.SetPoseParameter( "move_y", (stanceSpeed > 0 ? -local.y : local.y) * stride );

		// The weapon pose follows the legs' animation cycle.
		var movingAim = _layers.BlendWeaponStances && moving && stanceSpeed > 0;
		if ( movingAim && _layers.Upper[stance] is { } movingUpper )
			_animation.PlayOverlay( MovingUpperLayer, movingUpper, loop: true, weight: Math.Clamp( speed / stanceSpeed, 0, 1 ) );
		else
			_animation.StopOverlay( MovingUpperLayer );

		if ( !_layers.MaskedGait && _layers.Upper[movingAim ? (crouching ? 3 : 0) : stance] is { } upper )
			_animation.PlayOverlay( UpperLayer, upper, loop: true );
		else
			_animation.StopOverlay( UpperLayer );

		var shots = _layers.Shots[stance];
		if ( _shotPending && shots.Length == 1 )
			_animation.PlayGesture( shots[0] );
		else if ( _shotPending && shots.Length > 1 && Networking.IsHost && weapon.IsValid() )
			// The shot event may reach a client before the new magazine count.
			npc.Animation.Trigger( shots[Math.Max( weapon.Clip1, 0 ) % shots.Length] );
		_shotPending = false;
	}

	/// <summary>move_yaw follows the walk direction relative to the body, the aim matrix's yaw and pitch the synced look target.</summary>
	void UpdatePoseParameters()
	{
		var npc = Npc;
		_animation.SetMoveYaw( npc.Animation.MoveVelocity, WorldRotation, MoveYawOffset );
		_animation.LookWithHead( npc );

		if ( _aimYawParameter is null )
			return;

		var aiming = (_layers.BlendWeaponStances || npc.Animation.WeaponStance == AnimationLayer.WeaponStances.Ready) && npc.Animation.IsLooking && (npc.Action is null || _animation.Current != npc.Action)
			&& (npc.Animation.Traversal is null || _layers.Hop is not null && npc.Animation.Traversal == Sandbox.Engine.Resources.NavMeshLinkType.Jump);
		var aim = Rotation.LookAt( npc.Animation.CalculateLookPosition() - npc.EyePosition ).Angles();
		// Player-model locomotion and aim share the same view angles each frame.
		var blend = _layers.BlendWeaponStances ? 1 : Time.Delta * 8;
		_aimYaw = MathX.Lerp( _aimYaw, aiming ? Angles.NormalizeAngle( aim.yaw - WorldRotation.Yaw() ) : 0, blend );
		_aimPitch = MathX.Lerp( _aimPitch, aiming ? aim.pitch : 0, blend );
		var pose = AimPose( new Angles( _aimPitch, _aimYaw, 0 ) );
		_animation.SetPoseParameter( _aimYawParameter, pose.yaw );
		if ( _aimPitchParameter is not null )
			_animation.SetPoseParameter( _aimPitchParameter, pose.pitch );
	}

	/// <summary>Every event of the clips the NPC plays, on every client, such as a titan's footsteps.</summary>
	protected virtual void OnClipEvent( SourceModelSequenceData.Event e ) { }

	/// <summary>Whether a clip's sound event plays here, such as a piloted titan's stomps its pilot hears from the cockpit instead.</summary>
	protected virtual bool PlaysEventSound( SourceModelSequenceData.Event e ) => true;

	void OnAnimationEvent( SourceModelSequenceData.Event e )
	{
		OnClipEvent( e );
		if ( !Networking.IsHost ) return;

		if ( Npc.Weapon is BulletWeapon { IsReloading: true } weapon && _animation.Current == Reload
			&& (e.Id == ReloadEvent || e.Id is AnimEvents.WeaponReload or AnimEvents.WeaponReloadFillClip) )
			weapon.FillNpcMagazine();

		if ( PlayingAction )
			Npc.OnActionEvent( e );
	}

	void OnGesture( string clip ) => _animation?.PlayGesture( clip );

	protected override void OnDestroy()
	{
		if ( _npc.IsValid() && _npc.Animation.IsValid() ) _npc.Animation.Triggered -= OnGesture;
		_animation?.Dispose();
	}

	protected override void OnDisabled() => _animation?.Reveal();
}
