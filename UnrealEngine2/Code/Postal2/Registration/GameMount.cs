using Sandbox;
using Sandbox.Mounting;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;

namespace UnrealEngine2.Postal2;

public sealed partial class GameMount : Base.GameMount
{
	public override string Ident => "postal2";
	public override string Title => "POSTAL 2";
	public override long? SteamAppId => 223470;
	protected override float UnitsToInches => Units.InchesPerUnit;
	internal (float Range, int Interval) DeadHeadMarker { get; set; }
	internal (float Range, int Interval) DeadBodyMarker { get; set; }
	internal float StampedeShakeInterval { get; set; }
	internal float AnimalAttackRange { get; set; }
	internal float AccessorySpin { get; set; }
	internal float PlayerViewCone { get; set; }
	internal float PlayerVisibilityRange { get; set; }
	internal float GunshotRange { get; set; }
	internal float CatImpactNoticeRange { get; set; }
	internal float GrossThingRange { get; set; }
	internal float PoliceOrderRange { get; set; }
	internal RangedFloat FirearmPitch { get; private set; }
	Weapons.WeaponCatalog catalog;
	Npcs.PawnCatalog pawns;

	internal Dictionary<string, string[]> LimbBones { get; } = new( System.StringComparer.OrdinalIgnoreCase );

	private protected override void AddBoneMasks( Sandbox.Animation.SkeletonBuilder builder, Model model )
	{
		if ( LimbBones.TryGetValue( model.ResourcePath, out var pairs ) )
		{
			for ( int i = 0; i + 1 < pairs.Length; i += 2 )
			{
				var root = model.Bones.GetBone( pairs[i] );
				var end = model.Bones.GetBone( pairs[i + 1] );
				if ( root is null || end is null ) continue;
				var weights = model.Bones.AllBones.ToDictionary( b => b.Name, b => b == root ? Npcs.MountedPawn.CutRootScale : b == end ? 0f : 1f );
				builder.AddBoneMask( $"sever_{i / 2}", weights );
			}
		}
		foreach ( var root in new[] { "MALE01 spine1", "MALE01 spine2", "MALE01 head" } )
		{
			if ( model.Bones.GetBone( root ) is null ) continue;
			var weights = new Dictionary<string, float>();
			foreach ( var bone in model.Bones.AllBones )
				weights[bone.Name] = bone.Name == root || (bone.Parent is { } parent && weights.GetValueOrDefault( parent.Name ) > 0) ? 1 : 0;
			builder.AddBoneMask( root, weights, 0 );
		}
	}

	protected override Task Mount( MountContext context )
	{
		catalog = new();
		pawns = new();
		var roots = new[] { "Paradise Lost", "ShareThePain" }.Where( GameFiles.DirectoryExists ).ToArray();
		foreach ( var (folder, pattern) in new[] { ("Textures", "*.utx"), ("Sounds", "*.uax"), ("Animations", "*.ukx"), ("StaticMeshes", "*.usx"), ("System", "*.u") } )
			AddPackages( context, folder, pattern, roots );
		AddPackages( context, "Maps", "*.fuk", roots );
		AddMusic( context, "Music", roots );
		AddBitmaps( context, "System", roots );
		AddBitmaps( context, "System/EditorRes", roots );
		catalog.Register( context, GameFiles );
		FirearmPitch = catalog.FirearmPitch;
		mapPawns = pawns.Register( context, GameFiles, this, catalog );
		mapPickups = catalog.MapPickups( this );
		if ( GameFiles.FileExists( "Maps/rwsblock.fuk" ) )
		{
			var crowd = new ProtestPrefab();
			crowd.Tags.Add( "npc" );
			context.Add( ResourceType.PrefabFile, "entities/npcs/rws_protest.prefab", crowd );
		}
		PhysicsActorClasses = catalog.MapPhysicsClasses();
		dayBlockerMesh = catalog.DayBlockerMesh;
		catalog.RegisterBreakEffects( context, window.Effect, bottle.Effect, "AWEffects/WoodPieces", "BaseFX/WoodChunksDoor",
			"FX/SmokeHitPuffGeneric", "FX/WoodChips", "PLFX/RockExplosion", "PLFX/WeedEmitter" );
		catalog = null;
		pawns = null;
		IsMounted = true;
		return Task.CompletedTask;
	}

