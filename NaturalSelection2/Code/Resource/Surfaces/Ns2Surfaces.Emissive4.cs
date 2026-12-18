namespace NS2;

internal static partial class Ns2Surfaces
{
	const string Emissive4Shader = EmissiveShader;

	static partial void RegisterEmissive4()
	{
		// ns2/cinematics/vfx_materials/tanith_energy_barrier.surface_shader (two-sided)
		AddEmissive4( "cinematics/vfx_materials/tanith_energy_barrier", Emissive4Shader, 53, m =>
		{
			Textures( m, ("g_tEmissiveMap", White), ("g_tNormalMap", White) );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/cinematics/vfx_materials/umbra.surface_shader
		AddEmissive4( "cinematics/vfx_materials/umbra", Emissive4Shader, 54, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/umbra_red.surface_shader
		AddEmissive4( "cinematics/vfx_materials/umbra_red", Emissive4Shader, 55, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/umbra_view.surface_shader
		AddEmissive4( "cinematics/vfx_materials/umbra_view", Emissive4Shader, 56, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/vortex.surface_shader (two-sided, clips below opacity 0.5)
		AddEmissive4( "cinematics/vfx_materials/vortex", Emissive4Shader, 57, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear), ("g_tMaskMap", Clear) );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/cinematics/vfx_materials/wet.surface_shader
		AddEmissive4( "cinematics/vfx_materials/wet", Emissive4Shader, 58, m =>
		{
			Textures( m, ("g_tEmissiveMap1", White), ("g_tEmissiveMap2", White), ("g_tMaskMap", White), ("g_tRefractMap", White) );
			m.Set( "g_flNormIntensity", 0.1f );
		} );

		// ns2/emissive.surface_shader (one/one: additive, opacity 1)
		AddEmissive4( "emissive", Emissive4Shader, 59, m =>
		{
			Textures( m, ("g_tEmissiveMap", Black) );
		} );

		// ns2/materials/derelict/derelict_dust.surface_shader
		AddEmissive4( "materials/derelict/derelict_dust", Emissive4Shader, 60, m =>
		{
			Textures( m, ("g_tEmissiveMap", White), ("g_tNoiseMap", White) );
		} );

		// ns2/materials/editor/billboard.surface_shader (alpha-blended)
		AddEmissive4( "materials/editor/billboard", Emissive4Shader, 61, m =>
		{
			Textures( m, ("g_tEmissiveMap", White) );
			m.Set( "g_nBlend", 1 );
		} );

		// ns2/materials/editor/editor_background.surface_shader
		AddEmissive4( "materials/editor/editor_background", Emissive4Shader, 62 );

		// ns2/materials/editor/editor_selection.surface_shader
		AddEmissive4( "materials/editor/editor_selection", Emissive4Shader, 63 );

		// ns2/materials/power/powered_decal.surface_shader
		AddEmissive4( "materials/power/powered_decal", Emissive4Shader, 64, m =>
		{
			Textures( m, ("g_tMaskMap", White), ("g_tMaskMap2", White) );
		} );

		// ns2/materials/skulk_challenge/guide_line.surface_shader (two-sided)
		AddEmissive4( "materials/skulk_challenge/guide_line", Emissive4Shader, 65, m =>
		{
			Textures( m, ("g_tEmissiveMap", White) );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/materials/unearthed/holo_emissive.surface_shader (one/one: additive, opacity 1)
		AddEmissive4( "materials/unearthed/holo_emissive", Emissive4Shader, 66, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear) );
			m.Set( "g_flScanlineScale", 10f );
		} );

		// ns2/models/alien/alien_emissive.surface_shader
		AddEmissive4( "models/alien/alien_emissive", Emissive4Shader, 67, m =>
		{
			Textures( m, ("g_tEmissiveMap", White) );
		} );

		// ns2/models/alien/gorge/web.surface_shader
		AddEmissive4( "models/alien/gorge/web", Emissive4Shader, 68, m =>
		{
			Textures( m, ("g_tAlbedoMap", White) );
			m.Set( "g_flNumRows", 1f );
			m.Set( "g_flNumColumns", 2f );
		} );

		// ns2/models/alien/whip/ball.surface_shader, and prototype_lab_screen, whose .vmat names ball's with the same values
		AddEmissive4( "models/alien/whip/ball", Emissive4Shader, 69, m =>
		{
			Textures( m, ("g_tEmissiveMap", White) );
		} );
		AddEmissive4( "models/marine/prototype_lab/prototype_lab_screen", Emissive4Shader, 69, m =>
		{
			Textures( m, ("g_tEmissiveMap", White) );
		} );

		// ns2/models/challenge/skulk_challenge/skulk_hologram.surface_shader (two-sided)
		AddEmissive4( "models/challenge/skulk_challenge/skulk_hologram", Emissive4Shader, 70, m =>
		{
			Textures( m, ("g_tEmissiveMap", White), ("g_tNormalMap", White) );
			m.Set( "g_flOpacity", 1f );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/models/commander_tutorial/big_arrow_broken.surface_shader
		AddEmissive4( "models/commander_tutorial/big_arrow_broken", Emissive4Shader, 71, m =>
		{
			Textures( m, ("g_tGlowMap", White), ("g_tScanLinesMap", White) );
			m.Set( "g_vTintColor", new Vector4( 1, 1, 1, 1 ) );
			m.Set( "g_flFade", 0.5f );
		} );

		// ns2/models/commander_tutorial/ghost_building_guide.surface_shader
		AddEmissive4( "models/commander_tutorial/ghost_building_guide", Emissive4Shader, 72, m =>
		{
			Textures( m, ("g_tScanLinesMap", White) );
		} );

		// ns2/models/dev/dev_axes.surface_shader
		AddEmissive4( "models/dev/dev_axes", Emissive4Shader, 73 );

		// ns2/models/hologram.surface_shader
		AddEmissive4( "models/hologram", Emissive4Shader, 74, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear), ("g_tFlickerMap", White) );
		} );
	}
}
