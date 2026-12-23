using Sandbox;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using UnityMount.Formats;
using UnityMount.Phasmophobia;

namespace UnityMount.Resources;

internal sealed partial class UnitySurfaces( Workspace content, string prefix, Action<string> warn )
{
	const string Shader = "shaders/unity/phasmophobia_surface.shader";
	const string GroundShader = "shaders/unity/phasmophobia_ground.shader";
	readonly Dictionary<(Asset?, Asset?, uint?), Material> materials = [];
	readonly Dictionary<(Asset Asset, int Slice), (Texture Texture, int Usage, string Name)> textures = [];
	readonly Dictionary<Asset, UnityMesh> meshes = [];
	readonly Dictionary<Asset, (Material Material, Color Deep)> waters = [];
	readonly HashSet<Material> mappedEmission = [];

	public UnityMesh Mesh( Asset asset )
	{
		if ( meshes.TryGetValue( asset, out var mesh ) ) return mesh;
		return meshes[asset] = UnityMesh.Read( asset );
	}

	public void ClearMeshes() => meshes.Clear();

	public bool HasEmissionMap( Material material ) => mappedEmission.Contains( material );

	public Material Material( Asset? source, Asset? baked = null, uint? renderingLayers = 1 )
	{
		if ( materials.TryGetValue( (source, baked, renderingLayers), out var existing ) ) return existing;
		var id = source is { } asset ? $"{asset.File.Name}/{asset.Id}" : "default";
		var name = $"{prefix}/materials/{id}/{baked?.Id ?? 0}";
		if ( renderingLayers is null ) name += "/no_probes";
		else if ( renderingLayers != 1 ) name += $"/layers_{renderingLayers}";
		Material material = null;
		if ( source is { } file )
		{
			try
			{
				var input = SurfaceAsset.Read( file );
				if ( content.Resolve( file.File, input.Shader, UnityClass.Shader ) is { } shader &&
					content.ShaderName( shader ) == "Shader Graphs/UV_Light_Reveal" )
					return materials[(source, baked, renderingLayers)] = Reveal( name, file, ResolveSurface( shader, input ) ?? input );
				if ( input.Floats.TryGetValue( "_RefractionIOR", out var ior ) && ior is > 1 and < 4 &&
					content.Resolve( file.File, input.Shader, UnityClass.Shader ) is { } glass &&
					content.ShaderName( glass ).Contains( "Alpha Blend Refractive", StringComparison.Ordinal ) )
				{
					material = Sandbox.Material.Create( name, "shaders/unity/phasmophobia_refraction.shader" );
					material.Set( "g_flIor", ior );
					material.Set( "g_flSmoothness", Math.Clamp( input.Floats.GetValueOrDefault( "_Smoothness", 0.95f ), 0, 1 ) );
					return materials[(source, baked, renderingLayers)] = material;
				}
				var layers = input.Textures.GetValueOrDefault( "_Base_Color_Texture_Array" );
				var painted = input.Floats.ContainsKey( "_Texture_Array_Index_TS1" )
					? content.Resolve( file.File, layers.Texture, UnityClass.Texture2DArray )
					: null;
				material = Sandbox.Material.Create( name, painted is not null ? GroundShader : Shader );
				if ( painted is { } array ) BindPaintedGround( material, file, input, layers, array );
				else
				{
					if ( !TryBindLit( material, file, input, baked is null ? renderingLayers : null ) ) BindSurface( material, file, input );
					BindVegetation( material, input );
				}
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				warn( $"Could not load Unity material {file.File.Name}:{file.Id}. {error.Message}" );
			}
		}
		material ??= Sandbox.Material.Create( name, Shader );
		if ( baked is { } map && Texture( map ).Texture is { IsError: false } lightmap )
		{
			material.SetFeature( "F_UNITY_LIGHTMAP", 1 );
			BindTexture( material, "g_tUnityLightmap", lightmap );
		}
		return materials[(source, baked, renderingLayers)] = material;
	}

	readonly Dictionary<Asset, Material> rainGlass = [];
	public Material RainGlass( Asset source )
	{
		if ( rainGlass.TryGetValue( source, out var existing ) ) return existing;
		rainGlass[source] = null;
		try
		{
			var input = SurfaceAsset.Read( source );
			if ( !input.Textures.TryGetValue( "_RaindripsTexture", out var binding ) ||
				content.Resolve( source.File, binding.Texture, UnityClass.Texture2D ) is not { } asset ||
				Texture( asset ).Texture is not { IsError: false } texture ) return null;
			var material = Sandbox.Material.Create( $"{prefix}/rain/{source.File.Name}/{source.Id}", "shaders/unity/phasmophobia_rainglass.shader" );
			material.SetFeature( "F_TRANSLUCENT", 1 );
			BindTexture( material, "g_tDrips", texture );
			var f = input.Floats;
			material.Set( "g_vDrips", new Vector4( f.GetValueOrDefault( "_RaindripsTiling", 1 ), f.GetValueOrDefault( "_Raindripsspeed" ),
				f.GetValueOrDefault( "_NormalStrength" ), f.GetValueOrDefault( "_DistortionStrength" ) * f.GetValueOrDefault( "_Distortion" ) ) );
			material.Set( "g_vFilm", new Vector4( f.GetValueOrDefault( "_RainAlpha" ), f.GetValueOrDefault( "_RainMetallic" ),
				f.GetValueOrDefault( "_RainSmoothness" ), 0 ) );
			// Both window graphs use the first spots layer. The other two have zero amount.
			material.Set( "g_vSpots", new Vector4( f.GetValueOrDefault( "_Spotssize" ), f.GetValueOrDefault( "_Spotsamount" ),
				f.GetValueOrDefault( "_SpotsStrength" ), f.GetValueOrDefault( "_SpotsSpeed" ) ) );
			material.Set( "g_flSpotLife", f.GetValueOrDefault( "_SpotsLife" ) );
			return rainGlass[source] = material;
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			warn( $"Could not load rain glass {source.File.Name}:{source.Id}. {error.Message}" );
			return null;
		}
	}

