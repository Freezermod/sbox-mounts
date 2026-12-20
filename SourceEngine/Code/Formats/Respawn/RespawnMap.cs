using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using Sandbox.Mounting;

namespace Source1;

/// <summary>
/// A Titanfall 2 map (rBSP version 37). Lumps live in the .bsp or, when patched, in "map.bsp.XXXX.bsp_lump" files;
/// entities are split between the entity lump and "map_env/fx/script/snd/spawn.ent".
/// </summary>
internal sealed class RespawnBsp
{
	public const int Entities = 0x00, TexData = 0x02, Vertices = 0x03, Models = 0x0E, Normals = 0x1E, GameLump = 0x23,
		TexDataStrings = 0x2B, TexDataTable = 0x2C, VertsUnlit = 0x47, VertsLitFlat = 0x48, VertsLitBump = 0x49,
		VertsUnlitTs = 0x4A, MeshIndices = 0x4F, Meshes = 0x50, MeshBounds = 0x51, MaterialSorts = 0x52;

	private readonly R2.Mount _mount;
	private readonly string _path;
	private readonly byte[] _bsp;

	public RespawnBsp( R2.Mount mount, string path )
	{
		_mount = mount;
		_path = path;
		_bsp = mount.GetFileBytes( path );
		if ( _bsp.Length < 16 + 128 * 16 || BinaryPrimitives.ReadUInt32LittleEndian( _bsp ) != 0x50534272 )
			throw new InvalidDataException( $"{path}: not an rBSP." );
		if ( BinaryPrimitives.ReadUInt16LittleEndian( _bsp.AsSpan( 4 ) ) != 37 )
			throw new InvalidDataException( $"{path}: unsupported rBSP version." );
	}

	public (int Offset, int Length) LumpRange( int lump ) => (
		BinaryPrimitives.ReadInt32LittleEndian( _bsp.AsSpan( 16 + lump * 16 ) ),
		BinaryPrimitives.ReadInt32LittleEndian( _bsp.AsSpan( 20 + lump * 16 ) ) );

	public byte[] Lump( int lump )
	{
		if ( _mount.TryOpenContentFile( $"{_path}.{lump:x4}.bsp_lump", out var stream ) )
		{
			using ( stream )
			{
				var bytes = new byte[stream.Length];
				stream.ReadExactly( bytes );
				return bytes;
			}
		}
		var (offset, length) = LumpRange( lump );
		return length <= 0 || offset < 0 || (long)offset + length > _bsp.Length ? [] : _bsp.AsSpan( offset, length ).ToArray();
	}

	public T[] Lump<T>( int lump ) where T : unmanaged
	{
		var bytes = Lump( lump );
		// Whole records only, as the engine reads them.
		var length = bytes.Length - bytes.Length % System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
		return LumpReader<T>.ReadLump( bytes, 0, length );
	}

	public IEnumerable<string> EntityText()
	{
		yield return Encoding.UTF8.GetString( Lump( Entities ) );
		var stem = _path[..^4];
		foreach ( var suffix in new[] { "_env", "_fx", "_script", "_snd", "_spawn" } )
			if ( _mount.TryOpenContentFile( $"{stem}{suffix}.ent", out var stream ) )
				using ( var reader = new StreamReader( stream ) )
					yield return reader.ReadToEnd();
	}

	public static List<Dictionary<string, string>> ParseEntities( string text )
	{
		var entities = new List<Dictionary<string, string>>();
		Dictionary<string, string> current = null;
		var position = 0;
		string Token()
		{
			while ( position < text.Length && text[position] != '"' && text[position] != '{' && text[position] != '}' )
				position++;
			if ( position >= text.Length )
				return null;
			if ( text[position] != '"' )
				return text[position++].ToString();
			var end = text.IndexOf( '"', position + 1 );
			if ( end < 0 )
				return null;
			var token = text[(position + 1)..end];
			position = end + 1;
			return "\"" + token;
		}
		while ( Token() is { } token )
		{
			if ( token == "{" )
				current = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
			else if ( token == "}" && current is not null )
			{
				entities.Add( current );
				current = null;
			}
			else if ( token[0] == '"' && current is not null && Token() is { } value && value[0] == '"' )
				current[token[1..]] = value[1..];
		}
		return entities;
	}

	[StructLayout( LayoutKind.Sequential, Pack = 1 )]
	public struct TexDataEntry
	{
		public Vector3 Reflectivity;
		public int NameIndex, Width, Height, ViewWidth, ViewHeight, Flags;
	}

	[StructLayout( LayoutKind.Sequential, Pack = 1 )]
	public struct ModelEntry
	{
		public Vector3 Mins, Maxs;
		public int FirstMesh, MeshCount;
	}

	[StructLayout( LayoutKind.Sequential, Pack = 1 )]
	public struct MeshEntry
	{
		public int FirstIndex;
		public ushort TriangleCount;
		public short FirstVertex, VertexCount;
		public byte VertexType, Unused;
		public int Styles;
		public short LuxelOriginX, LuxelOriginY;
		public byte LuxelMaxX, LuxelMaxY;
		public ushort MaterialSort;
		public uint Flags;
	}

	[StructLayout( LayoutKind.Sequential, Pack = 1 )]
	public struct MaterialSortEntry
	{
		public short TexData, Lightmap, Cubemap, LastVertexOffset;
		public int FirstVertex;
	}

	/// <summary>Each mesh's bounds (lump 0x51: centre, then half-extents, 32 bytes).</summary>
	public BBox[] MeshBoxes()
	{
		var data = Lump( MeshBounds );
		var boxes = new BBox[data.Length / 32];
		for ( var i = 0; i < boxes.Length; i++ )
		{
			var centre = ReadVector3( data.AsSpan( i * 32 ) );
			var extents = ReadVector3( data.AsSpan( i * 32 + 16 ) );
			boxes[i] = new BBox( centre - extents, centre + extents );
		}
		return boxes;
	}

