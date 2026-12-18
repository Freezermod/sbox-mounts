namespace NS2;

internal static partial class Ns2Surfaces
{
	const string TranslucentShader = "shaders/ns2/surfaces/translucent.shader";

	// translucent.shader's Blend: BlendMap( Opaque, Additive, Alpha )
	const int TranslucentReplaces = 0;   // refractors: replace their pixels with the warped scene (the old ONE, ZERO)
	const int TranslucentAdds = 1;       // lit additive glass (ONE, ONE at opacity 1)
	const int TranslucentBlends = 2;     // lit, alpha-blended

	/// <summary>The render state of an effect: its blend, whether it reads the frame-buffer copy, Spark's twoSided.</summary>
	static void TranslucentState( Material m, int blend, bool refract, bool twoSided = false )
	{
		m.Set( "g_nBlend", blend );
		if ( refract ) m.SetFeature( "F_REFRACT", 1 );
		if ( twoSided ) m.SetFeature( "F_RENDER_BACKFACES", 1 );
	}

	static void TranslucentScrollDistort( Material m )
	{
		Textures( m, ("g_tEmissiveMap1", Black), ("g_tEmissiveMap2", Black), ("g_tNormalMap", FlatNormal) );
		m.Set( "g_vTransmissionColor", new Vector4( 1, 1, 1, 1 ) );
		m.Set( "g_vTint", new Vector4( 1, 1, 1, 1 ) );
		m.Set( "g_vEm1Coord", new Vector4( 1, 1, 0, 0 ) );
		m.Set( "g_vEm2Coord", new Vector4( 1, 1, 0, 0 ) );
		m.Set( "g_flNormIntensity", 0.1f );
	}

	static void TranslucentConstantGlass( Material m, float specular, float gloss, bool twoSided )
	{
		m.Set( "g_vSpecular", new Vector4( specular, specular, specular, 0 ) );
		m.Set( "g_flGloss", gloss );
		m.Set( "g_vEmissive", new Vector4( 0.001f, 0.001f, 0.001f, 0 ) );
		TranslucentState( m, TranslucentAdds, false, twoSided );
	}

	static void TranslucentEmissiveGlass( Material m, float specularScale, float gloss )
	{
		Textures( m, ("g_tNormalMap", FlatNormal), ("g_tEmissiveMap", Black), ("g_tOpacityMap", White) );
		m.Set( "g_flSpecularScale", specularScale );
		m.Set( "g_flGloss", gloss );
		TranslucentState( m, TranslucentAdds, false );
	}

	static void TranslucentDerelictGlass( Material m )
	{
		Textures( m, ("g_tNormalMap", FlatNormal), ("g_tEmissiveMap", Black), ("g_tOpacityMap", White) );
		m.Set( "g_vSpecular", new Vector4( 0.5f, 0.5f, 0.5f, 0 ) );
		m.Set( "g_flGloss", 0.1f );
		TranslucentState( m, TranslucentAdds, false );
	}

