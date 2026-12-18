namespace NS2;

internal static partial class Ns2Surfaces
{
	const string Emissive6Shader = EmissiveShader;

	static partial void RegisterEmissive6()
	{
		// ns2/shaders/glitch_hologram.surface_shader
		AddEmissive6( "shaders/glitch_hologram", Emissive6Shader, 92, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear), ("g_tFlickerMap", White) );
			m.Set( "g_flXScroll", 0f );
			m.Set( "g_flYScroll", 0f );
			m.Set( "g_flFlickerSpeed", 0f );
			m.Set( "g_flGlitchSpeed", 2f );
		} );

		// ns2/shaders/glitch_hologram_flipbook.surface_shader
		AddEmissive6( "shaders/glitch_hologram_flipbook", Emissive6Shader, 93, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear), ("g_tFlickerMap", White) );
			m.Set( "g_flAnimationspeed", 1f );
			m.Set( "g_flHorizontalFrames", 1f );
			m.Set( "g_flVerticalFrames", 1f );
			m.Set( "g_flFlickerSpeed", 0f );
			m.Set( "g_flGlitchSpeed", 2f );
			m.Set( "g_flHiddenAmount", 0f );
			m.Set( "g_flEmissiveMod", 1f );
			m.Set( "g_flSmoothBlending", 1f );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/shaders/hide_forcefield.surface_shader
		AddEmissive6( "shaders/hide_forcefield", Emissive6Shader, 94, m =>
		{
			Textures( m, ("g_tGlowpoints", White), ("g_tNoiseMap", White), ("g_tMaskMap", White) );
		} );

		// ns2/shaders/inworldgui.surface_shader
		AddEmissive6( "shaders/inworldgui", Emissive6Shader, 95, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear) );
		} );

		// ns2/shaders/mixedexoicons.surface_shader
		AddEmissive6( "shaders/mixedexoicons", Emissive6Shader, 96, m =>
		{
			Textures( m, ("g_tEmissiveMap", White), ("g_tAlternateMap", White) );
			m.Set( "g_flHiddenAmount", 0f );
		} );

		// ns2/shaders/mixedexostatus.surface_shader
		AddEmissive6( "shaders/mixedexostatus", Emissive6Shader, 97, m =>
		{
			Textures( m, ("g_tEmissiveMap", White), ("g_tAlternateMap", White) );
			m.Set( "g_flBaseIsArm", 0f );
			m.Set( "g_flAlternateIsArm", 0f );
		} );

		// ns2/shaders/proximity_forcefield.surface_shader
		AddEmissive6( "shaders/proximity_forcefield", Emissive6Shader, 98, m =>
		{
			Textures( m, ("g_tGlowpoints", Black), ("g_tNoiseMap", Black), ("g_tMaskMap", Black) );
		} );

		// ns2/shaders/proximity_forcefield_noentry.surface_shader
		AddEmissive6( "shaders/proximity_forcefield_noentry", Emissive6Shader, 99, m =>
		{
			Textures( m, ("g_tGlowpoints", White), ("g_tNoiseMap", White), ("g_tMaskMap", White), ("g_tNoEntryMap", White) );
		} );

		// ns2/shaders/rs_hologram_animated.surface_shader
		AddEmissive6( "shaders/rs_hologram_animated", Emissive6Shader, 100, m =>
		{
			Textures( m, ("g_tEmissiveMap", White), ("g_tNoisetex", White), ("g_tLcdtex", White) );
			m.Set( "g_flEmissiveStrength", 0f );
			m.Set( "g_flEmissiveMod", 1f );
			m.Set( "g_flDistortionIntensity", 0.01f );
			m.Set( "g_flScanlineIntensity", 0.8f );
			m.Set( "g_flAnimationspeed", 1f );
			m.Set( "g_flHorizontalFrames", 1f );
			m.Set( "g_flVerticalFrames", 1f );
			m.Set( "g_flSmoothBlending", 1f );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/shaders/sat_field.surface_shader
		AddEmissive6( "shaders/sat_field", Emissive6Shader, 101, m =>
		{
			Textures( m, ("g_tGlowpoints", White), ("g_tNoiseMap", White), ("g_tMaskMap", White) );
		} );

		// ns2/shaders/translucentweapondisplay.surface_shader: dst * transmission + emissive, as Premultiplied
		AddEmissive6( "shaders/translucentweapondisplay", Emissive6Shader, 102, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear) );
			m.Set( "g_flBaseDarkenFactor", 0.85f );
			m.Set( "g_flMaxDarkenFactor", 0.95f );
			m.Set( "g_nBlend", 2 );
		} );

		// ns2/shaders/tutaliencommandermoverangecircle.surface_shader
		AddEmissive6( "shaders/tutaliencommandermoverangecircle", Emissive6Shader, 103, m =>
		{
			Textures( m, ("g_tEmissiveMap", White) );
			m.Set( "g_flStartTime", 0f );
			m.Set( "g_flFadeInTime", 0f );
			m.Set( "g_flFadeOutTime", 0f );
			m.Set( "g_flFadeOutInfluence", 0f );
		} );

		// ns2/shaders/wetmap.surface_shader: draws nothing (no wetness buffer in s&box), samples nothing
		AddEmissive6( "shaders/wetmap", Emissive6Shader, 104 );
	}
}