	Material basinFilm;
	readonly Dictionary<Asset, Material> cleanBasins = [];
	public Material BasinFilm( Asset? source )
	{
		if ( source is { } asset )
		{
			if ( cleanBasins.TryGetValue( asset, out var existing ) ) return existing;
			var path = $"{prefix}/water/clean/{asset.File.Name}/{asset.Id}";
			if ( SinkWater( asset, path, true ) is { } clean )
				return cleanBasins[asset] = clean;
		}
		// Fall back to the procedural film if the authored wave texture is missing.
		if ( basinFilm is not null ) return basinFilm;
		basinFilm = Sandbox.Material.Create( $"{prefix}/water/basin_film", Shader );
		basinFilm.SetFeature( "F_TRANSLUCENT", 1 );
		basinFilm.SetFeature( "F_DOUBLE_SIDED", 1 );
		basinFilm.Set( "g_vUnityTint", Vector4.Zero );
		return basinFilm;
	}

	// The scene serializes the event material on the moving plane even for clean taps.
	public Material SinkWater( Asset asset, string path, bool clean )
	{
		try
		{
			var saved = SurfaceAsset.Read( asset );
			if ( content.Resolve( asset.File, saved.Shader, UnityClass.Shader ) is not { } shader ||
				content.ShaderName( shader ) != "Water for Sinks" ) return null;
			if ( ResolveSurface( shader, saved ) is not { } input ) return null;
			return CreateWater( asset, input, true, path, out _, clean );
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			warn( $"Skipping sink material {asset.Id}. {error.Message}" );
			return null;
		}
	}

	public Material Water( Asset asset, out Color deep )
	{
		if ( waters.TryGetValue( asset, out var existing ) )
		{
			deep = existing.Deep;
			return existing.Material;
		}
		return CreateWater( asset, SurfaceAsset.Read( asset ), false, $"{prefix}/water/{asset.File.Name}/{asset.Id}", out deep );
	}

	Material CreateWater( Asset asset, SurfaceAsset input, bool basin, string path, out Color deep, bool clean = false )
	{
		deep = default;
		if ( !input.Colors.TryGetValue( "_ShalowColor", out var shallow ) ||
			!input.Colors.TryGetValue( "_DeepColor", out var body ) ||
			content.Resolve( asset.File, input.Textures.GetValueOrDefault( "_WaterNormal" ).Texture, UnityClass.Texture2D ) is not { } normal ||
			Texture( normal ) is not { Texture: { IsError: false } bump, Usage: var usage, Name: var normalName } ) return null;

		var material = Sandbox.Material.Create( path, clean ? "shaders/unity/phasmophobia_basin.shader" : "shaders/unity/phasmophobia_water.shader" );
		if ( material is not { IsError: false } ) return null;
		float Value( string key, float fallback ) => input.Floats.GetValueOrDefault( key, fallback );
		static Vector4 ColorValue( System.Numerics.Vector4 c ) =>
			new( MathF.Pow( Math.Max( 0, c.X ), 2.2f ), MathF.Pow( Math.Max( 0, c.Y ), 2.2f ), MathF.Pow( Math.Max( 0, c.Z ), 2.2f ), c.W );
		static Vector4 Tiling( TextureBinding binding ) => new( binding.Scale.X, binding.Scale.Y, binding.Offset.X, binding.Offset.Y );
		var deepTint = ColorValue( body );
		deep = new Color( deepTint.x, deepTint.y, deepTint.z );
		material.SetFeature( "F_TRANSLUCENT", 1 );
		material.SetFeature( "F_DOUBLE_SIDED", 1 );
		material.Set( "g_vShallow", ColorValue( shallow ) );
		BindTexture( material, "g_tWaterNormal", bump );
		material.Set( "g_vNormalUv", Tiling( input.Textures["_WaterNormal"] ) );
		material.Set( "g_flNormalAlpha", usage == 3 || normalName == "SmallWaves" ? 1f : 0f );
		if ( clean )
		{
			material.Set( "g_flNormalScale", Value( "_NormalScale", 1 ) );
			material.Set( "g_flWaterDepth", Value( "_WaterDepth", 1.6f ) * UnityCoordinates.UnitsPerMeter );
			material.Set( "g_flSmoothness", Value( "_WaterSmoothness", 1 ) );
			material.Set( "g_flOpacity", Value( "_Opacity", 1 ) );
			return material;
		}
		material.Set( "g_vDeep", deepTint );
		if ( !basin && input.Floats.TryGetValue( "_WaterOpacity", out var opacity ) )
		{
			material.Set( "g_vTransmission", new Vector4( opacity, Value( "_WaterOpacityShoreline", opacity ),
				1, Value( "_WaterDepthOffset", Value( "_WaterDepth", 1.6f ) ) ) );
			if ( Value( "_WaterHorizontalNormalEnable", 0 ) > 0 )
			{
				var speed = Value( "_WaterHorizontalNormalFlowSpeed", 0 ) * Value( "_WaterHorizontalNormalFlowStrength", 1 );
				var u = speed / Math.Max( 1, Value( "_WaterHorizontalNormalTilingX", 1 ) );
				var v = speed / Math.Max( 1, Value( "_WaterHorizontalNormalTilingY", 1 ) );
				material.Set( "g_vFlow", new Vector4( -u, 0, u, v ) );
			}
		}
		var foam = input.Textures.GetValueOrDefault( "_Foam" );
		if ( content.Resolve( asset.File, foam.Texture, UnityClass.Texture2D ) is { } foamAsset &&
			Texture( foamAsset ).Texture is { IsError: false } froth )
		{
			BindTexture( material, "g_tFoam", froth );
			material.Set( "g_vFoamUv", Tiling( foam ) );
			material.Set( "g_flFoamTexture", 1f );
		}
		material.Set( "g_flUnitsPerMeter", UnityCoordinates.UnitsPerMeter );
		material.Set( "g_vOptics", new Vector4( Value( "_NormalScale", 1 ), Value( "_Distortion", 0 ),
			Value( basin ? "_WaterMetallic" : "_WaterSpecular", 0.04f ), Value( "_WaterSmoothness", 1 ) ) );
		material.Set( "g_vDepthFalloff", new Vector4( Value( "_WaterDepth", 1.6f ), Value( "_WaterFalloff", -1.8f ),
			Value( "_FoamDepth", 1.4f ), Value( "_FoamFalloff", -4 ) ) );
		material.Set( "g_vAppearance", new Vector4( basin ? Value( "_Opacity", 1 ) : 1, Value( "_FoamSpecular", 0 ),
			Value( "_FoamSmoothness", 0 ), basin ? 1 : 0 ) );
		if ( !basin ) waters[asset] = (material, deep);
		return material;
	}

