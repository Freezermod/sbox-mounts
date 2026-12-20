using System;
using Sandbox.Npcs;
using Sandbox.ModelEditor.Nodes;

namespace Source1.Tf2;

/// <summary>Shared construction, upgrades, team damage and maintenance for Engineer buildings.</summary>
public abstract partial class Building : Component, Component.IDamageable, Component.IPressable
{
	protected Connection Builder { get; private set; }

	protected override void OnStart()
	{
		// Sandbox sets Ownable before spawning the prefab. Other games may not define it.
		if ( !Networking.IsHost ) return;
		var type = Game.TypeLibrary.GetType<Component>( "Ownable" );
		if ( type is not null && Components.Get( type.TargetType ) is { } ownable )
			Builder = type.GetProperty( "Owner" )?.GetValue( ownable ) as Connection;
	}

	public virtual Vector3 EyePosition => WorldPosition + Vector3.Up * 32;
	protected virtual bool Shielded => false;
	protected virtual float BuildTime => 21;
	protected abstract string ModelName { get; }
	protected virtual string SapperModel => Label;
	protected abstract string ExplosionSound { get; }
	protected abstract string Label { get; }
	protected abstract string DamageEffect { get; }
	protected virtual string DamageAttachment => "build_point_0";
	protected virtual string Idle => "ref";
	protected virtual string AssemblyClip => Level == 1 ? "build" : "upgrade";
	protected virtual (string, bool)[] Sequences => [(Idle, true)];
	(string, bool)[] _sequences;
	protected virtual void ConfigureAnimation( Dictionary<string, IReadOnlyList<string>> layers ) { }
	protected virtual void AnimateActive() { }
	protected virtual void OnBuilt() { }
	protected virtual void OnUpgradeChanged() { }
	protected virtual void OnDowngraded() { }
	protected virtual bool Resupply() => false;
	protected virtual string Status => $"{Label} (level {Level})";
	protected abstract void Think();

	internal static EntityDefinition Prefab<T>( string name, string title, string model, string preview, string clip, Vector3 size, bool blue, Action<T> setup = null ) where T : Building, new()
		=> new( "tf2", EntityKind.Building, blue ? name + "_blu" : name, $"{title} ({(blue ? "BLU" : "RED")})", $"models/buildables/{preview}.mdl", clip )
		{
			ModelPath = $"models/buildables/{model}.mdl",
			Build = p =>
			{
				p.Root.NetworkMode = NetworkMode.Object;
				p.AddModel( p.Root, bones: true );
				var building = p.Root.AddComponent<T>();
				building.Blue = blue;
				building.Renderer = p.Renderer;
				setup?.Invoke( building );
				var box = p.Root.AddComponent<BoxCollider>();
				box.Center = Vector3.Up * (size.z / 2);
				box.Scale = size;
			}
		};

	public enum BuildingState { Constructing, Upgrading, Searching, Attacking }

	[Property] public SkinnedModelRenderer Renderer { get; set; }
	[Sync( SyncFlags.FromHost )] public float Health { get; private set; } = 1;
	public float MaxHealth => Level switch { 1 => 150, 2 => 180, _ => 216 };
	[Property] public bool Blue { get; set; }
	[Sync( SyncFlags.FromHost )] public int Level { get; private set; } = 1;
	[Sync( SyncFlags.FromHost )] public BuildingState State { get; protected set; }
	[Sync( SyncFlags.FromHost )] public float Progress { get; private set; }
	[Sync( SyncFlags.FromHost )] public int UpgradeMetal { get; private set; }
	protected bool Constructing => State is BuildingState.Constructing or BuildingState.Upgrading;
	TimeUntil _nextService, _assisted, _nextRequest;
	// Construction events follow the sampled build progress, including wrench assistance.
	protected readonly AnimationPlayer _animation = new() { UseBlendGrids = true, PlaysEventSound = _ => false };
	Model _animatedModel;
	int _modelLevel, _damageStage;
	bool _assemblyModel;
	GameObject _smoke;
	SourceModelSequenceData.Event[] _assemblyEvents = [];
	int _nextAssemblyEvent;
	bool _firstSample;

