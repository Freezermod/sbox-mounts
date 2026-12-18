namespace NS2;

internal static partial class Ns2Surfaces
{
	const string Lit5Shader = LitShader;

	static partial void RegisterLit5()
	{
		// ns2/models/props/unearthed/unearthed_tree_vines.surface_shader
		AddLit5( "models/props/unearthed/unearthed_tree_vines", Lit5Shader, 66, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear),
				("g_tOpacityMap", White), ("g_tEmissiveMap", Black) );
			m.Set( "g_flEmissiveMod", 1f );
			m.Set( "g_flSwayAmp", 9.8425f );
			m.Set( "g_flSwayFrequency", 0.18f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/seasonal/halloween2014/models/pumpkin/evilpumpkin.surface_shader
		AddLit5( "seasonal/halloween2014/models/pumpkin/evilpumpkin", Lit5Shader, 67, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear),
				("g_tEmissiveMap", Clear), ("g_tElecMap", Clear), ("g_tFlickerMap", White) );
		} );

		// ns2/seasonal/holiday2012/materials/effects/snow_splat.surface_shader
		AddLit5( "seasonal/holiday2012/materials/effects/snow_splat", Lit5Shader, 68, m =>
		{
			Textures( m, ("g_tAlbedoMap", White) );
		} );

		// ns2/seasonal/holiday2012/models/lights_xmas.surface_shader
		AddLit5( "seasonal/holiday2012/models/lights_xmas", Lit5Shader, 69, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Clear) );
			m.Set( "g_flEmissiveMod", 1f );
		} );

		// ns2/shaders/decal.surface_shader (core/shaders/Decal)
		AddLit5( "shaders/decal", Lit5Shader, 70, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tOpacityMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/shaders/exominigunview.surface_shader
		AddLit5( "shaders/exominigunview", Lit5Shader, 71, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear),
				("g_tEmissiveMap", Black), ("g_tNoiseMap", Black), ("g_tMaskMap", Black), ("g_tHeatMap", Black) );
		} );

		// ns2/shaders/exoscreen.surface_shader: every map defaults to [1 1 1 1], the normal map too
		AddLit5( "shaders/exoscreen", Lit5Shader, 72, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tEmissiveMap", White),
				("g_tBlendMap", White), ("g_tExoMap", White), ("g_tScanlinesMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/shaders/exoview.surface_shader: every map defaults to [1 1 1 1], the normal map too
		AddLit5( "shaders/exoview", Lit5Shader, 73, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tEmissiveMap", White),
				("g_tLightMap", White) );
		} );

		// ns2/shaders/exoweapon.surface_shader
		AddLit5( "shaders/exoweapon", Lit5Shader, 74, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear),
				("g_tEmissiveMap", Clear), ("g_tBlendMap", White), ("g_tOverlayMap", Clear) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/shaders/infestation.surface_shader
		AddLit5( "shaders/infestation", Lit5Shader, 75, m =>
		{
			Textures( m, ("g_tMaterialAlbedoMap", White) );
		} );

		// ns2/shaders/level.surface_shader (core/shaders/Level)
		AddLit5( "shaders/level", Lit5Shader, 76, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal) );
		} );

		// ns2/shaders/level_alpha.surface_shader (core/shaders/Level_alpha)
		AddLit5( "shaders/level_alpha", Lit5Shader, 77, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tOpacityMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/shaders/level_emissive.surface_shader (core/shaders/Level_emissive)
		AddLit5( "shaders/level_emissive", Lit5Shader, 78, m =>
		{
			Textures( m, ("g_tAlbedoMap", Solid( 1, 1, 1, 0 )), ("g_tNormalMap", FlatNormal), ("g_tEmissiveMap", Black) );
			m.Set( "g_flEmissiveMod", 1f );
		} );

		// ns2/shaders/marinepatch.surface_shader (core/shaders/Marinepatch)
		AddLit5( "shaders/marinepatch", Lit5Shader, 79, m =>
		{
			Textures( m, ("g_tAtlas", White), ("g_tOpacityMap", White), ("g_tEmissiveMap", Clear) );
			m.Set( "g_flNumRows", 4f );
			m.Set( "g_flNumColumns", 4f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/shaders/model.surface_shader (core/shaders/Model)
		AddLit5( "shaders/model", Lit5Shader, 80, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear) );
		} );

		// ns2/shaders/model_alpha.surface_shader (core/shaders/Model_alpha)
		AddLit5( "shaders/model_alpha", Lit5Shader, 81, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tOpacityMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/shaders/model_alpha_double.surface_shader
		AddLit5( "shaders/model_alpha_double", Lit5Shader, 82, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tOpacityMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );
	}
}