	private protected override void RegisterScriptPackage( MountContext context, string name, string path, System.IO.Stream stream, Formats.UnrealPackage package )
	{
		// Keep script class paths consistent with references inside the package, regardless of filename casing.
		name = package.Names.FirstOrDefault( n => string.Equals( n, name, System.StringComparison.OrdinalIgnoreCase ) ) ?? name;
		catalog.Index( name, path, package, stream );
		if ( name == "FX" ) ReadWindowDefaults( stream, package );
		pawns.Index( name, path, package );
		if ( name is not ("Inventory" or "EDStuff" or "AWPStuff" or "PLInventory") ) return;
		foreach ( var export in package.Exports )
		{
			if ( export.Class != 0 ) continue;
			switch ( (name, package.Names[export.Object.Name]) )
			{
				case ("Inventory", "PistolWeapon"): RegisterFirearm( context, export, "pistol", WeaponHolds.Pistol, 1, 0.4f ); break;
				case ("Inventory", "RifleWeapon"): RegisterFirearm( context, export, "Inventory/RifleWeapon", WeaponHolds.Rifle, 2 ); break;
				case ("Inventory", "ShotGunWeapon"): RegisterFirearm( context, export, "shotgun", WeaponHolds.Shotgun, 3, multiPellet: true ); break;
				case ("Inventory", "MachineGunWeapon"): RegisterFirearm( context, export, "machinegun", WeaponHolds.Rifle, 2 ); break;
				case ("PLInventory", "BeanBagWeapon"): RegisterFirearm( context, export, "PLInventory/BeanBagWeapon", WeaponHolds.Rifle, 4 ); break;
				case ("PLInventory", "LeverActionShotgunWeapon"): RegisterFirearm( context, export, "PLInventory/LeverActionShotgunWeapon", WeaponHolds.Shotgun, 3, multiPellet: true ); break;
				case ("PLInventory", "RevolverWeapon"): RegisterFirearm( context, export, "PLInventory/RevolverWeapon", WeaponHolds.Pistol, 1 ); break;
				case ("AWPStuff", "SawnOffWeapon"): RegisterFirearm( context, export, "AWPStuff/SawnOffWeapon", WeaponHolds.Shotgun, 3, multiPellet: true ); break;
				case ("EDStuff", "BetaShotgunWeapon"): RegisterFirearm( context, export, "EDStuff/BetaShotgunWeapon", WeaponHolds.Shotgun, 3, multiPellet: true ); break;
			}
		}

		void RegisterFirearm( MountContext ctx, Formats.UnrealPackage.Export export, string id, string hold, int slot, float? delay = null, bool multiPellet = false )
		{
			var data = Weapons.FirearmData.Read( stream, package, name, export );
			string graph = $"animations/weapons/{id}.ag";
			string actionSound = null;
			if ( data.ActionSample is not null )
			{
				actionSound = $"sounds/weapons/{id}_action.sound";
				ctx.Add( ResourceType.GameResource, actionSound, new Weapons.WeaponSound( data.ActionSample ) );
			}
			var view = new Weapons.FirearmViewPrefab( data, graph, actionSound );
			if ( data.LeverSound is not null ) view.NotifySounds.Add( "Notify_PlayLeverSound", new( data.LeverSound ) );
			ctx.Add( ResourceType.PrefabFile, $"entities/parts/{id}_view.prefab", view );
			if ( data.SupportsCat )
			{
				var catView = view.WithSilencer( data.AttachCat ? graph : $"animations/weapons/{id}_cat.ag" );
				ctx.Add( ResourceType.PrefabFile, $"entities/parts/{id}_cat_view.prefab", catView );
			}
			catalog.AddFirearm( $"{name}/{package.ObjectPath( export.Object )}", id, data );
			ctx.Add( ResourceType.GameResource, $"sounds/weapons/{id}_fire.sound", new Weapons.WeaponSound( data.FireSound ) );
			if ( data.HasAlternateShot )
				ctx.Add( ResourceType.GameResource, $"sounds/weapons/{id}_alternate.sound", new Weapons.WeaponSound( data.AlternateSound ) );
			var prefab = new Weapons.FirearmPrefab( id, data, hold, slot, delay, multiPellet ? data.ShotCount : 1 );
			prefab.Tags.Add( "weapon" );
			ctx.Add( ResourceType.PrefabFile, $"entities/weapons/{id}.prefab", prefab );
		}
	}
}