	internal Disposition DispositionOf( GameObject actor )
	{
		if ( !actor.IsValid() ) return Disposition.Neutral;
		if ( actor.GetComponentInParent<Building>() is { } building )
			return building.Blue == Blue ? Disposition.Friendly : Disposition.Hostile;
		var faction = actor.GetComponentInParent<BaseNpc>()?.Faction;
		if ( actor.GetComponentInParent<PlayerController>().IsValid() ) faction = Factions.Player;
		return faction switch
		{
			Factions.Enemy => Blue ? Disposition.Friendly : Disposition.Hostile,
			Factions.Player or Factions.Ally or Factions.Citizen => Blue ? Disposition.Hostile : Disposition.Friendly,
			Factions.Monster => Disposition.Hostile,
			_ => Disposition.Neutral
		};
	}

	public void OnDamage( in DamageInfo damage )
	{
		if ( !Networking.IsHost || Health <= 0 || !float.IsFinite( damage.Damage ) || damage.Damage <= 0 ) return;
		if ( DispositionOf( damage.Attacker ) == Disposition.Friendly ) return;
		Health = Math.Max( 0, Health - damage.Damage * (Shielded ? 0.34f : 1) );
		if ( Health > 0 ) return;
		Demolish();
	}

	void Demolish()
	{
		Health = 0;
		ShowDestruction( WorldPosition, ExplosionSound );
		foreach ( var piece in Renderer.Model?.GetData<ModelBreakPiece[]>() ?? [] )
		{
			var model = Model.Load( piece.Model );
			if ( !model.IsValid() || model.IsError ) continue;
			var go = new GameObject( false, "Building debris" ) { WorldTransform = WorldTransform };
			go.Tags.Add( "debris" );
			var gib = go.AddComponent<Gib>();
			gib.Model = model;
			gib.MaterialGroup = Renderer.MaterialGroup;
			gib.FadeTime = 30;
			go.Enabled = true;
			if ( go.GetComponent<Rigidbody>() is { } body )
				body.Velocity = new Vector3( Game.Random.Float( -0.5f, 0.5f ), Game.Random.Float( -0.5f, 0.5f ), Game.Random.Float( 0.75f, 1.25f ) ).Normal * Game.Random.Float( 100, 450 );
			go.NetworkSpawn();
		}
		GameObject.Destroy();
	}

	protected override void OnUpdate()
	{
		if ( Health <= 0 ) return;
		if ( Networking.IsHost )
		{
			if ( Sapped ) Drain();
			else if ( !Constructing ) Think();
		}
		if ( Health <= 0 ) return;
		if ( Networking.IsHost && Constructing && !Sapped )
		{
			var duration = State == BuildingState.Upgrading ? 1.5f : BuildTime;
			var step = Math.Min( 1 - Progress, Time.Delta * (_assisted > 0 && Level == 1 ? 2 : 1) / duration );
			Progress += step;
			if ( State == BuildingState.Constructing ) Health = Math.Min( MaxHealth, Health + step * (MaxHealth - 1) );
			if ( Progress >= 1 )
			{
				if ( State == BuildingState.Constructing ) Health = MathF.Round( Health, 3 );
				State = BuildingState.Searching;
				OnBuilt();
			}
		}
		Animate();
	}

