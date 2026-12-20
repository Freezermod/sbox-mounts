namespace Source1.Tf2;

public sealed partial class Character
{
	[Property] public string PlayerClass { get; set; }
	[Property] public string VoicePrefix { get; set; }
	[Property] public bool Worker { get; set; }

	TimeUntil _nextPain, _panicEnds;

	/// <summary>Use the TF impact at the actual contact point, leaving props and world surfaces to Sandbox.</summary>
	internal static bool TryImpact( in BaseCombatWeapon.ShotEffect shot, Vector3 direction, float damage )
	{
		if ( !shot.Hit || !shot.HitObject.IsValid() ) return false;
		var target = shot.HitObject;
		var npc = target.GetComponentInParent<Character>();
		var point = shot.HitPosition;
		var pose = new Transform( point, Rotation.LookAt( -direction ) );
		if ( npc.IsValid() && (npc.Worker || !string.IsNullOrEmpty( npc.VoicePrefix )) )
		{
			MountedEffects.Spawn( damage < 50 ? "bot_impact_light" : "bot_impact_heavy", pose, "tf2" );
			return true;
		}
		if ( npc?.PlayerClass is null && !target.GetComponentInParent<PlayerController>().IsValid() ) return false;
		if ( SourceWaterMap.IsUnderwater( target.Scene, point ) )
		{
			MountedEffects.Spawn( "water_blood_impact_red_01", pose, "tf2" );
			return true;
		}

		MountedEffects.Spawn( "blood_impact_red_01", pose, "tf2" );
		if ( target.Scene.Camera is { } camera )
		{
			var distance = camera.WorldPosition.Distance( point );
			var spray = -direction;
			// Push a head-on spray to the side so it reads against the silhouette.
			if ( System.MathF.Abs( spray.Dot( camera.WorldRotation.Forward ) ) > 0.5f )
			{
				var right = camera.WorldRotation.Right;
				var side = distance < 512 ? Game.Random.Float( -1, 1 ) : spray.Dot( right );
				spray += right * System.MathF.CopySign( Game.Random.Float( 0.5f, 1.5f ) + distance / 2048, side );
			}
			MountedEffects.Spawn( distance < 400 ? "blood_spray_red_01" : "blood_spray_red_01_far", new Transform( point, Rotation.LookAt( spray ) ), "tf2" );
		}
		return true;
	}

	protected override void PlayPainSound( Component.IDamageable.DamageEvent damage )
	{
		if ( Worker )
		{
			bool enteringPanic = _panicEnds <= 0;
			_panicEnds = 5;
			if ( enteringPanic || _nextPain <= 0 )
			{
				PlayCreatureSound( "Robot.Pain" );
				_nextPain = enteringPanic ? 3 : Game.Random.Float( 1.5f, 2 );
			}
			return;
		}

		if ( PlayerClass is null || _nextPain > 0 ) return;
		var tags = damage.DamageInfo.Tags;
		if ( tags.Has( "fall" ) ) { PlayCreatureSound( $"{PlayerClass}.{VoicePrefix}Death" ); return; }
		if ( tags.Has( "drown" ) ) { PlayCreatureSound( "TFPlayer.Drown" ); return; }
		if ( tags.IsEmpty || tags.Has( "generic" ) || tags.Has( "burn" ) || tags.Has( "fire" ) ) return;

		var pain = PainResponse( "tlk_player_pain" );
		if ( pain is null ) return;
		_nextPain = (Sandbox.Mounting.Directory.Get( "tf2" ) as SourceGameMount)?.SceneDuration( pain.Scene ) ?? 0;

		// The attacker hears a separate performance of the same hit.
		var player = damage.Instigator?.GetComponentInParent<PlayerController>();
		if ( player.IsValid() && PainResponse( "tlk_player_attacker_pain" ) is { } severe )
		{
			var owner = player.Network.Owner ?? Connection.Host;
			using ( Rpc.FilterInclude( owner ) ) PlayResponse( VoiceEvent( severe.Sound ), severe.Scene );
			using ( Rpc.FilterExclude( owner ) ) PlayResponse( VoiceEvent( pain.Sound ), pain.Scene );
		}
		else PlayResponse( VoiceEvent( pain.Sound ), pain.Scene );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void PlayResponse( string voice, string scene )
	{
		if ( Application.IsHeadless || Sounds.Sound( voice, "tf2" ) is not { } sound ) return;
		SentencePlayer.PlayResponse( this, sound, scene );
	}

	Response PainResponse( string concept )
	{
		if ( !Source1.Speech.Rules( "tf2" ).TryGetValue( concept, out var rules ) ) return null;
		var rule = rules.FirstOrDefault( r => r.Criteria.GetValueOrDefault( "playerclass" ) == PlayerClass.ToLowerInvariant()
			&& r.Criteria.Keys.All( key => key is "playerclass" or "isdominating" ) );
		return rule?.Responses is { Length: > 0 } lines ? lines[Game.Random.Next( lines.Length )] : null;
	}

	string VoiceEvent( string name ) => string.IsNullOrEmpty( VoicePrefix ) ? name : name.Insert( name.IndexOf( '.' ) + 1, VoicePrefix );
}
