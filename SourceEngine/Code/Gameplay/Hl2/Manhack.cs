using System;

namespace Source1.Hl2;

/// <summary>
/// npc_manhack's blades: one sk_manhack_melee_dmg slice per touch, at most every 0.3 s, a 200 unit/s bounce away from
/// whatever it slices, and a jittery approach. Its sparks: ManhackSparks and NPC_Manhack.Grind where the blades
/// meet a wall or something that does not bleed, g_pEffects->Sparks when clubbed and on death, and a smoke trail
/// once down to half health.
/// </summary>
[Title( "HL2 Manhack" )]
[Category( "Half-Life 2" )]
[Alias( "Source1.Hl2Manhack", "Hl2Manhack" )]
public sealed class Manhack : Component, INpcPart
{
	/// <summary>How far from its centre it cuts, set by eye: the nose of the model, so a hit lands as it touches the body.</summary>
	const float SliceReach = 7;

	/// <summary>How fast a hit knocks it back. The flying layer brakes that over about 70 units, then it comes in again.</summary>
	const float BounceSpeed = 240;
	const float SliceInterval = 0.3f;
	const float GrindInterval = 0.2f;

	/// <summary>Approximation: Source's flight noise comes from its physics controller; this wanders the goal instead.</summary>
	const float Wander = 40;

	/// <summary>The wander while it goes for a target, small enough that it still flies into it.</summary>
	const float AttackWander = 10;

	/// <summary>Hack: nothing spaces flyers, so manhacks steer their goals apart when they come this close to each other.</summary>
	const float Spacing = 40;

	Vector3 _wander;
	Vector3 _wanderGoal;
	Vector3 _apart;
	[Sync( SyncFlags.FromHost )] GameObject Enemy { get; set; }
	[Sync( SyncFlags.FromHost )] bool Packed { get; set; }
	SoundHandle _engine1, _engine2, _blades;
	bool _playing;
	TimeSince _spinUp;
	TimeUntil _nextEngineNoise;
	TimeUntil _nextWaterCheck;
	bool _underwater;
	Vector3 _heading;
	Vector3 _lastPosition;
	GameObject _smoke;
	TimeSince _lastWander;
	TimeSince _lastSlice = 10;
	TimeSince _lastGrind = 10;
	CreatureNpc _npc;

	CreatureNpc Npc => _npc.IsValid() ? _npc : _npc = GetComponent<CreatureNpc>();
	string Mount => MountContent.Of( GameObject );

	/// <summary>Where to steer this frame, added to the creature's flight goal.</summary>
	public Vector3 Offset => _wander + _apart;

	/// <summary>How close to its flight goal it stops while it goes for a target: it flies in until the blades touch.</summary>
	public float AttackStopDistance => 4;

	Sandbox.Npcs.Layers.FlyingLayer Flying => Npc?.Movement as Sandbox.Npcs.Layers.FlyingLayer;

	protected override void OnStart() => _lastPosition = WorldPosition;

	protected override void OnUpdate()
	{
		var npc = Npc;
		if ( Networking.IsHost && npc.IsValid() )
		{
			var packed = npc.PhysicsCarrier?.GetComponent<Sandbox.Npcs.BaseNpc>() is not null;
			if ( Packed && !packed ) Emit( "NPC_Manhack.Unpack" );
			Packed = packed;
		}

		var alive = npc.IsValid() && npc.Health > 0;
		var running = alive && !Packed;
		if ( running && _nextWaterCheck )
		{
			_underwater = SourceWaterMap.IsUnderwater( Scene, WorldPosition );
			_nextWaterCheck = 0.1f;
		}
		if ( !Application.IsDedicatedServer ) UpdateEngine( running );
		if ( npc.IsValid() && npc.Renderer.IsValid() )
		{
			// CNPC_Manhack::SpinBlades shows the blur once its flying engine is up to speed.
			npc.Renderer.SetBodyGroup( "Blade", 0 );
			npc.Renderer.SetBodyGroup( "BladeBlur", running ? 1 : 0 );
		}

		// The ragdoll keeps the original GameObject, so each client must stop its own trail.
		if ( !alive )
		{
			MountedEffects.StopEmission( _smoke );
			_smoke = null;
			return;
		}

		// CNPC_Manhack::OnTakeDamage_Alive's smoke trail below half health.
		if ( !_smoke.IsValid() && npc.Health <= npc.MaxHealth * 0.5f )
			_smoke = SmokeTrail.DamageSmoke( GameObject, Vector3.Zero, Mount );

		if ( IsProxy )
			return;

		Bump();

		// A new spot to drift toward now and then, eased so the flight goal never jumps.
		if ( _lastWander > 0.5f )
		{
			_lastWander = 0;
			_wanderGoal = Vector3.Random * (Enemy.IsValid() ? AttackWander : Wander);
		}
		_wander = _wander.LerpTo( _wanderGoal, Time.Delta * 4 );

		var apart = Vector3.Zero;
		foreach ( var other in Scene.GetAllComponents<Manhack>() )
		{
			if ( other == this ) continue;
			var from = WorldPosition - other.WorldPosition;
			var distance = from.Length;
			if ( distance < Spacing && distance > 0.01f )
				apart += from.Normal * (Spacing - distance);
		}
		_apart = _apart.LerpTo( apart, Time.Delta * 6 );
	}

