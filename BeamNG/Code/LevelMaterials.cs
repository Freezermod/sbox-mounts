using Sandbox;
using Sandbox.Mounting;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace BeamNG;

internal sealed partial class LevelMaterials
{
	readonly LevelArchives archives;
	readonly string resourcePath;
	readonly Dictionary<string, List<(string Directory, JsonElement Definition)>> definitions = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<(string Directory, string Symbol), Material> materials = new();
	readonly Dictionary<string, Texture> textures = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<string, Texture> ddsChains = new( StringComparer.OrdinalIgnoreCase );
	readonly HashSet<string> missingMaterials = new( StringComparer.OrdinalIgnoreCase );
	readonly HashSet<string> missingTextures = new( StringComparer.OrdinalIgnoreCase );
	long streamedBytes, residentBytes;
	int reusedChains, failedTextures;

	readonly Dictionary<string, JsonElement> terrainLayers = new( StringComparer.OrdinalIgnoreCase );
	readonly HashSet<string> readDefinitions = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<(Texture Color, Texture Opacity), Texture> masked = [];
	readonly HashSet<string> weatherMaterials = new( StringComparer.OrdinalIgnoreCase );
	public bool UsesWeatherUv( string symbol ) => weatherMaterials.Contains( symbol );
	Material vertexColor;
	readonly Texture flatNormal = Texture.Create( 1, 1 ).WithData( new byte[] { 128, 128, 200, 255 } ).Finish();

	public LevelMaterials( LevelArchives archives, string resourcePath )
	{
		this.archives = archives;
		this.resourcePath = resourcePath;
		foreach ( var entry in archives.MaterialFiles() )
			ReadDefinitions( entry );
		ReadGroundModels();
	}

	// Instanced foliage can first become visible long after the loader has finished.
	public IEnumerable<Material> RuntimeMaterials => materials.Values.Where( m => m != null );

	public void Report()
	{
		const float mib = 1024 * 1024;
		BeamNGMount.Logger.Info( $"{resourcePath} loaded {ddsChains.Count} DDS chains ({streamedBytes / mib:F1} MiB streamable, {residentBytes / mib:F1} MiB resident input), reused {reusedChains} equivalent chains. " +
			$"{missingMaterials.Count} unresolved materials, {missingTextures.Count} unresolved textures, {failedTextures} texture load failures." );
		if ( missingMaterials.Count > 0 ) BeamNGMount.Logger.Warning( $"Unresolved materials include {string.Join( ", ", missingMaterials.Take( 8 ) )}" );
		if ( missingTextures.Count > 0 ) BeamNGMount.Logger.Warning( $"Unresolved textures include {string.Join( ", ", missingTextures.Take( 8 ) )}" );
	}

	(string Directory, JsonElement Definition) Definition( string symbol, string folder )
	{
		// Duplicate Blender material slots acquire suffixes such as _1_3.
		while ( !definitions.ContainsKey( symbol ) && symbol.LastIndexOf( '_' ) is var split && split > 0 &&
			int.TryParse( symbol.AsSpan( split + 1 ), out _ ) )
			symbol = symbol[..split];
		if ( !definitions.TryGetValue( symbol, out var matches ) ) return default;
		return matches.OrderByDescending( d => folder.StartsWith( d.Directory + "/", StringComparison.OrdinalIgnoreCase ) ||
			folder.Equals( d.Directory, StringComparison.OrdinalIgnoreCase ) ? d.Directory.Length : -1 ).First();
	}