	public string[] TextureNames()
	{
		var strings = Lump( TexDataStrings );
		var table = Lump<int>( TexDataTable );
		return Lump<TexDataEntry>( TexData ).Select( entry =>
		{
			var start = table[entry.NameIndex];
			var end = Array.IndexOf( strings, (byte)0, start );
			return Encoding.UTF8.GetString( strings, start, (end < 0 ? strings.Length : end) - start ).Replace( '\\', '/' ).ToLowerInvariant();
		} ).ToArray();
	}

	/// <summary>
	/// Baked sky lightmap pages: headers (lump 0x53: type, width, height) and lump 0x62, which holds per page a colour
	/// plane then a direction plane, both RGBA8 (the world shader's lightmapTexture0 and lightmapTexture1).
	/// </summary>
	public (int Width, int Height, byte[] Color, byte[] Direction)[] LightmapPages() => Pages( 0x62 );

	/// <summary>
	/// The real-time-light lightmap (lump 0x69), laid out like the sky one: per page the texels' light IDs, a uint each
	/// (a page index in the top byte, four 6-bit slots below it, 63 for empty; slots index lump 0x7A), then those four
	/// lights' baked visibilities, RGBA8 (the world shader's lightmapTexture_RealTimeLightIDs and _RealTimeLightVisibilities).
	/// </summary>
	public (int Width, int Height, byte[] Color, byte[] Direction)[] RealTimeLightPages() => Pages( 0x69 );

	/// <summary>World light indices for each real-time-light page's 63 slots (lump 0x7A, s_realTimeLightIDs).</summary>
	public ushort[] RealTimeLightTable() => Lump<ushort>( 0x7A );

	/// <summary>
	/// Light probes (lump 0x65), 48 bytes each: int16 ambientSH[3][4] and skyDirSunVis[4] (both / 8192: bounce light as
	/// linear SH per colour, the dominant sky direction scaled by how much sky is seen, and sun visibility), then up to four
	/// static lights (u8 weights at 32, int16 light slots at 36; see RespawnMapLoader.ProbeLightResolver).
	/// </summary>
	public byte[] LightProbes() => Lump( 0x65 );

	/// <summary>
	/// Light probe sample points (lump 0x68, 20 bytes): a position and the probe (lump 0x65) lighting it. Probes with the
	/// same lighting are shared, so several points can name one probe.
	/// </summary>
	public (Vector3 Position, int Probe)[] LightProbeRefs()
	{
		var data = Lump( 0x68 );
		var refs = new (Vector3, int)[data.Length / 20];
		for ( var i = 0; i < refs.Length; i++ )
			refs[i] = (ReadVector3( data.AsSpan( i * 20 ) ), BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( i * 20 + 12 ) ));
		return refs;
	}

	/// <summary>A world light (lump 0x36, version 3: Source's dworldlight_t plus three fields, 112 bytes).</summary>
	public readonly record struct WorldLight( Vector3 Origin, Vector3 Intensity, Vector3 Normal, int Type, float StopDot, float StopDot2,
		float Exponent, float Radius, float Linear, float Quadratic, int Flags );

	// emittype_t: 1 point, 2 spot, 3 sun (emit_skylight), 5 sky ambient.
	public const int PointLight = 1, SpotLight = 2, SunLight = 3, SkyAmbientLight = 5;

	public WorldLight[] WorldLights()
	{
		var data = Lump( 0x36 );
		var lights = new WorldLight[data.Length / 112];
		for ( var i = 0; i < lights.Length; i++ )
		{
			var start = i * 112;
			var r = data.AsSpan( start, 112 );
			float F( int offset ) => BinaryPrimitives.ReadSingleLittleEndian( data.AsSpan( start + offset ) );
			lights[i] = new WorldLight( ReadVector3( r ), ReadVector3( r[12..] ), ReadVector3( r[24..] ), BinaryPrimitives.ReadInt32LittleEndian( r[52..] ),
				F( 60 ), F( 64 ), F( 68 ), F( 72 ), F( 80 ), F( 84 ), BinaryPrimitives.ReadInt32LittleEndian( r[88..] ) );
		}
		return lights;
	}

	private (int Width, int Height, byte[] Color, byte[] Direction)[] Pages( int lump )
	{
		var headers = Lump( 0x53 );
		var data = Lump( lump );
		var pages = new List<(int, int, byte[], byte[])>();
		var offset = 0;
		for ( var i = 0; i + 8 <= headers.Length; i += 8 )
		{
			int width = BinaryPrimitives.ReadUInt16LittleEndian( headers.AsSpan( i + 4 ) );
			int height = BinaryPrimitives.ReadUInt16LittleEndian( headers.AsSpan( i + 6 ) );
			var plane = width * height * 4;
			if ( offset + plane * 2 > data.Length )
				break;
			pages.Add( (width, height, data.AsSpan( offset, plane ).ToArray(), data.AsSpan( offset + plane, plane ).ToArray()) );
			offset += plane * 2;
		}
		return pages.ToArray();
	}

	public readonly record struct StaticProp( Vector3 Origin, Angles Angles, float Scale, int Model, byte Solid, int Skin );

	/// <summary>Static props from the "sprp" game lump (version 13: names, then three counts, then 64-byte props).</summary>
	public (string[] Models, StaticProp[] Props) StaticProps()
	{
		var lump = Lump( GameLump );
		if ( lump.Length < 4 )
			return ([], []);
		var count = BinaryPrimitives.ReadInt32LittleEndian( lump );
		var lumpOffset = LumpRange( GameLump ).Offset;
		for ( var i = 0; i < count; i++ )
		{
			var entry = lump.AsSpan( 4 + i * 16 );
			if ( BinaryPrimitives.ReadUInt32LittleEndian( entry ) != 0x73707270 || BinaryPrimitives.ReadUInt16LittleEndian( entry[6..] ) != 13 )
				continue;
			// Game lump offsets are absolute positions in the .bsp, even when the lump comes from a .bsp_lump file.
			var data = lump.AsSpan( BinaryPrimitives.ReadInt32LittleEndian( entry[8..] ) - lumpOffset, BinaryPrimitives.ReadInt32LittleEndian( entry[12..] ) );
			var names = new string[BinaryPrimitives.ReadInt32LittleEndian( data )];
			for ( var n = 0; n < names.Length; n++ )
			{
				var name = data.Slice( 4 + n * 128, 128 );
				var end = name.IndexOf( (byte)0 );
				names[n] = Encoding.UTF8.GetString( end < 0 ? name : name[..end] ).Replace( '\\', '/' );
			}
			var props = data[(4 + names.Length * 128)..];
			var result = new StaticProp[BinaryPrimitives.ReadInt32LittleEndian( props )];
			for ( var p = 0; p < result.Length; p++ )
			{
				var prop = props.Slice( 12 + p * 64, 64 );
				var origin = ReadVector3( prop );
				var angles = ReadVector3( prop[12..] );
				result[p] = new StaticProp( origin, new Angles( angles.x, angles.y, angles.z ),
					BinaryPrimitives.ReadSingleLittleEndian( prop[24..] ), BinaryPrimitives.ReadUInt16LittleEndian( prop[28..] ), prop[30],
					BinaryPrimitives.ReadInt16LittleEndian( prop[32..] ) );
			}
			return (names, result);
		}
		return ([], []);
	}

	internal static Vector3 ReadVector3( ReadOnlySpan<byte> data ) => new( BinaryPrimitives.ReadSingleLittleEndian( data ),
		BinaryPrimitives.ReadSingleLittleEndian( data[4..] ), BinaryPrimitives.ReadSingleLittleEndian( data[8..] ) );
	internal static Vector2 ReadVector2( ReadOnlySpan<byte> data ) => new( BinaryPrimitives.ReadSingleLittleEndian( data ),
		BinaryPrimitives.ReadSingleLittleEndian( data[4..] ) );
}