	void UpdateEngine( bool running )
	{
		if ( running != _playing )
		{
			if ( !running )
			{
				StopEngine();
				return;
			}

			_playing = true;
			_spinUp = 0;
			_engine1 = StartLoop( "NPC_Manhack.EngineSound1", 1 );
			_engine2 = StartLoop( "NPC_Manhack.EngineSound2", 0.85f );
			_blades = StartLoop( "NPC_Manhack.BladeSound", 1 );
		}

		if ( !running ) return;

		var distance = Enemy.IsValid() ? WorldPosition.Distance( Enemy.WorldPosition ) : float.MaxValue;
		var near = distance < 512;
		var pitch1 = _underwater ? 0.85f : near ? 1 + 0.6f * (1 - distance / 512) : 1;
		var pitch2 = _underwater ? 0.9f : near ? 0.85f + 1.05f * (1 - distance / 400) : 0.85f;
		var volume = 0.7f * Math.Clamp( (float)_spinUp / 2, 0, 1 );
		if ( _engine1.IsValid() )
		{
			_engine1.Volume = volume;
			_engine1.Pitch = MathX.Lerp( _engine1.Pitch, pitch1, Time.Delta / (_underwater ? 0.5f : 0.1f) );
		}
		if ( _engine2.IsValid() )
		{
			_engine2.Volume = volume;
			_engine2.Pitch = MathX.Lerp( _engine2.Pitch, pitch2, Time.Delta / (_underwater ? 0.5f : near ? 0.1f : 0.2f) );
		}
		if ( _blades.IsValid() ) _blades.Volume = volume;
	}

	SoundHandle StartLoop( string name, float pitch )
	{
		var handle = GameObject.PlaySound( Sounds.Sound( name, Mount ) );
		if ( handle.IsValid() )
		{
			handle.Volume = 0;
			handle.Pitch = pitch;
		}
		return handle;
	}

	void StopEngine()
	{
		_engine1?.Stop();
		_engine2?.Stop();
		_blades?.Stop();
		_playing = false;
	}

	protected override void OnDisabled() => StopEngine();

	/// <summary>Bounce: a knock the flying layer flies off, instead of moving the manhack ourselves.</summary>
	void Bounce( Vector3 direction )
	{
		if ( Flying is { } flying )
			flying.Velocity = direction * BounceSpeed;
	}

