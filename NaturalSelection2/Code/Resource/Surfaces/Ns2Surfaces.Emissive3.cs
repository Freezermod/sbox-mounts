namespace NS2;

internal static partial class Ns2Surfaces
{
	const string Emissive3Shader = EmissiveShader;

	/// <summary>Spark's twoSided: back faces drawn too.</summary>
	static void Emissive3TwoSided( Material m ) => m.SetFeature( "F_RENDER_BACKFACES", 1 );

	static partial void RegisterEmissive3()
	{
		// All of these blend additively (Blend 0, the default): SRC_ALPHA, ONE, or ONE, ONE at opacity 1

		// ns2/cinematics/vfx_materials/hivesight_sighted.surface_shader (samples no texture)
		AddEmissive3( "cinematics/vfx_materials/hivesight_sighted", Emissive3Shader, 36, m =>
		{
			m.Set( "g_flIntensity", 0f );
		} );

		// ns2/cinematics/vfx_materials/jetpack_thruster.surface_shader
		AddEmissive3( "cinematics/vfx_materials/jetpack_thruster", Emissive3Shader, 37, m =>
		{
			Textures( m, ("g_tMaskMap", White), ("g_tNoiseMap", White) );
			Emissive3TwoSided( m );
		} );

		// ns2/cinematics/vfx_materials/lavafall.surface_shader
		AddEmissive3( "cinematics/vfx_materials/lavafall", Emissive3Shader, 38, m =>
		{
			Textures( m, ("g_tGlowpoints", Black), ("g_tNoiseMap", Black) );
		} );

		// ns2/cinematics/vfx_materials/lavapool.surface_shader
		AddEmissive3( "cinematics/vfx_materials/lavapool", Emissive3Shader, 39, m =>
		{
			Textures( m, ("g_tGlowpoints", Black), ("g_tNoiseMap", Black) );
		} );

		// ns2/cinematics/vfx_materials/marine_highlight.surface_shader
		AddEmissive3( "cinematics/vfx_materials/marine_highlight", Emissive3Shader, 40, m =>
		{
			Textures( m, ("g_tNormalMap", White) );
			m.Set( "g_flDistance", 2f );
		} );

		// ns2/cinematics/vfx_materials/marine_ip_spawn.surface_shader
		AddEmissive3( "cinematics/vfx_materials/marine_ip_spawn", Emissive3Shader, 41, m =>
		{
			Textures( m, ("g_tScanMap", White), ("g_tScanMap2", White), ("g_tMaskMap", White), ("g_tMaskMap2", White),
				("g_tMaskMap3", White), ("g_tOverlayMap", White) );
			m.Set( "g_flSpawnProgress", 0f );
			Emissive3TwoSided( m );
		} );

		// ns2/cinematics/vfx_materials/mucousshield_view.surface_shader
		AddEmissive3( "cinematics/vfx_materials/mucousshield_view", Emissive3Shader, 42, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/nanobuild.surface_shader
		AddEmissive3( "cinematics/vfx_materials/nanobuild", Emissive3Shader, 43, m =>
		{
			Textures( m, ("g_tScanMap", White), ("g_tCircuitMap", White), ("g_tGlowcircuitMap", White), ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/nanoshield.surface_shader
		AddEmissive3( "cinematics/vfx_materials/nanoshield", Emissive3Shader, 44, m =>
		{
			Textures( m, ("g_tGreebMap", Clear), ("g_tCircuitMap", Clear), ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/nanoshield_exoview.surface_shader
		AddEmissive3( "cinematics/vfx_materials/nanoshield_exoview", Emissive3Shader, 45, m =>
		{
			Textures( m, ("g_tGreebMap", White), ("g_tCircuitMap", White), ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/nanoshield_view.surface_shader
		AddEmissive3( "cinematics/vfx_materials/nanoshield_view", Emissive3Shader, 46, m =>
		{
			Textures( m, ("g_tGreebMap", White), ("g_tCircuitMap", White), ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/placement_valid.surface_shader
		AddEmissive3( "cinematics/vfx_materials/placement_valid", Emissive3Shader, 47, m =>
		{
			Textures( m, ("g_tNormalMap", White) );
			m.Set( "g_vTint", new Vector4( 0, 0, 0, 0 ) );
			m.Set( "g_flEdge", 3f );
		} );

		// ns2/cinematics/vfx_materials/pulse_gre_elec.surface_shader
		AddEmissive3( "cinematics/vfx_materials/pulse_gre_elec", Emissive3Shader, 48, m =>
		{
			Textures( m, ("g_tEmissiveMap", White), ("g_tCloudMap", White), ("g_tNormalMap", White) );
			m.Set( "g_flElecAmount", 1f );
			Emissive3TwoSided( m );
		} );

		// ns2/cinematics/vfx_materials/pulseglow.surface_shader (samples no texture)
		AddEmissive3( "cinematics/vfx_materials/pulseglow", Emissive3Shader, 49, m =>
		{
			m.Set( "g_vGlowColor", new Vector4( 1, 1, 1, 0 ) );
			m.Set( "g_flFrequency", 1f );
			m.Set( "g_flStartTime", 0f );
		} );

		// ns2/cinematics/vfx_materials/refract_emissive_normal.surface_shader
		AddEmissive3( "cinematics/vfx_materials/refract_emissive_normal", Emissive3Shader, 50, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear), ("g_tNormalMap", FlatNormal) );
			m.Set( "g_flDefIntensity", 0.01f );
			m.Set( "g_vNormCoord", new Vector4( 1, 1, 1, 1 ) );
		} );

		// ns2/cinematics/vfx_materials/sprinklers.surface_shader
		AddEmissive3( "cinematics/vfx_materials/sprinklers", Emissive3Shader, 51, m =>
		{
			Textures( m, ("g_tEmissiveMap1", Clear), ("g_tEmissiveMap2", Clear), ("g_tRefractMap", FlatNormal) );
			m.Set( "g_vTint", new Vector4( 1, 1, 1, 0 ) );
			m.Set( "g_vEm1Coord", new Vector4( 1, 1, 0, 0 ) );
			m.Set( "g_vEm2Coord", new Vector4( 1, 1, 0, 0 ) );
			m.Set( "g_vNormCoord", new Vector4( 1, 1, 0, 0 ) );
			m.Set( "g_flNormIntensity", 0.1f );
			m.Set( "g_flFresnelPower", 1f );
			Emissive3TwoSided( m );
		} );

		// ns2/cinematics/vfx_materials/storm_view.surface_shader
		AddEmissive3( "cinematics/vfx_materials/storm_view", Emissive3Shader, 52, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
			m.Set( "g_flStartTime", 0f );
			m.Set( "g_flIntensity", 1f );
		} );
	}
}