/// <summary>
/// Builds a map's scene, or with <paramref name="skybox"/> its 3D skybox: the room around the sky_camera, drawn by the map's
/// <see cref="Skybox3D"/> at the camera's skyscale.
/// </summary>
internal sealed partial class RespawnMapLoader( string path, bool skybox = false ) : SceneLoader<SourceGameMount>
{
	private R2.Mount Mount => (R2.Mount)Host;
	private readonly List<Model> _models = [];

	private string MapName => System.IO.Path.GetFileNameWithoutExtension( path ).ToLowerInvariant();

	/// <summary>The level's name in the game's menus: a campaign level's mission (#SP_*_CAMPAIGN_NAME), a multiplayer map's #MP_*.</summary>
	public override string Title => skybox ? null
		: R2.Mount.Localize( MapName.StartsWith( "sp_" ) ? $"#{MapName}_campaign_name" : $"#{MapName}" ) is { } title && !title.StartsWith( '#' ) ? title : null;

	/// <summary>
	/// The level's picture in the game's menus: a multiplayer map's lobby image (menu_private_match.nut's mapImages, three of
	/// them named apart from their map), a campaign level's mission select image from sp_levels, which only each mission's
	/// first map has, so the mission's other maps take its.
	/// </summary>
	protected override Texture GetThumbnail()
	{
		var name = MapName;
		var image = name switch
		{
			"mp_angel_city" => "loadscreens/mp_angle_city_r2_lobby",
			"mp_lf_stacks" => "loadscreens/mp_stacks_lobby",
			"mp_lf_meadow" => "loadscreens/mp_meadow_lobby",
			_ when name.StartsWith( "mp_" ) => $"loadscreens/{name}_lobby",
			_ => MissionImage( name ),
		};
		return image is null ? null : Mount.Assets?.LoadUiImage( image );
	}

	private string MissionImage( string level )
	{
		var levels = Mount.Assets?.ReadDataTable( "datatable/sp_levels.rpak" ) ?? [];
		var mission = levels.FirstOrDefault( row => row.GetValueOrDefault( "level" ) == level )?.GetValueOrDefault( "levelNum" );
		return levels.FirstOrDefault( row => row.GetValueOrDefault( "levelNum" ) == mission && !string.IsNullOrEmpty( row.GetValueOrDefault( "missionSelectImage" ) ) )
			?.GetValueOrDefault( "missionSelectImage" );
	}

	/// <summary>The 3D skybox: the sky room's bounds, the sky_camera in it and how much bigger the room draws.</summary>
	private readonly record struct SkyRoom( BBox Bounds, Vector3 Origin, float Scale );

	/// <summary>
	/// The level's sky_camera. Maps can carry others for scripted moments (mp_angel_city's skybox_cam_intro); the level's
	/// is named skybox_cam_level.
	/// </summary>
	private static Dictionary<string, string> FindSkyCamera( List<Dictionary<string, string>> entities )
	{
		var cameras = entities.Where( e => e.GetValueOrDefault( "classname" ) == "sky_camera" ).ToList();
		return cameras.FirstOrDefault( e => e.GetValueOrDefault( "targetname" ) == "skybox_cam_level" ) ?? cameras.FirstOrDefault();
	}

	/// <summary>
	/// The room the sky_camera sits in: the smallest sky-walled mesh (mesh flag 0x4, the toolsskybox shell) holding the
	/// camera, which is how mp_angel_city's room is bounded though it pokes into world_mins/world_maxs. Failing that, the
	/// meshes whose bounds hold the camera and lie outside the playable world, so no level geometry passing under the room
	/// is taken for it.
	/// </summary>
	private static SkyRoom? FindSkyRoom( List<Dictionary<string, string>> entities, BBox[] meshBoxes, RespawnBsp.MeshEntry[] meshes )
	{
		var camera = FindSkyCamera( entities );
		if ( camera is null )
			return null;
		var origin = ParseVector( camera.GetValueOrDefault( "origin" ) );
		var scale = float.TryParse( camera.GetValueOrDefault( "skyscale" ) ?? camera.GetValueOrDefault( "scale" ), System.Globalization.NumberStyles.Float,
			System.Globalization.CultureInfo.InvariantCulture, out var s ) && s > 0 ? s : 16;
		var shell = Enumerable.Range( 0, Math.Min( meshBoxes.Length, meshes.Length ) )
			.Where( m => (meshes[m].Flags & 4) != 0 && meshBoxes[m].Contains( origin ) )
			.Select( m => meshBoxes[m] )
			.OrderBy( box => box.Volume )
			.Cast<BBox?>()
			.FirstOrDefault();
		if ( shell is { } walls )
			return new SkyRoom( walls, origin, scale );
		var worldspawn = entities.FirstOrDefault( e => e.GetValueOrDefault( "classname" ) == "worldspawn" );
		BBox? world = worldspawn?.GetValueOrDefault( "world_mins" ) is { } mins && worldspawn.GetValueOrDefault( "world_maxs" ) is { } maxs
			? new BBox( ParseVector( mins ), ParseVector( maxs ) ) : null;
		BBox? room = null;
		foreach ( var box in meshBoxes )
		{
			if ( !box.Contains( origin ) || world is { } w && w.Overlaps( box ) )
				continue;
			room = room is { } r ? r.AddBBox( box ) : box;
		}
		return room is { } bounds ? new SkyRoom( bounds, origin, scale ) : null;
	}

