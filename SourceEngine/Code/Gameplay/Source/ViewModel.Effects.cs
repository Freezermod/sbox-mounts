using System;

namespace Source1;

public partial class ViewModel
{
	int[] _eventAttachments = [];
	bool _attachmentsResolved;
	Model _mergedModel;

	/// <summary>A separate bone-merged mesh can supply the named ports missing from the animated mesh.</summary>
	internal SkinnedModelRenderer MergedRenderer => _separateHands.IsValid() ? _separateHands.Renderer : null;

	GameObject _muzzle;
	GameObject _worldMuzzle;
	readonly Dictionary<GameObject, GameObject> _effectAnchors = new();

	readonly List<(GameObject Anchor, string Type, float Scale, string Particle)> _muzzleFlashes = new();
	readonly List<(string Particle, string Attachment, Vector3? End)> _worldParticles = new();

	void OnSequenceEvent( SourceModelSequenceData.Event e )
	{
		(_weapon as Weapon)?.OnViewModelSequenceEvent( this, e );
		if ( e.Name == "AE_MUZZLEFLASH" )
		{
			// The event takes a weapon type and attachment name, or a one-based muzzle index.
			var attachment = e.Options?.Split( ' ', StringSplitOptions.RemoveEmptyEntries ).ElementAtOrDefault( 1 );
			MuzzleFlash( attachment is null ? EventAttachment( e.Options ) : NamedAttachment( attachment ), WeaponEffects.FlashType( e.Options ) );
		}
		// CL_EVENT_MUZZLEFLASH0-3 imply attachments 1-4. Counter-Strike's option numbers its attachment instead.
		else if ( AnimEvents.IsMuzzleFlash( e.Id ) )
			MuzzleFlash( EventAttachment( e.Options ) ?? AttachmentObject( (e.Id - AnimEvents.MuzzleFlash0) / 10 ), null );
		else if ( AnimEvents.FollowMuzzleParticle( e ) is { } muzzle )
			MuzzleFlash( Renderer.GetAttachmentObject( muzzle.Attachment ), null, muzzle.Name );
		else if ( AnimEvents.FollowParticle( e ) is { } particle && Renderer.GetAttachmentObject( particle.Attachment ) is { IsValid: true } target )
			MountedEffects.Attach( particle.Name, EffectAnchor( target ), _mount );
		else if ( _sourceMount?.ReadBrassEvent( e ) is { } brass )
			EjectShell( brass, EventAttachment( brass.Attachment ) ?? NamedAttachment( brass.Attachment ) );
		else if ( e.Name == "AE_WPN_EJECTMAG" )
			EjectMagazine();
		// CL_EVENT_EJECTBRASS1 always uses attachment 2; its option is the shell type.
		else if ( e.Id == AnimEvents.EjectBrass1 )
			EjectShell( new( WeaponEffects.ShellModel( int.TryParse( e.Options, out var shell ) ? shell : 0 ), null ), AttachmentObject( 1 ) );
		else if ( _weapon is Weapon weapon && weapon.BrassForEvent( e ) is { } casing )
			EjectShell( new( casing, ShellAttachment ), ShellAttachment is null ? AttachmentObject( 1 ) : ShellEjectGameObject );
	}

	GameObject NamedAttachment( string name ) => name is null ? null
		: Renderer.GetAttachmentObject( name ) ?? MergedRenderer?.GetAttachmentObject( name );

	/// <summary>An event's attachment by its 1-based number, as Source's GetAttachment( int ) reads it.</summary>
	GameObject EventAttachment( string option )
	{
		if ( !int.TryParse( option?.Trim(), out var number ) || number < 1 || number > Renderer.Model.Attachments.All.Count ) return null;
		var index = number - 1;
		return AttachmentObject( index < _eventAttachments.Length ? _eventAttachments[index] : index );
	}

	/// <summary>
	/// GMod's c_ copies of Counter-Strike's left-handed viewmodels mirror the geometry and animation but keep
	/// the authored attachment numbers, so an event names the mirror twin of the gun that fires (the dual
	/// Elites' other pistol). Map each attachment to the one at its mirrored bind-pose position, where there is one.
	/// </summary>
	static int[] MirrorTwins( Model model )
	{
		var attachments = model.Attachments.All;
		var positions = attachments.Select( a => a.WorldTransform.Position ).ToArray();
		return [.. positions.Select( ( position, index ) =>
		{
			var mirrored = position.WithY( -position.y );
			var twin = Enumerable.Range( 0, positions.Length ).Where( other => other != index ).OrderBy( other => positions[other].Distance( mirrored ) ).FirstOrDefault( -1 );
			return twin >= 0 && positions[twin].Distance( mirrored ) < 1 ? twin : index;
		} )];
	}

	GameObject AttachmentObject( int index )
	{
		var attachments = Renderer.Model.Attachments.All;
		return index >= 0 && index < attachments.Count ? Renderer.GetAttachmentObject( attachments[index] ) : null;
	}

	/// <summary>The muzzle where the world camera shows it, for tracers and projectiles.</summary>
	public Vector3 WorldMuzzlePosition => _muzzle.IsValid() ? DrawnPosition( _muzzle ) : GameObject.WorldPosition;

	/// <summary>Effects that stay on the gun share the viewmodel's depth layer.</summary>
	internal GameObject MuzzleEffectAnchor => _muzzle.IsValid() ? EffectAnchor( _muzzle ) : null;

	internal bool TryFinishShotEffects()
	{
		if ( _animation?.HasPendingEvent( "AE_CL_CREATE_PARTICLE_BRASS" ) == true ) return false;
		FlushWorldParticles();
		return true;
	}