	public Material Shape( string symbol, string shapePath, bool overlay = false, bool road = false )
	{
		var folder = Path.GetDirectoryName( shapePath )?.Replace( '\\', '/' ) ?? "";
		var key = (folder.ToLowerInvariant(), (road ? "road:" : overlay ? "decal:" : "") + symbol.ToLowerInvariant());
		if ( materials.TryGetValue( key, out var result ) ) return result;
		var local = archives.Find( $"{folder}/main.materials.json" );
		if ( local is not null ) ReadDefinitions( local );
		var name = $"{resourcePath}/materials/{materials.Count}.vmat";
		var source = Definition( symbol, folder );
		if ( source.Directory == null )
		{
			missingMaterials.Add( symbol );
			if ( overlay ) return materials[key] = null;
			var fallback = Create( name );
			fallback.Set( "g_vColorTint", new Vector3( 0.45f, 0.45f, 0.45f ) );
			return materials[key] = fallback;
		}
		var definition = source.Definition;
		// Many solid highway meshes have translucent=true but blending explicitly disabled.
		var translucent = definition.Flag( "translucent" ) &&
			!string.Equals( definition.Text( "translucentBlendOp" ), "None", StringComparison.OrdinalIgnoreCase );
		if ( road && definition.Array( "Stages" ).FirstOrDefault() is { ValueKind: JsonValueKind.Object } roadStage )
			return materials[key] = Road( name, definition, roadStage, source.Directory, symbol );

		// These atlases put many small signs, windows or fixtures on a single texture.
		// The commercial atlas contains individual glyphs as well as whole storefronts.
		// Keep the small set of shared text sheets and their coverage in lockstep.
		var lettering = symbol.ToLowerInvariant() is "roadsigns" or "clutter_commercial" or "billboards" or
			"sponsorboards" or "m_billboardsigns_dealers" or "eca_genericsigns";
		var atlas = lettering || symbol.Contains( "sign", StringComparison.OrdinalIgnoreCase ) ||
			symbol.Equals( "industrial_trim", StringComparison.OrdinalIgnoreCase ) ||
			symbol.Equals( "industrial", StringComparison.OrdinalIgnoreCase ) ||
			symbol.Contains( "window", StringComparison.OrdinalIgnoreCase ) ||
			symbol.Equals( "wca_objects1", StringComparison.OrdinalIgnoreCase ) ||
			symbol.Equals( "ind_metal_trim", StringComparison.OrdinalIgnoreCase );
		// Alpha testing and blending are independent. Blended materials clip
		// in the surface shader so surviving texels retain fractional opacity.
		var blended = !overlay && translucent && definition.Array( "Stages" ).Any();
		var cutout = !overlay && !blended && definition.Flag( "alphaTest" );
		var pbr = cutout || blended || (!overlay && !definition.Flag( "alphaTest" ) && !translucent &&
			!definition.Flag( "doubleSided" ) && definition.Array( "Stages" ).Any());
		var baseStage = definition.Array( "Stages" ).FirstOrDefault();
		var colorPath = ColorPath( baseStage );
		var foliage = cutout && (colorPath?.Contains( "/foliage/", StringComparison.OrdinalIgnoreCase ) == true ||
			colorPath?.Contains( "/tree/", StringComparison.OrdinalIgnoreCase ) == true ||
			definition.Text( "annotation" ) is "GRASS" or "NATURE" || folder.Contains( "/trees", StringComparison.OrdinalIgnoreCase ) ||
			folder.EndsWith( "/groundcover", StringComparison.OrdinalIgnoreCase ));
		var shader = foliage ? "shaders/beamng_foliage.shader" : "shaders/beamng_surface.shader";
		var material = pbr ? Material.Create( name, shader ) : Create( name );
		if ( foliage && folder.EndsWith( "/groundcover", StringComparison.OrdinalIgnoreCase ) ) material.Set( "g_flGroundCover", 1f );
		if ( cutout || blended )
		{
			material.SetFeature( cutout ? "F_ALPHA_TEST" : "F_TRANSLUCENT", 1 );
			if ( definition.Flag( "doubleSided" ) ) material.SetFeature( "F_RENDER_BACKFACES", 1 );
		}
		materials.Add( key, material );
		if ( definition.TryGetProperty( "Stages", out var stages ) && stages.ValueKind == JsonValueKind.Array && stages.GetArrayLength() > 0 )
		{
			var stage = stages[0];
			var separate = cutout || blended;
			var path = ColorPath( stage );
			// Resolve shared sheets by source path so all models using them get the same
			// mip chain regardless of which shape directory first referenced them.
			var sheet = path?.Contains( "/atlas/", StringComparison.OrdinalIgnoreCase ) == true;
			var trim = path?.Contains( "/trim/", StringComparison.OrdinalIgnoreCase ) == true;
			var detailed = !symbol.Contains( "LOD", StringComparison.OrdinalIgnoreCase ) &&
				(atlas || sheet || trim || folder.Contains( "/buildings", StringComparison.OrdinalIgnoreCase ) ||
				 folder.EndsWith( "/roads", StringComparison.OrdinalIgnoreCase ) || symbol.StartsWith( "road_", StringComparison.OrdinalIgnoreCase ));
			var resident = !overlay && (foliage || lettering || sheet || (trim && separate));
			var opacity = ReadTexture( stage.Text( "opacityMap" ), source.Directory, readback: !separate,
				highResolution: detailed && separate, strip: trim, resident: resident && separate );
			var color = ReadTexture( path, source.Directory, readback: (!separate && opacity is not null) || overlay,
				highResolution: detailed && (separate || opacity is null), strip: trim, resident: resident );
			if ( separate )
			{
				material.Set( "g_tBeamMask", opacity ?? color ?? Texture.White );
				material.Set( "g_flSeparateMask", opacity is null ? 0f : 1f );
			}
			else if ( opacity is not null ) color = ApplyMask( color ?? Texture.White, opacity );
			if ( color is null && overlay ) return materials[key] = null;
			material.Set( "g_tColor", color ?? Texture.White );
			var tint = StageTint( stage );
			material.Set( "g_vColorTint", new Vector3( tint.x, tint.y, tint.z ) );
			if ( separate )
			{
				material.Set( "g_flBeamOpacity", stage.Number( "opacityFactor", tint.w ) );
				if ( blended ) material.Set( "g_flBeamClip", AlphaClip( definition ) );
			}
			else if ( overlay ) material.Set( "g_flOpacityScale", stage.Number( "opacityFactor", tint.w ) );
			material.Set( "g_tAmbientOcclusion", ReadTexture( stage.Text( "ambientOcclusionMap" ), source.Directory, surface: true ) ?? Texture.White );
			if ( pbr )
			{
				BindDetail( material, stage, source.Directory );
				if ( stages.GetArrayLength() > 1 && WeatherStage( stages[1] ) )
					BindWeather( material, stages[1], source.Directory );
				var normal = ReadTexture( stage.Text( "normalMap" ), source.Directory, surface: true );
				var roughness = ReadTexture( stage.Text( "roughnessMap" ), source.Directory, surface: true );
				var metal = ReadTexture( stage.Text( "metallicMap" ), source.Directory, surface: true );
				material.Set( "g_tBeamNormal", normal ?? flatNormal );
				material.Set( "g_tBeamRoughness", roughness ?? Texture.White );
				material.Set( "g_tBeamMetallic", metal ?? Texture.White );
				material.Set( "g_vBeamFactors", new Vector4( normal is null ? 0 : stage.Number( "normalMapStrength", 1 ),
					stage.Number( "roughnessFactor", roughness is null ? 0.8f : 1 ),
					stage.Number( "metallicFactor", metal is null ? 0 : 1 ), stage.Flag( "vertColor" ) ? 1 : 0 ) );
			}
			else material.Set( "g_flModelTintAmount", 1f );
		}
		if ( overlay && !road )
		{
			material.SetFeature( "F_TRANSLUCENT", 1 );
			material.Set( "g_flRoughnessScaleFactor", 0.25f );
		}
		else if ( !blended && definition.Flag( "alphaTest" ) )
		{
			if ( !cutout ) material.SetFeature( "F_ALPHA_TEST", 1 );
			material.Set( "g_flAlphaTestReference", AlphaClip( definition ) );
			material.Set( "g_flAntiAliasedEdgeStrength", 0.55f );
		}
		else if ( translucent && !blended ) material.SetFeature( "F_TRANSLUCENT", 1 );
		if ( !cutout && !blended && definition.Flag( "doubleSided" ) ) material.SetFeature( "F_RENDER_BACKFACES", 1 );
		return material;
	}