	void Animate()
	{
		if ( !Renderer.IsValid() ) return;
		if ( _modelLevel != Level || _assemblyModel != Constructing )
		{
			_modelLevel = Level;
			_assemblyModel = Constructing;
			_animation.Dispose();
			var loader = Renderer.GetComponent<MountedModel>();
			var path = $"models/buildables/{ModelName}.mdl";
			if ( loader.ModelPath != path ) loader.ChangeModel( path );
		}
		var model = Renderer.Model;
		if ( !Renderer.Enabled || !model.IsValid() ) return;
		var clip = AssemblyClip;
		if ( _animatedModel != model )
		{
			_animatedModel = model;
			_sequences = Sequences;
			_damageStage = -1;
			_nextAssemblyEvent = 0;
			_firstSample = true;
			_assemblyEvents = Constructing && clip is not null ? ModelSequences.Of( model ).Get( clip )?.Events.OrderBy( e => e.Cycle ).ToArray() ?? [] : [];
			Renderer.MaterialGroup = model.GetMaterialGroupName( Blue ? 1 : 0 );
			_animation.Dispose();
			_animation.TimeControlledOverlays = ["assembly"];
			var layers = new Dictionary<string, IReadOnlyList<string>>();
			if ( Constructing && clip is not null ) layers["assembly"] = [clip];
			ConfigureAnimation( layers );
			_animation.OverlayLayers = layers;
		}
		if ( Sapped && !Application.IsDedicatedServer ) ShowSapper();
		if ( !Application.IsDedicatedServer ) UpdateDamageEffect();
		if ( !_animation.Ensure( Renderer, _sequences, Idle ) ) return;
		if ( Constructing && clip is not null )
		{
			_animation.SampleOverlay( "assembly", clip, Progress );
			while ( _nextAssemblyEvent < _assemblyEvents.Length && _assemblyEvents[_nextAssemblyEvent].Cycle <= Progress )
				ApplyAssemblyEvent( _assemblyEvents[_nextAssemblyEvent++] );
			_firstSample = false;
		}
		else if ( !Constructing ) AnimateActive();
		_animation.Tick();
	}

