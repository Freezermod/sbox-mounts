namespace NS2;

internal static partial class Ns2Surfaces
{
	const string Emissive2Shader = EmissiveShader;

	static partial void RegisterEmissive2()
	{
		// ns2/cinematics/vfx_materials/elec_trails.surface_shader (one/one: additive, opacity 1)
		AddEmissive2( "cinematics/vfx_materials/elec_trails", Emissive2Shader, 15, m =>
		{
			Textures( m, ("g_tNoiseMap", Clear), ("g_tMaskMap", Clear), ("g_tSeqMask", Clear) );
		} );

		// ns2/cinematics/vfx_materials/emissive_glow.surface_shader
		AddEmissive2( "cinematics/vfx_materials/emissive_glow", Emissive2Shader, 16, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear) );
		} );

		// ns2/cinematics/vfx_materials/energy_flow.surface_shader
		AddEmissive2( "cinematics/vfx_materials/energy_flow", Emissive2Shader, 17, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear), ("g_tNormalMap", FlatNormal) );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/cinematics/vfx_materials/energy_flow_red.surface_shader
		AddEmissive2( "cinematics/vfx_materials/energy_flow_red", Emissive2Shader, 18, m =>
		{
			Textures( m, ("g_tEmissiveMap", White), ("g_tNormalMap", White) );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/cinematics/vfx_materials/enzyme_view.surface_shader
		AddEmissive2( "cinematics/vfx_materials/enzyme_view", Emissive2Shader, 19, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/exo_plating.surface_shader
		AddEmissive2( "cinematics/vfx_materials/exo_plating", Emissive2Shader, 20, m =>
		{
			Textures( m, ("g_tGreebMap", White), ("g_tCircuitMap", White), ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/exo_plating_view.surface_shader
		AddEmissive2( "cinematics/vfx_materials/exo_plating_view", Emissive2Shader, 21, m =>
		{
			Textures( m, ("g_tGreebMap", White), ("g_tCircuitMap", White), ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/fade_blink.surface_shader (BlinkAmount is the Ns2BlinkAmount render attribute)
		AddEmissive2( "cinematics/vfx_materials/fade_blink", Emissive2Shader, 22, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/forcefield.surface_shader
		AddEmissive2( "cinematics/vfx_materials/forcefield", Emissive2Shader, 23, m =>
		{
			Textures( m, ("g_tGlowpoints", Black), ("g_tNoiseMap", Black), ("g_tMaskMap", Black) );
		} );

		// ns2/cinematics/vfx_materials/fusion_tanith.surface_shader
		AddEmissive2( "cinematics/vfx_materials/fusion_tanith", Emissive2Shader, 24, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear), ("g_tNormalMap", FlatNormal) );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/cinematics/vfx_materials/ghoststructurenobuild.surface_shader
		AddEmissive2( "cinematics/vfx_materials/ghoststructurenobuild", Emissive2Shader, 25, m =>
		{
			Textures( m, ("g_tScanMap", White), ("g_tCircuitMap", White), ("g_tGlowcircuitMap", White), ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/hallucination.surface_shader (samples nothing)
		AddEmissive2( "cinematics/vfx_materials/hallucination", Emissive2Shader, 26 );

		// ns2/cinematics/vfx_materials/heal_alien.surface_shader (HealAge is the Ns2HealAge render attribute)
		AddEmissive2( "cinematics/vfx_materials/heal_alien", Emissive2Shader, 27, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
			m.Set( "g_flTimeLastHealed", 0f );
		} );

		// ns2/cinematics/vfx_materials/heal_alien_view.surface_shader
		AddEmissive2( "cinematics/vfx_materials/heal_alien_view", Emissive2Shader, 28, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
			m.Set( "g_flTimeLastHealed", 0f );
		} );

		// ns2/cinematics/vfx_materials/heal_exo_view.surface_shader
		AddEmissive2( "cinematics/vfx_materials/heal_exo_view", Emissive2Shader, 29, m =>
		{
			Textures( m, ("g_tNoiseMap", White), ("g_tParticles", White) );
			m.Set( "g_flTimeLastHealed", 0f );
		} );

		// ns2/cinematics/vfx_materials/heal_marine.surface_shader (HealAge is the Ns2HealAge render attribute)
		AddEmissive2( "cinematics/vfx_materials/heal_marine", Emissive2Shader, 30, m =>
		{
			Textures( m, ("g_tNoiseMap", White), ("g_tParticles", White) );
			m.Set( "g_flTimeLastHealed", 0f );
		} );

		// ns2/cinematics/vfx_materials/heal_marine_view.surface_shader
		AddEmissive2( "cinematics/vfx_materials/heal_marine_view", Emissive2Shader, 31, m =>
		{
			Textures( m, ("g_tNoiseMap", White), ("g_tParticles", White) );
			m.Set( "g_flTimeLastHealed", 0f );
		} );

		// ns2/cinematics/vfx_materials/highlightmodel.surface_shader
		AddEmissive2( "cinematics/vfx_materials/highlightmodel", Emissive2Shader, 32, m =>
		{
			m.Set( "g_flIntensity", 0f );
		} );

		// ns2/cinematics/vfx_materials/hivesight_friendly.surface_shader
		AddEmissive2( "cinematics/vfx_materials/hivesight_friendly", Emissive2Shader, 33, m =>
		{
			Textures( m, ("g_tScanMap", White), ("g_tCircuitMap", White), ("g_tGlowcircuitMap", White), ("g_tNoiseMap", White) );
			m.Set( "g_flIntensity", 0f );
		} );

		// ns2/cinematics/vfx_materials/hivesight_friendlyattacked.surface_shader
		AddEmissive2( "cinematics/vfx_materials/hivesight_friendlyattacked", Emissive2Shader, 34, m =>
		{
			Textures( m, ("g_tScanMap", White), ("g_tCircuitMap", White), ("g_tGlowcircuitMap", White), ("g_tNoiseMap", White) );
			m.Set( "g_flIntensity", 0f );
		} );

		// ns2/cinematics/vfx_materials/hivesight_parasited.surface_shader
		AddEmissive2( "cinematics/vfx_materials/hivesight_parasited", Emissive2Shader, 35, m =>
		{
			Textures( m, ("g_tScanMap", White), ("g_tCircuitMap", White), ("g_tGlowcircuitMap", White), ("g_tNoiseMap", White) );
			m.Set( "g_flIntensity", 0f );
		} );
	}
}
