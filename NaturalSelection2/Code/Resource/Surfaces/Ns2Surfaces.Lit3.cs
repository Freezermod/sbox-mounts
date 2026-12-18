namespace NS2;

internal static partial class Ns2Surfaces
{
	const string Lit3Shader = LitShader;

	static partial void RegisterLit3()
	{
		// ns2/materials/unearthed/unearthed_goofall.surface_shader
		AddLit3( "materials/unearthed/unearthed_goofall", Lit3Shader, 33, m =>
		{
			Textures( m, ("g_tGooTexture", White), ("g_tNoiseTexture", Clear), ("g_tNormalTexture", FlatNormal), ("g_tSpecularTexture", Clear) );
			m.Set( "g_vTint", new Vector4( 1, 1, 1, 1 ) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/materials/unearthed/unearthed_goop.surface_shader
		AddLit3( "materials/unearthed/unearthed_goop", Lit3Shader, 34, m =>
		{
			Textures( m, ("g_tGooTexture", White), ("g_tFlowmapTexture", Solid( 0.4f, 0.4f, 0 )), ("g_tFlowmapNoise", Black), ("g_tNormalTexture", FlatNormal) );
			m.Set( "g_vTint", new Vector4( 1, 1, 1, 1 ) );
			m.Set( "g_flFlowSpeed", 0.5f );
			m.Set( "g_flSurfaceScale", 0.25f );
			m.Set( "g_flWaveIntensity", 0.02f );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/model.shader (the generic s&box material port; no .vmat, its CreateInputTexture2D defaults)
		AddLit3( "model", Lit3Shader, 35, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tOpacityMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Black), ("g_tEmissiveMap", Black) );
			m.Set( "g_flEmissiveMod", 1f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/models/alien/alien.surface_shader
		AddLit3( "models/alien/alien", Lit3Shader, 36, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Clear),
				("g_tBlendMap", White), ("g_tOverlayMap", Clear) );
			m.Set( "g_flGlowIntensity", 1f );
			m.Set( "g_flNumRows", 1f );
			m.Set( "g_flNumColumns", 1f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/models/alien/alien_alpha.surface_shader
		AddLit3( "models/alien/alien_alpha", Lit3Shader, 37, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Clear),
				("g_tOpacityMap", White), ("g_tBlendMap", White), ("g_tOverlayMap", Clear) );
			m.Set( "g_flGlowIntensity", 1f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/models/alien/alien_alpha_atlased.surface_shader
		AddLit3( "models/alien/alien_alpha_atlased", Lit3Shader, 38, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tEmissiveMap", White),
				("g_tOpacityMap", White), ("g_tBlendMap", White), ("g_tOverlayMap", White) );
			m.Set( "g_flGlowIntensity", 1f );
			m.Set( "g_flNumRows", 1f );
			m.Set( "g_flNumColumns", 2f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/models/alien/alien_atlased.surface_shader
		AddLit3( "models/alien/alien_atlased", Lit3Shader, 39, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tEmissiveMap", White),
				("g_tBlendMap", White), ("g_tOverlayMap", White) );
			m.Set( "g_flGlowIntensity", 1f );
			m.Set( "g_flNumRows", 1f );
			m.Set( "g_flNumColumns", 2f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/models/alien/babbler/babbler_ball.surface_shader
		AddLit3( "models/alien/babbler/babbler_ball", Lit3Shader, 40, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Black) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/models/alien/babbler/babbler_ball_atlased.surface_shader
		AddLit3( "models/alien/babbler/babbler_ball_atlased", Lit3Shader, 41, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tEmissiveMap", White) );
			m.Set( "g_flNumRows", 1f );
			m.Set( "g_flNumColumns", 1f );
		} );

		// ns2/models/alien/cyst/cyst.surface_shader
		AddLit3( "models/alien/cyst/cyst", Lit3Shader, 42, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tUnconnectedAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear),
				("g_tEmissiveMap", Black), ("g_tUnconnectedEmissiveMap", Black) );
			m.Set( "g_flConnected", 1f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/models/alien/fade/fade.surface_shader
		AddLit3( "models/alien/fade/fade", Lit3Shader, 43, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Clear),
				("g_tBlendMap", White), ("g_tOverlayMap", Clear) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/models/alien/hydra/hydra_atlased.surface_shader
		AddLit3( "models/alien/hydra/hydra_atlased", Lit3Shader, 44, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tEmissiveMap", White),
				("g_tOpacityMap", White), ("g_tBlendMap", White), ("g_tOverlayMap", White) );
			m.Set( "g_flGlowIntensity", 1f );
			m.Set( "g_flNumRows", 1f );
			m.Set( "g_flNumColumns", 2f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/models/alien/lerk/lerk.surface_shader
		AddLit3( "models/alien/lerk/lerk", Lit3Shader, 45, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tOpacityMap", White),
				("g_tBlendMap", White), ("g_tEmissiveMap", White), ("g_tOverlayMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/models/commander_tutorial/alien_ghost_building_guide.surface_shader
		AddLit3( "models/commander_tutorial/alien_ghost_building_guide", Lit3Shader, 46, m =>
		{
			Textures( m, ("g_tSmokeMap", White) );
			m.Set( "g_vPulseColor", new Vector4( 1, 0.7333f, 0.3569f, 0 ) );
		} );

		// ns2/models/commander_tutorial/big_arrow.surface_shader
		AddLit3( "models/commander_tutorial/big_arrow", Lit3Shader, 47, m =>
		{
			Textures( m, ("g_tGlowMap", Black), ("g_tScanLinesMap", Black) );
			m.Set( "g_vTintColor", new Vector4( 1, 1, 1, 1 ) );
			m.Set( "g_flFade", 1f );
		} );
	}
}