	void ApplyAssemblyEvent( SourceModelSequenceData.Event evt )
	{
		// Restore bodygroups through the current cycle on join. Only newly crossed events make sound.
		switch ( evt.Name )
		{
			case "AE_CL_ENABLE_BODYGROUP":
			case "AE_CL_DISABLE_BODYGROUP":
				Renderer.SetBodyGroup( evt.Options, evt.Name == "AE_CL_ENABLE_BODYGROUP" ? 1 : 0 );
				break;
			case "AE_CL_BODYGROUP_SET_VALUE":
				if ( evt.Options.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) is [var group, var value] && int.TryParse( value, out var index ) )
					Renderer.SetBodyGroup( group, index );
				break;
			default:
				if ( !_firstSample && !Application.IsDedicatedServer && Sounds.IsSoundEvent( evt ) && Sounds.Sound( evt.Options, "tf2" ) is { } sound )
					GameObject.PlaySound( sound );
				break;
		}
	}

	void UpdateDamageEffect()
	{
		var stage = Constructing ? 0 : (Health / MaxHealth) switch { < 0.25f => 4, < 0.45f => 3, < 0.65f => 2, < 0.85f => 1, _ => 0 };
		if ( stage == _damageStage ) return;
		_damageStage = stage;
		if ( _smoke.IsValid() ) ITemporaryEffect.DisableLoopingEffects( _smoke );
		if ( stage > 0 && Renderer.GetAttachmentObject( DamageAttachment ) is { } attachment )
			_smoke = MountedEffects.Attach( $"{DamageEffect}_{stage}", attachment, "tf2" );
	}

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) => Blue ? null : new IPressable.Tooltip(
		Constructing ? $"Building level {Level} ({Progress:P0})" : Health < MaxHealth ? $"Repair {Label} ({Health:0}/{MaxHealth})"
		: Level < 3 ? $"Upgrade {Label} ({UpgradeMetal}/200)" : Status, "build", null );

	bool IPressable.CanPress( IPressable.Event e ) => !Blue;
	bool IPressable.Press( IPressable.Event e ) => Service( e );
	bool IPressable.Pressing( IPressable.Event e ) => Service( e );

	bool Service( IPressable.Event e )
	{
		if ( _nextRequest <= 0 )
		{
			_nextRequest = 0.1f;
			RequestService( e.Source.GameObject );
		}
		return true;
	}

	[Rpc.Host]
	void RequestService( GameObject source )
	{
		var player = source?.GetComponentInParent<PlayerController>();
		if ( !player.IsValid() ) return;
		if ( Rpc.Caller != Connection.Local && player.Network.Owner != Rpc.Caller ) return;
		Wrench( player );
	}

	internal bool Repair( GameObject attacker, float amount )
	{
		if ( !Networking.IsHost || Constructing || Sapped || Health <= 0 || Health >= MaxHealth || amount <= 0 ) return false;
		if ( DispositionOf( attacker ) != Sandbox.Npcs.Disposition.Friendly ) return false;
		Health = System.Math.Min( Health + amount * (Shielded ? 0.34f : 1), MaxHealth );
		ServiceEffect( EyePosition, true, "nutsnbolts_repair" );
		return true;
	}

	internal void Wrench( PlayerController player ) => Wrench( player.GameObject, player.EyeTransform.Position );

	internal void Wrench( GameObject wielder, Vector3 eye )
	{
		if ( !Networking.IsHost || !wielder.IsValid() || DispositionOf( wielder ) != Disposition.Friendly
			|| _nextService > 0 || State == BuildingState.Upgrading ) return;
		var point = EyePosition;
		if ( eye.Distance( point ) > 96 ) return;
		var trace = Scene.Trace.Ray( eye, point ).IgnoreGameObjectHierarchy( wielder ).WithoutTags( "trigger" ).Run();
		if ( trace.Hit && !trace.GameObject.IsDescendant( GameObject ) && trace.GameObject != GameObject ) return;
		_nextService = 0.8f;
		var contact = trace.EndPosition;
		if ( State == BuildingState.Constructing )
		{
			ServiceEffect( contact, true, null );
			_assisted = 1;
			return;
		}
		string particle = null;
		if ( Health < MaxHealth )
		{
			Health = Math.Min( MaxHealth, Health + (Shielded ? 34 : 100) );
			particle = "nutsnbolts_repair";
		}
		else if ( Level < 3 )
		{
			particle = "nutsnbolts_upgrade";
			SetUpgrade( Level, UpgradeMetal + 25 );
			OnUpgradeChanged();
		}
		ServiceEffect( contact, Constructing || Resupply() || particle is not null, particle );
	}

	protected void SetUpgrade( int level, int metal )
	{
		UpgradeMetal = metal % 200;
		var next = level + metal / 200;
		if ( next <= Level ) return;
		Level = next;
		Health = MaxHealth;
		Progress = 0;
		State = BuildingState.Upgrading;
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	static void ShowDestruction( Vector3 origin, string soundName )
	{
		if ( Application.IsDedicatedServer ) return;
		MountedEffects.Spawn( "ExplosionCore_buildings", new Transform( origin ), "tf2" );
		if ( Sounds.Sound( soundName, "tf2" ) is { } sound ) Sound.Play( sound, origin );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	static void ServiceEffect( Vector3 contact, bool useful, string particle )
	{
		if ( Application.IsDedicatedServer ) return;
		if ( particle is not null ) MountedEffects.Spawn( particle, new Transform( contact ), "tf2" );
		var name = useful ? "Weapon_Wrench.HitBuilding_Success" : "Weapon_Wrench.HitBuilding_Failure";
		if ( Sounds.Sound( name, "tf2" ) is { } sound ) Sound.Play( sound, contact );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	protected void PlaySound( string name )
	{
		if ( !Application.IsDedicatedServer && Sounds.Sound( name, "tf2" ) is { } sound ) Sound.Play( sound, WorldPosition );
	}

	protected override void OnDestroy()
	{
		_sapperTimer?.Stop();
		_animation.Dispose();
		base.OnDestroy();
	}
}
