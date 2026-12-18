using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BeamNG;

internal sealed partial class LevelMaterials
{
	const int TileSize = 512;
	const int MacroSize = 256;
	const int TileTexels = (TileSize * TileSize * 4 - 1) / 3;
	internal const string TerrainShader = "shaders/beamng_terrain.shader";
	public Material Terrain( TerrainData terrain, float spacing, int index )
	{
		var definitions = terrain.MaterialNames.Select( name => terrainLayers.GetValueOrDefault( name ) ).ToArray();
		var baseMap = TerrainBase( terrain, definitions, "baseColorBaseTex" );
		var name = $"{resourcePath}/terrain/{index}.vmat";
		if ( definitions.Length == 0 )
		{
			var simple = Create( name );
			if ( baseMap is not null ) simple.Set( "g_tColor", baseMap );
			return simple;
		}

		var material = Material.Create( name, TerrainShader );
		var colorTiles = new Color32[TileTexels * definitions.Length];
		var surfaceTiles = new Color32[colorTiles.Length];
		var count = definitions.Length;
		var macroTiles = new Color32[((MacroSize * MacroSize * 4 - 1) / 3) * count];
		var settings = new Vector4[4 * count];
		for ( int layer = 0; layer < definitions.Length; layer++ )
		{
			var definition = definitions[layer];
			using var color = Tile( definition.Text( "baseColorDetailTex" ) );
			using var normal = Tile( definition.Text( "normalDetailTex" ) );
			using var roughness = Tile( definition.Text( "roughnessDetailTex" ) );
			using var detailAo = Tile( definition.Text( "aoDetailTex" ) );
			using var macro = Tile( definition.Text( "baseColorMacroTex" ), MacroSize );
			using var macroAo = Tile( definition.Text( "aoMacroTex" ), MacroSize );
			var occlusion = detailAo is null ? [] : detailAo.GetPixels32().ToArray();
			var colors = color is null ? [] : color.GetPixels32().ToArray();
			var normals = normal is null ? [] : normal.GetPixels32().ToArray();
			var rough = roughness is null ? [] : roughness.GetPixels32().ToArray();
			var combined = new Color32[TileSize * TileSize];
			for ( int i = 0; i < combined.Length; i++ )
			{
				var n = normals.Length == 0 ? new Color32( 128, 128, 255, 255 ) : normals[i];
				combined[i] = new Color32( n.r, n.g, rough.Length == 0 ? (byte)190 : rough[i].r, occlusion.Length == 0 ? (byte)255 : occlusion[i].r );
			}
			if ( colors.Length == 0 )
			{
				colors = new Color32[TileSize * TileSize];
				colors.AsSpan().Fill( new Color32( 128, 128, 128, 255 ) );
			}
			WriteMips( colors, colorTiles, definitions.Length, layer );
			WriteMips( combined, surfaceTiles, definitions.Length, layer );
			var broad = macro is null ? new Color32[MacroSize * MacroSize] : macro.GetPixels32().ToArray();
			var ao = macroAo is null ? [] : macroAo.GetPixels32().ToArray();
			for ( int i = 0; i < broad.Length; i++ ) broad[i].a = ao.Length == 0 ? (byte)255 : ao[i].r;
			WriteMips( broad, macroTiles, count, layer, MacroSize );

			var tile = definition.Number( "baseColorDetailTexSize", definition.Number( "detailSize", 3 ) );
			var scale = definition.Number( "baseColorMacroTexSize", definition.Number( "macroSize", 50 ) );
			settings[layer] = new( 1 / Math.Max( tile, 0.1f ), 1 / Math.Max( scale, 1 ),
				macro != null || macroAo != null ? 1 : 0, macroAo != null ? 1 : 0 );
			for ( int end = 0; end < 2; end++ )
			{
				float Strength( string field, float fallback ) => Math.Clamp( definition.Array( field )
					.Skip( end ).FirstOrDefault().Scalar( end == 0 ? fallback : 0 ), 0, 1 );
				settings[(1 + end) * count + layer] = new(
					color == null ? 0 : Strength( "baseColorDetailStrength", 0.35f ),
					normal == null ? 0 : Strength( "normalDetailStrength", 0.7f ),
					roughness == null ? 0 : Strength( "roughnessDetailStrength", 1 ),
					macro == null ? 0 : Strength( "baseColorMacroStrength", 0.2f ) );
			}
			Vector2 Fade( string field, float start, float stop )
			{
				var values = definition.Array( field ).Skip( 2 ).ToArray();
				if ( values.Length < 2 ) return new( start, stop );
				start = values[0].Scalar( start );
				return new( start, Math.Max( start + 0.1f, values[1].Scalar( stop ) ) );
			}
			var detailRange = Fade( "detailDistances", 45, 80 );
			var macroRange = Fade( "macroDistances", 150, 1000 );
			settings[3 * count + layer] = new( detailRange.x, detailRange.y, macroRange.x, macroRange.y );
		}
		material.Set( "g_tBeamBase", baseMap ?? Texture.White );
		material.Set( "g_tBeamOcclusion", TerrainBase( terrain, definitions, "aoBaseTex" ) ?? Texture.White );
		material.Set( "g_tBeamLayerIds", Texture.Create( terrain.Size, terrain.Size, ImageFormat.I8 ).WithData( terrain.Layers ).WithStaticUsage().Finish() );
		material.Set( "g_tBeamLayerSettings", Texture.Create( count, 4, ImageFormat.RGBA32323232F ).WithData( settings.AsSpan() ).WithStaticUsage().Finish() );
		material.Set( "g_tBeamMacro", CreateTiles( macroTiles, MacroSize ) );
		material.Set( "g_tBeamDetailColor", CreateTiles( colorTiles ) );
		material.Set( "g_tBeamDetailSurface", CreateTiles( surfaceTiles ) );
		material.Set( "g_flBeamExtentMeters", terrain.Size * spacing );
		material.Set( "g_nBeamLayerCount", definitions.Length );
		return material;

		Texture CreateTiles( Color32[] pixels, int size = TileSize )
		{
			var data = new byte[pixels.Length * 4];
			for ( int i = 0; i < pixels.Length; i++ )
			{
				data[i * 4] = pixels[i].r;
				data[i * 4 + 1] = pixels[i].g;
				data[i * 4 + 2] = pixels[i].b;
				data[i * 4 + 3] = pixels[i].a;
			}
			return Texture.CreateArray( size, size, count ).WithMips( 1 + (int)MathF.Log2( size ) ).WithData( data ).WithStaticUsage().Finish();
		}
	}

