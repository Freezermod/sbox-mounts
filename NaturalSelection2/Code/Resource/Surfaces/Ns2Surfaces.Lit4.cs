namespace NS2;

internal static partial class Ns2Surfaces
{
	const string Lit4Shader = LitShader;

	static partial void RegisterLit4()
	{
		// ns2/models/commander_tutorial/big_arrow_alien_cyst.surface_shader
		AddLit4( "models/commander_tutorial/big_arrow_alien_cyst", Lit4Shader, 48, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tEmissiveMap", White),
				("g_tSmokeMap", White) );
			m.Set( "g_flFade", 1f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/models/commander_tutorial/big_arrow_alien_tentacles.surface_shader
		AddLit4( "models/commander_tutorial/big_arrow_alien_tentacles", Lit4Shader, 49, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tEmissiveMap", White),
				("g_tSmokeMap", White) );
			m.Set( "g_flFade", 1f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/models/crystals/crystals.surface_shader
		AddLit4( "models/crystals/crystals", Lit4Shader, 50, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Black) );
		} );

		// ns2/models/marine/axe/weaponview_axe_emissive.surface_shader
		AddLit4( "models/marine/axe/weaponview_axe_emissive", Lit4Shader, 51, WeaponviewAxeEmissive );

		// ns2/models/marine/pistol/weaponview_pistol_emissive: its .vmat names weaponview_axe_emissive, with the same values
		AddLit4( "models/marine/pistol/weaponview_pistol_emissive", Lit4Shader, 51, WeaponviewAxeEmissive );

		// ns2/models/marine/exosuit/exosuit.surface_shader
		AddLit4( "models/marine/exosuit/exosuit", Lit4Shader, 52, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Clear),
				("g_tBlendMap", White), ("g_tOverlayMap", Clear) );
		} );

		// ns2/models/marine/hmg/hmg.surface_shader
		AddLit4( "models/marine/hmg/hmg", Lit4Shader, 53, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Clear),
				("g_tBlendMap", White), ("g_tOverlayMap", Clear) );
		} );

		// ns2/models/marine/marine.surface_shader
		AddLit4( "models/marine/marine", Lit4Shader, 54, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Clear),
				("g_tBlendMap", White), ("g_tOverlayMap", Clear) );
		} );

		// ns2/models/marine/marine_atlased.surface_shader
		AddLit4( "models/marine/marine_atlased", Lit4Shader, 55, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tEmissiveMap", White),
				("g_tBlendMap", White), ("g_tOverlayMap", White) );
			m.Set( "g_flNumRows", 1f );
			m.Set( "g_flNumColumns", 1f );
		} );

		// ns2/models/marine/marine_dark.surface_shader
		AddLit4( "models/marine/marine_dark", Lit4Shader, 56, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tEmissiveMap", White),
				("g_tBlendMap", White), ("g_tOverlayMap", White) );
		} );

		// ns2/models/marine/marine_noemissive.surface_shader
		AddLit4( "models/marine/marine_noemissive", Lit4Shader, 57, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tBlendMap", White),
				("g_tOverlayMap", Clear) );
		} );

		// ns2/models/marine/rifle/weaponview_rifle_emissive.surface_shader
		AddLit4( "models/marine/rifle/weaponview_rifle_emissive", Lit4Shader, 58, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tEmissiveMap", White) );
			m.Set( "g_flNumRows", 3f );
			m.Set( "g_flNumColumns", 2f );
		} );

		// ns2/models/props/descent/descent_skybox_planet.surface_shader
		AddLit4( "models/props/descent/descent_skybox_planet", Lit4Shader, 59, SkyboxPlanet );

		// ns2/models/props/descent/descent_skybox_planet_asteroids.surface_shader
		AddLit4( "models/props/descent/descent_skybox_planet_asteroids", Lit4Shader, 60, m =>
		{
			Textures( m, ("g_tAlbedoMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
		} );

		// ns2/models/props/origin/biodome_foliage_tree_leaves.surface_shader
		AddLit4( "models/props/origin/biodome_foliage_tree_leaves", Lit4Shader, 61, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tOpacityMap", White) );
			m.SetFeature( "F_ALPHA_TEST", 1 );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		} );

		// ns2/models/props/refinery/digital_infestation.surface_shader
		AddLit4( "models/props/refinery/digital_infestation", Lit4Shader, 62, m =>
		{
			Textures( m, ("g_tInfestMap", Clear) );
			m.Set( "g_flEmissiveMod", 1f );
		} );

		// ns2/models/props/refinery/docking_generator_01.surface_shader
		AddLit4( "models/props/refinery/docking_generator_01", Lit4Shader, 63, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Clear),
				("g_tElecMap", Clear) );
		} );

		// ns2/models/props/tanith/tanith_skybox_planet.surface_shader
		AddLit4( "models/props/tanith/tanith_skybox_planet", Lit4Shader, 64, SkyboxPlanet );

		// ns2/models/props/unearthed/unearthed_tree_leaves.surface_shader
		AddLit4( "models/props/unearthed/unearthed_tree_leaves", Lit4Shader, 65, UnearthedTreeLeaves );

		// ns2/models/props/unearthed/unearthed_vines: its .vmat names unearthed_tree_leaves, with the same values
		AddLit4( "models/props/unearthed/unearthed_vines", Lit4Shader, 65, UnearthedTreeLeaves );

		static void WeaponviewAxeEmissive( Material m )
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tSpecularMap", White), ("g_tEmissiveMap", White) );
			m.Set( "g_flNumRows", 1f );
			m.Set( "g_flNumColumns", 2f );
		}

		static void SkyboxPlanet( Material m )
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White), ("g_tCloudMap", White), ("g_tMaskMap", White),
				("g_tEmissiveMap", White) );
		}

		static void UnearthedTreeLeaves( Material m )
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Clear), ("g_tEmissiveMap", Black),
				("g_tOpacityMap", White) );
			m.Set( "g_flEmissiveMod", 1f );
			m.SetFeature( "F_ALPHA_TEST", 1 );
			m.SetFeature( "F_RENDER_BACKFACES", 1 );
		}
	}
}