	protected override void BuildScene()
	{
		_models.Clear();
		var timer = System.Diagnostics.Stopwatch.StartNew();
		var (pakLoads, pakSeconds) = (RespawnAssets.PakLoads, RespawnAssets.PakSeconds);
		var bsp = new RespawnBsp( Mount, path );
		var entities = bsp.EntityText().SelectMany( RespawnBsp.ParseEntities ).ToList();
		var meshBoxes = bsp.MeshBoxes();
		var sky = FindSkyRoom( entities, meshBoxes, bsp.Lump<RespawnBsp.MeshEntry>( RespawnBsp.Meshes ) );
		if ( skybox && sky is null )
			return;
		// The map leaves out the sky room, the skybox keeps only it.
		bool Keep( Vector3 position ) => skybox == (sky is { } room && room.Bounds.Contains( position ));

		var world = new GameObject( true, skybox ? "3d skybox content" : "worldspawn" );
		if ( skybox )
			world.Tags.Add( "skybox" );
		var worldLights = bsp.WorldLights();
		var skyColor = SkyColor( worldLights );
		// The world lights as the shaders' records, for the lightmaps' real-time lights and the props' probe lights.
		var lightData = worldLights.Length > 0 ? CreateWorldLightTexture( worldLights ) : null;
		var models = BuildModels( bsp, skyColor, worldLights, lightData, mesh => mesh < meshBoxes.Length && Keep( meshBoxes[mesh].Center ) );
		var worldSeconds = timer.Elapsed.TotalSeconds;
		if ( models.Length > 0 && models[0] is { } worldModel )
		{
			var geometry = new GameObject( true, "world" ) { Parent = world, IsStatic = true };
			geometry.Tags.Add( "world" );
			geometry.AddComponent<ModelRenderer>().Model = worldModel;
			geometry.AddComponent<ModelCollider>().Model = worldModel;
		}

		BuildStaticProps( bsp, world, Keep );
		var propSeconds = timer.Elapsed.TotalSeconds - worldSeconds;
		BuildEntities( entities, models, world, Keep );
		if ( !skybox )
		{
			BuildLightProbeVolumes( bsp, world, skyColor, worldLights, Keep );
			BuildEnvironmentMaps( entities, world );
			BuildFog( entities, world );
		}
		if ( !skybox && sky is { } skyRoom )
		{
			var skyboxPath = $"mount://{Host.Ident}/{path}_skybox.scene";
			var go = new GameObject( true, "3d skybox" )
			{
				Parent = world,
				LocalPosition = -skyRoom.Origin * skyRoom.Scale,
				LocalScale = new Vector3( skyRoom.Scale )
			};
			var component = go.AddComponent<Skybox3D>( false );
			component.SkyboxScene = SceneFile.Load( skyboxPath ) ?? throw new InvalidOperationException( $"{path}: could not load skybox scene '{skyboxPath}'." );
			component.Enabled = true;
		}
		Log.Info( $"{path}{(skybox ? " skybox" : "")}: built in {timer.Elapsed.TotalSeconds:0.0}s (world {worldSeconds:0.0}s, static props {propSeconds:0.0}s, "
			+ $"{RespawnAssets.PakLoads - pakLoads} RPak loads taking {RespawnAssets.PakSeconds - pakSeconds:0.0}s)" );
	}

	private static readonly Dictionary<uint, (int Lump, int Stride)> VertexLumps = new()
	{
		[0x000] = (RespawnBsp.VertsLitFlat, 36),
		[0x200] = (RespawnBsp.VertsLitBump, 44),
		[0x400] = (RespawnBsp.VertsUnlit, 20),
		[0x600] = (RespawnBsp.VertsUnlitTs, 28),
	};