	public Material Ground( UnityTerrain terrain, Asset source )
	{
		var name = $"{prefix}/terrain/{source.File.Name}/{source.Id}";
		var material = Sandbox.Material.Create( name, GroundShader );
		material.SetFeature( "F_TERRAIN_CONTROL", 1 );
		var controls = new Vector4();
		for ( var i = 0; i < Math.Min( terrain.Weights.Length, 4 ); i++ )
		{
			if ( terrain.Weights[i] is not { } weight || Upload( weight with { Srgb = false }, $"{name}/control_{i}", Math.Min( TextureLimit(), 1024 ) ) is not { } texture ) continue;
			material.Set( $"g_tGroundControl{i}", texture );
			controls[i] = 1;
		}
		material.Set( "g_vGroundHasControls", controls );

		if ( terrain.Layers.Length > 16 )
			warn( $"Terrain {source.File.Name}:{source.Id} uses more than 16 surface layers." );
		for ( var i = 0; i < Math.Min( terrain.Layers.Length, 16 ); i++ )
			if ( terrain.Layers[i] is { } layer ) BindTerrainLayer( material, i, layer );
		return material;
	}

	void BindTerrainLayer( Material material, int index, Asset layer )
	{
		using var reader = layer.Open();
		reader.SkipBlob();
		var diffuse = reader.Reference();
		var normal = reader.Reference();
		reader.Reference(); // Metallic, AO, height, and smoothness mask
		var tileSize = reader.Vector2();
		var tileOffset = reader.Vector2();
		reader.Skip( 16 ); // Specular color
		var metalness = Math.Clamp( reader.ReadSingle(), 0, 1 );
		var roughness = 1 - Math.Clamp( reader.ReadSingle(), 0, 1 );
		var strength = reader.ReadSingle();
		var repeatX = 1 / MathF.Max( 0.01f, tileSize.X );
		var repeatY = 1 / MathF.Max( 0.01f, tileSize.Y );
		if ( content.Resolve( layer.File, diffuse, UnityClass.Texture2D ) is not { } color ) return;
		var bump = content.Resolve( layer.File, normal, UnityClass.Texture2D );
		BindGroundLayer( material, index, Texture( color ).Texture, bump,
			new( repeatX, repeatY, tileOffset.X * repeatX, tileOffset.Y * repeatY ), strength, roughness, metalness );
	}

	readonly Dictionary<Material, float> paintedGround = [];

	internal float GroundProjection( Material material, UnityMesh mesh, ReadOnlySpan<int> triangles )
	{
		if ( !paintedGround.TryGetValue( material, out var repeats ) ) return 0;
		// Some painted pavement has UV islands collapsed to lines. Use a
		// metric projection for these surfaces, preserving layer ratios.
		float total = 0, collapsed = 0;
		for ( var i = 0; i + 2 < triangles.Length; i += 3 )
		{
			var a = triangles[i];
			var b = triangles[i + 1];
			var c = triangles[i + 2];
			var p = mesh.Positions;
			var area = System.Numerics.Vector3.Cross( p[b] - p[a], p[c] - p[a] ).Length();
			total += area;
			var x = mesh.Uvs[b] - mesh.Uvs[a];
			var y = mesh.Uvs[c] - mesh.Uvs[a];
			if ( Math.Abs( x.X * y.Y - x.Y * y.X ) < area * 1e-6f ) collapsed += area;
		}
		return collapsed > total * 0.1f ? 1f / repeats : 0;
	}

	void BindPaintedGround( Material material, Asset asset, SurfaceAsset input, TextureBinding layers, Asset baseArray )
	{
		var packedArray = content.Resolve( asset.File, input.Textures.GetValueOrDefault( "_Metallic_Texture_Array" ).Texture, UnityClass.Texture2DArray );
		var world = input.Floats.GetValueOrDefault( "_Use_World_UVs" ) > 0.5f;
		if ( !world ) paintedGround[material] = Math.Max( 1, input.Floats.GetValueOrDefault( "_Tiling_Amount_TS1", 1 ) );
		if ( world )
			material.Set( "g_flGroundWorldUv", Math.Max( 0.01f, input.Floats.GetValueOrDefault( "_World_UV_Scale", 1 ) ) / UnityCoordinates.UnitsPerMeter );
		var packedModes = new Vector4();
		for ( var i = 0; i < 4; i++ )
		{
			var suffix = $"_TS{i + 1}";
			var slice = Math.Max( 0, (int)MathF.Round( input.Floats.GetValueOrDefault( $"_Texture_Array_Index{suffix}", i ) ) );
			var color = Texture( baseArray, slice ).Texture;
			var normal = content.Resolve( asset.File, input.Textures.GetValueOrDefault( $"_Normal{suffix}" ).Texture, UnityClass.Texture2D );
			var tiling = Math.Max( 0.01f, input.Floats.GetValueOrDefault( $"_Tiling_Amount{suffix}", 1 ) );
			var repeat = world ? 1 / tiling : tiling;
			var uv = new Vector4( layers.Scale.X * repeat, layers.Scale.Y * repeat, layers.Offset.X, layers.Offset.Y );
			var strength = input.Floats.GetValueOrDefault( $"_Normal_Strength{suffix}", 1 );
			var roughness = 1 - Math.Clamp( input.Floats.GetValueOrDefault( $"_Smoothness{suffix}", 0.2f ), 0, 1 );
			BindGroundLayer( material, i, color, normal, uv, strength, roughness, 0 );
			if ( packedArray is { } packed && Texture( packed, slice ) is { Texture: { IsError: false } texture, Name: var name } )
			{
				BindTexture( material, $"g_tGroundPbr{i}", texture );
				packedModes[i] = IsRoughness( name ) ? 2 : 1;
			}
		}
		material.Set( "g_vGroundPacked", packedModes );
	}

