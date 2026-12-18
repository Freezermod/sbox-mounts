namespace NS2;

internal static partial class Ns2Surfaces
{
	/// <summary>
	/// The ported Spark GUI surface shaders: one UI pass module (not a surface), its effect a uniform switch on the
	/// material's <c>g_nEffect</c> int. BaseTexture is the UI draw's own texture (its "Texture" attribute), as in the old
	/// ports, so the white set here only stands for Spark's default; the other textures are the material's.
	/// </summary>
	const string GuiShader = "shaders/ns2/surfaces/gui.shader";

	static partial void RegisterGui()
	{
		// ns2/shaders/distancefieldfont.surface_shader
		Add( "shaders/distancefieldfont", GuiShader, 0, m =>
		{
			Textures( m, ("g_tBaseTexture", White) );
			m.Set( "g_flSmoothing", 1f );
		} );

		// ns2/shaders/gui/menu/badgeslotglimmer.surface_shader
		Add( "shaders/gui/menu/badgeslotglimmer", GuiShader, 1, m =>
		{
			Textures( m, ("g_tBaseTexture", White), ("g_tScanlinesTexture", White) );
		} );

		// ns2/shaders/gui/menu/coolbox.surface_shader
		Add( "shaders/gui/menu/coolbox", GuiShader, 2, m =>
		{
			m.Set( "g_vBoxSize", new Vector4( 128f, 128f, 0, 0 ) );
			m.Set( "g_vSurfaceSize", new Vector4( 132f, 132f, 0, 0 ) );
			m.Set( "g_flOpacity", 1f );
		} );

		// ns2/shaders/gui/menu/coolboxinnershadow.surface_shader
		Add( "shaders/gui/menu/coolboxinnershadow", GuiShader, 3, m =>
		{
			m.Set( "g_vBoxSize", new Vector4( 128f, 128f, 0, 0 ) );
			m.Set( "g_vSurfaceSize", new Vector4( 132f, 132f, 0, 0 ) );
			m.Set( "g_flOpacity", 1f );
			m.Set( "g_vStrokeColor", new Vector4( 0.553f, 0.588f, 0.627f, 0.5f ) );
			m.Set( "g_flStrokeWidth", 2f );
			m.Set( "g_vDropShadowColor", new Vector4( 0.027f, 0.039f, 0.059f, 0.5f ) );
			m.Set( "g_vDropShadowRadius", new Vector4( 20f, 20f, 0, 0 ) );
			m.Set( "g_vDropShadowCSqr", new Vector4( 32.08001667f, 32.08001667f, 0, 0 ) );
			m.Set( "g_flInnerShadowOpacity", 0.75f );
			m.Set( "g_vInnerShadowRadius", new Vector4( 20f, 20f, 0, 0 ) );
			m.Set( "g_vInnerShadowCSqr", new Vector4( 32.08001667f, 32.08001667f, 0, 0 ) );
		} );

		// ns2/shaders/gui/menu/crispytext.surface_shader
		Add( "shaders/gui/menu/crispytext", GuiShader, 4, m =>
		{
			Textures( m, ("g_tBaseTexture", White) );
			m.Set( "g_flCrispy", 1f );
		} );

		// ns2/shaders/gui/menu/diagonalsbox.surface_shader
		Add( "shaders/gui/menu/diagonalsbox", GuiShader, 5, m =>
		{
			m.Set( "g_vSurfaceSize", new Vector4( 132f, 132f, 0, 0 ) );
			m.Set( "g_flLineWidth", 10f );
			m.Set( "g_flXFactor", 1f );
		} );

		// ns2/shaders/gui/menu/flash.surface_shader
		Add( "shaders/gui/menu/flash", GuiShader, 6, m =>
		{
			Textures( m, ("g_tBaseTexture", White) );
			m.Set( "g_flMultAmount", 1f );
		} );

		// ns2/shaders/gui/menu/flipbook.surface_shader
		Add( "shaders/gui/menu/flipbook", GuiShader, 7, m =>
		{
			Textures( m, ("g_tBaseTexture", White) );
			m.Set( "g_flFramesPerSecond", 1f );
			m.Set( "g_flHorizontalFrames", 1f );
			m.Set( "g_flVerticalFrames", 1f );
			m.Set( "g_flNumFrames", 1f );
		} );

		// ns2/shaders/gui/menu/fourgon.surface_shader
		Add( "shaders/gui/menu/fourgon", GuiShader, 8, m =>
		{
			m.Set( "g_vSurfaceSize", new Vector4( 132f, 132f, 0, 0 ) );
			m.Set( "g_flOpacity", 1f );
			m.Set( "g_vPt0", new Vector4( 2f, 2f, 0, 0 ) );
			m.Set( "g_vPt1", new Vector4( 2f, 129f, 0, 0 ) );
			m.Set( "g_vPt2", new Vector4( 129f, 129f, 0, 0 ) );
			m.Set( "g_vPt3", new Vector4( 129f, 2f, 0, 0 ) );
			m.Set( "g_vStrokeColor", new Vector4( 1f, 1f, 1f, 1f ) );
			m.Set( "g_flStrokeWidth", 2f );
			m.Set( "g_vGradColor1", new Vector4( 1f, 1f, 1f, 1f ) );
			m.Set( "g_vGradColor2", new Vector4( 1f, 1f, 1f, 1f ) );
		} );

		// ns2/shaders/gui/menu/gaussianblurx.surface_shader
		Add( "shaders/gui/menu/gaussianblurx", GuiShader, 9, m =>
		{
			Textures( m, ("g_tBaseTexture", White) );
			m.Set( "g_flScaleFactorX", 1f );
			m.Set( "g_flRcpFrameX", 1f );
		} );

		// ns2/shaders/gui/menu/gaussianblury.surface_shader
		Add( "shaders/gui/menu/gaussianblury", GuiShader, 10, m =>
		{
			Textures( m, ("g_tBaseTexture", White) );
			m.Set( "g_flScaleFactorY", 1f );
			m.Set( "g_flRcpFrameY", 1f );
		} );

		// ns2/shaders/gui/menu/gradient.surface_shader
		Add( "shaders/gui/menu/gradient", GuiShader, 11, m =>
		{
			m.Set( "g_vColor1", new Vector4( 1f, 1f, 1f, 1f ) );
			m.Set( "g_vColor2", new Vector4( 0, 0, 0, 1f ) );
			m.Set( "g_vColor2Origin", new Vector4( 0, 1f, 0, 0 ) );
		} );

		// ns2/shaders/gui/menu/mainbarbuttonglow.surface_shader
		Add( "shaders/gui/menu/mainbarbuttonglow", GuiShader, 12, m =>
		{
			Textures( m, ("g_tBaseTexture", White), ("g_tInnerGlowBlur", White), ("g_tOuterGlowBlur", White) );
			m.Set( "g_vTextColor", new Vector4( 1f, 1f, 1f, 1f ) );
			m.Set( "g_vInnerGlowColor", new Vector4( 1f, 1f, 1f, 1f ) );
			m.Set( "g_vOuterGlowColor", new Vector4( 1f, 1f, 1f, 1f ) );
		} );

		// ns2/shaders/gui/menu/missioncompletionobj.surface_shader
		Add( "shaders/gui/menu/missioncompletionobj", GuiShader, 13, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/gui/menu/opaque.surface_shader
		Add( "shaders/gui/menu/opaque", GuiShader, 14, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/gui/menu/outlinedbox.surface_shader
		Add( "shaders/gui/menu/outlinedbox", GuiShader, 15, m =>
		{
			m.Set( "g_vSurfaceSize", new Vector4( 132f, 132f, 0, 0 ) );
			m.Set( "g_vBoxSize", new Vector4( 128f, 128f, 0, 0 ) );
			m.Set( "g_flOpacity", 1f );
			m.Set( "g_vStrokeColor", new Vector4( 1f, 1f, 1f, 1f ) );
			m.Set( "g_flStrokeWidth", 2f );
		} );

		// ns2/shaders/gui/menu/outlinedshadowedbox.surface_shader
		Add( "shaders/gui/menu/outlinedshadowedbox", GuiShader, 16, m =>
		{
			m.Set( "g_vSurfaceSize", new Vector4( 132f, 132f, 0, 0 ) );
			m.Set( "g_vCornerOffset", new Vector4( 132f, 132f, 0, 0 ) );
			m.Set( "g_vBoxSize", new Vector4( 128f, 128f, 0, 0 ) );
			m.Set( "g_flOpacity", 1f );
			m.Set( "g_vStrokeColor", new Vector4( 1f, 1f, 1f, 1f ) );
			m.Set( "g_flStrokeWidth", 2f );
			m.Set( "g_flInnerShadowOpacity", 0.75f );
			m.Set( "g_vInnerShadowRadius", new Vector4( 20f, 20f, 0, 0 ) );
			m.Set( "g_vInnerShadowCSqr", new Vector4( 32.08001667f, 32.08001667f, 0, 0 ) );
		} );

		// ns2/shaders/gui/menu/serverbrowserbox.surface_shader
		Add( "shaders/gui/menu/serverbrowserbox", GuiShader, 17, m =>
		{
			m.Set( "g_vSurfaceSize", new Vector4( 132f, 132f, 0, 0 ) );
			m.Set( "g_flOpacity", 1f );
			m.Set( "g_vBoxSize", new Vector4( 128f, 128f, 0, 0 ) );
			m.Set( "g_vTabSize", new Vector4( 64f, 32f, 0, 0 ) );
			m.Set( "g_flStrokeWidth", 2f );
			m.Set( "g_vStrokeColor", new Vector4( 0.5529411765f, 0.5882352941f, 0.6274509804f, 0.5f ) );
			m.Set( "g_vGradColor2", new Vector4( 0.1490196078f, 0.168627451f, 0.2078431373f, 1f ) );
			m.Set( "g_flShadowRadius", 15f );
			m.Set( "g_vShadowColor", new Vector4( 0.0274509804f, 0.0392156863f, 0.0588235294f, 0.5f ) );
			m.Set( "g_vShadowOffset", new Vector4( 0, 7.5f, 0, 0 ) );
			m.Set( "g_flGlowRadius", 10f );
			m.Set( "g_vGlowColor", new Vector4( 0.6705882353f, 0.7411764706f, 0.8f, 0.1f ) );
		} );

		// ns2/shaders/gui/menu/serverentrydetails.surface_shader
		Add( "shaders/gui/menu/serverentrydetails", GuiShader, 18, m =>
		{
			m.Set( "g_vSurfaceSize", new Vector4( 132f, 132f, 0, 0 ) );
			m.Set( "g_flOpacity", 1f );
			m.Set( "g_vBoxSize", new Vector4( 300f, 200f, 0, 0 ) );
			m.Set( "g_flTabHeight", 30f );
			m.Set( "g_flHighWidth", 100f );
			m.Set( "g_flStrokeWidth", 2f );
			m.Set( "g_vStrokeColor", new Vector4( 0.5529411765f, 0.5882352941f, 0.6274509804f, 0.5f ) );
			m.Set( "g_vGradColor2", new Vector4( 0.1490196078f, 0.168627451f, 0.2078431373f, 1f ) );
		} );

		// ns2/shaders/gui/menu/serverentryselected.surface_shader
		Add( "shaders/gui/menu/serverentryselected", GuiShader, 19, m =>
		{
			m.Set( "g_vSurfaceSize", new Vector4( 132f, 132f, 0, 0 ) );
			m.Set( "g_flOpacity", 0.43f );
			m.Set( "g_vBoxSize", new Vector4( 300f, 300f, 0, 0 ) );
			m.Set( "g_flStrokeWidth", 2f );
			m.Set( "g_vStrokeColor", new Vector4( 0, 0.921569f, 1f, 0 ) );
			m.Set( "g_flFillOpacity", 0.51f );
			m.Set( "g_vGradColor1", new Vector4( 0.0549f, 0.2863f, 0.3725f, 0 ) );
			m.Set( "g_vGradColor2", new Vector4( 0.1294f, 0.3569f, 0.4471f, 0 ) );
		} );

		// ns2/shaders/gui/menu/simplebox.surface_shader
		Add( "shaders/gui/menu/simplebox", GuiShader, 20, m =>
		{
			m.Set( "g_vSurfaceSize", new Vector4( 132f, 132f, 0, 0 ) );
			m.Set( "g_flOpacity", 1f );
			m.Set( "g_flStrokeWidth", 2f );
		} );

		// ns2/shaders/gui/menu/simpleboxdashed.surface_shader
		Add( "shaders/gui/menu/simpleboxdashed", GuiShader, 21, m =>
		{
			m.Set( "g_vSurfaceSize", new Vector4( 132f, 132f, 0, 0 ) );
			m.Set( "g_flOpacity", 1f );
			m.Set( "g_flStrokeWidth", 2f );
			m.Set( "g_flDashLength", 4f );
		} );

		// ns2/shaders/gui/menu/tabbedbox.surface_shader
		Add( "shaders/gui/menu/tabbedbox", GuiShader, 22, m =>
		{
			m.Set( "g_vSurfaceSize", new Vector4( 132f, 132f, 0, 0 ) );
			m.Set( "g_vBoxSize", new Vector4( 128f, 128f, 0, 0 ) );
			m.Set( "g_vTabSize", new Vector4( 64f, 32f, 0, 0 ) );
			m.Set( "g_flStrokeWidth", 2f );
			m.Set( "g_vStrokeColor", new Vector4( 0.5529411765f, 0.5882352941f, 0.6274509804f, 0.5f ) );
			m.Set( "g_flShadowRadius", 15f );
			m.Set( "g_vShadowColor", new Vector4( 0.0274509804f, 0.0392156863f, 0.0588235294f, 0.5f ) );
			m.Set( "g_vShadowOffset", new Vector4( 0, 7.5f, 0, 0 ) );
			m.Set( "g_flGlowRadius", 10f );
			m.Set( "g_vGlowColor", new Vector4( 0.6705882353f, 0.7411764706f, 0.8f, 0.1f ) );
		} );

		// ns2/shaders/gui/menu/tdgotovotescreenbutton_2.surface_shader
		Add( "shaders/gui/menu/tdgotovotescreenbutton_2", GuiShader, 23, m =>
		{
			Textures( m, ("g_tBaseTexture", White) );
			m.Set( "g_vIndexSize", new Vector4( 3f, 7f, 0, 0 ) );
			m.Set( "g_flGradientDiv", 0.5f );
			m.Set( "g_flSlope", 1f );
			m.Set( "g_flGradientBorderThickness", 0.007f );
		} );

		// ns2/shaders/gui/menu/tdgotovotescreenbutton_3.surface_shader
		Add( "shaders/gui/menu/tdgotovotescreenbutton_3", GuiShader, 24, m =>
		{
			Textures( m, ("g_tBaseTexture", White) );
			m.Set( "g_vIndexSize", new Vector4( 3f, 7f, 0, 0 ) );
			m.Set( "g_flGradientDiv", 0.33f );
			m.Set( "g_flSlope", 1f );
			m.Set( "g_flGradientBorderThickness", 0.007f );
		} );

		// ns2/shaders/gui/menu/tdrewardsplaybuttonarrows.surface_shader
		Add( "shaders/gui/menu/tdrewardsplaybuttonarrows", GuiShader, 25, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/gui/menu/textgradient.surface_shader
		Add( "shaders/gui/menu/textgradient", GuiShader, 26, m =>
		{
			Textures( m, ("g_tBaseTexture", White) );
			m.Set( "g_flOpacity", 1f );
			m.Set( "g_flGradScale", 1f );
			m.Set( "g_vTextColor", new Vector4( 1f, 1f, 1f, 1f ) );
		} );

		// ns2/shaders/guialiencommanderbuttonhighlight.surface_shader
		Add( "shaders/guialiencommanderbuttonhighlight", GuiShader, 27, m =>
		{
			Textures( m, ("g_tBaseTexture", White), ("g_tSmokeTexture", White) );
		} );

		// ns2/shaders/guialienobjectivedisplay.surface_shader
		Add( "shaders/guialienobjectivedisplay", GuiShader, 28, m =>
		{
			Textures( m, ("g_tBaseTexture", White), ("g_tWavyMask", White), ("g_tNoiseMap", White), ("g_tSmokeMask", White), ("g_tFadeMap", White) );
			m.Set( "g_flEndTime", 1f );
		} );

		// ns2/shaders/guiaura.surface_shader
		Add( "shaders/guiaura", GuiShader, 29, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guibasic.surface_shader
		Add( "shaders/guibasic", GuiShader, 30, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guibasicsaturation.surface_shader
		Add( "shaders/guibasicsaturation", GuiShader, 31, m =>
		{
			Textures( m, ("g_tBaseTexture", White) );
			m.Set( "g_flSaturation", 1f );
		} );

		// ns2/shaders/guicoloredtexturelerp.surface_shader
		Add( "shaders/guicoloredtexturelerp", GuiShader, 32, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guicrispytext.surface_shader
		Add( "shaders/guicrispytext", GuiShader, 33, m =>
		{
			Textures( m, ("g_tBaseTexture", White) );
			m.Set( "g_flCrispy", 1f );
		} );

		// ns2/shaders/guigreytoalpha.surface_shader
		Add( "shaders/guigreytoalpha", GuiShader, 34, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guihueshift.surface_shader
		Add( "shaders/guihueshift", GuiShader, 35, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guimarinecommanderbuttonhighlight.surface_shader
		Add( "shaders/guimarinecommanderbuttonhighlight", GuiShader, 36, m =>
		{
			Textures( m, ("g_tBaseTexture", White), ("g_tScanlinesTexture", White) );
		} );

		// ns2/shaders/guimousebuttonsicon.surface_shader
		Add( "shaders/guimousebuttonsicon", GuiShader, 37, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guimousewheelicon.surface_shader
		Add( "shaders/guimousewheelicon", GuiShader, 38, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guiobjectivedisplay.surface_shader
		Add( "shaders/guiobjectivedisplay", GuiShader, 39, m =>
		{
			Textures( m, ("g_tBaseTexture", White), ("g_tScanlineTex", White), ("g_tMask", White), ("g_tTransitionMap", White) );
			m.Set( "g_flEndTime", 1f );
			m.Set( "g_flStartPosition", 2f );
			m.Set( "g_flEndPosition", 2f );
		} );

		// ns2/shaders/guiplaymenublur.surface_shader
		Add( "shaders/guiplaymenublur", GuiShader, 40, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guiplaymenurollover.surface_shader
		Add( "shaders/guiplaymenurollover", GuiShader, 41, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guiplaymenuscanlines.surface_shader
		Add( "shaders/guiplaymenuscanlines", GuiShader, 42, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guiplaymenuscanlinesmult.surface_shader
		Add( "shaders/guiplaymenuscanlinesmult", GuiShader, 43, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guiplaymenutextglow.surface_shader
		Add( "shaders/guiplaymenutextglow", GuiShader, 44, m =>
		{
			Textures( m, ("g_tBaseTexture", White), ("g_tGlowMap", White) );
			m.Set( "g_flGlowRadius", 13f );
		} );

		// ns2/shaders/guisidebysidergbavideo.surface_shader
		Add( "shaders/guisidebysidergbavideo", GuiShader, 45, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guismoke.surface_shader
		Add( "shaders/guismoke", GuiShader, 46, m => Textures( m, ("g_tBaseTexture", White), ("g_tNoise", White) ) );

		// ns2/shaders/guismokealpha.surface_shader
		Add( "shaders/guismokealpha", GuiShader, 47, m =>
		{
			Textures( m, ("g_tBaseTexture", White), ("g_tNoise", White) );
			m.Set( "g_flCorrectionX", 0.5f );
			m.Set( "g_flCorrectionY", 0.5f );
			m.Set( "g_flTimeOffset", 1f );
			m.Set( "g_flFadeEndTime", 1f );
			m.Set( "g_flFadeTarget", 1f );
		} );

		// ns2/shaders/guismokehud.surface_shader
		Add( "shaders/guismokehud", GuiShader, 48, m => Textures( m, ("g_tBaseTexture", White), ("g_tNoise", White) ) );

		// ns2/shaders/guismokesaturation.surface_shader
		Add( "shaders/guismokesaturation", GuiShader, 49, m =>
		{
			Textures( m, ("g_tBaseTexture", White), ("g_tNoise", White) );
			m.Set( "g_flCorrectionX", 0.5f );
			m.Set( "g_flCorrectionY", 0.5f );
			m.Set( "g_flSaturation", 1f );
			m.Set( "g_flTimeOffset", 1f );
		} );

		// ns2/shaders/guiwavy.surface_shader
		Add( "shaders/guiwavy", GuiShader, 50, m => Textures( m, ("g_tBaseTexture", White), ("g_tWavyMask", White) ) );

		// ns2/shaders/guiwavyhueshift.surface_shader
		Add( "shaders/guiwavyhueshift", GuiShader, 51, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guiwavynomask.surface_shader
		Add( "shaders/guiwavynomask", GuiShader, 52, m => Textures( m, ("g_tBaseTexture", White) ) );

		// ns2/shaders/guiwavysaturation.surface_shader
		Add( "shaders/guiwavysaturation", GuiShader, 53, m =>
		{
			Textures( m, ("g_tBaseTexture", White), ("g_tWavyMask", White) );
			m.Set( "g_flSaturation", 1f );
		} );

		// ns2/shaders/infested_marines/guiairpurifiericon.surface_shader
		Add( "shaders/infested_marines/guiairpurifiericon", GuiShader, 54, m =>
		{
			Textures( m, ("g_tBaseTexture", White) );
			m.Set( "g_flPulseInfluence", 1f );
			m.Set( "g_flPulseFreq", 1f );
		} );

		// ns2/ui/badges/nsl_open_tournament_2019_animated.surface_shader
		Add( "ui/badges/nsl_open_tournament_2019_animated", GuiShader, 55, m =>
		{
			Textures( m, ("g_tBaseTexture", White) );
			m.Set( "g_flFrameCount", 30f );
		} );
	}
}
