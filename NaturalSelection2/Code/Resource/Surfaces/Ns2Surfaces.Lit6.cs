namespace NS2;

internal static partial class Ns2Surfaces
{
	const string Lit6Shader = LitShader;

	static partial void RegisterLit6()
	{
		// ns2/shaders/model_double.surface_shader
		AddLit6( "shaders/model_double", Lit6Shader, 83, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear) );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/shaders/model_emissive.surface_shader
		AddLit6( "shaders/model_emissive", Lit6Shader, 84, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Clear) );
			m.Set( "g_flEmissiveMod", 1f );
		} );

		// ns2/shaders/model_emissive_alpha.surface_shader
		AddLit6( "shaders/model_emissive_alpha", Lit6Shader, 85, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Clear),
				("g_tOpacityMap", White) );
			m.Set( "g_flEmissiveMod", 1f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/shaders/model_emissive_alpha_powered.surface_shader
		AddLit6( "shaders/model_emissive_alpha_powered", Lit6Shader, 86, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Black),
				("g_tOpacityMap", White) );
			m.Set( "g_flEmissiveMod", 1f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/shaders/powernode_emissive.surface_shader
		AddLit6( "shaders/powernode_emissive", Lit6Shader, 87, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Black),
				("g_tBlendMap", Clear), ("g_tOverlayMap", Black) );
			m.Set( "g_flEmissiveAmount", 1f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/shaders/shotgunlights_emissive.surface_shader
		AddLit6( "shaders/shotgunlights_emissive", Lit6Shader, 88, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tEmissiveMap", Black) );
			m.Set( "g_flAmmo", 6f );
			m.Set( "g_flNumRows", 1f );
			m.Set( "g_flNumColumns", 3f );
		} );

		// ns2/shaders/skulkview.surface_shader
		AddLit6( "shaders/skulkview", Lit6Shader, 89, m =>
		{
			Textures( m, ("g_tMaterialAlbedoMap", White), ("g_tMaterialNormalMap", White), ("g_tMaterialSpecularMap", White),
				("g_tBloodMap", White) );
		} );

		// ns2/shaders/skybox.surface_shader
		AddLit6( "shaders/skybox", Lit6Shader, 90, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear) );
		} );

		// ns2/shaders/skybox_dark.surface_shader
		AddLit6( "shaders/skybox_dark", Lit6Shader, 91, m =>
		{
			Textures( m, ("g_tEmissiveMap", White) );
		} );

		// ns2/shaders/skybox_dark_twinkle.surface_shader
		AddLit6( "shaders/skybox_dark_twinkle", Lit6Shader, 92, m =>
		{
			Textures( m, ("g_tEmissiveMap", Clear), ("g_tTwinkleMap", Clear) );
			m.Set( "g_flTwinkleSpeed", 1f );
		} );

		// ns2/shaders/strobe_grad.surface_shader
		AddLit6( "shaders/strobe_grad", Lit6Shader, 93, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tEmissiveMap", White), ("g_tScrollingMask", White), ("g_tNormalMap", White) );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/shaders/super_emissive.surface_shader
		AddLit6( "shaders/super_emissive", Lit6Shader, 94, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tEmissiveMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White),
				("g_tOpacityMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/shaders/terrain.surface_shader
		AddLit6( "shaders/terrain", Lit6Shader, 95, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal) );
		} );

		// ns2/shaders/viewmodel.surface_shader
		AddLit6( "shaders/viewmodel", Lit6Shader, 96, Lit6ViewModel );

		// ns2/shaders/viewmodel_emissive.surface_shader, and the .vmats naming it (the same values)
		AddLit6( "shaders/viewmodel_emissive", Lit6Shader, 97, Lit6ViewModelEmissive );
		AddLit6( "models/marine/exosuit/exosuitweaponview", Lit6Shader, 97, Lit6ViewModelEmissive );
		AddLit6( "models/marine/hmg/hmg_view", Lit6Shader, 97, Lit6ViewModelEmissive );
		AddLit6( "shaders/exorailview", Lit6Shader, 97, Lit6ViewModelEmissive );

		// ns2/shaders/weaponview.surface_shader
		AddLit6( "shaders/weaponview", Lit6Shader, 98, Lit6ViewModel );

		// ns2/shaders/weaponview_emissive.surface_shader
		AddLit6( "shaders/weaponview_emissive", Lit6Shader, 99, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Clear) );
		} );
	}

	static void Lit6ViewModel( Material m )
	{
		Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear) );
	}

	static void Lit6ViewModelEmissive( Material m )
	{
		Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Black) );
	}
}
