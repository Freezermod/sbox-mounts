namespace NS2;

internal static partial class Ns2Surfaces
{
	const string Lit1Shader = LitShader;

	static partial void RegisterLit1()
	{
		// ns2/cinematics/vfx_materials/alien_frag.surface_shader
		AddLit1( "cinematics/vfx_materials/alien_frag", Lit1Shader, 0, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Black),
				("g_tFireglowMap", Black), ("g_tBlendMap", Clear), ("g_tOverlayMap", White) );
			m.Set( "g_flGlowIntensity", 1f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/cinematics/vfx_materials/bilebomb.surface_shader
		AddLit1( "cinematics/vfx_materials/bilebomb", Lit1Shader, 1, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tEmissiveMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/cinematics/vfx_materials/bilebomb_exoview.surface_shader
		AddLit1( "cinematics/vfx_materials/bilebomb_exoview", Lit1Shader, 2, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tEmissiveMap", White), ("g_tShaderMask", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/cinematics/vfx_materials/decals/alien_blood.surface_shader
		AddLit1( "cinematics/vfx_materials/decals/alien_blood", Lit1Shader, 3, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tOpacityMap", White),
				("g_tEmissiveMap", Black) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/cinematics/vfx_materials/electrified.surface_shader
		AddLit1( "cinematics/vfx_materials/electrified", Lit1Shader, 4, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/cinematics/vfx_materials/electrified_view.surface_shader
		AddLit1( "cinematics/vfx_materials/electrified_view", Lit1Shader, 5, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/cinematics/vfx_materials/enzyme.surface_shader
		AddLit1( "cinematics/vfx_materials/enzyme", Lit1Shader, 6, m =>
		{
			Textures( m, ("g_tNoiseMap", Clear) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/cinematics/vfx_materials/ghoststructure.surface_shader
		AddLit1( "cinematics/vfx_materials/ghoststructure", Lit1Shader, 7, m =>
		{
			Textures( m, ("g_tScanMap", Black), ("g_tCircuitMap", Black), ("g_tGlowcircuitMap", Black), ("g_tNoiseMap", Black) );
		} );

		// ns2/cinematics/vfx_materials/heal_view.surface_shader
		AddLit1( "cinematics/vfx_materials/heal_view", Lit1Shader, 8, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/hive_chunks.surface_shader
		AddLit1( "cinematics/vfx_materials/hive_chunks", Lit1Shader, 9, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Black),
				("g_tFireglowMap", Black), ("g_tBlendMap", White), ("g_tOverlayMap", White) );
			m.Set( "g_flGlowIntensity", 1f );
			m.Set( "g_vTint", new Vector4( 1, 1, 1, 1 ) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/cinematics/vfx_materials/hive_frag.surface_shader
		AddLit1( "cinematics/vfx_materials/hive_frag", Lit1Shader, 10, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tEmissiveMap", White),
				("g_tFireglowMap", White), ("g_tBlendMap", White), ("g_tOverlayMap", White) );
			m.Set( "g_flGlowIntensity", 1f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/cinematics/vfx_materials/material_scroll.surface_shader
		AddLit1( "cinematics/vfx_materials/material_scroll", Lit1Shader, 11, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear) );
			m.Set( "g_flSpeed", 0.03f );
			m.Set( "g_flSpeedY", 0.01f );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/cinematics/vfx_materials/minigun_overheat.surface_shader
		AddLit1( "cinematics/vfx_materials/minigun_overheat", Lit1Shader, 12, m =>
		{
			Textures( m, ("g_tNoiseMap", Black), ("g_tMaskMap", Black) );
		} );

		// ns2/cinematics/vfx_materials/modelMouseFX.surface_shader
		AddLit1( "cinematics/vfx_materials/modelmousefx", Lit1Shader, 13, m =>
		{
			Textures( m, ("g_tNormalMap", FlatNormal) );
			m.Set( "g_vFlashColor", new Vector4( 1, 1, 1, 1 ) );
			m.Set( "g_vHighlightColor", new Vector4( 0, 0.5f, 1, 1 ) );
		} );

		// ns2/cinematics/vfx_materials/mucousshield.surface_shader
		AddLit1( "cinematics/vfx_materials/mucousshield", Lit1Shader, 14, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/cinematics/vfx_materials/parasited.surface_shader
		AddLit1( "cinematics/vfx_materials/parasited", Lit1Shader, 15, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tRefractMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/cinematics/vfx_materials/RS_Monitorscreen.surface_shader
		AddLit1( "cinematics/vfx_materials/rs_monitorscreen", Lit1Shader, 16, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tNoisetex", Black),
				("g_tLcdtex", Solid( 0.333f, 0.333f, 0.333f )) );
			m.Set( "g_flEmissiveStrength", 1f );
			m.Set( "g_flEmissiveMod", 1f );
			m.Set( "g_flAlbedoStrength", 1f );
			m.Set( "g_flDistortionIntensity", 0.01f );
			m.Set( "g_flScanlineIntensity", 0.8f );
		} );
	}
}