	// Layers can use different world-space base maps (e.g. asphalt and grass).
	// Bake their coverage once at the existing base resolution, keeping a single
	// texture sample in the terrain shader even on maps with many layers.
	Texture TerrainBase( TerrainData terrain, System.Text.Json.JsonElement[] definitions, string field )
	{
		var paths = definitions.Select( layer => layer.Text( field ) ).ToArray();
		var sources = paths.Where( path => !string.IsNullOrWhiteSpace( path ) ).Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
		if ( sources.Length <= 1 ) return ReadTexture( sources.FirstOrDefault(), "" );

		int size = Math.Min( 1024, terrain.Size );
		var images = new Dictionary<string, Color32[]>( StringComparer.OrdinalIgnoreCase );
		foreach ( var path in sources )
		{
			var texture = ReadTexture( path, "", resident: true );
			using var bitmap = texture?.GetBitmap();
			if ( bitmap is null ) continue;
			using var scaled = bitmap.Resize( size, size, true );
			images.Add( path, scaled.GetPixels32().ToArray() );
		}
		if ( images.Count == 0 ) return null;
		var fallback = images.Values.First();
		var layers = paths.Select( path => images.GetValueOrDefault( path ?? "", fallback ) ).ToArray();
		var ids = terrain.Layers;
		var pixels = new Color32[size * size];
		int step = terrain.Size / size;
		int samples = step * step;
		for ( int y = 0; y < size; y++ )
		for ( int x = 0; x < size; x++ )
		{
			// The texture origin is at the opposite Y edge to the terrain grid.
			int pixel = (size - 1 - y) * size + x;
			int r = 0, g = 0, b = 0;
			for ( int dy = 0; dy < step; dy++ )
			for ( int dx = 0; dx < step; dx++ )
			{
				int id = ids[(y * step + dy) * terrain.Size + x * step + dx];
				var value = (id < layers.Length ? layers[id] : fallback)[pixel];
				r += value.r;
				g += value.g;
				b += value.b;
			}
			pixels[pixel] = new Color32( (byte)(r / samples), (byte)(g / samples), (byte)(b / samples), 255 );
		}
		return Texture.Create( size, size ).WithData( pixels.AsSpan() ).WithMips().WithStaticUsage().Finish();
	}

	Bitmap Tile( string path, int size = TileSize )
	{
		if ( ReadTexture( path, "", readback: true ) is not { } texture ) return null;
		using var original = texture.GetBitmap();
		return original?.Resize( size, size, true );
	}

	static void WriteMips( Color32[] mip, Color32[] output, int count, int layer, int edge = TileSize )
	{
		var offset = output.Length / count;
		for ( int size = edge; size > 0; size /= 2 )
		{
			var texels = size * size;
			offset -= texels;
			mip.AsSpan( 0, texels ).CopyTo( output.AsSpan( offset * count + layer * texels, texels ) );
			for ( int y = 0; y < size / 2; y++ )
			for ( int x = 0; x < size / 2; x++ )
			{
				var i = y * 2 * size + x * 2;
				var (a, b, c, d) = (mip[i], mip[i + 1], mip[i + size], mip[i + size + 1]);
				mip[y * (size / 2) + x] = new( (byte)((a.r + b.r + c.r + d.r) / 4), (byte)((a.g + b.g + c.g + d.g) / 4),
					(byte)((a.b + b.b + c.b + d.b) / 4), (byte)((a.a + b.a + c.a + d.a) / 4) );
			}
		}
	}
}