	static string ColorPath( JsonElement stage ) =>
		stage.Text( "baseColorMap" ) ?? stage.Text( "colorMap" ) ?? stage.Text( "diffuseMap" );

	static float AlphaClip( JsonElement definition ) => definition.Flag( "alphaTest" )
		? Math.Clamp( definition.Number( "alphaRef", 128 ) / 255f, 0f, 1f ) : 0f;

	Material Road( string name, JsonElement definition, JsonElement stage, string folder, string symbol )
	{
		// Stream color and coverage independently instead of baking a low resolution RGBA copy.
		var color = ReadTexture( ColorPath( stage ), folder, highResolution: true, strip: true );
		var mask = ReadTexture( stage.Text( "opacityMap" ), folder, strip: true );
		if ( color is null && mask is null ) return null;
		var material = Material.Create( name, "shaders/beamng_road.shader" );
		var tint = StageTint( stage );
		var roughness = ReadTexture( stage.Text( "roughnessMap" ), folder, surface: true );
		BindDetail( material, stage, folder );
		var normal = ReadTexture( stage.Text( "normalMap" ), folder, surface: true );
		material.Set( "g_tColor", color ?? Texture.White );
		material.Set( "g_tRoadOpacity", mask ?? Texture.White );
		material.Set( "g_flRoadClip", AlphaClip( definition ) );
		material.Set( "g_flRoadEdge", mask is not null && symbol.Contains( "edge", StringComparison.OrdinalIgnoreCase ) ? 1f : 0f );
		material.Set( "g_tRoadNormal", normal ?? flatNormal );
		material.Set( "g_tRoadRoughness", roughness ?? Texture.White );
		material.Set( "g_tAmbientOcclusion", ReadTexture( stage.Text( "ambientOcclusionMap" ), folder, surface: true ) ?? Texture.White );
		material.Set( "g_vColorTint", new Vector3( tint.x, tint.y, tint.z ) );
		material.Set( "g_vRoadFactors", new Vector4( stage.Number( "opacityFactor", tint.w ), mask is null ? 0 : 1,
			stage.Number( "roughnessFactor", roughness is null ? 0.8f : 1 ),
			normal is null ? 0 : stage.Number( "normalMapStrength", 1 ) ) );
		return material;
	}