	/// <summary>Every BSP model; meshes grouped by material, tool textures left out.</summary>
	private Model[] BuildModels( RespawnBsp bsp, Vector3 skyColor, RespawnBsp.WorldLight[] worldLights, Texture worldLightData, Func<int, bool> includeMesh )
	{
		var realTime = bsp.RealTimeLightPages();
		var lightTable = bsp.RealTimeLightTable();
		var lightData = realTime.Length > 0 && lightTable.Length > 0 ? worldLightData : null;
		// Pages become textures when a mesh first uses one, so the skybox doesn't upload the whole map's.
		var pages = bsp.LightmapPages();
		var lightmaps = pages.Select( ( page, i ) => new Lazy<Lightmap>( () => new Lightmap(
			CreateLightmapTexture( page.Width, page.Height, page.Color ),
			CreateLightmapTexture( page.Width, page.Height, page.Direction ),
			lightData is not null && i < realTime.Length ? CreateLightIdTexture( page.Width, page.Height, realTime[i].Color, lightTable, worldLights ) : null,
			lightData is not null && i < realTime.Length ? CreateLightmapTexture( page.Width, page.Height, realTime[i].Direction ) : null,
			lightData ) ) ).ToArray();
		var skyLight = new Color( skyColor.x, skyColor.y, skyColor.z );
		var names = bsp.TextureNames();
		var sorts = bsp.Lump<RespawnBsp.MaterialSortEntry>( RespawnBsp.MaterialSorts );
		var meshes = bsp.Lump<RespawnBsp.MeshEntry>( RespawnBsp.Meshes );
		var indices = bsp.Lump<ushort>( RespawnBsp.MeshIndices );
		var positions = bsp.Lump<Vector3>( RespawnBsp.Vertices );
		var normals = bsp.Lump<Vector3>( RespawnBsp.Normals );
		var vertexData = VertexLumps.ToDictionary( v => v.Key, v => bsp.Lump( v.Value.Lump ) );
		var materials = new Dictionary<string, Material>();
		var variants = new Dictionary<(string Name, int Lightmap), Material>();
		var result = new List<Model>();

		foreach ( var (modelIndex, model) in bsp.Lump<RespawnBsp.ModelEntry>( RespawnBsp.Models ).Index() )
		{
			var groups = new Dictionary<(string Name, int Lightmap), (List<Vertex> Vertices, List<int> Indices, Dictionary<long, int> Map)>();
			var collision = (Positions: new List<Vector3>(), Indices: new List<int>());
			for ( var m = model.FirstMesh; m < model.FirstMesh + model.MeshCount && m < meshes.Length; m++ )
			{
				if ( !includeMesh( m ) )
					continue;
				var mesh = meshes[m];
				var sort = sorts[mesh.MaterialSort];
				var name = names[sort.TexData];
				if ( name.StartsWith( "tools/" ) )
					continue;
				if ( !materials.TryGetValue( name, out var material ) )
					materials[name] = material = LoadWorldMaterial( name );
				if ( material is null || Mount.Assets?.IsEffectCard( material ) == true )
					continue;
				var type = mesh.Flags & 0x600;
				var (_, stride) = VertexLumps[type];
				var data = vertexData[type];
				// Lit vertex types (flat, bump) carry lightmap coordinates at +20; unlit ones have none.
				var lit = type is 0x000 or 0x200;
				var lightmap = lit && sort.Lightmap >= 0 && sort.Lightmap < lightmaps.Length ? sort.Lightmap : -1;
				var key = (name, lightmap);
				if ( !variants.ContainsKey( key ) )
					variants[key] = lightmap < 0 ? material : CreateLightmappedMaterial( name, lightmap, lightmaps[lightmap].Value, skyLight ) ?? material;
				if ( !groups.TryGetValue( key, out var group ) )
					groups[key] = group = ([], [], []);
				for ( var t = 0; t < mesh.TriangleCount * 3; t++ )
				{
					var vertex = sort.FirstVertex + indices[mesh.FirstIndex + t];
					var vertexKey = ((long)type << 32) | (uint)vertex;
					if ( !group.Map.TryGetValue( vertexKey, out var mapped ) )
					{
						var record = data.AsSpan( vertex * stride );
						var position = positions[BinaryPrimitives.ReadInt32LittleEndian( record )];
						var normal = normals[BinaryPrimitives.ReadInt32LittleEndian( record[4..] )];
						var uv = RespawnBsp.ReadVector2( record[8..] );
						var lightmapUv = lit ? RespawnBsp.ReadVector2( record[20..] ) : Vector2.Zero;
						mapped = group.Vertices.Count;
						group.Map.Add( vertexKey, mapped );
						group.Vertices.Add( new Vertex( position, normal, Vector3.Zero, new Vector4( uv.x, uv.y, 0, 0 ) )
						{
							TexCoord1 = new Vector4( lightmapUv.x, lightmapUv.y, 0, 0 )
						} );
					}
					group.Indices.Add( mapped );
					// Respawn winds triangles the other way round from the engine; swap the last two corners.
					if ( t % 3 == 2 )
						(group.Indices[^1], group.Indices[^2]) = (group.Indices[^2], group.Indices[^1]);
				}
			}
			if ( groups.Count == 0 )
			{
				result.Add( null );
				continue;
			}

			// A .vmdl resource name lets the serialized scene find the model again; the loader keeps it alive.
			var builder = Model.Builder.WithName( $"source1/{Host.Ident}/{path}/{(skybox ? "skybox_" : "")}{(modelIndex == 0 ? "world" : $"brush_{modelIndex}")}.vmdl" );
			foreach ( var (key, group) in groups )
			{
				var vertices = CollectionsMarshal.AsSpan( group.Vertices );
				ComputeTangents( vertices, group.Indices );
				var renderMesh = new Mesh( variants[key] );
				renderMesh.CreateVertexBuffer( group.Vertices.Count, group.Vertices );
				renderMesh.CreateIndexBuffer( group.Indices.Count, group.Indices );
				var bounds = new BBox( vertices[0].Position, vertices[0].Position );
				foreach ( var vertex in vertices )
					bounds = bounds.AddPoint( vertex.Position );
				renderMesh.Bounds = bounds;
				builder.AddMesh( renderMesh );

				var start = collision.Positions.Count;
				foreach ( var vertex in vertices )
					collision.Positions.Add( vertex.Position );
				foreach ( var index in group.Indices )
					collision.Indices.Add( start + index );
			}
			builder.AddCollisionMesh( collision.Positions, collision.Indices );
			var created = builder.Create();
			_models.Add( created );
			result.Add( created );
		}
		return result.ToArray();
	}

	/// <summary>
	/// RPak material, else a VMT shipped in the VPKs. Names with neither are dev and effect surfaces (team edge
	/// detection, holo grids, debugempty) that need Respawn's own shaders; they are left out rather than drawn as errors.
	/// </summary>
	private Material LoadWorldMaterial( string name )
	{
		if ( Mount.LoadExternalMaterial( name ) is { } material )
			return material;
		// Its VPK VMT is a "Basic" one, which would now draw; the game draws nothing.
		if ( name.Equals( "debug/debugempty", StringComparison.OrdinalIgnoreCase ) )
			return null;
		var vmt = $"materials/{name}.vmt";
		return Host.GetContentPath( vmt ) is null ? HoloGrid( name ) : Host.LoadContentMaterial( vmt );
	}

