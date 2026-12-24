using Sandbox;
using Sandbox.Mounting;
using SourceEngine2.Formats;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SourceEngine2.Base;

sealed partial class WorldScene : SceneLoader<GameMount>
{
	readonly Content parent;
	readonly string archive;
	readonly bool packed;
	Content local;
	bool invalidArchive;
	string folder;
	readonly List<Model> models = [];
	Dictionary<string, List<SoundscapeLoader.Loop>> soundscapes;
	Dictionary<string, List<SoundscapeLoader.Loop>> Soundscapes => soundscapes ??= Host.ReadSoundscapes( local, Name );
	PhysicsGroupDescription physics, playerClip;

	string ResourcePrefix => $"source2/{Host.Ident}/{RelativePath}";

	public WorldScene( Content parent, string archive, bool packed )
	{
		this.parent = parent;
		this.archive = archive;
		this.packed = packed;
	}

	protected override void OnShutdown()
	{
		lock ( this ) local?.Dispose();
	}

	protected override Task<object> LoadAsync() => Open() ? base.LoadAsync() : Task.FromResult<object>( null );

	protected override void BuildScene()
	{
		var world = new WorldFile( local, $"{folder}/world.vwrld" );
		var root = new GameObject( true, Name ) { NetworkMode = NetworkMode.Never };
		LoadLighting( root.Scene, world );
		var geometry = new GameObject( true, "World" ) { Parent = root, IsStatic = true };
		geometry.Tags.Add( "world" );
		var starts = new List<MapLoader.ObjectEntry>();

		physics = ReadPhysics( root );
		GameObject clip = null;
		if ( playerClip is not null )
		{
			clip = new GameObject( root, true, "Player clip" ) { IsStatic = true };
			clip.Tags.Add( "playerclip" );
			var collider = clip.AddComponent<PhysicsCollider>();
			collider.Static = true;
			collider.Physics = playerClip;
		}

		// Other lumps belong to layers that the game enables as it runs.
		foreach ( var path in world.EntityLumps )
		{
			var lump = world.ReadEntities( path );
			var name = string.IsNullOrEmpty( lump.Name ) ? System.IO.Path.GetFileNameWithoutExtension( path ) : lump.Name;
			if ( name != "default_ents" ) continue;
			var lighting = new ProbeLighting( this );
			var objects = new MapObjects( clip );
			var cables = new StaticParticleCable( local, ResourcePrefix );
			var entities = new List<MapLoader.ObjectEntry>();
			foreach ( var source in lump.Entities )
			{
				var entity = ResolveEntity( source.Values, lighting );
				if ( entity.TypeName == "env_soundscape" ) CreateSoundscape( root, entity );
				if ( entity.TypeName is "path_particle_rope_clientside" or "path_particle_rope" )
					cables.Create( root, entity );
				entities.Add( entity );
				if ( source.Connections is { Length: > 0 } ) objects.AddOutputs( entity, source.Connections );
			}
			Host.CreateMapEntities( root, entities, starts, objects );
			objects.Connect( root, entities );
		}

		if ( physics is not null )
		{
			var collider = geometry.AddComponent<PhysicsCollider>( false );
			collider.Static = true;
			collider.Physics = physics;
			if ( starts.Count > 0 )
			{
				// Only the temporary build scene needs to check the starts against world collision.
				collider.OnComponentEnabled = () =>
				{
					collider.OnComponentEnabled = null;
					GameMount.CreateSpawnPoints( root, starts );
				};
			}
			collider.Enabled = true;
		}

		// Procedural models made by the mount need to live as long as the serialized scene.
		foreach ( var renderer in root.GetComponentsInChildren<ModelRenderer>( true ) )
		{
			if ( renderer.Model is { IsProcedural: true } model ) models.Add( model );
		}

		var probes = new ProbeLookup();
		foreach ( var volume in root.GetComponentsInChildren<LightProbeVolume>( true ) )
			if ( volume.Enabled && volume.Handshake != 0 && volume.Texture is { IsError: false } ) probes.Add( volume );

		foreach ( var obj in world.Objects )
		{
			if ( obj.BlockLight && obj.NoShadows ) continue;
			if ( obj.IsAggregate ) AddAggregate( geometry, obj, probes );
			else AddObject( geometry, obj, probes );
		}
	}

	protected override void OnSceneUnloaded()
	{
		models.Clear();
		overlays.Clear();
		lightingTextures.Clear();
		waterVolumes.Clear();
		physics = playerClip = null;
	}

	// Only the scene is indexed. Its own files are resolved as children of the scene, so
	// two maps can supply the same material name without modifying the global search path.
	bool Open()
	{
		lock ( this )
		{
			if ( IsShutdown || parent.IsDisposed || invalidArchive ) return false;
			if ( local is not null ) return true;
			Content source = null;
			try
			{
				source = new Content( Host, Path, parent );
				const string suffix = "/world.vwrld_c";
				var worlds = source.AddArchive( archive, packed ).Where( x => x.EndsWith( suffix, StringComparison.OrdinalIgnoreCase ) );
				if ( worlds.Take( 2 ).ToArray() is not [var world] )
				{
					// An archive without a unique world stays a miss until the mount is refreshed.
					invalidArchive = true;
					return false;
				}

				folder = world[..^suffix.Length];
				if ( Parent is null && Host.GetMapDependencyArchive( Name, folder ) is { } dependency && Host.Files.FileExists( dependency ) )
					source.AddArchive( dependency );
				local = source;
				source = null;
				return !IsShutdown;
			}
			finally
			{
				source?.Dispose();
			}
		}
	}

