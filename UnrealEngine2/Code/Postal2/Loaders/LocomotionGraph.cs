using Sandbox.Animation;
using Sandbox.Mounting;
using System.Collections.Generic;
using System.Linq;

namespace UnrealEngine2.Postal2.Npcs;

internal sealed class LocomotionGraph( string model, float walkSpeed, float trotSpeed, float trotRate, float runSpeed, string idleName,
	string walkName, string alternateWalk, string turnName, string runName, string fallName, float walkRate, float runRate, float scaredRunRate, string[] scaredRuns, string coreAnimation, bool humanHits, string[] animalHits, float pounceRate, bool armed, float armedRunRate, bool trained, string fist, string extraAnimation, string[] linkedAnimations, string[] gestures, bool canCall, bool canRest, bool canTalk, bool personStuns, bool canGraze, bool fastSwipe, bool zombieHits ) : ResourceLoader<GameMount>
{
	protected override object Load()
	{
		var path = $"mount://{Host.Ident}/{model}";
		bool zombie = runName == "z_charge";
		var idle = zombie ? FindClip( idleName ) : LoadClip( idleName );
		if ( idle is null ) return null;
		var builder = new GraphBuilder().WithSkeleton( idle.Skeleton );
		var speed = walkName is null ? default : builder.FloatParameter( "move_groundspeed", 0, runSpeed );
		var alternate = alternateWalk is null ? null : FindClip( alternateWalk );
		var chargeStyle = zombie ? builder.FloatParameter( "charge_style", 0, 1 ) : default;
		var walkStyle = alternate is null && !zombie ? default : builder.FloatParameter( "walk_style", 0, zombie ? 9 : 1 );
		var pivotClip = turnName ?? (idleName == "s_base1" ? "s_turn1" : null);
		var turn = walkName is not null && pivotClip is not null ? FindClip( pivotClip ) : null;
		var turning = turn is null ? default : builder.FloatParameter( "move_rotationspeed", 0, 120 );
		var protest = idleName == "s_base1" ? FindClip( "s_protest" ) : null;
		var protesting = protest is null ? default : builder.FloatParameter( "protesting", 0, 1 );
		var scaredRun = scaredRuns is { Length: > 0 } ? FindClip( scaredRuns[0] ) : null;
		var fear = scaredRun is null ? default : builder.FloatParameter( "scared_run", 0, 1 );
		var fireRun = scaredRuns is { Length: > 1 } ? FindClip( "s_run1a" ) : null;
		var fearStyle = scaredRun is not null && scaredRuns.Length > 1 ? builder.FloatParameter( "scared_style", fireRun is null ? 0 : -1, scaredRuns.Length - 1 ) : default;
		var names = animalHits ?? new[] { "s_shotSPINE", "s_shotstomach", "s_shotRTfrontshoulder", "s_shotRTbackshoulder" };
		bool hasHits = (animalHits is null ? humanHits : animalHits.Length > 0) && System.Array.TrueForAll( names, name => Host.HasSequence( path, name ) || Host.HasSequence( path, name, coreAnimation ) );
		var direction = hasHits ? builder.FloatParameter( "hit_direction", 0, 3 ) : default;
		var weight = hasHits ? builder.FloatParameter( "hit_weight", 0, 1 ) : default;
		bool dogBite = pounceRate > 0;
		var biteTrigger = dogBite ? builder.BoolParameter( "bite" ) : default;
		var style = armed ? builder.FloatParameter( "gun_style", 0, 6 ) : default;
		var side = armed ? builder.FloatParameter( "move_side", -1, 1 ) : default;
		var punchStyle = armed ? builder.FloatParameter( "punch", 0, 3 ) : default;
		var gunWeight = armed || armedRunRate > 0 ? builder.FloatParameter( "gun_weight", 0, 1 ) : default;
		var draw = armed ? builder.BoolParameter( "gun_draw" ) : default;
		var fire = armed ? builder.BoolParameter( "gun_fire" ) : default;
		var throwGrenade = armed ? builder.BoolParameter( "grenade_throw" ) : default;
		var reload = armed ? builder.BoolParameter( "gun_reload" ) : default;
		var catchTrigger = dogBite ? builder.BoolParameter( "catch_projectile" ) : default;
		var airborne = fallName is not null ? builder.BoolParameter( "airborne" ) : default;
		var pounceTrigger = dogBite ? builder.BoolParameter( "pounce" ) : default;
		var jumpTrigger = dogBite ? builder.BoolParameter( "fetch_jump" ) : default;
		var barkTrigger = dogBite ? builder.BoolParameter( "bark" ) : default;
		var pickupTrigger = dogBite ? builder.BoolParameter( "fetch_pickup" ) : default;
		var catnip = canRest ? builder.BoolParameter( "catnip_sleep" ) : default;
		var flashStunned = personStuns ? builder.BoolParameter( "flash_stunned" ) : default;
		var phonePhase = canCall ? builder.FloatParameter( "cell_phase", 0, 4 ) : default;
		var shockClip = canRest ? FindClip( "fall" ) : dogBite ? FindClip( "attack" ) : personStuns &&
			FindShockClipPath( Host, path, coreAnimation, extraAnimation, linkedAnimations ) is { } shockPath ? Clip.Load( shockPath ) : null;
		var shocked = shockClip is not null ? builder.BoolParameter( "shocked" ) : default;
		var fall = personStuns && shockClip is not null ? FindClip( "pl_s_fall_fore_inplace" ) ?? FindClip( "s_fall_fore_inplace" ) : null;
		var cower = fall is null ? null : FindClip( "p_cower" );
		var cowerRate = cower is null ? default : builder.FloatParameter( "shock_cower_rate", -1, 10 );
		var markClip = canRest || dogBite ? FindClip( "piss" ) : null;
		var markRate = markClip is null ? default : builder.FloatParameter( "mark_rate", 0, 1 );
		var recoilNames = zombieHits ? new[] { "z_hitleft", "z_hitright", "z_hitback" } : [];
		var recoilClips = System.Array.ConvertAll( recoilNames, name => (clip: FindClip( name ), trigger: builder.BoolParameter( name )) );
		var gestureTriggers = System.Array.ConvertAll( gestures, name => (name, trigger: builder.BoolParameter( name )) );
		var kissClip = canTalk ? FindClip( "kiss2" ) : null;
		var kissTrigger = kissClip is not null ? builder.BoolParameter( "kiss2" ) : default;
		var talk = canTalk ? builder.BoolParameter( "talk" ) : default;
		var gestureEnd = gestures.Length > 0 ? builder.BoolParameter( "gesture_end" ) : default;
		var talkStyle = canTalk ? builder.FloatParameter( "talk_style", 0, 2 ) : default;
		var talkRate = canTalk ? builder.FloatParameter( "talk_rate", 0.5f, 2 ) : default;
		var sitting = canRest ? builder.BoolParameter( "sitting" ) : default;
		var resting = canRest || dogBite ? builder.BoolParameter( "resting" ) : default;
		var crouch = walkName is null ? null : FindClip( "c_base_pose" );
		var crouching = crouch is null ? default : builder.BoolParameter( "crouching" );
		var kneeling = canTalk ? FindClip( "c_base_beg" ) : null;
		var crawl = personStuns && !zombieHits ? FindClip( "p_deathcrawl" ) : null;
		var woundedFall = crawl is null ? null : fall ?? FindClip( "pl_s_fall_fore_inplace" ) ?? FindClip( "s_fall_fore_inplace" );
		var crawling = woundedFall is null ? default : builder.BoolParameter( "wounded_crawl" );
		var proneBeg = woundedFall is null ? null : FindClip( "p_beg" );
		var proneCower = woundedFall is null ? null : cower ?? FindClip( "p_cower" );
		var proneBegging = proneBeg is null ? default : builder.BoolParameter( "prone_beg" );
		var proneCowering = proneCower is null ? default : builder.BoolParameter( "prone_cower" );
		var begging = kneeling is null ? default : builder.BoolParameter( "begging" );
		var right = FindClip( "s_look_right" );
		var left = FindClip( "s_look_left" );
		var down = FindClip( "s_look_down" );
		bool canGlance = right is not null && left is not null && down is not null;
		var talkEnd = canTalk || canGlance || System.Array.Exists( gestures, IsReply ) ? builder.BoolParameter( "talk_end" ) : default;
		var glanceTrigger = canGlance ? builder.BoolParameter( "glance" ) : default;
		var glanceDirection = canGlance ? builder.FloatParameter( "glance_direction", 0, 2 ) : default;
		var glanceRate = canGlance ? builder.FloatParameter( "glance_rate", 2f / 3, 2 ) : default;
		var glanceWeight = canGlance ? builder.FloatParameter( "glance_weight", 0, 1 ) : default;
		var feed = canGraze ? FindClip( "feed" ) : null;
		var feeding = feed is null ? default : builder.BoolParameter( "feed" );
		var aim = armedRunRate > 0 ? builder.FloatParameter( "pistol_aim", 0, 2 ) : default;
		var cowCharge = System.Array.IndexOf( gestures, "precharge" ) >= 0 ? FindClip( "charge" ) : null;
		bool canStunCow = cowCharge is not null && FindClip( "stun_loop" ) is not null;
		var stunnedCow = canStunCow ? builder.BoolParameter( "cow_stunned" ) : default;
		var charging = cowCharge is null ? default : builder.FloatParameter( "cow_charge", 0, 1 );
		var cuts = idle.Skeleton.MaskNames.Where( name => name.StartsWith( "sever_", System.StringComparison.Ordinal ) )
			.Select( name => (name, enabled: builder.BoolParameter( name )) ).ToArray();
		var rest = builder.Clip( idle, new() { SampleRootMotion = false } );
		if ( armedRunRate > 0 && FindClip( "shoot1" ) is { } shootOne && FindClip( "shoot2" ) is { } shootTwo )
		{
			var loop = new GraphBuilder.ClipSettings { SampleRootMotion = false, Looping = true };
			rest = builder.BlendSpace( aim, looping: true ).Add( 0, rest ).Add( 1, builder.Clip( shootOne, loop ) ).Add( 2, builder.Clip( shootTwo, loop ) );
		}
		if ( feed is not null )
		{
			var posture = builder.StateMachine();
			var standing = posture.AddState( rest );
			var grazing = posture.AddState( builder.Clip( feed, new() { SampleRootMotion = false, Looping = true } ) );
			var blend = new GraphBuilder.TransitionSettings { Duration = 0.2f };
			posture.AddTransition( standing, grazing, feeding, blend );
			posture.AddTransition( grazing, standing, builder.Not( feeding ), blend );
			rest = posture.Build();
		}
		if ( walkName is null ) return Finish( rest );
		var walk = FindClip( walkName ) ?? (idleName == "s_base1" ? FindClip( "s_walk1" ) : null);
		var run = zombie ? FindClip( runName ) : LoadClip( runName );
		if ( walk is null || run is null ) return null;
		var groundSpeed = builder.Spring( speed, new() { Hertz = 4, DampingRatio = 1 } );
		var motion = builder.BlendSpace( groundSpeed, looping: true );
		var onFire = fireRun is null ? default : builder.Clip( fireRun, new() { SampleRootMotion = false, Speed = runRate } );
		if ( turn is not null )
		{
			var pivot = builder.BlendSpace( builder.Spring( turning, new() { Hertz = 4, DampingRatio = 1 } ), looping: true );
			pivot.Add( 0, rest );
			var stepping = builder.Clip( turn, new() { SampleRootMotion = false } );
			if ( fireRun is not null && scaredRun is not null )
				stepping = builder.BlendSpace( fearStyle, looping: true ).Add( -1, onFire ).Add( 0, stepping );
			pivot.Add( 120, stepping );
			rest = pivot;
		}
		if ( crouch is not null )
		{
			var posture = builder.StateMachine();
			var standing = posture.AddState( rest );
			var lowered = posture.AddState( builder.Clip( crouch, new() { Looping = true, SampleRootMotion = false } ) );
			var blend = new GraphBuilder.TransitionSettings { Duration = 0.25f };
			posture.AddTransition( standing, lowered, crouching, blend );
			posture.AddTransition( lowered, standing, builder.Not( crouching ), blend );
			rest = posture.Build();
		}
		motion.Add( 0, rest );
		var walkSettings = new GraphBuilder.ClipSettings { SampleRootMotion = false, Speed = walkRate };
		var walking = builder.Clip( walk, walkSettings );
		if ( zombie )
		{
			var walks = builder.BlendSpace( walkStyle, looping: true ).Add( 0, walking );
			for ( int i = 1; i < 10; i++ )
				if ( FindClip( $"z_walk{i + 1}" ) is { } gait ) walks.Add( i, builder.Clip( gait, walkSettings ) );
			walking = walks;
		}
		else if ( alternate is not null )
			walking = builder.Blend( walking, builder.Clip( alternate, walkSettings ), walkStyle );
		motion.Add( walkSpeed, walking );
		if ( trotRate > 0 && trotSpeed > walkSpeed && trotSpeed < runSpeed )
			motion.Add( trotSpeed, builder.Clip( walk, new() { SampleRootMotion = false, Speed = trotRate } ) );
		var running = builder.Clip( run, new() { SampleRootMotion = false, Speed = runRate } );
		if ( cowCharge is not null )
			running = builder.Blend( running, builder.Clip( cowCharge, new() { SampleRootMotion = false, Speed = 4 } ), charging );
		if ( armedRunRate > 0 && FindClip( "run" ) is { } armedRun )
			running = builder.Blend( running, builder.Clip( armedRun, new() { SampleRootMotion = false, Speed = armedRunRate } ), gunWeight );
		if ( zombie && FindClip( "z_charge_alt" ) is { } charge )
			running = builder.Blend( running, builder.Clip( charge, new() { SampleRootMotion = false, Speed = runRate } ), chargeStyle );
		if ( scaredRun is not null )
		{
			GraphBuilder.Node ScaredClip( Clip clip ) => builder.Clip( clip, new() { SampleRootMotion = false, Speed = scaredRunRate } );
			var frightened = ScaredClip( scaredRun );
			if ( scaredRuns.Length > 1 )
			{
				var styles = builder.BlendSpace( builder.Spring( fearStyle, new() { Hertz = 4, DampingRatio = 1 } ), looping: true );
				if ( fireRun is not null ) styles.Add( -1, onFire );
				styles.Add( 0, frightened );
				for ( int i = 1; i < scaredRuns.Length; i++ )
					styles.Add( i, ScaredClip( FindClip( scaredRuns[i] ) ?? scaredRun ) );
				frightened = styles;
			}
			running = builder.Blend( running, frightened, builder.Spring( fear, new() { Hertz = 4, DampingRatio = 1 } ) );
		}
		motion.Add( runSpeed, running );
		GraphBuilder.Node movement = motion;
		if ( armed )
		{
			GraphBuilder.Node Pose( string name, Clip fallback, bool loop, float speed = 1 )
				=> builder.Clip( (name is null ? null : FindClip( name )) ?? fallback, new() { Looping = loop, Speed = speed, SampleRootMotion = false } );

			// P2MoCapPawn uses the same weapon-specific strafes for walking and running.
			GraphBuilder.Node Directional( Clip fallback, string name, string prefix )
			{
				var forward = Pose( name, fallback, true );
				if ( fallback == idle || FindClip( $"{prefix}_strafel" ) is not { } left || FindClip( $"{prefix}_strafer" ) is not { } right )
					return forward;
				var strafe = new GraphBuilder.ClipSettings { Looping = true, SampleRootMotion = false };
				return builder.BlendSpace( side, looping: true )
					.Add( -1, builder.Clip( right, strafe ) ).Add( 0, forward ).Add( 1, builder.Clip( left, strafe ) );
			}

			GraphBuilder.Node Gait( Clip fallback, string pistol, string longGun, string shovel, string bat, string toss, string punch = null )
				=> builder.BlendSpace( style, looping: true )
					.Add( 0, Directional( fallback, pistol, "ss" ) ).Add( 1, Directional( fallback, longGun, "sd2" ) )
					.Add( 2, Pose( shovel, fallback, true ) ).Add( 3, Pose( null, fallback, true ) ).Add( 4, Pose( bat, fallback, true ) ).Add( 5, Pose( toss, fallback, true ) ).Add( 6, Pose( punch, fallback, true ) );

			var gait = builder.BlendSpace( groundSpeed, looping: true );
			gait.Add( 0, Gait( idle, "ss_base_singleframe", trained ? "sd1_base" : "sd2_base", "sd_base", "BatIdle", "sg_base", $"{fist}_idle" ) );
			gait.Add( walkSpeed, Gait( walk, "ss_walk", trained ? "sd1_walk" : "sd2_walk", "sd_walk", "sd_walk", "sg_walk" ) );
			gait.Add( runSpeed, Gait( run, trained ? "ss_run" : "s_run2", trained ? "sd1_run" : "sd2_run", "sd_run", "sd_run", "sg_run" ) );
			var upper = builder.StateMachine();
			var ready = upper.AddOffState();
			var actions = new List<(GraphBuilder.StateMachineBuilder.State State, GraphBuilder.Node Trigger, float Blend, float Fade)>();
			GraphBuilder.Node Action( string name, float rate ) => Pose( name, idle, false, rate );
			var singleDraw = Action( "s_draw_sh_in", 2f );
			var draws = builder.BlendSpace( style, looping: false )
				.Add( 0, Action( "s_load_sh", 2f ) ).Add( 1, Action( "s_load_dh", 2f ) )
				.Add( 2, Action( "s_load_shovel", 2f ) ).Add( 3, singleDraw ).Add( 4, singleDraw ).Add( 5, Action( "s_load_sh", 2f ) ).Add( 6, singleDraw );
			actions.Add( (upper.AddState( draws ), draw, 0f, 0.1f) );
			var batSwing = builder.Variation( builder.RandomFloat( 0, 2 ) ).Add( Action( "BatHit1", 1.25f ) ).Add( Action( "BatHit3", 1.25f ) );
			var punches = builder.BlendSpace( punchStyle, looping: false )
				.Add( 0, Action( $"{fist}_left_jab", 2f ) ).Add( 1, Action( $"{fist}_left_hook", 2f ) )
				.Add( 2, Action( $"{fist}_right_jab", 2f ) ).Add( 3, Action( $"{fist}_right_hook", 2f ) );
			var attacks = builder.BlendSpace( style, looping: false )
				.Add( 0, Action( "ss_recoil_singleframe1", 1f ) ).Add( 1, Action( trained ? "sd1_recoil_singleframe3" : "sd2_recoil_singleframe1", 1f ) )
				.Add( 2, Action( "sd_shovel1", 1.5f ) ).Add( 3, Action( "sd_baton1", 1f ) ).Add( 4, batSwing ).Add( 5, Action( "sg_throw_scissors", 1f ) ).Add( 6, punches );
			actions.Add( (upper.AddState( attacks ), fire, 0.05f, 0.05f) );
			actions.Add( (upper.AddState( Action( "sg_throw", 1f ) ), throwGrenade, 0.1f, 0.05f) );
			var reloads = builder.BlendSpace( style, looping: false )
				.Add( 0, Action( "ReloadSingle", 0.8f ) ).Add( 1, Action( "ReloadDouble", 0.8f ) );
			actions.Add( (upper.AddState( reloads ), reload, 0f, 0f) );
			foreach ( var action in actions )
			{
				var transition = upper.CreateTransition( action.State, new() { Duration = action.Blend } );
				var route = new GraphBuilder.StateMachineBuilder.TransitionRouteSettings { Condition = action.Trigger, CanBeForced = true };
				upper.AddTransition( ready, action.State, transition, route );
				foreach ( var other in actions )
					if ( other.State != action.State ) upper.AddTransition( other.State, action.State, transition, route );
			}
			foreach ( var action in actions )
				upper.AddTransition( action.State, ready, upper.Completed( action.State ), new GraphBuilder.TransitionSettings { Duration = action.Fade } );
			var holdWeight = builder.Spring( gunWeight, new() { Hertz = 5, DampingRatio = 1 } );
			var weaponMotion = builder.Layers( gait ).AddLayer( upper, new() { BoneMask = builder.BoneMask( "MALE01 spine1" ) } );
			movement = builder.Blend( motion, weaponMotion, holdWeight );
		}
		if ( gestures.Length > 0 || canTalk || personStuns || markClip is not null )
		{
			var states = builder.StateMachine();
			if ( kneeling is not null )
			{
				var posture = builder.StateMachine();
				var upright = posture.AddState( movement );
				var knees = posture.AddState( builder.Clip( kneeling, new() { Looping = true, SampleRootMotion = false } ) );
				var blend = new GraphBuilder.TransitionSettings { Duration = 0.25f };
				posture.AddTransition( upright, knees, begging, blend );
				posture.AddTransition( knees, upright, builder.Not( begging ), blend );
				movement = posture.Build();
			}
			if ( canCall && FindClip( "s_load_sh" ) is { } drawPhone && FindClip( "s_idle_cellon2" ) is { } answer && FindClip( "s_idle_cell" ) is { } phone && FindClip( "s_idle_cellout" ) is { } hangup )
			{
				var call = builder.StateMachine();
				var drawPose = builder.Clip( drawPhone, new() { Speed = 2, Looping = false, SampleRootMotion = false } );
				var poses = new GraphBuilder.Node[] { movement,
					builder.Layers( motion ).AddLayer( drawPose, new() { BoneMask = builder.BoneMask( "MALE01 spine1" ) } ),
					builder.Clip( answer, new() { Speed = 1.1f, SampleRootMotion = false } ),
					builder.Clip( phone, new() { Speed = 0.8f, Looping = true, SampleRootMotion = false } ),
					builder.Clip( hangup, new() { SampleRootMotion = false } ) };
				var stages = System.Array.ConvertAll( poses, pose => call.AddState( pose ) );
				for ( int i = 0; i < stages.Length; i++ )
				{
					var enter = call.CreateTransition( stages[i], new() { Duration = 0.2f } );
					var route = new GraphBuilder.StateMachineBuilder.TransitionRouteSettings { Condition = builder.Compare( phonePhase, GraphBuilder.FloatComparison.NearEqual, i, 0.01f ), CanBeForced = true };
					for ( int j = 0; j < stages.Length; j++ )
						if ( i != j ) call.AddTransition( stages[j], stages[i], enter, route );
				}
				movement = call.Build();
			}
			var normal = states.AddState( movement );
			if ( markClip is not null )
			{
				var finished = builder.Compare( markRate, GraphBuilder.FloatComparison.NearEqual, 0, 0.01f );
				var mark = states.AddState( builder.SpeedScale( builder.Clip( markClip, new() { Looping = false, SampleRootMotion = false } ), markRate ) );
				var blend = new GraphBuilder.TransitionSettings { Duration = 0.2f };
				states.AddTransition( normal, mark, builder.Not( finished ), blend );
				states.AddTransition( mark, normal, finished, blend );
				if ( canRest && FindClip( "cover" ) is { } cover )
				{
					var bury = states.AddState( builder.Clip( cover, new() { Looping = false, SampleRootMotion = false } ) );
					states.AddTransition( mark, bury, states.Completed( mark ), blend );
					states.AddTransition( bury, normal, finished, blend );
				}
			}
			List<(GraphBuilder.StateMachineBuilder.State Pose, GraphBuilder.Node Trigger)> raptorActions = null;
			foreach ( var (gesture, trigger) in gestureTriggers )
			{
				bool kick = gesture == "body_kick";
				var gestureClip = kick ? FindBodyKick( Host, path, coreAnimation, extraAnimation, linkedAnimations ) : FindClip( gesture );
				if ( gestureClip is null ) continue;
				var gesturePose = states.AddState( builder.Clip( gestureClip, new() { SampleRootMotion = false, Looping = false, Speed = kick ? BodyKickSpeed : gesture is "raptor_roar" or "raptor_bite" ? MountedPawn.RaptorGestureSpeed : gesture == "raptor_pounce" ? MountedPawn.RaptorPounceSpeed : SwipeSpeed( gesture, fastSwipe ) } ) );
				if ( gesture is "raptor_roar" or "raptor_jump" or "raptor_pounce" or "raptor_bite" )
				{
					raptorActions ??= [];
					var blend = new GraphBuilder.TransitionSettings { Duration = 0.2f };
					foreach ( var action in raptorActions )
					{
						states.AddTransition( action.Pose, gesturePose, trigger, blend );
						states.AddTransition( gesturePose, action.Pose, action.Trigger, blend );
					}
					raptorActions.Add( (gesturePose, trigger) );
				}
				states.AddTransition( normal, gesturePose, trigger, new GraphBuilder.TransitionSettings { Duration = kick ? 0.15f : gesture == "s_flames" ? 0.3f : 0.2f } );
				var end = gesture == "s_block" ? builder.Not( trigger ) : IsReply( gesture ) ? builder.Or( gestureEnd, talkEnd ) : gestureEnd;
				states.AddTransition( gesturePose, normal, end, new GraphBuilder.TransitionSettings { Duration = 0.1f } );
				if ( gesture != "s_block" ) states.AddTransition( gesturePose, normal, states.Completed( gesturePose ), new GraphBuilder.TransitionSettings { Duration = MountedPawn.GestureFade } );
			}
			if ( canTalk && FindClip( "s_gesture1" ) is { } first && FindClip( "s_gesture2" ) is { } second && FindClip( "s_gesture3" ) is { } third )
			{
				var blend = new GraphBuilder.TransitionSettings { Duration = 0.1f };
				var speaking = new List<(GraphBuilder.StateMachineBuilder.State State, GraphBuilder.Node Trigger)>();
				foreach ( var clip in new[] { first, second, third } )
				{
					var selected = builder.And( talk, builder.Compare( talkStyle, GraphBuilder.FloatComparison.NearEqual, speaking.Count, 0.01f ) );
					var gestureClip = builder.Clip( clip, new() { SampleRootMotion = false, Looping = false, ResetTime = selected } );
					speaking.Add( (states.AddState( builder.SpeedScale( gestureClip, talkRate ) ), selected) );
				}
				if ( kissClip is not null )
					speaking.Add( (states.AddState( builder.Clip( kissClip, new() { SampleRootMotion = false, Looping = false, ResetTime = kissTrigger } ) ), kissTrigger) );
				foreach ( var (state, selected) in speaking )
				{
					var enter = states.CreateTransition( state, blend );
					var route = new GraphBuilder.StateMachineBuilder.TransitionRouteSettings { Condition = selected, CanBeForced = true };
					states.AddTransition( normal, state, enter, route );
					foreach ( var (other, _) in speaking )
						if ( other != state ) states.AddTransition( other, state, enter, route );
					states.AddTransition( state, normal, talkEnd, blend );
					states.AddTransition( state, normal, states.Completed( state ), blend );
				}
			}
			GraphBuilder.StateMachineBuilder.State? ThreeStagePose( string prefix, GraphBuilder.Node active, string loopName, GraphBuilder.StateMachineBuilder.State? lieDown = null )
			{
				if ( FindClip( $"{prefix}_in" ) is not { } down || FindClip( loopName ) is not { } lying || FindClip( $"{prefix}_out" ) is not { } up ) return null;
				var enter = states.AddState( builder.Clip( down, new() { Looping = false, SampleRootMotion = false } ) );
				var loop = states.AddState( builder.Clip( lying, new() { Looping = true, SampleRootMotion = false } ) );
				var exit = states.AddState( builder.Clip( up, new() { Looping = false, SampleRootMotion = false } ) );
				var blend = new GraphBuilder.TransitionSettings { Duration = 0.2f };
				var stand = builder.Not( active );
				states.AddTransition( normal, enter, active, blend );
				if ( lieDown is { } lay )
				{
					states.AddTransition( enter, lay, resting, blend );
					states.AddTransition( loop, lay, resting, blend );
				}
				states.AddTransition( enter, exit, stand, blend );
				states.AddTransition( enter, loop, states.Completed( enter ), blend );
				states.AddTransition( loop, exit, stand, blend );
				states.AddTransition( exit, normal, states.Completed( exit ), blend );
				return enter;
			}
			if ( canStunCow ) ThreeStagePose( "stun", stunnedCow, "stun_loop" );
			if ( canRest || dogBite )
			{
				var lieDown = ThreeStagePose( "lay", resting, "lay_on" );
				if ( canRest )
				{
					ThreeStagePose( "sit", sitting, "sit_on", lieDown );
					ThreeStagePose( "lay", catnip, "cheech" );
				}
			}
			if ( personStuns ) ThreeStagePose( "pl_blindreaction", flashStunned, "pl_blindreaction_loop" );
			movement = states.Build();
		}
		if ( protest is not null )
			movement = builder.Blend( movement, builder.Clip( protest, new() { SampleRootMotion = false, Looping = true } ), protesting );
		if ( canGlance )
		{
			var glance = builder.StateMachine();
			var off = glance.AddOffState();
			var poses = builder.BlendSpace( glanceDirection, looping: false );
			GraphBuilder.Node HeadTurn( Clip clip ) => builder.Clip( clip, new() { SampleRootMotion = false, Looping = false } );
			poses.Add( 0, HeadTurn( right ) ).Add( 1, HeadTurn( left ) ).Add( 2, HeadTurn( down ) );
			var active = glance.AddState( builder.SpeedScale( poses, glanceRate ) );
			glance.AddTransition( off, active, glanceTrigger, new GraphBuilder.TransitionSettings { Duration = 0.2f } );
			glance.AddTransition( active, off, builder.Or( glance.Completed( active ), talkEnd ), new GraphBuilder.TransitionSettings { Duration = 0.2f } );
			movement = builder.Layers( movement ).AddLayer( glance, new() { BoneMask = builder.BoneMask( "MALE01 head" ),
				Weight = glanceWeight, IgnoreEvents = true } );
		}
		if ( recoilClips.Length > 0 )
		{
			var recoil = builder.StateMachine();
			var off = recoil.AddOffState();
			var blend = new GraphBuilder.TransitionSettings { Duration = 0.2f };
			var states = recoilClips.Where( hit => hit.clip is not null ).Select( hit => (
				state: recoil.AddState( builder.Clip( hit.clip, new() { Looping = false, SampleRootMotion = false, ResetTime = hit.trigger } ) ), hit.trigger ) ).ToArray();
			foreach ( var hit in states )
			{
				recoil.AddTransition( off, hit.state, hit.trigger, blend );
				foreach ( var other in states )
					if ( other.state != hit.state ) recoil.AddTransition( other.state, hit.state, hit.trigger, blend );
				recoil.AddTransition( hit.state, off, recoil.Completed( hit.state ), blend );
			}
			movement = builder.Layers( movement ).AddLayer( recoil, new() { BoneMask = builder.BoneMask( "MALE01 spine1" ),
				Weight = builder.Constant( 0.5f ), IgnoreEvents = true } );
		}
		if ( fallName is not null )
		{
			var gait = builder.StateMachine();
			var ground = gait.AddState( movement );
			var inAir = gait.AddState( builder.Clip( LoadClip( fallName ), new() { Looping = true, SampleRootMotion = false } ) );
			var blend = new GraphBuilder.TransitionSettings { Duration = 0.1f };
			gait.AddTransition( ground, inAir, airborne, blend );
			gait.AddTransition( inAir, ground, builder.Not( airborne ), blend );
			movement = gait.Build();
		}
		if ( !hasHits ) return Build( movement );

		GraphBuilder.Node Sample( string name ) => builder.TimeControlledClip( LoadClip( name ), builder.Constant( 0f ), new() { SampleRootMotion = false } );
		GraphBuilder.Node reaction = Sample( names[0] );
		if ( names.Length > 1 )
		{
			var hits = builder.BlendSpace( direction, looping: false ).Add( 0, reaction );
			for ( int i = 1; i < names.Length; i++ ) hits.Add( i, Sample( names[i] ) );
			reaction = hits;
		}
		var pose = builder.Layers( movement ).AddLayer( reaction, new() { BoneMask = humanHits ? builder.BoneMask( "MALE01 spine2" ) : default,
			Weight = weight, IgnoreEvents = true } );
		if ( !dogBite ) return Build( pose );
		var machine = builder.StateMachine();
		var moving = machine.AddState( pose );
		void DogAction( string clip, float rate, GraphBuilder.Node trigger, float blend )
		{
			var action = machine.AddState( builder.Clip( LoadClip( clip ), new() { Speed = rate, SampleRootMotion = false, Looping = false } ) );
			machine.AddTransition( moving, action, trigger, new GraphBuilder.TransitionSettings { Duration = blend } );
			machine.AddTransition( action, moving, machine.Completed( action ), new GraphBuilder.TransitionSettings { Duration = 0.1f } );
		}
		DogAction( "pounce", 1, pickupTrigger, 0.2f );
		DogAction( "pounce", 3, catchTrigger, 0.1f );
		DogAction( "pounce", 2, jumpTrigger, 0.2f );
		DogAction( "pounce", pounceRate, pounceTrigger, 0.2f );
		DogAction( "bark", 1, barkTrigger, 0.3f );
		DogAction( "attack", 1.5f, biteTrigger, 0.2f );
		return Build( machine.Build() );

		Graph Build( GraphBuilder.Node output )
		{
			if ( woundedFall is not null )
			{
				var posture = builder.StateMachine();
				var upright = posture.AddState( output );
				var drop = posture.AddState( builder.Clip( woundedFall, new() { Speed = ForwardFallRate, Looping = false, SampleRootMotion = false } ) );
				var prone = posture.AddState( builder.Clip( crawl, new() { Looping = true, SampleRootMotion = false } ) );
				var transition = new GraphBuilder.TransitionSettings { Duration = 0.25f };
				posture.AddTransition( upright, drop, crawling, transition );
				posture.AddTransition( drop, prone, posture.Completed( drop ), transition );
				posture.AddTransition( drop, upright, builder.Not( crawling ), transition );
				posture.AddTransition( prone, upright, builder.Not( crawling ), transition );
				AddProneReaction( proneBegging, proneBeg );
				AddProneReaction( proneCowering, proneCower );
				void AddProneReaction( GraphBuilder.Node active, Clip clip )
				{
					if ( clip is null ) return;
					var state = posture.AddState( builder.Clip( clip, new() { Looping = true, SampleRootMotion = false } ) );
					posture.AddTransition( prone, state, active, new GraphBuilder.TransitionSettings { Duration = 0.5f } );
					posture.AddTransition( state, upright, builder.Not( crawling ), transition );
					posture.AddTransition( state, prone, builder.Not( active ), transition );
				}
				output = posture.Build();
			}
			if ( shockClip is null ) return Finish( output );
			var shock = builder.StateMachine();
			var normal = shock.AddState( output );
			var shake = shock.AddState( builder.Clip( shockClip, new() { Speed = personStuns ? PersonShockRate : 10, Looping = true, SampleRootMotion = false } ) );
			var blend = new GraphBuilder.TransitionSettings { Duration = 0.15f };
			shock.AddTransition( normal, shake, shocked, blend );
			shock.AddTransition( shake, normal, builder.Not( shocked ), blend );
			var standing = shock.Build();
			if ( cower is null )
				return Finish( standing );

			var falling = builder.Compare( cowerRate, GraphBuilder.FloatComparison.LessThan, 0 );
			var cowering = builder.Compare( cowerRate, GraphBuilder.FloatComparison.GreaterThan, 0 );
			var recovery = builder.StateMachine();
			var up = recovery.AddState( standing );
			var down = recovery.AddState( builder.Clip( fall, new() { Speed = ForwardFallRate, Looping = false, SampleRootMotion = false } ) );
			var curled = recovery.AddState( builder.SpeedScale( builder.Clip( cower, new() { Looping = true, SampleRootMotion = false } ), cowerRate ) );
			recovery.AddTransition( up, down, falling, new GraphBuilder.TransitionSettings { Duration = 0.3f } );
			recovery.AddTransition( down, curled, cowering, new GraphBuilder.TransitionSettings { Duration = 0.5f } );
			recovery.AddTransition( up, curled, cowering, blend );
			var standingAgain = builder.Compare( cowerRate, GraphBuilder.FloatComparison.NearEqual, 0, 0.01f );
			recovery.AddTransition( down, up, standingAgain, blend );
			recovery.AddTransition( curled, up, standingAgain, blend );
			return Finish( recovery.Build() );
		}

		Graph Finish( GraphBuilder.Node output )
		{
			foreach ( var (name, enabled) in cuts )
				output = builder.Scale( output, builder.BoneMask( name ), enabled );
			return builder.Create( output, Path );
		}

		Clip FindClip( string name ) => FindClipPath( Host, path, name, coreAnimation, extraAnimation, linkedAnimations ) is { } clipPath ? Clip.Load( clipPath ) : null;

		Clip LoadClip( string name )
		{
			var set = coreAnimation is null || Host.HasSequence( path, name ) ? "" : $"{coreAnimation}/";
			return Clip.Load( $"{path}/{set}{name}.anim" );
		}
	}

	static bool IsReply( string gesture ) => gesture is "s_angry" or "s_midfinger";

	internal const float BodyKickSpeed = 1.5f;
	internal static Clip FindBodyKick( GameMount mount, string model, string core, string extra, string[] linked )
	{
		var path = FindClipPath( mount, model, "pl_s_rodney", core, extra, linked ) ?? FindClipPath( mount, model, "s_rodney", core, extra, linked );
		return path is null ? null : Clip.Load( path );
	}

	internal const float ForwardFallRate = 3;
	internal const float PersonShockRate = 1.5f;

	internal static string FindShockClipPath( GameMount mount, string model, string core, string extra, string[] linked ) =>
		FindClipPath( mount, model, "pl_s_shock", core, extra, linked ) ?? FindClipPath( mount, model, "s_shock", core, extra, linked );

	internal static float SwipeSpeed( string name, bool fastSwipe ) => fastSwipe && name is ("z_swipeleft" or "z_swiperight" or "z_spit") ? 1.5f : 1;

	internal static string FindClipPath( GameMount mount, string model, string name, string core, string extra, string[] linked )
	{
		if ( mount.HasSequence( model, name ) ) return $"{model}/{name}.anim";
		if ( core is not null && mount.HasSequence( model, name, core ) ) return $"{model}/{core}/{name}.anim";
		if ( extra is not null && mount.HasSequence( model, name, extra ) ) return $"{model}/{extra}/{name}.anim";
		if ( linked is not null )
			foreach ( var set in linked )
				if ( set is not null && mount.HasSequence( model, name, set ) ) return $"{model}/{set}/{name}.anim";
		return null;
	}
}