	static bool WeatherStage( JsonElement stage ) => stage.Number( "diffuseMapUseUV", 0 ) == 1 &&
		stage.Number( "opacityMapUseUV", 0 ) == 1 && ColorPath( stage ) is not null && stage.Text( "opacityMap" ) is not null;

	void BindWeather( Material material, JsonElement stage, string folder )
	{
		var color = ReadTexture( ColorPath( stage ), folder, surface: true );
		var mask = ReadTexture( stage.Text( "opacityMap" ), folder, surface: true );
		if ( color is null || mask is null ) return;
		var roughness = stage.Number( "roughnessMapUseUV", 0 ) == 1
			? ReadTexture( stage.Text( "roughnessMap" ), folder, surface: true ) : null;
		material.Set( "g_tWeatherColor", color );
		material.Set( "g_tWeatherMask", mask );
		material.Set( "g_tWeatherRoughness", roughness ?? Texture.White );
		material.Set( "g_vWeather", new Vector4( stage.Number( "opacityFactor", 1 ), roughness is null ? 0 : 1, stage.Flag( "vertColor" ) ? 1 : 0, 0 ) );
	}

	void BindDetail( Material material, JsonElement stage, string folder )
	{
		var detail = ReadTexture( stage.Text( "detailMap" ), folder, surface: true );
		var normal = ReadTexture( stage.Text( "detailNormalMap" ), folder, surface: true );
		var scale = stage.Array( "detailScale" ).Select( n => n.Scalar( 1 ) ).ToArray();
		material.Set( "g_tBeamDetail", detail ?? Texture.White );
		material.Set( "g_tBeamDetailNormal", normal ?? flatNormal );
		material.Set( "g_vBeamDetail", new Vector4( scale.Length >= 2 ? scale[0] : 1, scale.Length >= 2 ? scale[1] : 1,
			detail is null ? 0 : stage.Number( "detailBaseColorMapStrength", 1 ),
			normal is null ? 0 : stage.Number( "detailNormalMapStrength", 1 ) ) );
	}