	protected override ResourceLoader ResolveChild( string name, out ResourceType type )
	{
		type = default;
		// A referenced world is a separate VPK, either embedded in this map or
		// installed relative to the game's maps directory. Only the parent is indexed.
		if ( Parent is null && name.StartsWith( "maps/", StringComparison.Ordinal ) && name.EndsWith( ".scene", StringComparison.Ordinal ) )
		{
			if ( !Open() ) return null;
			type = ResourceType.Scene;
			var path = System.IO.Path.ChangeExtension( name, ".vpk" );
			if ( local.Contains( path ) ) return new WorldScene( local, path, true );
			if ( packed || path.Contains( ':' ) ) return null;

			var external = System.IO.Path.Join( System.IO.Path.GetDirectoryName( archive ), path["maps/".Length..] );
			return Host.Files.FileExists( external ) ? new WorldScene( local, external, false ) : null;
		}

		const string soundscape = ".sndscape";
		if ( name.EndsWith( soundscape, StringComparison.OrdinalIgnoreCase ) )
		{
			if ( !Open() || !Soundscapes.TryGetValue( name[..^soundscape.Length], out var loops ) ) return null;
			type = ResourceType.GameResource;
			return new SoundscapeLoader( loops );
		}

		if ( name.EndsWith( ".vpost.vmat", StringComparison.OrdinalIgnoreCase ) )
		{
			var profile = name[..^5];
			if ( !Open() || !local.Contains( profile + "_c", includeParents: true ) ) return null;
			type = ResourceType.Material;
			return new PostProcessLoader( local, profile );
		}

		var file = name.EndsWith( ".vpcf.prefab", StringComparison.Ordinal ) ? name[..^7] + "_c" : name + "_c";
		var kind = Content.ResourceKind( System.IO.Path.GetExtension( file.AsSpan() ).TrimStart( '.' ) );
		if ( kind is not (ResourceType.Model or ResourceType.Material or ResourceType.Texture or ResourceType.Sound or ResourceType.PrefabFile) ) return null;
		if ( !Open() || !local.Contains( file ) ) return null;
		type = kind.Value;
		return local.CreateLoader( type, file );
	}

	void CreateSoundscape( GameObject root, MapLoader.ObjectEntry entity )
	{
		if ( entity.GetValue<bool>( "startdisabled" ) || entity.GetString( "soundevent" ) is not { Length: > 0 } name ) return;
		if ( !Soundscapes.ContainsKey( name ) || GameResource.Load<Soundscape>( $"{Path}/{name}.sndscape" ) is not { } soundscape ) return;

		var radius = entity.GetValue<float>( "radius" );
		var go = new GameObject( root, false, name ) { LocalPosition = entity.Position };
		var trigger = go.AddComponent<SoundscapeTrigger>();
		trigger.Soundscape = soundscape;
		trigger.Type = radius == -1 ? SoundscapeTrigger.TriggerType.Point : SoundscapeTrigger.TriggerType.Sphere;
		trigger.Radius = radius;
		trigger.StayActiveOnExit = true;
		go.Enabled = true;
	}

	string ProfilePath( string path )
	{
		path = path.Replace( '\\', '/' ).TrimStart( '/' );
		return local.Contains( path + "_c", includeParents: true ) ? $"{Path}/{path}.vmat" : null;
	}

	MapLoader.ObjectEntry ResolveEntity( Dictionary<uint, string> entity, ProbeLighting lighting )
	{
		var source = new MapLoader.ObjectEntry( entity );
		if ( source.TypeName == "func_water" ) ReadWater( source );

		var values = new Dictionary<uint, string>( entity.Count );
		foreach ( var (key, value) in entity )
		{
			values[key] = System.IO.Path.GetExtension( value.AsSpan() ) switch
			{
				".vmap" when Parent is null => $"{Path}/{System.IO.Path.ChangeExtension( value, ".scene" ).Replace( '\\', '/' )}",
				".vpost" => ProfilePath( value ),
				".vpcf" when key == new StringToken( "effect_name" ).Value
					&& entity.GetValueOrDefault( new StringToken( "classname" ).Value ) is "info_particle_system" or "env_particle_glow"
					=> local.FindDependency( value, ResourceType.PrefabFile ),
				".vmdl" => local.FindDependency( value, ResourceType.Model ),
				".vmat" => local.FindDependency( value, ResourceType.Material ),
				".vtex" => local.FindDependency( value, ResourceType.Texture ),
				".vsnd" => local.FindDependency( value, ResourceType.Sound ),
				_ => value
			};
		}
		lighting.Resolve( source, values );
		return new MapLoader.ObjectEntry( values );
	}
}
