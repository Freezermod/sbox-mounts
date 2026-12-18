using System;
using Sandbox.Engine.Resources;

namespace Source1.Portal2;

partial class CoopRobot
{
	internal const string Idle = "noGun_standing_idle";
	const string Run = "noGun_run", Crouch = "noGun_crouch_idle", CrouchWalk = "noGun_crouchWalk";
	const string Jump = "noGun_standing_jump", Float = "noGun_jump_float", AirWalk = "noGun_airwalk", Land = "noGun_jump_land";
	const string Wave = "taunt_noGun_small_wave", Laugh = "taunt_laugh", Shrug = "taunt_shrug";

	static readonly (string, bool)[] Clips = [(Idle, true), (Run, true), (Crouch, true), (CrouchWalk, true),
		(Jump, false), (Float, true), (AirWalk, true), (Land, false), (Wave, false), (Laugh, false), (Shrug, false)];
	// The taunts only supply motion while their authored layer has weight.
	static readonly Dictionary<string, string> TauntStances = new() { [Wave] = Idle, [Laugh] = Idle, [Shrug] = Idle };
	readonly AnimationPlayer player = new() { UseBlendGrids = true, SequenceStances = TauntStances };
	string gesture;

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void ShowGesture( Reaction reaction ) => gesture = reaction switch
	{
		Reaction.Hello => Wave, Reaction.Amused => Laugh, Reaction.Puzzled => Shrug, _ => null
	};

	bool wasAirborne;
	float bodyYaw, bodyPitch;

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( !IsValid ) return;
		if ( Networking.IsHost ) UpdateSocial();
		if ( Application.IsDedicatedServer || !Renderer.IsValid() || !Renderer.SceneModel.IsValid() ) return;
		var ready = player.Ensure( Renderer, Clips, Idle );
		player.HideWhilePreparing( Renderer.GameObject );
		if ( !ready ) return;

		var sequence = ModelSequences.Of( Renderer.Model );
		var velocity = WorldRotation.Inverse * Animation.MoveVelocity.WithZ( 0 );
		var speed = velocity.Length;
		bool airborne = Animation.Traversal == NavMeshLinkType.Jump || !Animation.IsGrounded && MathF.Abs( Animation.MoveVelocity.z ) > 10;
		bool moving = speed > 3;
		var clip = SelectClip();
		float rate = 1;
		if ( clip is Run or CrouchWalk )
		{
			// The centre of the retail 3x3 grid stands still. Its perimeter holds the eight strides.
			float edge = MathF.Max( MathF.Abs( velocity.x ), MathF.Abs( velocity.y ) );
			float x = velocity.x / edge, y = -velocity.y / edge;
			player.SetPoseParameter( "move_x", x );
			player.SetPoseParameter( "move_y", y );
			// Rows run forward to backward, columns right to left in the authored grid.
			var strides = sequence.Get( clip ).BlendGridSpeeds;
			if ( strides is { Length: 9 } )
			{
				float row = 1 - x, col = 1 + y;
				int r = Math.Min( (int)row, 1 ), c = Math.Min( (int)col, 1 );
				float a = MathX.Lerp( strides[r * 3 + c], strides[r * 3 + c + 1], col - c );
				float b = MathX.Lerp( strides[r * 3 + c + 3], strides[r * 3 + c + 4], col - c );
				float groundSpeed = MathX.Lerp( a, b, row - r );
				if ( groundSpeed > 0 ) rate = speed / groundSpeed;
			}
		}

		var target = Attention.IsValid() ? Attention : Leader;
		var look = target.IsValid() ? WorldRotation.Inverse * (target.GetBounds().Center - EyePosition) : Vector3.Forward;
		var aim = Rotation.LookAt( look ).Angles();
		float blend = Math.Clamp( Time.Delta * 6, 0, 1 );
		bodyYaw = MathX.Lerp( bodyYaw, Angles.NormalizeAngle( aim.yaw ), blend );
		bodyPitch = MathX.Lerp( bodyPitch, Angles.NormalizeAngle( aim.pitch ), blend );
		player.SetPoseParameter( "body_yaw", bodyYaw );
		player.SetPoseParameter( "body_pitch", bodyPitch );
		player.Play( clip, rate, blend: true );
		player.Tick();
		wasAirborne = airborne;


		string SelectClip()
		{
			if ( airborne || moving || Animation.Crouch > 0.5f ) gesture = null;
			if ( airborne )
			{
				if ( !wasAirborne || player.Current == Jump && !player.Finished ) return Jump;
				return !moving && sequence.Get( Float ) is not null ? Float : AirWalk;
			}
			if ( wasAirborne || player.Current == Land && !player.Finished ) return Land;
			if ( Animation.Crouch > 0.5f ) return moving ? CrouchWalk : Crouch;
			if ( moving ) return Run;
			if ( gesture is not null )
			{
				if ( player.Current != gesture || !player.Finished ) return gesture;
				gesture = null;
			}
			return Idle;
		}
	}
}