	void BindGroundLayer( Material material, int index, Texture color, Asset? normal,
		Vector4 uv, float strength, float roughness, float metalness )
	{
		if ( color is not { IsError: false } ) return;
		var normalMode = 0;
		BindTexture( material, $"g_tGroundColor{index}", color );
		if ( normal is { } bump && Texture( bump ) is { Texture: { IsError: false } texture, Usage: var usage } )
		{
			BindTexture( material, $"g_tGroundNormal{index}", texture );
			normalMode = usage == 3 ? 2 : 1;
		}
		material.Set( $"g_vGroundUv{index}", uv );
		material.Set( $"g_vGroundSurface{index}", new Vector4( normalMode, strength, roughness, metalness ) );
	}

	readonly HashSet<Material> grassCards = [];
	public bool IsGrassCard( Material material ) => grassCards.Contains( material );

	void BindVegetation( Material material, SurfaceAsset input )
	{
		var values = input.Floats;
		// Small two-sided grass cutouts otherwise render into every local
		// shadow face. Keep floors and opaque vegetation in the caster set.
		if ( input.Name.Contains( "Grass", StringComparison.OrdinalIgnoreCase ) &&
			values.GetValueOrDefault( "_Cull", 2 ) == 0 && material.GetFeature( "F_ALPHA_TEST" ) != 0 )
		{
			grassCards.Add( material );
			if ( material.GetFeature( "F_UNITY_LIT" ) == 1 ) material.SetFeature( "F_UNITY_LIT", 2 );
			material.Set( "g_flGrassTransmission", Math.Clamp( values.GetValueOrDefault( "_TransShadow", 0.5f ), 0, 1 ) );
		}
		if ( !values.ContainsKey( "_EnableWind" ) && !values.ContainsKey( "_WindQuality" ) &&
			!values.ContainsKey( "_WindStrength" ) && !values.ContainsKey( "_WindEnable" ) &&
			!values.ContainsKey( "_WindColorThreshold" ) && !values.ContainsKey( "_WindEnableType" ) ) return;

		// HDRP vegetation can retain a different legacy _Cutoff on the same material.
		if ( values.GetValueOrDefault( "_AlphaCutoffEnable" ) > 0 && values.TryGetValue( "_AlphaCutoff", out var cutoff ) )
		{
			material.SetFeature( "F_ALPHA_TEST", 1 );
			material.Set( "g_flAlphaCutoff", Math.Clamp( cutoff, 0, 1 ) );
		}
		if ( values.GetValueOrDefault( "_DoubleSidedEnable" ) > 0 ) material.SetFeature( "F_DOUBLE_SIDED", 1 );

		// Different vegetation shaders serialize a mode, a quality tier or
		// just a strength. Newer shaders store a separate wind type.
		var mode = values.GetValueOrDefault( "_EnableWind", values.GetValueOrDefault( "_WindEnable",
			values.GetValueOrDefault( "_WindQuality", values.GetValueOrDefault( "_WindStrength" ) ) ) );
		if ( mode <= 0 && values.GetValueOrDefault( "_WindEnableType" ) <= 0 ) return;
		var strength = values.GetValueOrDefault( "_LocalWindStrength", values.GetValueOrDefault( "_WindStrength", values.GetValueOrDefault( "_WindLocalIntensity", 1 ) ) ) *
			values.GetValueOrDefault( "_GlobalWindInfluenceOther", 1 );
		if ( !float.IsFinite( strength ) || strength <= 0 ) return;
		var flutter = values.GetValueOrDefault( "_WindFlutterScale", values.GetValueOrDefault( "_WindVariation", 0.3f ) * 0.35f );
		material.SetFeature( "F_UNITY_WIND", 1 );
		material.Set( "g_vUnityVegetation", new Vector4( UnityGeometry.MaxBend * Math.Min( strength, 1 ),
			material.GetFeature( "F_ALPHA_TEST" ) != 0 ? Math.Clamp( flutter, 0, 0.25f ) : 0, 0, 0 ) );
	}

	readonly List<(Material Material, float Depth)> reliefMaterials = [];
	float reliefScale = MountedPostProcessing.Limit( MountedReflections.Parallax );
	readonly List<Material> reflectiveSurfaces = [];
	bool screenSpace = MountedReflections.ScreenSpace;

	internal void UpdateReflections()
	{
		var scale = MountedPostProcessing.Limit( MountedReflections.Parallax );
		if ( scale != reliefScale )
		{
			reliefScale = scale;
			foreach ( var (material, depth) in reliefMaterials )
				if ( material.IsValid() ) material.Set( "g_flUnityHeight", depth * scale );
		}
		if ( screenSpace == MountedReflections.ScreenSpace ) return;
		screenSpace = MountedReflections.ScreenSpace;
		foreach ( var material in reflectiveSurfaces )
			if ( material.IsValid() ) material.Set( "g_flUnitySSR", screenSpace ? 1f : 0f );
	}