	Material Create( string name )
	{
		var material = Material.Create( name, "shaders/complex.shader" );
		material.Set( "g_tColor", Texture.White );
		material.Set( "g_tAmbientOcclusion", Texture.White );
		// The standard shader expects a packed hemi-octahedral normal and roughness.
		material.Set( "g_tNormal", flatNormal );
		return material;
	}

	public Material VertexColor()
	{
		if ( vertexColor is not null ) return vertexColor;
		vertexColor = Material.Create( $"{resourcePath}/materials/lod_vertex.vmat", "shaders/vertex_color.shader" );
		vertexColor.Set( "g_tColor", Texture.White );
		vertexColor.Set( "g_tAmbientOcclusion", Texture.White );
		return vertexColor;
	}

	static Vector4 StageTint( JsonElement stage )
	{
		foreach ( var key in new[] { "baseColorFactor", "diffuseColor" } )
		{
			if ( stage.ValueKind != JsonValueKind.Object || !stage.TryGetProperty( key, out var tint ) ||
				tint.ValueKind != JsonValueKind.Array || tint.GetArrayLength() != 4 ) continue;
			var values = tint.EnumerateArray().Select( v => v.ValueKind == JsonValueKind.Number && v.TryGetSingle( out var f ) && float.IsFinite( f ) ? f : 1f ).ToArray();
			return new( values[0], values[1], values[2], values[3] );
		}
		return new( 1, 1, 1, 1 );
	}

	void ReadDefinitions( ZipArchiveEntry entry )
	{
		if ( !readDefinitions.Add( entry.FullName ) ) return;
		try
		{
			using var document = LevelArchives.ReadJson( entry );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return;
			var folder = Path.GetDirectoryName( entry.FullName )?.Replace( '\\', '/' ) ?? "";
			foreach ( var item in document.RootElement.EnumerateObject() )
			{
				var type = item.Value.Text( "class" );
				if ( string.Equals( type, "TerrainMaterial", StringComparison.OrdinalIgnoreCase ) )
					terrainLayers.TryAdd( item.Value.Text( "internalName" ) ?? item.Name, item.Value.Clone() );
				if ( !string.Equals( type, "Material", StringComparison.OrdinalIgnoreCase ) ) continue;
				var definition = (folder, item.Value.Clone());
				Add( item.Name, definition );
				if ( item.Value.Text( "mapTo" ) is { } alias && !alias.Equals( item.Name, StringComparison.OrdinalIgnoreCase ) &&
					!alias.Equals( "unmapped_mat", StringComparison.OrdinalIgnoreCase ) ) Add( alias, definition );
			}
		}
		catch ( Exception e ) when ( e is IOException or InvalidDataException or JsonException )
		{
			BeamNGMount.Logger.Warning( $"Could not read {entry.FullName}. {e.Message}" );
		}
		void Add( string symbol, (string, JsonElement) definition )
		{
			if ( !definitions.TryGetValue( symbol, out var matches ) ) definitions.Add( symbol, matches = [] );
			matches.Add( definition );
			if ( WeatherStage( definition.Item2.Array( "Stages" ).Skip( 1 ).FirstOrDefault() ) )
				weatherMaterials.Add( symbol );
		}
	}

