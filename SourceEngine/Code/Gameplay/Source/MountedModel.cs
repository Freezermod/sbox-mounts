using System;
using Sandbox.Npcs;

namespace Source1;

/// <summary>Resolves local mounted art after loading, without baking mount URLs into prefab dependencies.</summary>
[Title( "Source Mounted Model" )]
[Category( "Source 1" )]
[Alias( "Source1.SourceMountedModel", "SourceMountedModel" )]
public sealed class MountedModel : Component
{
	[Property] public string MountName { get; set; } = "hl2";
	/// <summary>Source filename relative to the selected mount, such as models/police.mdl.</summary>
	[Property] public string ModelPath { get; set; }
	/// <summary>Used when the mount lacks <see cref="ModelPath"/>, such as a game's own viewmodel when an optional handless one is missing.</summary>
	[Property] public string FallbackModelPath { get; set; }
	[Property] public SkinnedModelRenderer Renderer { get; set; }
	[Property] public ModelCollider Collider { get; set; }
	/// <summary>Single-body props inherit their physics settings from the mounted model.</summary>
	[Property] public Rigidbody PropBody { get; set; }
	string _loadError;
	BoxCollider _bounds;

	internal SourceGameMount SourceMount => Sandbox.Mounting.Directory.Get( MountName ) as SourceGameMount;
	internal string ResourcePath
	{
		get
		{
			var model = ResolvedModelPath;
			var path = $"mount://{MountName}/{model}.vmdl";
			if ( GetComponentInParent<ViewModel>( true ) is { } view
				&& SourceMount?.FindWeaponScript( model, null, FallbackModelPath, view.WeaponClass ) is { BuiltRightHanded: false } script
				&& string.Equals( script.ViewModel, model, StringComparison.OrdinalIgnoreCase ) )
				return $"{path}/{ModelLoader.MirroredView}";
			return path;
		}
	}

	/// <summary>
	/// The model this mount provides: <see cref="ModelPath"/>, else <see cref="FallbackModelPath"/>. A viewmodel's fallback is
	/// the game's own one with its gloves, so it's also taken while no arms are set to draw on the handless one
	/// (<see cref="ViewModel.HandsModel"/>), which would otherwise show no hands at all.
	/// </summary>
	public string ResolvedModelPath => string.IsNullOrEmpty( FallbackModelPath )
		|| !KeepsGloves && Sandbox.Mounting.Directory.Get( MountName )?.GetByPath( $"mount://{MountName}/{ModelPath}.vmdl" ) is not null ? ModelPath : FallbackModelPath;

	/// <summary>Without sandbox hands, a viewmodel whose fallback is the gloved Source one (HL2's v_ for its c_) shows that.</summary>
	bool KeepsGloves => string.IsNullOrEmpty( ViewModel.HandsModel ) && GetComponentInParent<ViewModel>( true ) is { ReplaceHands: true }
		&& Sandbox.Mounting.Directory.Get( MountName )?.GetByPath( $"mount://{MountName}/{FallbackModelPath}.vmdl" ) is not null;

	/// <summary>The host's NPC model choice, including for clients joining after it spawned.</summary>
	[Sync( SyncFlags.FromHost ), Change( nameof( OnSpawnModelChanged ) )]
	internal string SpawnModel { get; set; }

	void OnSpawnModelChanged( string previous, string current ) => ChangeModel( current ?? ModelPath );

	protected override void OnAwake() => ChangeModel( SpawnModel ?? ModelPath );

