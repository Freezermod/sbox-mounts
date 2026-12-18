using System;
using Sandbox.Npcs;
using Sandbox.Npcs.Schedules;
using Sandbox.Npcs.Tasks;
using Sandbox.Engine.Resources;

namespace Source1.Css;

[Title( "CS:S Hostage" )]
public sealed partial class Hostage : BaseNpc, Component.IPressable, Component.ICollisionListener
{
	const string StrideLayer = "stride";
	static int _nextModel;
	[Sync( SyncFlags.FromHost )] public GameObject Leader { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool Rescued { get; private set; }
	TimeUntil _reuse;
	TimeUntil _doorUse;
	TimeUntil _disappear;
	readonly AnimationPlayer _player = new() { UseBlendGrids = true };
	Model _model;
	string _queue, _idle, _walk, _run, _cover, _duckWalk, _hop;
	(string, bool)[] _choices;

	protected override void OnStart()
	{
		base.OnStart();
		_face = GetComponent<ActorFace>();
		if ( !Networking.IsHost ) return;
		if ( _face.IsValid() ) _face.MaxBlinkInterval = 4;
		GetComponent<Rigidbody>().CollisionUpdateEventsEnabled = true;
		Renderer.GetComponent<MountedModel>().SpawnModel = $"models/characters/hostage_{1 + (uint)_nextModel++ % 4:00}.mdl";
	}

	protected override BaseSchedule SelectSchedule()
	{
		if ( !Rescued && Leader.IsValid() && WorldPosition.Distance( Leader.WorldPosition ) > 150 )
			return GetSchedule<EscortSchedule>();
		return GetSchedule<IdleSchedule>();
	}

	sealed class EscortSchedule : BaseSchedule
	{
		TimeUntil _checkRoute;

		protected override void OnStart()
		{
			var leader = ((Hostage)Npc).Leader;
			Npc.Animation.SetLookTarget( leader );
			AddTask( new MoveToTask( leader, 125 ) );
		}
		protected override bool ShouldCancel()
		{
			if ( _checkRoute > 0 ) return false;
			_checkRoute = 0.5f;
			var points = Npc.GetComponent<NavMeshAgent>()?.GetPath().Points;
			if ( points is null ) return false;

			float distance = 0;
			for ( var i = 1; i < points.Count; i++ )
				distance += points[i - 1].Position.Distance( points[i].Position );
			return distance > 4000;
		}

		protected override void OnCancelled() => ((Hostage)Npc).Leader = null;
		protected override void OnEnd() => Npc.Animation.ClearLookTarget();
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();

		if ( !IsValid ) return;

		if ( Networking.IsHost )
		{
			if ( Rescued && _disappear <= 0 ) { GameObject.Destroy(); return; }
			if ( Leader.IsValid() && (!IsLiveTarget( Leader ) || WorldPosition.Distance( Leader.WorldPosition ) > 2000) )
			{
				Leader = null;
				EndCurrentSchedule();
			}
		}
		if ( Renderer?.Model is not { } model || !Renderer.SceneModel.IsValid() ) return;
		if ( Rescued && !Application.IsDedicatedServer )
			Renderer.Tint = Renderer.Tint.WithAlpha( MathF.Max( 0, Renderer.Tint.a - 2f / 255 ) );

		if ( model != _model )
		{
			_model = model;
			InitializeGaze( model );
			var seq = ModelSequences.Of( model );
			_queue = seq.PickActivity( "ACT_BUSY_QUEUE", GameObject.Id.GetHashCode() );
			_idle = seq.FindActivity( "ACT_IDLE" );
			_walk = seq.FindActivity( "ACT_WALK" );
			_run = seq.FindActivity( "ACT_RUN" );
			_cover = seq.FindActivity( "ACT_COVER_LOW" );
			_duckWalk = seq.FindActivity( "ACT_RUN_CROUCH" );
			_hop = seq.FindActivity( "ACT_HOP" );
			_player.OverlayLayers = new Dictionary<string, IReadOnlyList<string>> { [StrideLayer] = [_idle, _cover] };
			_choices = [(_queue, true), (_idle, true), (_walk, true), (_run, true), (_cover, true), (_duckWalk, true), (_hop, false)];
		}
		if ( !_player.Ensure( Renderer, _choices, _queue ) ) return;
		var speed = Animation.MoveVelocity.WithZ( 0 ).Length;
		var clip = Animation.Traversal == NavMeshLinkType.Jump && _hop is not null ? _hop
			: Animation.Crouch > 0.5f ? (speed > 0.5f ? _duckWalk : _cover)
			: speed > 175 ? _run : speed > 0.5f ? _walk : Leader.IsValid() ? _idle : _queue;
		UpdateGaze();
		_player.SetMoveYaw( Animation.MoveVelocity, WorldRotation );
		_player.Play( clip ?? _idle );
		var topSpeed = clip == _walk ? 100 : clip == _run ? 250 : clip == _duckWalk ? 85 : 0;
		if ( topSpeed > 0 && speed < topSpeed )
			_player.PlayOverlay( StrideLayer, clip == _duckWalk ? _cover : _idle, loop: true, fade: false, weight: 1 - speed / topSpeed );
		else
			_player.StopOverlay( StrideLayer );
		_player.Tick();
	}

	void ICollisionListener.OnCollisionStart( Collision collision ) => TouchDoor( collision );
	void ICollisionListener.OnCollisionUpdate( Collision collision ) => TouchDoor( collision );

	void TouchDoor( Collision collision )
	{
		if ( !Networking.IsHost || _doorUse > 0 || collision.Other.GameObject.GetComponentInParent<BrushDoor>() is not { } door ) return;
		_doorUse = 3f;
		door.UseByNpc( GameObject );
	}

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) => Npcs.FollowTooltip( !Rescued, Leader );
	bool IPressable.CanPress( IPressable.Event e ) => !Rescued;
	bool IPressable.Press( IPressable.Event e ) { Use( e.Source.GameObject ); return true; }

	[Rpc.Host]
	private void Use( GameObject source )
	{
		if ( Rescued || Health <= 0 || _reuse > 0 || Npcs.FollowPlayer( source, WorldPosition, 1000 ) is not { } player ) return;
		if ( Leader.IsValid() && Leader != player ) return;
		Leader = Leader == player ? null : player;
		EndCurrentSchedule();
		_reuse = 1f;
		NpcVoice.PlaySoundScript( this, Leader.IsValid() ? "Hostage.StartFollowCT" : "Hostage.StopFollowCT" );
	}

	internal void Rescue()
	{
		if ( !Networking.IsHost || Rescued || Health <= 0 ) return;
		Rescued = true;
		Leader = null;
		_disappear = 3f;
		EndCurrentSchedule();
		foreach ( var collider in GetComponentsInChildren<Collider>() ) collider.Enabled = false;
	}

	protected override void OnDamaging( IDamageable.DamageEvent e )
	{
		base.OnDamaging( e );
		if ( Rescued ) e.Cancelled = true;
	}

	protected override void OnDamaged( IDamageable.DamageEvent e )
	{
		base.OnDamaged( e );
		NpcVoice.PlaySoundScript( this, "Hostage.Pain" );
	}

	protected override void OnDestroy()
	{
		_player.Dispose();
		base.OnDestroy();
	}
}

public sealed class HostageRescueZone : PlayerTrigger
{
	protected override void OccupancyChanged( GameObject actor, bool inside )
	{
		if ( inside ) actor.GetComponentInParent<Hostage>()?.Rescue();
	}
}