	void BindSurface( Material material, Asset asset, SurfaceAsset input )
	{
		reflectiveSurfaces.Add( material );
		material.Set( "g_flUnitySSR", screenSpace ? 1f : 0f );

		TextureBinding FindTexture( params string[] properties )
		{
			foreach ( var property in properties )
				if ( input.Textures.TryGetValue( property, out var value ) && value.Texture.Id != 0 ) return value;
			return default;
		}

		var foliage = input.Textures.ContainsKey( "_Base_Color" ) &&
			input.Floats.TryGetValue( "_Alpha_Cutoff", out var foliageCutoff ) && foliageCutoff > 0;
		var blurGlass = input.Floats.ContainsKey( "_Blur_Amount" ) && input.Colors.ContainsKey( "_Blur_Colour" );
		var albedo = FindTexture( "_BaseMap", "_Base_Map", "_Base_Color", "_Albedo", "_Basecolor", "_Albedo_OpacityA", "_NumberAtlas", "_CandleSprite", "_MainTex", "_Paper" );
		var fountain = input.Colors.TryGetValue( "_WaterPan1", out var pan ) && input.Colors.ContainsKey( "_SplitsSpeed" ) &&
			input.Textures.GetValueOrDefault( "_TextureSample0" ).Texture.Id != 0;
		if ( fountain )
		{
			albedo = FindTexture( "_TextureSample0" );
			var second = input.Colors.GetValueOrDefault( "_WaterPan2" );
			var splits = input.Colors["_SplitsSpeed"];
			material.Set( "g_vUnitySplits", new Vector4( splits.X, splits.Y, input.Colors.GetValueOrDefault( "_SplitsSpeed2" ).Y,
				input.Floats.GetValueOrDefault( "_BreaksStep", 0.26f ) ) );
			material.Set( "g_vUnityWaterPan", new Vector4( pan.X, pan.Y, second.X, second.Y ) );
		}
		var flame = input.Textures.GetValueOrDefault( "_CandleSprite" ).Texture.Id != 0;
		var numbers = input.Textures.GetValueOrDefault( "_NumberAtlas" ).Texture.Id != 0;
		if ( flame ) albedo = albedo with { Offset = default };
		// The Blur Glass graph reads this differently named texture for its pane tint and opacity.
		if ( blurGlass && FindTexture( "_Albdeo" ) is { Texture.Id: not 0 } glassAlbedo ) albedo = glassAlbedo;
		var graph = albedo.Texture.Id != 0 && albedo == input.Textures.GetValueOrDefault( "_Base_Map" );
		if ( graph )
		{
			var tiles = input.Colors.GetValueOrDefault( "_Tiling", System.Numerics.Vector4.One );
			var offset = input.Colors.GetValueOrDefault( "_Offset_UVs" );
			var scale = new System.Numerics.Vector2( tiles.X, tiles.Y );
			if ( input.Floats.GetValueOrDefault( "_Use_World_UVs" ) > 0.5f && scale.X != 0 && scale.Y != 0 )
			{
				material.Set( "g_flUnityWorldProject", input.Floats.GetValueOrDefault( "_World_UV_Scale", 1 ) / UnityCoordinates.UnitsPerMeter );
				scale = System.Numerics.Vector2.One / scale;
			}
			else material.Set( "g_flUnityUvSet", input.Floats.GetValueOrDefault( "_UV_Set" ) );
			albedo = albedo with { Scale = scale, Offset = new( offset.X, offset.Y ) };
		}
		var color = content.Resolve( asset.File, albedo.Texture, UnityClass.Texture2D );
		var array = color is null;
		if ( array )
		{
			albedo = FindTexture( "_Base_Color_Texture_Array" );
			color = content.Resolve( asset.File, albedo.Texture, UnityClass.Texture2DArray );
		}
		var diffuse = color is { } albedoAsset ? Texture( albedoAsset ) : default;
		var colorTexture = diffuse.Texture;
		if ( colorTexture is not null )
		{
			BindTexture( material, "g_tColor", colorTexture );
			material.Set( "g_vUnityUv", new Vector4( albedo.Scale.X, albedo.Scale.Y, albedo.Offset.X, albedo.Offset.Y ) );
			if ( array && input.Floats.GetValueOrDefault( "_Use_World_UVs" ) > 0.5f )
				material.Set( "g_flUnityWorldTile", Math.Max( 1, input.Floats.GetValueOrDefault( "_Tiling_Amount_TS1", 1 ) ) * UnityCoordinates.UnitsPerMeter );
		}

		var normal = fountain ? FindTexture( "_WaterNormal" ) : FindTexture( "_BumpMap", "_Normal_Map", "_Normal", "_Normal_TS1" );
		if ( content.Resolve( asset.File, normal.Texture, UnityClass.Texture2D ) is { } normalAsset &&
			Texture( normalAsset ) is { Texture: { } normalTexture, Usage: var normalUsage } )
		{
			BindTexture( material, "g_tNormal", normalTexture );
			material.Set( "g_flNormalMode", normalUsage == 3 ? 2f : 1f );
			material.Set( "g_flNormalStrength", input.Floats.GetValueOrDefault( graph ? "_Normal_Strength" : "_BumpScale", 1 ) );
		}

		var tint = input.Colors.GetValueOrDefault( "_BaseColor", input.Colors.GetValueOrDefault( "_Color", System.Numerics.Vector4.One ) );
		if ( fountain ) tint = new( 0.13f, 0.165f, 0.18f, 0.48f );
		if ( numbers && input.Colors.TryGetValue( "_Text_Color", out var text ) )
			tint = new( text.X, text.Y, text.Z, tint.W );
		if ( flame && input.Colors.TryGetValue( "_TintColour", out var fire ) )
		{
			var offset = input.Colors.GetValueOrDefault( "_Offset" );
			var noiseScale = 0f;
			if ( content.Resolve( asset.File, FindTexture( "_NoiseTexture" ).Texture, UnityClass.Texture2D ) is { } noise &&
				Texture( noise ).Texture is { IsError: false } noiseTexture )
			{
				BindTexture( material, "g_tUnityFlameNoise", noiseTexture );
				noiseScale = input.Floats.GetValueOrDefault( "_NoiseScale", 1 );
			}
			material.Set( "g_vUnityFlame", new Vector4( fire.X, fire.Y, fire.Z, 1 ) );
			material.Set( "g_vUnityFlameMotion", new Vector4( offset.X, offset.Y,
				input.Floats.GetValueOrDefault( "_FlameFlickerSpeed", 0.1647059f ), noiseScale ) );
			material.Set( "g_flUnityFlameWorldScale", input.Floats.GetValueOrDefault( "_Localspacenoise", 1 ) == 0
				? 1 / UnityCoordinates.UnitsPerMeter : 0 );
		}
		if ( graph && input.Colors.TryGetValue( "_Base_Color_Tint", out var baseTint ) )
			tint = new( baseTint.X, baseTint.Y, baseTint.Z, tint.W );
		if ( input.Textures.GetValueOrDefault( "_Albedo_OpacityA" ).Texture.Id != 0 &&
			input.Colors.TryGetValue( "_Decal_Color", out var decal ) )
			tint = new( decal.X, decal.Y, decal.Z, tint.W );

		var custom = input.Floats.GetValueOrDefault( "_ColorChange" ) > 0.5f;
		var mask = FindTexture( custom ? "_ColorMask" : "_ColourMask" );
		if ( input.Colors.TryGetValue( custom ? "_Custom_Color" : "_Tint", out var dye ) &&
			content.Resolve( asset.File, mask.Texture, UnityClass.Texture2D ) is { } maskAsset &&
			Texture( maskAsset ) is { Texture: { IsError: false } maskTexture, Name: var maskName } )
		{
			// Point Hope uses a tent atlas as a placeholder beneath the solid fabric
			// dye. Keep it out of the curtain edges when the mask mip is filtered.
			if ( diffuse.Name?.StartsWith( "Medium Tent_", StringComparison.Ordinal ) == true &&
				maskName.StartsWith( "Curtains and Pole_Curtains_", StringComparison.Ordinal ) &&
				input.Floats.GetValueOrDefault( "_AddMultiply" ) == 0 )
			{
				material.Set( "g_tColor", Sandbox.Texture.White );
				tint = new( dye.X, dye.Y, dye.Z, 1 );
			}
			BindTexture( material, "g_tUnityTintMask", maskTexture );
			material.Set( "g_vUnityMaskUv", new Vector4( mask.Scale.X, mask.Scale.Y, mask.Offset.X, mask.Offset.Y ) );
			var multiply = custom || input.Floats.GetValueOrDefault( "_AddMultiply" ) > 0.5f;
			var invert = input.Floats.GetValueOrDefault( "_Invertmask" ) > 0.5f;
			material.Set( "g_vUnityDye", new Vector4( dye.X, dye.Y, dye.Z, (multiply ? 2 : 1) * (invert ? -1 : 1) ) );
		}
		// Without a scene-color blur, use translucent glass and a fallback opacity for untextured panes.
		if ( blurGlass && colorTexture is not { IsError: false } ) tint.W = Math.Min( tint.W, 0.35f );
		// The window atlas also covers opaque wooden frames. Only the
		// transparent panes have opposing faces with different alpha UVs.
		var window = input.Keywords.Contains( "_SURFACE_TYPE_TRANSPARENT" ) &&
			diffuse.Name?.EndsWith( "Window Frames_AlbedoTransparency", StringComparison.OrdinalIgnoreCase ) == true;
		// Split opacity between the two faces, respecting lower authored opacity.
		if ( window ) tint.W *= Math.Clamp( input.Floats.GetValueOrDefault( "_Opacity", 0.5f ), 0, 0.5f );
		material.Set( "g_vUnityTint", new Vector4( tint.X, tint.Y, tint.Z, tint.W ) );
		var pbr = FindTexture( "_MetallicGlossMap", "_Metallic_Map", "_MetallicGloss", "_MetallicSmoothness", "_Metallic_Texture_Array", "_Metallic", "_SpecularGlossMap", "_SpecGlossMap" );
		var pbrAsset = content.Resolve( asset.File, pbr.Texture, UnityClass.Texture2D ) ??
			content.Resolve( asset.File, pbr.Texture, UnityClass.Texture2DArray );
		var smoothness = Math.Clamp( input.Floats.GetValueOrDefault( array ? "_Smoothness_TS1" : "_Smoothness", 0.2f ), 0, 1 );
		var metalness = Math.Clamp( input.Floats.GetValueOrDefault( "_Metallic" ), 0, 1 );
		if ( pbrAsset is { } packed && Texture( packed ) is { Texture: { } pbrTexture, Name: var pbrName } )
		{
			var isRoughness = IsRoughness( pbrName );
			BindTexture( material, "g_tUnityPbr", pbrTexture );
			// Legacy specular slots also hold converted metallic/smoothness
			// maps. The M/AO/G convention packs metal in red, occlusion
			// in green and gloss in alpha, including the washroom mirrors.
			var specular = pbr == FindTexture( "_SpecularGlossMap", "_SpecGlossMap" ) &&
				!pbrName.Contains( "MetallicSmoothness", StringComparison.OrdinalIgnoreCase ) &&
				!pbrName.EndsWith( "_m_ao_g", StringComparison.OrdinalIgnoreCase );
			material.Set( "g_flUnityPbrMode", isRoughness ? 2f : !specular ? 1f :
				TextureAsset.Source( packed )?.Header.Srgb == true ? 4f : 3f );
			material.Set( "g_flUnityMetalness", 0f );
		}
		else
		{
			// A material authored for a packed map has no useful scalar fallback for metalness.
			material.Set( "g_flUnityMetalness", pbr.Texture.Id == 0 ? metalness : 0f );
		}
		material.Set( "g_flUnityRoughness", 1 - smoothness );

		BindEmission( material, asset, input );
		if ( input.Floats.GetValueOrDefault( "_TransStrength" ) is > 0 and var transmission )
			material.Set( "g_flUnityShadeTransmission", Math.Clamp( transmission * input.Floats.GetValueOrDefault( "_TransDirect", 1 ), 0, 1 ) );
		var renderType = input.Tags.GetValueOrDefault( "RenderType" );
		var cutout = foliage || input.Keywords.Contains( "_ALPHATEST_ON" ) || input.Floats.GetValueOrDefault( "_AlphaClip" ) > 0.5f ||
			renderType == "TransparentCutout";
		// Tent windows use source alpha and one-minus-source-alpha in their distance shader.
		var blendedBaseAlpha = input.Floats.GetValueOrDefault( "_UseBaseColorAlpha" ) > 0.5f &&
			input.Floats.GetValueOrDefault( "_SrcBlend" ) == 5 && input.Floats.GetValueOrDefault( "_DstBlend" ) == 10;
		// Cutout and blending are independent. A glass pane can enable alpha
		// testing with a zero threshold and still need its full alpha range.
		var translucent = fountain || flame || numbers || input.Textures.GetValueOrDefault( "_Albedo_OpacityA" ).Texture.Id != 0 || blurGlass || blendedBaseAlpha || input.Floats.GetValueOrDefault( "_Surface" ) > 0.5f ||
			input.Keywords.Contains( "_SURFACE_TYPE_TRANSPARENT" ) || renderType == "Transparent";
		if ( cutout )
		{
			material.SetFeature( "F_ALPHA_TEST", 1 );
			material.Set( "g_flAlphaCutoff", Math.Clamp( input.Floats.GetValueOrDefault( foliage ? "_Alpha_Cutoff" : "_Cutoff", 0.5f ), 0, 1 ) );
		}
		if ( translucent ) material.SetFeature( "F_TRANSLUCENT", 1 );
		if ( !fountain && (flame || foliage || window || (input.Floats.TryGetValue( "_Cull", out var cull ) && cull == 0)) ) material.SetFeature( "F_DOUBLE_SIDED", 1 );
	}