	internal async void ChangeModel( string requested, bool keepVisible = false )
	{
		ModelPath = requested;
		if ( !Renderer.IsValid() || string.IsNullOrEmpty( requested ) ) return;
		_loadError = null;
		if ( !keepVisible ) Renderer.Enabled = false;
		try
		{
			var mount = await Sandbox.Mounting.Directory.Mount( MountName );
			if ( !IsValid || requested != ModelPath ) return;
			if ( mount?.IsMounted != true )
			{
				_loadError = $"{MountName} content required";
				return;
			}
			var model = await ModelLoader.LoadAsync( ResourcePath );
			if ( !IsValid || !Renderer.IsValid() || requested != ModelPath ) return;
			if ( !model.IsValid() || model.IsError )
			{
				_loadError = $"Could not load {ResolvedModelPath}";
				return;
			}
			Renderer.Model = model;
			if ( GetComponentInParent<BaseNpc>( true ) is { } npc && npc.Renderer == Renderer )
				AssignNpcPhysics( npc, model );
			foreach ( var (part, choice) in SourceMount?.GetWeaponData( ResolvedModelPath )?.FirstOrDefault( x => x.BodyGroups.Count > 0 )?.BodyGroups ?? [] )
				if ( model.Parts.Get( part ) is not null ) Renderer.SetBodyGroup( part, choice );
			var weapon = GetComponentInParent<BaseCombatWeapon>();
			if ( weapon is BulletWeapon gun ) gun.ApplySilencerBodyGroup( Renderer, gun.Silenced );
			if ( weapon is Weapon pickup && pickup.DroppedGameObject == GameObject && Sandbox.Animation.Graph.Load( $"{model.ResourcePath}/{PickupPoseLoader.FileName}" ) is { } pose )
			{
				Renderer.Animation.Graph = pose;
				Renderer.UseAnimGraph = true;
			}
			if ( Collider.IsValid() ) AssignCollider( model );
			Renderer.Enabled = true;
			// World models exist on the host as well as the owning client. Derive
			// gameplay reload timing there, not just on the owner-only viewmodel.
			if ( weapon.IsValid() ) await WeaponSetup.ConfigureWeapon( weapon );
		}
		catch ( Exception e )
		{
			if ( !IsValid || requested != ModelPath ) return;
			_loadError = $"Could not load {ResolvedModelPath}";
			Log.Trace( $"Couldn't load {MountName} model '{ModelPath}': {e.Message}" );
		}
	}

	static void AssignNpcPhysics( BaseNpc npc, Model model )
	{
		// The NPC carries its ragdoll disabled until knockdown or death.
		foreach ( var physics in npc.Renderer.GetComponents<ModelPhysics>( true ) )
		{
			if ( physics.Renderer == npc.Renderer )
				physics.Model = model;
		}

		// Source's $mass is the total mass of the ragdoll.
		if ( npc.GetComponent<Rigidbody>( true ) is not { } body || model.Physics?.Parts is not { Count: > 0 } parts ) return;
		var mass = parts.Sum( part => part.Mass );
		if ( float.IsFinite( mass ) && mass > 0 ) body.MassOverride = mass;
	}

	/// <summary>
	/// Source draws some models, such as the SMG grenade, without a collision model; Source's item code
	/// gives those a bounding box, so they get one from their render bounds.
	/// </summary>
	void AssignCollider( Model model )
	{
		Collider.Model = model;
		// Like Prop, keep these on the component so they survive freezing and unfreezing.
		if ( PropBody.IsValid() && model.Physics?.Parts is [var part] )
		{
			PropBody.MassOverride = part.Mass;
			PropBody.LinearDamping = part.LinearDamping;
			PropBody.AngularDamping = part.AngularDamping;
			PropBody.OverrideMassCenter = part.OverrideMassCenter;
			PropBody.MassCenterOverride = part.MassCenterOverride;
			PropBody.GravityScale = part.GravityScale;
		}

		if ( model.Physics?.Parts.Count > 0 )
		{
			if ( _bounds.IsValid() ) _bounds.Destroy();
			return;
		}

		if ( !_bounds.IsValid() ) _bounds = Collider.GameObject.AddComponent<BoxCollider>();
		_bounds.Enabled = Collider.Enabled;
		_bounds.Center = model.Bounds.Center;
		_bounds.Scale = model.Bounds.Size;
	}

	protected override void OnDestroy()
	{
		if ( _bounds.IsValid() ) _bounds.Destroy();
	}

	protected override void OnUpdate()
	{
		// Pickups and dropped weapons switch their collider off while loading or held.
		if ( _bounds.IsValid() ) _bounds.Enabled = Collider.IsValid() && Collider.Enabled;
		if ( _loadError is not null )
			DebugOverlay.Text( WorldPosition + Vector3.Up * 32, _loadError, color: Color.White );
	}
}