	/// <summary>
	/// mp_wargames' holo_map_grid variants are in neither the paks nor the VPKs; only the light blue one has a VMT, so the
	/// others are it retinted (linear tints, its own being $color2 [1 1.7 2]).
	/// </summary>
	private Material HoloGrid( string name )
	{
		const string prefix = "world/utility/holo_map_grid_", blue = prefix + "light_blue";
		if ( !name.StartsWith( prefix, StringComparison.OrdinalIgnoreCase ) || name.Equals( blue, StringComparison.OrdinalIgnoreCase )
			|| LoadWorldMaterial( blue ) is not { } source )
			return null;
		if ( name.Contains( "light_blue", StringComparison.OrdinalIgnoreCase ) )
			return source;
		var material = source.CreateCopy( $"source1/{Host.Ident}/materials/{name}.vmat" );
		material.Set( "g_vSourceColorTint", name.Contains( "red", StringComparison.OrdinalIgnoreCase ) ? new Vector3( 4.6f, 0.15f, 0.1f ) : new Vector3( 4.6f, 1.2f, 0.1f ) );
		return material;
	}

	private static Texture CreateLightmapTexture( int width, int height, byte[] rgba ) => new Texture2DBuilder()
		.WithFormat( ImageFormat.RGBA8888 )
		.WithSize( width, height )
		.WithData( rgba )
		.WithStaticUsage()
		.Finish();

	/// <summary>One lightmap page's textures, and the map's light data its real-time lights index.</summary>
	private sealed record Lightmap( Texture Color, Texture Direction, Texture LightIds, Texture LightVisibility, Texture Lights );

	/// <summary>An RPak material lit by one baked lightmap page. VMT fallbacks keep dynamic lighting.</summary>
	private Material CreateLightmappedMaterial( string name, int page, Lightmap lightmap, Color skyLight )
	{
		var material = Mount.Assets?.LoadMaterial( name, $"source1/{Host.Ident}/{path}/lightmap{page}/{RespawnAssets.NormalizeName( name )}.vmat" );
		if ( material is null )
			return null;
		material.SetFeature( "F_LIGHTMAP", 1 );
		material.Set( "g_tLightmapColor", lightmap.Color );
		material.Set( "g_tLightmapDirection", lightmap.Direction );
		material.Set( "g_vSkyLightColor", new Vector3( skyLight.r, skyLight.g, skyLight.b ) );
		material.Set( "g_flLightmapScale", LightScale );
		if ( lightmap.LightIds is not null )
		{
			material.Set( "R2RealTimeLightIds", lightmap.LightIds );
			material.Set( "R2RealTimeLightVisibility", lightmap.LightVisibility );
			material.Set( "R2WorldLights", lightmap.Lights );
		}
		return material;
	}

	/// <summary>
	/// The map's world lights as the world shader's HardwareLight records, four RGBA32F texels per light (a row each):
	/// (pos, rcpMaxRadius), (color, kind: 1 inverse-square falloff, 2 spot, 4 not a real-time light), (spotDir, spotBias),
	/// (spotExpSel, attenLinear, attenQuadratic, rcpMaxRadiusSq). Respawn's lights carry their falloff as a window that
	/// reaches zero at their radius (1 + linear d + quadratic d²); flag 0x20 marks the inverse-square ones instead, whose
	/// intensities are in the thousands. Spots fade linearly from stopdot2 to stopdot, squared as their exponent nears 2.
	/// </summary>
	private static Texture CreateWorldLightTexture( RespawnBsp.WorldLight[] lights )
	{
		var data = new byte[lights.Length * 4 * 16];
		for ( var i = 0; i < lights.Length; i++ )
		{
			var light = lights[i];
			var radius = light.Radius > 0 ? light.Radius : 0;
			var rcp = radius > 0 ? 1 / radius : 0;
			var kind = (light.Flags & 0x20) != 0 ? 1 : 0;
			var spotDir = Vector3.Zero;
			var spotBias = 0f;
			if ( light.Type == RespawnBsp.SpotLight )
			{
				kind |= 2;
				var k = 1 / MathF.Max( light.StopDot - light.StopDot2, 1e-4f );
				spotDir = -light.Normal * k;
				spotBias = -light.StopDot2 * k;
			}
			if ( light.Type is not (RespawnBsp.PointLight or RespawnBsp.SpotLight) )
				kind |= 4; // the sun stays s&box's shadowed directional light; sky ambient is the lightmaps' sky term
			float[] texels =
			[
				light.Origin.x, light.Origin.y, light.Origin.z, rcp,
				light.Intensity.x, light.Intensity.y, light.Intensity.z, kind,
				spotDir.x, spotDir.y, spotDir.z, spotBias,
				Math.Clamp( light.Exponent - 1, 0, 1 ), light.Linear * radius, light.Quadratic * radius * radius, rcp * rcp,
			];
			for ( var t = 0; t < texels.Length; t++ )
				BinaryPrimitives.WriteSingleLittleEndian( data.AsSpan( (i * 16 + t) * 4 ), texels[t] );
		}
		return new Texture2DBuilder().WithFormat( ImageFormat.RGBA32323232F ).WithSize( 4, lights.Length ).WithData( data ).WithStaticUsage().Finish();
	}

	/// <summary>
	/// A real-time-light page's light IDs resolved to world light indices, as the world shader resolves them: each texel's
	/// uint packs a page in its top byte and four 6-bit slots (63 empty) below; page * 63 + slot indexes the light table.
	/// Stored as 16-bit channels (65535 none) so the shader reads them exactly; lights that aren't real-time ones (the sun,
	/// sky ambient) are left out here, as the game's loop skips them.
	/// </summary>
	private static Texture CreateLightIdTexture( int width, int height, byte[] ids, ushort[] table, RespawnBsp.WorldLight[] lights )
	{
		var data = new byte[width * height * 8];
		for ( var texel = 0; texel < width * height; texel++ )
		{
			var packed = BinaryPrimitives.ReadUInt32LittleEndian( ids.AsSpan( texel * 4 ) );
			var page = (int)(packed >> 24);
			for ( var slot = 0; slot < 4; slot++ )
			{
				var field = (int)(packed >> (slot * 6)) & 63;
				var index = field == 63 || page * 63 + field >= table.Length ? ushort.MaxValue : table[page * 63 + field];
				if ( index < lights.Length && lights[index].Type is not (RespawnBsp.PointLight or RespawnBsp.SpotLight) )
					index = ushort.MaxValue;
				BinaryPrimitives.WriteUInt16LittleEndian( data.AsSpan( texel * 8 + slot * 2 ), index );
			}
		}
		return new Texture2DBuilder().WithFormat( ImageFormat.RGBA16161616 ).WithSize( width, height ).WithData( data ).WithStaticUsage().Finish();
	}