	void FlushWorldParticles()
	{
		foreach ( var (particle, attachment, end) in _worldParticles )
		{
			var pose = attachment is null ? null : Renderer.GetAttachment( attachment ) ?? MergedRenderer?.GetAttachment( attachment );
			if ( end.HasValue )
				MountedEffects.Spawn( particle, new Transform( pose.HasValue ? DrawnPoint( pose.Value.Position ) : GetTracerOrigin().Position ), _mount, end );
			else if ( pose is { } port )
				MountedEffects.Spawn( particle, new Transform( DrawnPoint( port.Position ), port.Rotation ), _mount );
		}
		_worldParticles.Clear();
	}

	internal void QueueParticle( string particle, string attachment, Vector3? end = null ) => _worldParticles.Add( (particle, attachment, end) );

	/// <summary>
	/// The muzzle where the world camera shows it, outside the stretched viewmodel so effects parented to it keep their
	/// own proportions.
	/// </summary>
	void UpdateWorldMuzzle()
	{
		if ( !_muzzle.IsValid() ) return;
		if ( !_worldMuzzle.IsValid() )
		{
			_worldMuzzle = new GameObject( GameObject.Parent, true, "Mounted viewmodel world muzzle" );
			_worldMuzzle.NetworkMode = NetworkMode.Never;
			_worldMuzzle.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		}
		_worldMuzzle.WorldTransform = new Transform( DrawnPosition( _muzzle ), _muzzle.WorldRotation );
		MuzzleGameObject = _worldMuzzle;
	}

	internal GameObject EffectAnchor( GameObject attachment )
	{
		if ( _effectAnchors.TryGetValue( attachment, out var anchor ) ) return anchor;

		anchor = new GameObject( GameObject, true, "Viewmodel effect attachment" );
		anchor.NetworkMode = NetworkMode.Never;
		_effectAnchors.Add( attachment, anchor );
		PlaceEffectAnchor( attachment, anchor );
		return anchor;
	}

	void PlaceEffectAnchor( GameObject attachment, GameObject anchor )
	{
		if ( !attachment.IsValid() ) return;
		anchor.WorldPosition = DrawnPosition( attachment );
		anchor.WorldScale = Vector3.One;
		if ( !Mirrored ) anchor.WorldRotation = attachment.WorldRotation;
	}

	void MuzzleFlash( GameObject attachment, string type, string particle = null )
	{
		var weapon = _weapon as Weapon;
		particle ??= weapon?.MuzzleFlashParticle;
		// Non-bullet weapons have muzzle flashes only when their sequence authors a particle.
		if ( !weapon.IsValid() || (weapon is not BulletWeapon && particle is null)
			|| weapon is BulletWeapon { Silenced: true } || GameObject.Tags.Has( "sniper_scoped" ) ) return;
		if ( weapon.ViewMuzzleAttachment is { } port ) attachment = NamedAttachment( port ) ?? attachment;
		attachment ??= _muzzle;
		type ??= _flashType ?? weapon.Setup.FlashType;
		if ( !attachment.IsValid() ) return;
		attachment = EffectAnchor( attachment );
		_muzzleFlashes.Add( (attachment, type, weapon.Setup.FlashScale, particle) );
	}

	/// <summary>
	/// Like Source's FormatViewModelAttachment, world brass starts where the viewmodel draws the port; that only
	/// moves the origin, so the port's axes are used as posed. A mirrored model reflects them with its bones.
	/// </summary>
	void EjectShell( ShellEjection shell, GameObject attachment )
	{
		if ( !attachment.IsValid() || !Scene.Camera.IsValid() ) return;
		var owner = _weapon?.Owner;
		shell.Eject( attachment, Scene.Camera.WorldRotation, owner.IsValid() ? owner.Velocity : Vector3.Zero, _mount, this );
	}

	void EjectMagazine()
	{
		if ( _weapon is not Weapon { Setup.Data: { MagazineModel: { } model } script } weapon ) return;
		if ( Renderer.GetAttachmentObject( "mag_point" ) is not { IsValid: true } port ) return;

		var facing = Rotation.LookAt( weapon.AimRay.Forward );
		var force = script.MagazineEjectForce;
		var velocity = facing.Forward * force.x + facing.Right * force.y + facing.Up * force.z;
		if ( weapon.Owner is { IsValid: true } owner ) velocity += owner.Velocity * 0.25f;
		var position = DrawnPosition( port );
		var exit = Scene.Trace.Ray( weapon.AimRay.Position, position ).Size( Vector3.One * 6 )
			.IgnoreGameObjectHierarchy( weapon.AimIgnoreRoot ).WithTag( "world" ).Run();
		if ( exit.Hit ) position = exit.EndPosition;
		WeaponEffects.SpawnShell( model, position, port.WorldRotation, velocity, Angles.Zero, _mount,
			lifetime: 20, bounce: null, casing: false, viewModelLayer: true );
	}

	/// <summary>Resolved once per model, after the renderer has built its attachment objects.</summary>
	void ResolveAttachments()
	{
		var merged = MergedRenderer;
		if ( _attachmentsResolved && _mergedModel == merged?.Model ) return;
		_mergedModel = merged?.Model;
		_attachmentsResolved = true;
		// Source's default muzzle is attachment 1; muzzle events may name another.
		_muzzle = MuzzleAttachment is null ? (NamedAttachment( "muzzle_flash" ) ?? AttachmentObject( 0 )) : NamedAttachment( MuzzleAttachment );
		ShellEjectGameObject = ShellAttachment is null ? (NamedAttachment( "shell" ) ?? AttachmentObject( 1 )) : NamedAttachment( ShellAttachment );
	}
}