	void BindEmission( Material material, Asset asset, SurfaceAsset input )
	{
		var map = input.Textures.GetValueOrDefault( "_EmissionMap" );
		var tint = input.Colors.GetValueOrDefault( "_EmissionColor" );
		var enabled = input.Keywords.Contains( "_EMISSION" ) || input.Floats.GetValueOrDefault( "_EMISSION" ) > 0.5f;
		// The legacy RGB screen graph uses an HDR tint and a signal atlas.
		// Its LightSource drives emission independently of the shared material.
		if ( map.Texture.Id != 0 && input.Textures.GetValueOrDefault( "_RGB" ).Texture.Id != 0 &&
			input.Colors.TryGetValue( "_Tint", out var screen ) )
		{
			tint = screen;
			enabled = false;
		}
		var panel = input.Textures.GetValueOrDefault( "_ONMask" );
		if ( panel.Texture.Id != 0 )
		{
			map = input.Textures.GetValueOrDefault( "_Emission" );
			var off = input.Textures.GetValueOrDefault( "_OFFmask" );
			if ( map.Texture.Id == 0 ||
				content.Resolve( asset.File, panel.Texture, UnityClass.Texture2D ) is not { } onAsset ||
				content.Resolve( asset.File, off.Texture, UnityClass.Texture2D ) is not { } offAsset ||
				Texture( onAsset ).Texture is not { IsError: false } onTexture ||
				Texture( offAsset ).Texture is not { IsError: false } offTexture ) return;
			BindTexture( material, "g_tUnityPanelOn", onTexture );
			BindTexture( material, "g_tUnityPanelOff", offTexture );
			material.Set( "g_flUnityPanel", 1f );
			tint = input.Colors.GetValueOrDefault( "_EmissionColour", tint );
			enabled = true;
		}
		else if ( input.Textures.GetValueOrDefault( "_EmissionTex" ) is { Texture.Id: not 0 } emission )
		{
			map = emission;
			tint = input.Colors.GetValueOrDefault( "_EmissionColour", tint );
			enabled = input.Floats.GetValueOrDefault( "_Emission" ) > 0.5f;
		}
		else if ( input.Floats.ContainsKey( "_Enable_Emission" ) )
		{
			// Disabled graph slots can contain unrelated textures left by the editor.
			if ( input.Floats["_Enable_Emission"] <= 0.5f ) return;
			map = input.Textures.GetValueOrDefault( "_Emission_Map" );
			tint = input.Colors.GetValueOrDefault( "_Emission_Color", tint ) * input.Floats.GetValueOrDefault( "_Emission_Intensity", 1 );
			enabled = true;
		}
		if ( !float.IsFinite( tint.X + tint.Y + tint.Z ) || Math.Max( Math.Max( tint.X, tint.Y ), tint.Z ) <= 0 ) return;

		if ( map.Texture.Id != 0 )
		{
			if ( content.Resolve( asset.File, map.Texture, UnityClass.Texture2D ) is not { } image ||
				Texture( image ).Texture is not { IsError: false } texture ) return;

			mappedEmission.Add( material );
			BindTexture( material, "g_tUnityEmission", texture );
			material.Set( "g_vUnityEmissionUv", new Vector4( map.Scale.X, map.Scale.Y, map.Offset.X, map.Offset.Y ) );
		}
		else
		{
			// Zero-signal TV screens generate their static procedurally.
			if ( !input.Textures.ContainsKey( "_EmissionMap" ) && input.Floats.ContainsKey( "_TVonoff" ) )
			{
				if ( !input.Colors.TryGetValue( "_NoiseTiling", out var tiles ) ||
					!input.Colors.TryGetValue( "_NoiseSpeed", out var speed ) ) return;
				material.Set( "g_vUnityScreenNoise", new Vector4( tiles.X, tiles.Y, speed.X, speed.Y ) );
			}
			material.Set( "g_tUnityEmission", Sandbox.Texture.White );
		}

		material.Set( "g_vUnityEmissionTint", new Vector4( tint.X, tint.Y, tint.Z, enabled ? 1f : 0f ) );
	}