	/// <summary>The sky's colour: the brightest sky-ambient world light (maps also have a dim one for their 3D skybox).</summary>
	private static Vector3 SkyColor( RespawnBsp.WorldLight[] lights ) => lights
		.Where( light => light.Type == RespawnBsp.SkyAmbientLight )
		.Select( light => light.Intensity )
		.DefaultIfEmpty( Vector3.Zero )
		.MaxBy( intensity => intensity.x + intensity.y + intensity.z );

	private static void ComputeTangents( Span<Vertex> vertices, List<int> indices )
	{
		var tangents = new Vector3[vertices.Length];
		for ( var i = 0; i + 2 < indices.Count; i += 3 )
		{
			var (a, b, c) = (vertices[indices[i]], vertices[indices[i + 1]], vertices[indices[i + 2]]);
			var edge1 = b.Position - a.Position;
			var edge2 = c.Position - a.Position;
			var du1 = b.TexCoord0.x - a.TexCoord0.x;
			var dv1 = b.TexCoord0.y - a.TexCoord0.y;
			var du2 = c.TexCoord0.x - a.TexCoord0.x;
			var dv2 = c.TexCoord0.y - a.TexCoord0.y;
			var determinant = du1 * dv2 - du2 * dv1;
			if ( MathF.Abs( determinant ) < 1e-12f )
				continue;
			var tangent = (edge1 * dv2 - edge2 * dv1) / determinant;
			tangents[indices[i]] += tangent;
			tangents[indices[i + 1]] += tangent;
			tangents[indices[i + 2]] += tangent;
		}
		for ( var i = 0; i < vertices.Length; i++ )
		{
			var normal = vertices[i].Normal;
			var tangent = tangents[i] - normal * Vector3.Dot( normal, tangents[i] );
			if ( tangent.LengthSquared < 1e-12f )
				tangent = Vector3.Cross( MathF.Abs( normal.z ) > 0.9f ? Vector3.Forward : Vector3.Up, normal );
			vertices[i].Tangent = new Vector4( tangent.Normal, -1 );
		}
	}

	/// <summary>Static props, lit by the map's light probe volumes like everything else without lightmaps.</summary>
	private void BuildStaticProps( RespawnBsp bsp, GameObject world, Func<Vector3, bool> keep )
	{
		var (names, props) = bsp.StaticProps();
		if ( props.Length == 0 )
			return;
		var parent = new GameObject( true, "static_props" ) { Parent = world, IsStatic = true };
		var loaded = new Dictionary<int, Model>();
		for ( var p = 0; p < props.Length; p++ )
		{
			var prop = props[p];
			if ( (uint)prop.Model >= names.Length || !keep( prop.Origin ) )
				continue;
			if ( !loaded.TryGetValue( prop.Model, out var model ) )
				loaded[prop.Model] = model = LoadModel( names[prop.Model] );
			if ( model is null )
				continue;
			var go = new GameObject( true, System.IO.Path.GetFileNameWithoutExtension( names[prop.Model] ) )
			{
				Parent = parent,
				IsStatic = true,
				WorldPosition = prop.Origin,
				WorldRotation = prop.Angles.ToRotation(),
				WorldScale = prop.Scale > 0 ? prop.Scale : 1,
			};
			var renderer = go.AddComponent<ModelRenderer>();
			renderer.Model = model;
			if ( prop.Skin > 0 )
				renderer.MaterialGroup = $"Skin {prop.Skin}";
			if ( prop.Solid != 0 )
				go.AddComponent<ModelCollider>().Model = model;
		}
	}

	/// <summary>A model, or null when it's missing or is only atmosphere effect cards (see RespawnAssets.IsEffectCard).</summary>
	private Model LoadModel( string name )
	{
		// Some entities name dev models the game doesn't ship (models/dev/mp_titan_spawn.mdl).
		if ( Host.GetContentPath( name ) is null )
			return null;
		var model = Model.Load( $"mount://{Host.Ident}/{name}.vmdl" );
		if ( model is not { IsValid: true, IsError: false } )
			return null;
		return Mount.Assets is { } assets && model.Materials.Any() && model.Materials.All( assets.IsEffectCard ) ? null : model;
	}

	/// <summary>
	/// An npc_soldier placed at load, as the grunt for its model (or team: 2 IMC, 3 Militia) with its additionalequipment.
	/// </summary>
	private void BuildNpc( Dictionary<string, string> entity, GameObject parent, string classname, string model )
	{
		var prefab = classname switch
		{
			"npc_spectre" => "spectre",
			"npc_stalker" => "stalker",
			"npc_prowler" => "prowler",
			"npc_super_spectre" => "reaper",
			_ => System.IO.Path.GetFileNameWithoutExtension( model ).ToLowerInvariant() switch
			{
				"imc_grunt_smg" => "imc_grunt_smg",
				"imc_grunt_shotgun" => "imc_grunt_shotgun",
				"mlt_grunt_rifle" => "militia_grunt",
				_ => entity.GetValueOrDefault( "teamnumber" ) == "3" ? "militia_grunt" : "imc_grunt",
			},
		};
		var a = ParseVector( entity.GetValueOrDefault( "angles" ) );
		var go = new GameObject( true, entity.GetValueOrDefault( "targetname" ) ?? classname )
		{
			Parent = parent,
			WorldPosition = ParseVector( entity.GetValueOrDefault( "origin" ) ),
			WorldRotation = Rotation.FromYaw( a.y ),
		};
		var spawn = go.AddComponent<R2.NpcSpawn>();
		spawn.Prefab = $"mount://{Host.Ident}/entities/npcs/{prefab}.prefab";
		spawn.Weapon = entity.GetValueOrDefault( "additionalequipment" );
	}