	Texture ReadTexture( string path, string folder, bool readback = false, bool surface = false, bool highResolution = false, bool strip = false, bool resident = false )
	{
		if ( string.IsNullOrWhiteSpace( path ) ) return null;
		try
		{
			var entry = archives.Find( path, true ) ?? (folder.Length > 0 ? archives.Find( $"{folder}/{path}", true ) : null);
			if ( entry is null )
			{
				missingTextures.Add( path );
				return null;
			}
			// Terrain tiles and opacity composites need complete pixels during import.
			var dds = entry.FullName.EndsWith( ".dds", StringComparison.OrdinalIgnoreCase );
			var limit = (readback || surface) ? 512 : dds && highResolution ? 2048 : 1024;
			// Mesh roads and projected strips reference the same DDS through different
			// materials. Share one chain, including long, narrow coverage maps.
			if ( dds && !readback && !surface &&
				entry.FullName.StartsWith( "assets/materials/decalroad/", StringComparison.OrdinalIgnoreCase ) )
			{
				strip = true;
				limit = entry.FullName.EndsWith( "_o.data.dds", StringComparison.OrdinalIgnoreCase ) ? 1024 : 2048;
				resident = entry.FullName.Contains( "/lines/", StringComparison.OrdinalIgnoreCase ) ||
					entry.FullName.Contains( "/concrete/", StringComparison.OrdinalIgnoreCase ) ||
					entry.FullName.Contains( "/treadmark/", StringComparison.OrdinalIgnoreCase );
			}
			var key = $"{readback || resident}:{limit}:{strip}:{entry.FullName}";
			if ( textures.TryGetValue( key, out var cached ) ) return cached;
			using var stream = entry.Open();
			var bytes = new byte[checked((int)entry.Length)];
			stream.ReadExactly( bytes );
			Texture texture;
			if ( dds )
			{
				bytes = DdsMipChain.Limit( bytes, limit, strip );
				// Different size limits can select the same mip chain. For a given
				// source each trimmed level strictly reduces the byte count.
				var chain = $"{readback || resident}:{bytes.Length}:{entry.FullName}";
				if ( ddsChains.TryGetValue( chain, out var shared ) )
				{
					reusedChains++;
					return textures[key] = shared;
				}
				// ZIPs close after scene construction. Each worker needs its own seekable cursor.
				texture = readback || resident ? TextureLoader.FromDds( bytes ) : TextureLoader.FromDds( () => new MemoryStream( bytes, false ) );
				if ( texture is { IsError: false } )
				{
					ddsChains.Add( chain, texture );
					if ( readback || resident ) residentBytes += bytes.Length;
					else streamedBytes += bytes.Length;
				}
			}
			else
			{
				using var bitmap = Bitmap.CreateFromBytes( bytes );
				if ( bitmap is null ) return Failed( entry.FullName );
				var longest = Math.Max( bitmap.Width, bitmap.Height );
				if ( longest > limit )
				{
					using var resized = bitmap.Resize( Math.Max( 1, bitmap.Width * limit / longest ), Math.Max( 1, bitmap.Height * limit / longest ), true );
					texture = resized.ToTexture();
				}
				else texture = bitmap.ToTexture();
			}
			if ( texture is null || texture.IsError ) texture = Failed( entry.FullName );
			textures.Add( key, texture );
			return texture;
		}
		catch ( Exception e ) when ( e is IOException or InvalidDataException or JsonException or NotSupportedException or ArgumentException )
		{
			return Failed( $"{path}. {e.Message}" );
		}

		Texture Failed( string source )
		{
			if ( ++failedTextures <= 8 ) BeamNGMount.Logger.Warning( $"Could not read texture {source}" );
			return null;
		}
	}

	Texture ApplyMask( Texture color, Texture mask )
	{
		if ( masked.TryGetValue( (color, mask), out var texture ) ) return texture;
		try
		{
			using var rgb = color.GetBitmap();
			using var alpha = mask.GetBitmap();
			if ( rgb is null || alpha is null ) return color;
			const int limit = 512;
			var width = Math.Min( limit, Math.Max( rgb.Width, alpha.Width ) );
			var height = Math.Min( limit, Math.Max( rgb.Height, alpha.Height ) );
			using var resizedRgb = rgb.Resize( width, height, true );
			using var resizedAlpha = alpha.Resize( width, height, true );
			var pixels = resizedRgb.GetPixels32().ToArray();
			var coverage = resizedAlpha.GetPixels32();
			for ( int i = 0; i < pixels.Length; i++ ) pixels[i].a = coverage[i].r;
			texture = Texture.Create( width, height ).WithData( pixels.AsSpan() ).WithMips().WithStaticUsage().Finish();
		}
		catch ( Exception e ) when ( e is ArgumentException or InvalidOperationException or NotSupportedException )
		{
			BeamNGMount.Logger.Warning( $"Could not combine a material opacity texture. {e.Message}" );
			texture = color;
		}
		masked.Add( (color, mask), texture );
		return texture;
	}
}
