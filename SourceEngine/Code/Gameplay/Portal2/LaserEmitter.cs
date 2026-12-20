using Source1.Portal;

namespace Source1.Portal2;

[Title( "Thermal Discouragement Beam" )]
public sealed class LaserEmitter : Device
{
	[Sync( SyncFlags.FromHost )] public bool Powered { get; private set; } = true;
	protected override IPressable.Tooltip Prompt => new( Powered ? "Disable laser" : "Enable laser", "power_settings_new", null );
	protected override void Use() => Powered = !Powered;

	readonly List<LineRenderer> _beams = [];
	readonly List<ReflectionCube> _path = [];
	LaserCatcher _receiver;
	SoundHandle _hum;
	TimeUntil _nextBurn;

	protected override void OnUpdate()
	{
		if ( !Powered || GetComponent<SkinnedModelRenderer>()?.GetAttachment( "laser_attachment", false ) is not { } origin )
		{
			Stop();
			return;
		}

		if ( !Application.IsDedicatedServer )
			_hum ??= GameObject.PlaySound( Sounds.Sound( "Laser.BeamLoop", Mount ) );

		_path.Clear();
		var source = GameObject;
		var start = WorldTransform.PointToWorld( origin.Position );
		var direction = WorldRotation.Forward;
		while ( true )
		{
			var trace = Scene.Trace.Ray( start, start + direction * 8192 ).IgnoreGameObjectHierarchy( source )
				.WithoutTags( "trigger" ).Run();
			DrawBeam( _path.Count, start, trace.EndPosition );

			var target = trace.GameObject;
			var cube = target?.GetComponentInParent<ReflectionCube>();
			// A pair of cubes can point back at one another.
			if ( !cube.IsValid() || _path.Contains( cube ) )
			{
				if ( Networking.IsHost )
				{
					SetReceiver( target?.GetComponentInParent<LaserCatcher>() );
					if ( _nextBurn <= 0 && target?.GetComponentInParent<IDamageable>() is { } victim )
					{
						_nextBurn = 0.1f;
						var hit = new DamageInfo( 1, GameObject, GameObject ) { Origin = start, Position = trace.EndPosition };
						hit.Tags.Add( "burn" );
						victim.OnDamage( hit );
					}
				}
				break;
			}

			_path.Add( cube );
			source = cube.GameObject;
			start = cube.Focus;
			direction = cube.WorldRotation.Forward;
		}
		HideBeams( _path.Count + 1 );
	}

	void DrawBeam( int index, Vector3 start, Vector3 end )
	{
		if ( Application.IsDedicatedServer ) return;
		if ( index == _beams.Count ) _beams.Add( MountedEffects.AddBeam( GameObject, "effects/laser1", Mount ) );
		MountedEffects.SetBeam( _beams[index], start, end, 4, 255, Color.Red );
	}

	void HideBeams( int first )
	{
		for ( var i = first; i < _beams.Count; i++ )
			if ( _beams[i].IsValid() ) _beams[i].Enabled = false;
	}

	void SetReceiver( LaserCatcher receiver )
	{
		if ( receiver == _receiver ) return;
		if ( _receiver.IsValid() ) _receiver.Disconnect();
		_receiver = receiver;
		if ( _receiver.IsValid() ) _receiver.Connect();
	}

	void Stop()
	{
		_hum?.Stop();
		_hum = null;
		SetReceiver( null );
		HideBeams( 0 );
	}

	protected override void OnDisabled() => Stop();
}
