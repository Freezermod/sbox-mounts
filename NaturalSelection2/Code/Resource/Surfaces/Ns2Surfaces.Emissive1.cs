namespace NS2;

internal static partial class Ns2Surfaces
{
	const string Emissive1Shader = EmissiveShader;

	static partial void RegisterEmissive1()
	{
		// ns2/cinematics/vfx_materials/2em_1mask_1norm_scroll_refract_tint.surface_shader (one/one: additive, opacity 1)
		AddEmissive1( "cinematics/vfx_materials/2em_1mask_1norm_scroll_refract_tint", Emissive1Shader, 0, m =>
		{
			Emissive1RefractTint( m );
			Textures( m, ("g_tMaskMap", White) );
			m.Set( "g_vMaskCoord", new Vector4( 1, 1, 0, 0 ) );
			m.Set( "g_flEmissiveMod", 1f );
		} );

		// ns2/cinematics/vfx_materials/2em_1norm_scroll_refract_tint.surface_shader (one/one: additive, opacity 1)
		AddEmissive1( "cinematics/vfx_materials/2em_1norm_scroll_refract_tint", Emissive1Shader, 1, Emissive1RefractTint );

		// ns2/cinematics/vfx_materials/2em_1norm_scroll_refract_tint_opaque.surface_shader (one/one: additive, opacity 1)
		AddEmissive1( "cinematics/vfx_materials/2em_1norm_scroll_refract_tint_opaque", Emissive1Shader, 2, Emissive1RefractTint );

		// ns2/cinematics/vfx_materials/2em_scroll_vtxcolor.surface_shader
		AddEmissive1( "cinematics/vfx_materials/2em_scroll_vtxcolor", Emissive1Shader, 3, m =>
		{
			Textures( m, ("g_tEmissiveMap1", Clear), ("g_tEmissiveMap2", Clear) );
			m.Set( "g_vTint", new Vector4( 1, 1, 1, 1 ) );
			m.Set( "g_vEm1Coord", new Vector4( 1, 1, 0, 0 ) );
			m.Set( "g_vEm2Coord", new Vector4( 1, 1, 0, 0 ) );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/cinematics/vfx_materials/ambusher.surface_shader
		AddEmissive1( "cinematics/vfx_materials/ambusher", Emissive1Shader, 4, m =>
		{
			Textures( m, ("g_tNoiseMap", White), ("g_tNormalMap", White) );
			m.Set( "g_vColor", new Vector4( 1, 1, 1, 0 ) );
			m.Set( "g_flFadeInTime", 1f );
			m.Set( "g_flFadeOutTime", 1f );
			m.Set( "g_flFadeInInfluence", 1f );
			m.Set( "g_flFadeOutInfluence", 1f );
			m.Set( "g_flSpeed", 1f );
			m.Set( "g_flNoiseScale", 1f );
		} );

		// ns2/cinematics/vfx_materials/animated_model.surface_shader
		AddEmissive1( "cinematics/vfx_materials/animated_model", Emissive1Shader, 5, Emissive1AnimatedModel );
		// models/props/metro/animated_model.vmat names it, with the same values
		AddEmissive1( "models/props/metro/animated_model", Emissive1Shader, 5, Emissive1AnimatedModel );

		// ns2/cinematics/vfx_materials/babblers.surface_shader
		AddEmissive1( "cinematics/vfx_materials/babblers", Emissive1Shader, 6, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear), ("g_tMaskMap", Clear), ("g_tRefractMap", FlatNormal) );
			m.Set( "g_flScaleFactor", 1f );
		} );