	static bool IsRoughness( string name ) => name.Contains( "roughness", StringComparison.OrdinalIgnoreCase ) &&
		!name.Contains( "metallic", StringComparison.OrdinalIgnoreCase );

	(Texture Texture, int Usage, string Name) Texture( Asset asset, int slice = 0 )
	{
		var key = (asset, slice);
		if ( textures.TryGetValue( key, out var existing ) ) return existing;
		try
		{
			var source = TextureAsset.Source( asset, slice );
			var input = source?.Header;
			if ( input is not null )
			{
				var name = $"{prefix}/textures/{asset.File.Name}/{asset.Id}";
				if ( slice != 0 ) name += $"/slice_{slice}";
				var limit = TextureLimit();
				// RGBM lightmaps carry the irradiance multiplier in alpha.
				Texture texture = null;
				if ( PhasmophobiaMount.StreamTextures && input.Usage is not (1 or 2) &&
					asset.Entry.Class != UnityClass.Cubemap && PixelFormat( input ) != ImageFormat.None && MipSource( source ) is { } mips )
				{
					try
					{
						var preview = MountedTextureQuality.WorldResidentMb > 0 ? PreviewLimit( limit ) : limit;
						texture = mips.CreateTexture( name, preview, source.Payload.Path, content.Open );
						if ( texture is { IsError: false } ) streamed[texture] = new( key, source, mips, name );
					}
					catch ( IOException error )
					{
						warn( $"Could not start streaming Unity texture {asset.File.Name}:{asset.Id}. {error.Message}" );
					}
				}
				if ( texture is not { IsError: false } )
					texture = Upload( source.Load(), name, Math.Min( limit, textureSizes.GetValueOrDefault( asset, 1024 ) ) );
				return textures[key] = (texture, input.Usage, input.Name);
			}
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			warn( $"Could not load Unity texture {asset.File.Name}:{asset.Id}. {error.Message}" );
		}
		return textures[key] = default;
	}

