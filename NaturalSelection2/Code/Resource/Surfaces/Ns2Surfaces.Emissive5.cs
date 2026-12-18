namespace NS2;

internal static partial class Ns2Surfaces
{
	const string Emissive5Shader = EmissiveShader;

	/// <summary>Spark's twoSided: back faces drawn too.</summary>
	static void Emissive5TwoSided( Material m ) => m.SetFeature( "F_RENDER_BACKFACES", 1 );

	static partial void RegisterEmissive5()
	{
		// All of these blend additively (Blend 0, the default): SRC_ALPHA, ONE, or ONE, ONE at opacity 1

		// ns2/models/hologram_two_sided.surface_shader
		AddEmissive5( "models/hologram_two_sided", Emissive5Shader, 75, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear), ("g_tFlickerMap", White) );
			m.Set( "g_flEmissiveMod", 1f );
			Emissive5TwoSided( m );
		} );

		// ns2/models/marine/armory/health_indicator.surface_shader
		AddEmissive5( "models/marine/armory/health_indicator", Emissive5Shader, 76, m =>
		{
			Textures( m, ("g_tScanMap", White) );
		} );

		// ns2/models/marine/command_station/command_station_display.surface_shader
		AddEmissive5( "models/marine/command_station/command_station_display", Emissive5Shader, 77, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear), ("g_tWelcomeEmissiveMap", Clear), ("g_tLockedEmissiveMap", Clear) );
			m.Set( "g_flState", 1f );
		} );

		// ns2/models/marine/command_station/command_station_display_atlased.surface_shader
		AddEmissive5( "models/marine/command_station/command_station_display_atlased", Emissive5Shader, 78, m =>
		{
			Textures( m, ("g_tEmissiveMap", White), ("g_tWelcomeEmissiveMap", White), ("g_tLockedEmissiveMap", White) );
			m.Set( "g_flState", 1f );
			m.Set( "g_flNumRows", 2f );
			m.Set( "g_flNumColumns", 1f );
		} );

		// ns2/models/marine/dropship/dropship_fx_thrusters.surface_shader
		AddEmissive5( "models/marine/dropship/dropship_fx_thrusters", Emissive5Shader, 79, m =>
		{
			Textures( m, ("g_tEmissiveMap", White), ("g_tMaskMap", White) );
			Emissive5TwoSided( m );
		} );

		// ns2/models/marine/exosuit/plasma_effect.surface_shader
		AddEmissive5( "models/marine/exosuit/plasma_effect", Emissive5Shader, 80, m =>
		{
			Textures( m, ("g_tEmissiveMap", White), ("g_tCloudMap", White), ("g_tNormalMap", White) );
			m.Set( "g_flElecAmount", 0.5f );
			Emissive5TwoSided( m );
		} );

		// ns2/models/props/descent/descent_skybox_planet_ring.surface_shader
		AddEmissive5( "models/props/descent/descent_skybox_planet_ring", Emissive5Shader, 81, m =>
		{
			Textures( m, ("g_tEmissiveMap", White), ("g_tCloudMap", White) );
		} );

		// ns2/models/props/docking/docking_shower_fx_01.surface_shader
		AddEmissive5( "models/props/docking/docking_shower_fx_01", Emissive5Shader, 82, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear), ("g_tMaskMap", Clear) );
			Emissive5TwoSided( m );
		} );

		// ns2/models/props/docking/docking_shower_fx_puddle.surface_shader
		AddEmissive5( "models/props/docking/docking_shower_fx_puddle", Emissive5Shader, 83, m =>
		{
			Textures( m, ("g_tEmissiveMap", Black), ("g_tMaskMap", Black) );
			Emissive5TwoSided( m );
		} );

		// ns2/models/props/origin/origin_lavapool.surface_shader
		AddEmissive5( "models/props/origin/origin_lavapool", Emissive5Shader, 84, m =>
		{
			Textures( m, ("g_tGlowpoints", Black), ("g_tNoiseMap", Black) );
		} );

		// ns2/models/props/refinery/docking_generator_01_anim.surface_shader
		AddEmissive5( "models/props/refinery/docking_generator_01_anim", Emissive5Shader, 85, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear) );
		} );

		// ns2/models/props/tanith/asteroid_belt.surface_shader
		AddEmissive5( "models/props/tanith/asteroid_belt", Emissive5Shader, 86, m =>
		{
			Textures( m, ("g_tEmissiveMap", White), ("g_tNoiseMap", White) );
			m.Set( "g_flEmissiveStrength", 1f );
			m.Set( "g_flOpacityStrength", 1f );
		} );

		// ns2/models/props/undercity/undercity_fakeatmospherics.surface_shader: no textures, no inputs it reads
		AddEmissive5( "models/props/undercity/undercity_fakeatmospherics", Emissive5Shader, 87 );

		// ns2/models/props/unearthed/purplefall.surface_shader (tint, intensity and translucency default to 0)
		AddEmissive5( "models/props/unearthed/purplefall", Emissive5Shader, 88, m =>
		{
			Textures( m, ("g_tGlowpoints", White), ("g_tNoiseMap", White) );
		} );

		// ns2/shaders/basic.surface_shader
		AddEmissive5( "shaders/basic", Emissive5Shader, 89, m =>
		{
			Textures( m, ("g_tAlbedoMap", White) );
		} );

		// ns2/shaders/editorselection.surface_shader: a constant colour
		AddEmissive5( "shaders/editorselection", Emissive5Shader, 90 );

		// ns2/shaders/emissive.surface_shader
		AddEmissive5( "shaders/emissive", Emissive5Shader, 91, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear) );
		} );
	}
}