	static void TranslucentModelTranslucent( Material m )
	{
		Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Solid( 0, 0, 0, 0 )),
			("g_tEmissiveMap", Black), ("g_tOpacityMap", Black) );
		m.Set( "g_vTransmissionColor", new Vector4( 1, 1, 1, 1 ) );
		m.Set( "g_flEmissiveMod", 1f );
		m.Set( "g_flWsOffset", -0.06f );
		TranslucentState( m, TranslucentReplaces, true );
	}

	static partial void RegisterTranslucent()
	{
		// ns2/cinematics/vfx_materials/2em_1norm_scroll_distort_vtxcolor.surface_shader
		Add( "cinematics/vfx_materials/2em_1norm_scroll_distort_vtxcolor", TranslucentShader, 0, m =>
		{
			TranslucentScrollDistort( m );
			m.Set( "g_vNormCoord", new Vector4( 1, 1, 0, 0 ) );
			TranslucentState( m, TranslucentReplaces, true, twoSided: true );
		} );

		// ns2/cinematics/vfx_materials/2em_1norm_scroll_distort_vtxcolor_speed.surface_shader
		Add( "cinematics/vfx_materials/2em_1norm_scroll_distort_vtxcolor_speed", TranslucentShader, 1, m =>
		{
			TranslucentScrollDistort( m );
			m.Set( "g_vNormCoord", new Vector4( 1, 1, 0, 0 ) );
			m.Set( "g_flSpeed", 1f );
			TranslucentState( m, TranslucentReplaces, true, twoSided: true );
		} );

		// ns2/cinematics/vfx_materials/distort.surface_shader
		Add( "cinematics/vfx_materials/distort", TranslucentShader, 2, m =>
		{
			Textures( m, ("g_tNormalMap", FlatNormal), ("g_tEmissiveMap", Black) );
			TranslucentState( m, TranslucentReplaces, true );
		} );

		// ns2/cinematics/vfx_materials/refract_normal.surface_shader
		Add( "cinematics/vfx_materials/refract_normal", TranslucentShader, 3, m =>
		{
			Textures( m, ("g_tNormalMap", FlatNormal) );
			TranslucentState( m, TranslucentReplaces, true );
		} );

		// ns2/cinematics/vfx_materials/rs_forcefield.surface_shader
		Add( "cinematics/vfx_materials/rs_forcefield", TranslucentShader, 4, m =>
		{
			Textures( m, ("g_tNoisetex", Black) );
			m.Set( "g_vLaserColor", new Vector4( 40, 1, 0, 0 ) );
			m.Set( "g_vGlowCorrection", new Vector4( 0.7126f, 0.1152f, 0.0722f, 0 ) );
			m.Set( "g_vNoiseColor", new Vector4( 1, 0.02f, 0, 0 ) );
			m.Set( "g_flNoiseScale", 0.4f );
			m.Set( "g_flDistortionIntensity", 0.015f );
			m.Set( "g_flNoiseMidpoint", 0.75f );
			m.Set( "g_flLaserDistance", 0.2f );
			TranslucentState( m, TranslucentReplaces, true, twoSided: true );
		} );

		// ns2/cinematics/vfx_materials/window_rain.surface_shader
		Add( "cinematics/vfx_materials/window_rain", TranslucentShader, 5, m =>
		{
			TranslucentScrollDistort( m );
			m.Set( "g_vNorm1Coord", new Vector4( 1, 1, 0, 0 ) );
			m.Set( "g_vNorm2Coord", new Vector4( 1, 1, 0, 0 ) );
			TranslucentState( m, TranslucentReplaces, true );
		} );

		// ns2/materials/ayumi/ayumi_ice01.surface_shader
		Add( "materials/ayumi/ayumi_ice01", TranslucentShader, 6, m => TranslucentEmissiveGlass( m, 6f, 0.075f ) );

		// ns2/materials/biodome/biodome_glass.surface_shader
		Add( "materials/biodome/biodome_glass", TranslucentShader, 7, m => TranslucentConstantGlass( m, 2f, 0.25f, false ) );

		// ns2/materials/biodome/biodome_glass_lowgloss.surface_shader
		Add( "materials/biodome/biodome_glass_lowgloss", TranslucentShader, 8, m => TranslucentConstantGlass( m, 0.2f, 0.05f, false ) );

		// ns2/materials/unearthed/name_decals.surface_shader
		Add( "materials/unearthed/name_decals", TranslucentShader, 9, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal) );
			m.Set( "g_vDecalColor", new Vector4( 1, 1, 1, 1 ) );
			TranslucentState( m, TranslucentBlends, false );
		} );

		// ns2/models/alien/gorge/web_distort.surface_shader
		Add( "models/alien/gorge/web_distort", TranslucentShader, 10, m =>
		{
			Textures( m, ("g_tNormalMap", FlatNormal), ("g_tOpacityMap", White) );
			m.Set( "g_flNoVisDist", 5f );
			m.Set( "g_flFullVisDist", 2.5f );
			m.Set( "g_flDistortionIntensity", 0.25f );
			TranslucentState( m, TranslucentReplaces, true );
		} );

		// ns2/models/props/derelict/derelict_glass.surface_shader
		Add( "models/props/derelict/derelict_glass", TranslucentShader, 11, TranslucentDerelictGlass );

		// ns2/models/props/refinery/refinery_glass_greasy.surface_shader
		Add( "models/props/refinery/refinery_glass_greasy", TranslucentShader, 12, m => TranslucentEmissiveGlass( m, 200f, 10.075f ) );

		// ns2/models/props/tanith/tanith_glass_greasy.surface_shader
		Add( "models/props/tanith/tanith_glass_greasy", TranslucentShader, 13, m => TranslucentEmissiveGlass( m, 200f, 10.075f ) );

		// ns2/models/props/unearthed/model_translucent.surface_shader
		Add( "models/props/unearthed/model_translucent", TranslucentShader, 14, TranslucentModelTranslucent );

		// ns2/shaders/exoshield_hexagon.surface_shader: no shader of its own, its .vmat names model_translucent (same values)
		Add( "shaders/exoshield_hexagon", TranslucentShader, 14, TranslucentModelTranslucent );

		// ns2/models/props/unearthed/unearthed_hologram.surface_shader
		Add( "models/props/unearthed/unearthed_hologram", TranslucentShader, 15, m =>
		{
			Textures( m, ("g_tAlphaTexture", White) );
			m.Set( "g_flScanlineScale", 10f );
			m.Set( "g_flOpacity", 0.5f );
			TranslucentState( m, TranslucentReplaces, true, twoSided: true );
		} );

		// ns2/seasonal/halloween2014/models/webs/webs.surface_shader
		Add( "seasonal/halloween2014/models/webs/webs", TranslucentShader, 16, TranslucentDerelictGlass );

		// ns2/shaders/biodome_glass_double.surface_shader
		Add( "shaders/biodome_glass_double", TranslucentShader, 17, m => TranslucentConstantGlass( m, 2f, 0.25f, true ) );

		// ns2/shaders/exoshield_hexagon_kindatomuch.surface_shader
		Add( "shaders/exoshield_hexagon_kindatomuch", TranslucentShader, 18, m =>
		{
			Textures( m, ("g_tOpacityMap", White) );
			TranslucentState( m, TranslucentReplaces, true );
		} );

		// ns2/shaders/exoshield_hexagon_nice.surface_shader
		Add( "shaders/exoshield_hexagon_nice", TranslucentShader, 19, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", White) );
			TranslucentState( m, TranslucentReplaces, true );
		} );

		// ns2/shaders/glass_refract.surface_shader
		Add( "shaders/glass_refract", TranslucentShader, 20, m =>
		{
			Textures( m, ("g_tNormalMap", FlatNormal) );
			m.Set( "g_vTransmissionColor", new Vector4( 1, 1, 1, 1 ) );
			m.Set( "g_flDistortionScale", 0.01f );
			TranslucentState( m, TranslucentReplaces, true );
		} );

		// ns2/shaders/model_blend.surface_shader (core/shaders/Model_blend)
		Add( "shaders/model_blend", TranslucentShader, 21, m =>
		{
			Textures( m, ("g_tAlbedoMap", White), ("g_tNormalMap", FlatNormal), ("g_tSpecularMap", Solid( 0, 0, 0, 0 )), ("g_tOpacityMap", White) );
			TranslucentState( m, TranslucentBlends, false );
		} );

		// ns2/shaders/water_refract.surface_shader
		Add( "shaders/water_refract", TranslucentShader, 22, m =>
		{
			Textures( m, ("g_tNormalMap", FlatNormal) );
			m.Set( "g_vTransmissionColor", new Vector4( 1, 1, 1, 1 ) );
			m.Set( "g_flScale1", 0.01f );
			m.Set( "g_flScale2", 0.01f );
			m.Set( "g_flSpeed1", 0.1f );
			m.Set( "g_flSpeed2", 0.1f );
			TranslucentState( m, TranslucentReplaces, true );
		} );
	}
}