	void Bump()
	{
		var moved = WorldPosition - _lastPosition;
		_lastPosition = WorldPosition;
		if ( Packed || Npc is not { Health: > 0 } ) return;
		var carrier = Npc.PhysicsCarrier;
		if ( !carrier.IsValid() && moved.Length <= 0.01f ) return;
		var hull = CombatNpc.Body( GameObject );
		var velocity = carrier.IsValid() ? GetComponent<Rigidbody>()?.Velocity : Flying?.Velocity;
		var travel = (velocity ?? Vector3.Zero) * Time.Delta;
		var holder = carrier.IsValid() ? carrier.GetComponentInParent<PlayerController>() : null;
		if ( holder.IsValid() && CombatNpc.Body( holder.GameObject ).ClosestPoint( hull.Center ).Distance( hull.Center ) < 30 )
			travel = holder.EyeTransform.Rotation.Forward * 40;
		_heading = travel.IsNearlyZero() ? moved.Normal : travel.Normal;
		var trace = Scene.Trace.Box( BBox.FromPositionAndSize( Vector3.Zero, hull.Size ), hull.Center, hull.Center + travel )
			.IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger", "ragdoll" );
		trace = holder.IsValid() ? trace.IgnoreGameObjectHierarchy( holder.GameObject ) : trace.WithoutTags( "player", "npc" );
		var tr = trace.Run();
		if ( !tr.Hit || !tr.GameObject.IsValid() ) return;

		var victim = holder.IsValid() ? tr.GameObject.GetComponentInParent<Sandbox.Npcs.BaseNpc>() : null;
		if ( holder.IsValid() && (victim.IsValid() || Npcs.IsPlayer( tr.GameObject.Root )) )
		{
			if ( _underwater || tr.GameObject.GetComponentInParent<Manhack>().IsValid() ||
				victim?.GetDisposition( holder.GameObject ) == Sandbox.Npcs.Disposition.Friendly )
				return;

			Npc.Damage( tr.GameObject, hull.Center, tr.EndPosition, DamageTags.Melee, HeldDamage, holder.GameObject, _heading * DamageForce.FromDamage( HeldDamage ) );
			if ( _lastSlice >= SliceInterval )
			{
				_lastSlice = 0;
				Emit( "NPC_Manhack.Slice" );
			}
			return;
		}

		HitProp( tr, hull.Size.x * 0.5f, holder );
		if ( MathF.Abs( WorldRotation.Up.Dot( tr.Normal ) ) >= 0.25f )
			return;

		var direction = SparkDirection( tr.Normal );
		Bounce( tr.Normal );
		_heading = tr.Normal;
		if ( _lastGrind < GrindInterval )
			return;

		_lastGrind = 0;
		Grind( tr.EndPosition, direction );
	}

	static float HeldDamage => MathF.Max( 1, 100 * Time.Delta );

	void HitProp( SceneTraceResult tr, float bladeRadius, PlayerController holder )
	{
		var prop = tr.GameObject.GetComponentInParent<Prop>();
		if ( prop is { Health: > 0 } && !_underwater )
		{
			var damage = Npc.PhysicsCarrier.IsValid() ? HeldDamage : prop.Health;
			var direction = _heading.IsNearlyZero() ? (prop.WorldPosition - WorldPosition).Normal : _heading;
			PropDamage.ApplyHit( prop.GameObject, holder.IsValid() ? holder.GameObject : GameObject, GameObject, tr.EndPosition, tr.EndPosition,
				direction * DamageForce.FromDamage( damage ), damage, [DamageTags.Melee] );
		}
		else if ( tr.GameObject.GetComponentInParent<Rigidbody>() is { MotionEnabled: true } body && !Npcs.IsPlayer( body.GameObject ) )
		{
			var toward = (body.WorldPosition - WorldPosition).Normal;
			var blade = WorldPosition + toward * bladeRadius;
			PropDamage.ApplyImpulseAt( body.GameObject, blade, toward.Cross( Vector3.Up ).Normal * 3000 );
		}
	}

	/// <summary>ManhackSparks' direction: halfway between the surface normal and the flight direction.</summary>
	Vector3 SparkDirection( Vector3 normal )
	{
		var direction = normal + _heading;
		return direction.IsNearlyZero() ? normal : direction.Normal;
	}

