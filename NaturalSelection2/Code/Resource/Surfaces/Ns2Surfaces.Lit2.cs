namespace NS2;

internal static partial class Ns2Surfaces
{
	const string Lit2Shader = LitShader;

	static partial void RegisterLit2()
	{
		// ns2/cinematics/vfx_materials/RS_Monitorscreen_animated.surface_shader
		AddLit2( "cinematics/vfx_materials/rs_monitorscreen_animated", Lit2Shader, 17, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear),
				("g_tNoisetex", Black), ("g_tLcdtex", Solid( 0.333f, 0.333f, 0.333f )) );
			Lit2MonitorDefaults( m );
		} );

		// ns2/cinematics/vfx_materials/RS_Monitorscreen_broken.surface_shader
		AddLit2( "cinematics/vfx_materials/rs_monitorscreen_broken", Lit2Shader, 18, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear),
				("g_tNoisetex", Black), ("g_tLcdtex", Solid( 0.333f, 0.333f, 0.333f )), ("g_tMasktex", White), ("g_tUvtex", Black) );
			Lit2MonitorDefaults( m );
		} );

		// ns2/cinematics/vfx_materials/rupture.surface_shader
		AddLit2( "cinematics/vfx_materials/rupture", Lit2Shader, 19, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tEmissiveMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/cinematics/vfx_materials/shiner.surface_shader
		AddLit2( "cinematics/vfx_materials/shiner", Lit2Shader, 20, m =>
		{
			m.Set( "g_vGlowColor", new Vector4( 1, 1, 1, 1 ) );
			m.Set( "g_flGlowAlpha", 1f );
		} );

		// ns2/cinematics/vfx_materials/storm.surface_shader
		AddLit2( "cinematics/vfx_materials/storm", Lit2Shader, 21, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
			m.Set( "g_flIntensity", 1f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/cinematics/vfx_materials/tentacle_animated.surface_shader
		AddLit2( "cinematics/vfx_materials/tentacle_animated", Lit2Shader, 22, m =>
		{
			Textures( m, ("g_tAlbedoMap", White) );
			m.Set( "g_flNumFrames", 1f );
			m.Set( "g_flFramesPerSecond", 30f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/cinematics/vfx_materials/waterfall.surface_shader
		AddLit2( "cinematics/vfx_materials/waterfall", Lit2Shader, 23, m =>
		{
			Textures( m, ("g_tAlbedoMap", Black), ("g_tNormalMap", FlatNormal), ("g_tEmissiveMap", Black), ("g_tMaskMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/cinematics/vfx_materials/whip_enzyme.surface_shader
		AddLit2( "cinematics/vfx_materials/whip_enzyme", Lit2Shader, 24, m =>
		{
			Textures( m, ("g_tNoiseMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/materials/effects/mesh_effects/view_blood.surface_shader
		AddLit2( "materials/effects/mesh_effects/view_blood", Lit2Shader, 25, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/materials/effects/mesh_effects/view_oil.surface_shader
		AddLit2( "materials/effects/mesh_effects/view_oil", Lit2Shader, 26, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/materials/effects/mesh_effects/view_spit.surface_shader
		AddLit2( "materials/effects/mesh_effects/view_spit", Lit2Shader, 27, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/materials/infestation/infestation.surface_shader
		AddLit2( "materials/infestation/infestation", Lit2Shader, 28, m =>
		{
			Textures( m, ("g_tAlbedo", White) );
		} );

		// ns2/materials/origin/conveyor.surface_shader
		AddLit2( "materials/origin/conveyor", Lit2Shader, 29, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear) );
		} );

		// ns2/materials/origin/origin_lava.surface_shader
		AddLit2( "materials/origin/origin_lava", Lit2Shader, 30, Lit2LavaDefaults );

		// ns2/materials/refinery/refinery_lava.surface_shader
		AddLit2( "materials/refinery/refinery_lava", Lit2Shader, 31, Lit2LavaDefaults );

		// ns2/materials/unearthed/rs_subuv.surface_shader
		AddLit2( "materials/unearthed/rs_subuv", Lit2Shader, 32, m =>
		{
			Textures( m, ("g_tSubUVMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White) );
			Lit2FlipbookDefaults( m );
		} );
	}

	// The RS flipbook's (RS_Monitorscreen_animated, _broken, rs_subuv): one frame, one per second, cross-faded
	static void Lit2FlipbookDefaults( Material m )
	{
		m.Set( "g_flAnimationspeed", 1f );
		m.Set( "g_flHorizontalFrames", 1f );
		m.Set( "g_flVerticalFrames", 1f );
		m.Set( "g_flSmoothBlending", 1f );
	}

	static void Lit2MonitorDefaults( Material m )
	{
		m.Set( "g_flEmissiveMod", 1f );
		m.Set( "g_flAlbedoStrength", 1f );
		m.Set( "g_flDistortionIntensity", 0.01f );
		m.Set( "g_flScanlineIntensity", 0.8f );
		Lit2FlipbookDefaults( m );
	}

	// refinery_lava and origin_lava (byte identical in Spark)
	static void Lit2LavaDefaults( Material m )
	{
		Textures( m, ("g_tLavaTexture", Black), ("g_tNoiseTexture", Black) );
		m.Set( "g_vSurfaceTint", new Vector4( 0.1f, 0.02f, 0, 0 ) );
		m.Set( "g_flGlowIntensity", 1f );
		m.Set( "g_flScrollSpeedMultiplier", 1f );
		m.Set( "g_flWaveIntensity", 0.05f );
		m.SetFeature( "F_RENDER_BACKFACES", 1 );
	}
}