	private static Vector3 ParseVector( string text )
	{
		var parts = (text ?? "").Split( ' ', StringSplitOptions.RemoveEmptyEntries );
		float Part( int i ) => i < parts.Length && float.TryParse( parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v ) ? v : 0;
		return new Vector3( Part( 0 ), Part( 1 ), Part( 2 ) );
	}

	/// <summary>
	/// A light entity's "r g b brightness" as Source turns it linear (TexLightToLinear: (c / 255)^2.2 * brightness / 255),
	/// which is what the map's own world light records hold (sp_beacon's sun: 255 237 211 1530 is 6, 5.11, 3.96).
	/// </summary>
	private static Color ParseColor( string text, float scale )
	{
		var c = ParseVector( text );
		var parts = (text ?? "").Split( ' ', StringSplitOptions.RemoveEmptyEntries );
		var brightness = parts.Length > 3 && float.TryParse( parts[3], System.Globalization.CultureInfo.InvariantCulture, out var b ) ? b / 255f : 1f;
		float Linear( float v ) => MathF.Pow( Math.Clamp( v, 0, 255 ) / 255f, 2.2f );
		return new Color( Linear( c.x ), Linear( c.y ), Linear( c.z ) ) * brightness * scale;
	}

	// Calibration knob: Respawn light colours carry a 0-255 brightness (a map sun is ~1000-2000); this maps sun, sky
	// and baked lightmap alike onto s&box intensities so their balance is kept.
	private const float LightScale = 0.5f;

	/// <summary>
	/// Maps carry two light_environments: a dim one lighting the 3D skybox and the real sun. The sun is the brighter.
	/// </summary>
	private static Dictionary<string, string> FindEnvironment( List<Dictionary<string, string>> entities ) => entities
		.Where( e => e.GetValueOrDefault( "classname" ) == "light_environment" )
		.MaxBy( e => ParseColor( e.GetValueOrDefault( "_light" ), 1 ) is var c ? c.r + c.g + c.b : 0 );

	private void BuildEntities( List<Dictionary<string, string>> entities, Model[] models, GameObject world, Func<Vector3, bool> keep )
	{
		var sunEntity = FindEnvironment( entities );
		var sun = new GameObject( true, "light_environment" ) { Parent = world };
		var angles = ParseVector( sunEntity?.GetValueOrDefault( "angles" ) );
		sun.WorldRotation = sunEntity is null ? Rotation.From( 50, 135, 0 ) : new Angles( angles.x, angles.y, 0 ).ToRotation();
		var light = sun.AddComponent<DirectionalLight>();
		light.LightColor = sunEntity is null ? Color.White * 3 : ParseColor( sunEntity.GetValueOrDefault( "_light" ), LightScale );
		// Light probe volumes give what they light (static props, dynamic models) the sun as indexed light 0; mixed shadows
		// keep the cascades on it. Lightmapped world surfaces aren't probe-lit and take it as a dynamic light.
		light.BakeLightIndex = 0;
		light.MixedShadows = true;
		// Mixed shadows skip static casters by default; the lightmaps hold no sun, so static props must still cast into it.
		light.IncludeStaticShadowCasters = true;
		// Only what's outside both the lightmaps and the light probe volumes takes this as its ambient.
		var ambient = sun.AddComponent<AmbientLight>();
		ambient.Color = sunEntity?.GetValueOrDefault( "_ambient" ) is { } ambientText ? ParseColor( ambientText, LightScale ) : Color.White * 0.2f;
		if ( !skybox )
			new GameObject( true, "sky" ) { Parent = world }.AddComponent<SkyBox2D>();

		var dynamic = new GameObject( true, "entities" ) { Parent = world };
		foreach ( var entity in entities )
		{
			var classname = entity.GetValueOrDefault( "classname" ) ?? "";
			var model = entity.GetValueOrDefault( "model" );
			if ( string.IsNullOrEmpty( model ) || classname.StartsWith( "trigger_" ) || classname.StartsWith( "func_window_hint" )
				|| !keep( ParseVector( entity.GetValueOrDefault( "origin" ) ) ) )
				continue;
			// Spawners are templates the level's scripts spawn from as it plays; nothing stands there at load.
			if ( entity.GetValueOrDefault( "spawner" ) == "1" )
				continue;
			if ( classname is "npc_soldier" or "npc_spectre" or "npc_stalker" or "npc_prowler" or "npc_super_spectre" && !skybox )
			{
				BuildNpc( entity, dynamic, classname, model );
				continue;
			}
			Model resource;
			if ( model.StartsWith( '*' ) )
				resource = int.TryParse( model.AsSpan( 1 ), out var index ) && index > 0 && index < models.Length ? models[index] : null;
			else if ( model.EndsWith( ".mdl", StringComparison.OrdinalIgnoreCase ) )
				resource = LoadModel( model.Replace( '\\', '/' ) );
			else
				continue;
			if ( resource is null )
				continue;
			var a = ParseVector( entity.GetValueOrDefault( "angles" ) );
			var go = new GameObject( true, entity.GetValueOrDefault( "targetname" ) ?? classname )
			{
				Parent = dynamic,
				WorldPosition = ParseVector( entity.GetValueOrDefault( "origin" ) ),
				WorldRotation = new Angles( a.x, a.y, a.z ).ToRotation(),
			};
			if ( float.TryParse( entity.GetValueOrDefault( "modelscale" ), System.Globalization.CultureInfo.InvariantCulture, out var scale ) && scale > 0 )
				go.WorldScale = scale;
			go.AddComponent<ModelRenderer>().Model = resource;
			if ( entity.GetValueOrDefault( "solid" ) != "0" )
				go.AddComponent<ModelCollider>().Model = resource;
		}

		if ( !skybox && entities.FirstOrDefault( e => e.GetValueOrDefault( "classname" ) is "info_spawnpoint_human_start" or "info_spawnpoint_human" or "info_player_start" ) is { } spawn )
		{
			var a = ParseVector( spawn.GetValueOrDefault( "angles" ) );
			new GameObject( true, "spawn" ) { Parent = world, WorldPosition = ParseVector( spawn.GetValueOrDefault( "origin" ) ), WorldRotation = new Angles( 0, a.y, 0 ).ToRotation() }
				.AddComponent<SpawnPoint>();
		}
	}
}