	static ImageFormat PixelFormat( TextureAsset texture ) => texture.Format switch
	{
		1 => ImageFormat.RGBA8888,
		3 => ImageFormat.RGBA8888,
		4 or 5 => texture.Srgb ? ImageFormat.RGBA8888 : ImageFormat.RGBA8888_LINEAR,
		10 => ImageFormat.DXT1,
		12 => ImageFormat.DXT5,
		17 => ImageFormat.RGBA16161616F,
		25 => ImageFormat.BC7,
		26 => ImageFormat.ATI1N,
		27 => ImageFormat.ATI2N,
		_ => ImageFormat.None
	};

	internal static Texture Upload( TextureAsset texture, string name, int maxDimension = 1024 )
	{
		var format = PixelFormat( texture );
		if ( format == ImageFormat.None ) return null;
		var bake = texture.Format is 4 or 12 && texture.Usage is 1 or 2;
		if ( bake ) format = ImageFormat.RGBA16161616F;

		var mips = new List<(int Offset, int Bytes, int Width, int Height)>();
		var offset = 0;
		var width = texture.Width;
		var height = texture.Height;
		for ( var i = 0; i < Math.Max( texture.MipCount, 1 ); i++ )
		{
			var size = texture.Format switch
			{
				10 or 26 => checked(((width + 3) / 4) * ((height + 3) / 4) * 8),
				12 or 25 or 27 => checked(((width + 3) / 4) * ((height + 3) / 4) * 16),
				1 => checked(width * height),
				3 => checked(width * height * 3),
				17 => checked(width * height * 8),
				_ => checked(width * height * 4)
			};
			if ( size > texture.Data.Length - offset ) break;
			mips.Add( (offset, size, width, height) );
			offset += size;
			if ( width == 1 && height == 1 ) break;
			width = Math.Max( width >> 1, 1 );
			height = Math.Max( height >> 1, 1 );
		}
		if ( mips.Count == 0 ) return null;
		// Keep authored mip levels and upload from a smaller top level on large textures.
		// Small props share atlases, so the highest levels otherwise dominate the map's video memory.
		var first = 0;
		while ( first + 1 < mips.Count && Math.Max( mips[first].Width, mips[first].Height ) > maxDimension ) first++;
		var top = mips[first];
		var usedBytes = offset - top.Offset;

		var convert = texture.Format is 1 or 3 or 5;
		var outputLength = bake ? 0 : texture.Format switch
		{
			1 => checked(usedBytes * 4),
			3 => usedBytes / 3 * 4,
			_ => usedBytes
		};
		if ( bake )
			for ( var i = first; i < mips.Count; i++ )
				outputLength = checked(outputLength + mips[i].Width * mips[i].Height * 8);
		var output = new byte[outputLength];
		var cursor = 0;
		for ( var i = mips.Count - 1; i >= first; i-- )
		{
			var (start, length, _, _) = mips[i];
			var source = texture.Data.AsSpan( start, length );
			if ( bake && texture.Format == 12 )
			{
				var mip = mips[i];
				for ( var y = 0; y < mip.Height; y++ )
				for ( var x = 0; x < mip.Width; x++ )
				{
					var block = (y / 4 * ((mip.Width + 3) / 4) + x / 4) * 16;
					ProbeCube.Decode( source.Slice( block, 16 ), (y % 4) * 4 + x % 4, texture.Usage == 2,
						output.AsSpan( cursor, 8 ), texture.Usage == 1 ? 4.59f : 1 );
					cursor += 8;
				}
			}
			else if ( bake )
			{
				for ( var j = 0; j < source.Length; j += 4 )
				{
					var multiplier = texture.Usage == 2 ? 34.493242f * MathF.Pow( source[j + 3] / 255f, 2.2f ) : 4.59f;
					for ( var channel = 0; channel < 3; channel++ )
						BinaryPrimitives.WriteHalfLittleEndian( output.AsSpan( cursor + channel * 2 ), (Half)(ToLinear( source[j + channel] ) * multiplier) );
					BinaryPrimitives.WriteHalfLittleEndian( output.AsSpan( cursor + 6 ), (Half)1 );
					cursor += 8;
				}
			}
			else if ( texture.Format == 5 ) // ARGB32
			{
				for ( var j = 0; j < source.Length; j += 4 )
				{
					output[cursor++] = source[j + 1];
					output[cursor++] = source[j + 2];
					output[cursor++] = source[j + 3];
					output[cursor++] = source[j];
				}
			}
			else if ( convert )
			{
				var stride = texture.Format == 1 ? 1 : 3;
				for ( var j = 0; j < source.Length; j += stride )
				{
					output[cursor++] = stride == 1 ? (byte)255 : source[j];
					output[cursor++] = stride == 1 ? (byte)255 : source[j + 1];
					output[cursor++] = stride == 1 ? (byte)255 : source[j + 2];
					output[cursor++] = stride == 1 ? source[j] : (byte)255;
				}
			}
			else
			{
				source.CopyTo( output.AsSpan( cursor ) );
				cursor += length;
			}
		}
		return Sandbox.Texture.Create( top.Width, top.Height, format ).WithName( name ).WithMips( mips.Count - first )
			.WithStaticUsage().WithData( output ).Finish();
	}

	internal static float ToLinear( byte value )
	{
		var srgb = value / 255f;
		return srgb <= 0.04045f ? srgb / 12.92f : MathF.Pow( (srgb + 0.055f) / 1.055f, 2.4f );
	}
}