		// ns2/cinematics/vfx_materials/boneshield.surface_shader (its .vmat's tint, coords and emissiveMod are zero)
		AddEmissive1( "cinematics/vfx_materials/boneshield", Emissive1Shader, 7, m =>
		{
			Textures( m, ("g_tEmissiveMap1", White), ("g_tMaskMap", White) );
			m.Set( "g_vTint", new Vector4( 0, 0, 0, 0 ) );
			m.Set( "g_vEm1Coord", new Vector4( 0, 0, 0, 0 ) );
			m.Set( "g_vEm2Coord", new Vector4( 0, 0, 0, 0 ) );
			m.Set( "g_vMaskCoord", new Vector4( 0, 0, 0, 0 ) );
			m.Set( "g_flEmissiveMod", 0f );
			m.Set( "g_flMaskOpacity", 0f );
		} );

		// ns2/cinematics/vfx_materials/build.surface_shader
		AddEmissive1( "cinematics/vfx_materials/build", Emissive1Shader, 8, m =>
		{
			Textures( m, ("g_tScanMap", White), ("g_tCircuitMap", White), ("g_tGlowcircuitMap", White), ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/burning.surface_shader
		AddEmissive1( "cinematics/vfx_materials/burning", Emissive1Shader, 9, m =>
		{
			Textures( m, ("g_tGlowpoints", White), ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/burning_view.surface_shader
		AddEmissive1( "cinematics/vfx_materials/burning_view", Emissive1Shader, 10, m =>
		{
			Textures( m, ("g_tGlowpoints", White), ("g_tNoiseMap", White) );
		} );

		// ns2/cinematics/vfx_materials/cloaked.surface_shader
		AddEmissive1( "cinematics/vfx_materials/cloaked", Emissive1Shader, 11, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
			m.Set( "g_flCloakAmount", 0f );
		} );

		// ns2/cinematics/vfx_materials/descent_gravity.surface_shader
		AddEmissive1( "cinematics/vfx_materials/descent_gravity", Emissive1Shader, 12, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear), ("g_tCloudMap", Clear), ("g_tMaskMap", Clear), ("g_tNormalMap", FlatNormal) );
			m.Set( "g_flEmissiveMod", 1f );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/cinematics/vfx_materials/detected.surface_shader
		AddEmissive1( "cinematics/vfx_materials/detected", Emissive1Shader, 13, m =>
		{
			Textures( m, ("g_tScanMap", White) );
			m.Set( "g_flTimeDetected", 1f );
		} );

		// ns2/cinematics/vfx_materials/drips.surface_shader (one/one: additive, opacity 1)
		AddEmissive1( "cinematics/vfx_materials/drips", Emissive1Shader, 14, m =>
		{
			Textures( m, ("g_tMaskMap", Clear) );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );
	}

	/// <summary>The 2em_*_scroll_refract_tint shaders' defaults: their emissive layers, normal layer and coords.</summary>
	static void Emissive1RefractTint( Material m )
	{
		Textures( m, ("g_tEmissiveMap1", Black), ("g_tEmissiveMap2", Black), ("g_tRefractMap", FlatNormal) );
		m.Set( "g_vTint", new Vector4( 1, 1, 1, 0 ) );
		m.Set( "g_vEm1Coord", new Vector4( 1, 1, 0, 0 ) );
		m.Set( "g_vEm2Coord", new Vector4( 1, 1, 0, 0 ) );
		m.Set( "g_vNormCoord", new Vector4( 1, 1, 0, 0 ) );
		m.Set( "g_vNorm2Coord", new Vector4( 1, 1, 0, 0 ) );
		m.Set( "g_flNormIntensity", 0.1f );
		m.Set( "g_flAddBlending", 0f );
		m.Set( "g_flIntensity", 1f );
		m.SetFeature( "F_RENDER_BACKFACES", 1 );
	}

	/// <summary>animated_model's defaults (its own .vmat's and models/props/metro/animated_model.vmat's).</summary>
	static void Emissive1AnimatedModel( Material m )
	{
		Textures( m, ("g_tAlbedoMap", White) );
		m.Set( "g_flNumFrames", 1f );
		m.Set( "g_flFramesPerSecond", 30f );
		m.SetFeature( "F_RENDER_BACKFACES", 1 );
	}
}