	/// <summary>Host: slice the target while touching it, then bounce off.</summary>
	public void Contact( GameObject target )
	{
		Enemy = target;
		if ( !target.IsValid() || !Npc.IsValid() )
			return;

		if ( _nextEngineNoise && WorldPosition.Distance( target.WorldPosition ) < 48 )
		{
			Emit( "NPC_Manhack.EngineNoise" );
			_nextEngineNoise = Game.Random.Float( 3, 10 );
		}

		var center = WorldPosition;
		if ( !Npcs.Touches( GameObject, target, center, SliceReach, out var closest ) )
			return;

		var away = (center - target.GetBounds().Center).WithZ( 0 ).Normal;
		Bounce( away );
		if ( _lastSlice < SliceInterval )
			return;

		// Each hit ends the victim's schedule, so per-frame damage would pin it in place.
		_lastSlice = 0;
		Npc.Damage( target, center, closest, "melee" );

		// Source sparks on anything that does not bleed; here, a hit surface that is not flesh.
		var tr = Scene.Trace.Ray( center, closest + (closest - center).Normal * 8 ).IgnoreGameObjectHierarchy( GameObject ).Run();
		var bleeds = !tr.Hit || tr.GameObject?.Root != target.Root || tr.Surface?.HasTag( "flesh" ) == true;
		if ( bleeds )
			Emit( "NPC_Manhack.Slice" );
		else
			Grind( tr.EndPosition, SparkDirection( tr.Normal ) );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void Emit( string name )
	{
		if ( !Application.IsDedicatedServer && Sounds.Sound( name, Mount ) is { } sound )
			GameObject.PlaySound( sound );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void Grind( Vector3 position, Vector3 direction )
	{
		if ( Sounds.Sound( "NPC_Manhack.Grind", Mount ) is { } sound )
			Sound.Play( sound, position );
		WeaponEffects.SparkFan( position, direction, Mount );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void Sparks( Vector3 position, int magnitude, Vector3 direction ) => WeaponEffects.ElectricSpark( position, magnitude, direction, Mount );

	void INpcPart.OnNpcHurt( Component.IDamageable.DamageEvent damage )
	{
		// CNPC_Manhack::TraceAttack: clubbed, it sparks where it was hit.
		var info = damage.DamageInfo;
		var clubbed = info.Tags.Has( "melee" ) || info.Weapon?.GetComponent<BaseCombatWeapon>() is MeleeWeapon;
		if ( clubbed )
		{
			Emit( "NPC_Manhack.Bat" );
			Sparks( info.Position, 1, (info.Origin - info.Position).Normal );
		}
	}

	void INpcPart.OnNpcDeath( Component.IDamageable.DeathEvent death )
	{
		for ( var i = 0; i < 3; i++ )
			Sparks( WorldPosition + new Vector3( Game.Random.Float( -12, 12 ), Game.Random.Float( -12, 12 ), Game.Random.Float( -12, 12 ) ), 2, Vector3.Zero );
	}
}

/// <summary>
/// npc_cscanner's photo: the eye flash (sprites/blueflare1 at scale 1.4, kRenderGlow) and its TakePhoto sound. A glow sprite draws over
/// the model and keeps the screen size it has at 200 units. BlindFlashTarget whites out the photographed player's screen.
/// </summary>
[Title( "HL2 Scanner Photo" )]
[Category( "Half-Life 2" )]
[Alias( "Source1.Hl2ScannerPhoto", "Hl2ScannerPhoto" )]
public sealed class ScannerPhoto : Component
{
	/// <summary>SCANNER_FLASH_MAX_VALUE, cut to 0.9 under HDR.</summary>
	const float BlindAlpha = 240 / 255f * 0.9f;

	[Rpc.Broadcast( NetFlags.HostOnly )]
	public void Flash( GameObject target )
	{
		var mount = MountContent.Of( GameObject );
		if ( Sounds.Sound( "NPC_CScanner.TakePhoto", mount ) is { } sound )
			GameObject.PlaySound( sound );

		Blind( target );

		var renderer = GetComponent<Sandbox.Npcs.BaseNpc>()?.Renderer;
		var light = renderer?.GetAttachmentObject( "light" ) ?? GameObject;
		if ( Application.IsDedicatedServer || !light.IsValid() )
			return;

		var go = new GameObject( light, true, "Scanner flash" );
		go.NetworkMode = NetworkMode.Never;
		var distance = 200f;
		if ( Scene.Camera is { } camera )
		{
			// Brought out of the shell toward the eye, as the glow draws without depth.
			var toCamera = camera.WorldPosition - light.WorldPosition;
			distance = MathF.Max( toCamera.Length, 1 );
			go.WorldPosition = light.WorldPosition + toCamera.Normal * MathF.Min( 32, distance * 0.5f );
		}

		// A 64 px sprite at scale 1.4, given as a radius.
		go.AddComponent<SpriteBurst>().Add( "sprites/blueflare1", mount, 0, 64 * 1.4f * 0.5f * distance / 200, Color.White, 0.3f );
	}

	/// <summary>
	/// BlindFlashTarget, for the local player when photographed: looking within 60 degrees of the scanner with nothing opaque
	/// between, a white UTIL_ScreenFade as strong as the look is square, held half a second and fading over three.
	/// </summary>
	void Blind( GameObject target )
	{
		var player = target.IsValid() ? target.Root.GetComponentInChildren<PlayerController>() : null;
		if ( !player.IsValid() || player.IsProxy || Scene.Camera is not { } camera )
			return;

		var eye = player.EyeTransform;
		var dot = (WorldPosition - eye.Position).Normal.Dot( eye.Rotation.Forward );
		if ( dot <= 0.5f )
			return;

		if ( Scene.Trace.Ray( WorldPosition, eye.Position ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "player", "npc", "trigger" ).Run().Hit )
			return;

		ScreenFade.Show( camera, Color.White.WithAlpha( BlindAlpha * dot ), 0.5f, 3 );
	}
}
