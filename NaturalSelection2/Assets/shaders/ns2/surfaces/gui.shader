// HEADER: Description = "NS2 GUI";
// NS2 GUI pass module: the 56 ported Spark GUI surface shaders in one UI shader, one effect each (Ns2Surfaces.Gui.cs).
// The material's g_nEffect (an int, set by Ns2Surfaces.Create) picks the effect: a uniform switch in the pixel stage, so
// every effect shares this module's variants. The values below are the union of the effects' inputs, one global per
// material key; where two effects' defaults differ the global's is 0 and each effect's Setup sets its own.

#include "sbox/pass.slangh"
Mode( Default );
Mode( Forward );
#include "sbox/ui/features.slangh"
#include "sbox/ui/common.slangh"
#if ( PROGRAM == VFX_PROGRAM_VS )
#include "sbox/ui/vertex.slangh"
#endif
#if ( PROGRAM == VFX_PROGRAM_PS )
#define UI_SKIP_LIGHTING
#include "sbox/ui/pixel.slangh"

RenderState( ColorWriteEnable0, RGBA );
RenderState( CullMode, NONE );
RenderState( DepthWriteEnable, false );

SamplerState g_sSparkWrap < Filter( BILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState g_sSparkClamp < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;
float g_flTextured < Attribute( "Textured" ); Default( 1 ); >;

// Which effect draws (Ns2Surfaces.Gui.cs ids): a material value, bound by its name as Material.Set( "g_nEffect", id ) sets it
int g_nEffect < Default( 0 ); >;

// BaseTexture is the UI draw's texture, as in the old ports; read linear or, for the effects whose port read it with
// SrgbRead( True ), through an sRGB view (as ui_filter.shader binds "Texture" twice)
Texture2D g_tBaseTexture < Attribute( "Texture" ); SrgbRead( False ); >;
Texture2D g_tBaseTextureSrgb < Attribute( "Texture" ); SrgbRead( True ); >;

// The material's own textures (Setup sets each effect's to white, its Spark default)
Texture2D g_tFadeMap < SrgbRead( False ); >;
Texture2D g_tGlowMap < SrgbRead( False ); >;
Texture2D g_tInnerGlowBlur < SrgbRead( True ); >;
Texture2D g_tMask < SrgbRead( False ); >;
Texture2D g_tNoise < SrgbRead( False ); >;
Texture2D g_tNoiseMap < SrgbRead( False ); >;
Texture2D g_tOuterGlowBlur < SrgbRead( True ); >;
Texture2D g_tScanlineTex < SrgbRead( False ); >;
Texture2D g_tScanlinesTexture < SrgbRead( False ); >;
Texture2D g_tSmokeMask < SrgbRead( False ); >;
Texture2D g_tSmokeTexture < SrgbRead( False ); >;
Texture2D g_tTransitionMap < SrgbRead( False ); >;
Texture2D g_tWavyMask < SrgbRead( False ); >;

// Values
float g_flAValue < Default1( 0 ); >;
float g_flBIntensity < Default1( 0 ); >;
float g_flBValue < Default1( 0 ); >;
float g_flBlurRadius < Default1( 0 ); >;
float g_flCValue < Default1( 0 ); >;
float g_flCorrectionX < Default1( 0 ); >;
float g_flCorrectionY < Default1( 0 ); >;
float g_flCrispy < Default1( 1 ); >;
float g_flDashLength < Default1( 4 ); >;
float g_flEndOpacity < Default1( 0 ); >;
float g_flEndPosition < Default1( 2 ); >;
float g_flEndTime < Default1( 1 ); >;
float g_flFadeEndTime < Default1( 1 ); >;
float g_flFadeInTime < Default1( 0 ); >;
float g_flFadeOutTime < Default1( 0 ); >;
float g_flFadeOutWeight < Default1( 0 ); >;
float g_flFadeStartTime < Default1( 0 ); >;
float g_flFadeTarget < Default1( 1 ); >;
float g_flFading < Default1( 0 ); >;
float g_flFillOpacity < Default1( 0.51 ); >;
float g_flFrameCount < Default1( 30 ); >;
float g_flFramesPerSecond < Default1( 1 ); >;
float g_flGIntensity < Default1( 0 ); >;
float g_flGlowRadius < Default1( 0 ); >;
float g_flGradScale < Default1( 1 ); >;
float g_flGradientBorderThickness < Default1( 0.007 ); >;
float g_flGradientDiv < Default1( 0 ); >;
float g_flHighWidth < Default1( 100 ); >;
float g_flHorizontalFrames < Default1( 1 ); >;
float g_flHueOffset < Default1( 0 ); >;
float g_flInnerShadowOpacity < Default1( 0.75 ); >;
float g_flLerpFactor < Default1( 0 ); >;
float g_flLineWidth < Default1( 10 ); >;
float g_flMultAmount < Default1( 1 ); >;
float g_flNumFrames < Default1( 1 ); >;
float g_flOpacity < Default1( 0 ); >;
float g_flOverTime < Default1( 0 ); >;
float g_flPulseFreq < Default1( 1 ); >;
float g_flPulseInfluence < Default1( 1 ); >;
float g_flRIntensity < Default1( 0 ); >;
float g_flRcpFrameX < Default1( 0 ); >;
float g_flRcpFrameY < Default1( 0 ); >;
float g_flResScale < Default1( 0 ); >;
float g_flSaturation < Default1( 1 ); >;
float g_flScaleFactorX < Default1( 1 ); >;
float g_flScaleFactorY < Default1( 1 ); >;
float g_flScreenAmount < Default1( 0 ); >;
float g_flShadowRadius < Default1( 15 ); >;
float g_flSlope < Default1( 1 ); >;
float g_flSmoothing < Default1( 1 ); >;
float g_flStage < Default1( 0 ); >;
float g_flStartOpacity < Default1( 0 ); >;
float g_flStartPosition < Default1( 2 ); >;
float g_flStartTime < Default1( 0 ); >;
float g_flStrokeWidth < Default1( 2 ); >;
float g_flTabHeight < Default1( 30 ); >;
float g_flTimeOffset < Default1( 0 ); >;
float g_flVerticalFrames < Default1( 1 ); >;
float g_flXFactor < Default1( 0 ); >;
float g_flYFactor < Default1( 0 ); >;
float2 g_vBoxSize < Default2( 0, 0 ); >;
float4 g_vColor1 < Default4( 1, 1, 1, 1 ); >;
float2 g_vColor1Origin < Default2( 0, 0 ); >;
float4 g_vColor2 < Default4( 0, 0, 0, 1 ); >;
float2 g_vColor2Origin < Default2( 0, 1 ); >;
float2 g_vCornerOffset < Default2( 0, 0 ); >;
float2 g_vDropShadowCSqr < Default2( 32.08001667, 32.08001667 ); >;
float4 g_vDropShadowColor < Default4( 0.027, 0.039, 0.059, 0.5 ); >;
float2 g_vDropShadowRadius < Default2( 20, 20 ); >;
float4 g_vGlowColor < Default4( 0.6705882353, 0.7411764706, 0.8, 0.1 ); >;
float4 g_vGradColor1 < Default4( 0, 0, 0, 0 ); >;
float4 g_vGradColor2 < Default4( 0, 0, 0, 0 ); >;
float2 g_vIndexSize < Default2( 3, 7 ); >;
float4 g_vInnerGlowColor < Default4( 1, 1, 1, 1 ); >;
float2 g_vInnerShadowCSqr < Default2( 32.08001667, 32.08001667 ); >;
float2 g_vInnerShadowRadius < Default2( 20, 20 ); >;
float2 g_vLeftTextureIndex < Default2( 0, 0 ); >;
float2 g_vMiddleTextureIndex < Default2( 0, 0 ); >;
float4 g_vOuterGlowColor < Default4( 1, 1, 1, 1 ); >;
float2 g_vPt0 < Default2( 2, 2 ); >;
float2 g_vPt1 < Default2( 2, 129 ); >;
float2 g_vPt2 < Default2( 129, 129 ); >;
float2 g_vPt3 < Default2( 129, 2 ); >;
float2 g_vRightTextureIndex < Default2( 0, 0 ); >;
float4 g_vShadowColor < Default4( 0.0274509804, 0.0392156863, 0.0588235294, 0.5 ); >;
float2 g_vShadowOffset < Default2( 0, 7.5 ); >;
float4 g_vStrokeColor < Default4( 0, 0, 0, 0 ); >;
float2 g_vSurfaceSize < Default2( 132, 132 ); >;
float2 g_vTabSize < Default2( 64, 32 ); >;
float4 g_vTextColor < Default4( 1, 1, 1, 1 ); >;

#include "gui_effects.slangh"

void MaterialShader( bool textured, float2 texCoord, float4 color, inout float4 resultColor )
{
	switch ( g_nEffect )
	{
		case 0: GuiDistanceFieldFont( textured, texCoord, color, resultColor ); break;
		case 1: GuiBadgeSlotGlimmer( textured, texCoord, color, resultColor ); break;
		case 2: GuiCoolBox( textured, texCoord, color, resultColor ); break;
		case 3: GuiCoolBoxInnerShadow( textured, texCoord, color, resultColor ); break;
		case 4: GuiMenuCrispyText( textured, texCoord, color, resultColor ); break;
		case 5: GuiDiagonalsBox( textured, texCoord, color, resultColor ); break;
		case 6: GuiFlash( textured, texCoord, color, resultColor ); break;
		case 7: GuiFlipbook( textured, texCoord, color, resultColor ); break;
		case 8: GuiFourgon( textured, texCoord, color, resultColor ); break;
		case 9: GuiGaussianBlurX( textured, texCoord, color, resultColor ); break;
		case 10: GuiGaussianBlurY( textured, texCoord, color, resultColor ); break;
		case 11: GuiGradient( textured, texCoord, color, resultColor ); break;
		case 12: GuiMainBarButtonGlow( textured, texCoord, color, resultColor ); break;
		case 13: GuiMissionCompletionObj( textured, texCoord, color, resultColor ); break;
		case 14: GuiOpaque( textured, texCoord, color, resultColor ); break;
		case 15: GuiOutlinedBox( textured, texCoord, color, resultColor ); break;
		case 16: GuiOutlinedShadowedBox( textured, texCoord, color, resultColor ); break;
		case 17: GuiServerBrowserBox( textured, texCoord, color, resultColor ); break;
		case 18: GuiServerEntryDetails( textured, texCoord, color, resultColor ); break;
		case 19: GuiServerEntrySelected( textured, texCoord, color, resultColor ); break;
		case 20: GuiSimpleBox( textured, texCoord, color, resultColor ); break;
		case 21: GuiSimpleBoxDashed( textured, texCoord, color, resultColor ); break;
		case 22: GuiTabbedBox( textured, texCoord, color, resultColor ); break;
		case 23: GuiTdGoToVoteScreenButton2( textured, texCoord, color, resultColor ); break;
		case 24: GuiTdGoToVoteScreenButton3( textured, texCoord, color, resultColor ); break;
		case 25: GuiTdRewardsPlayButtonArrows( textured, texCoord, color, resultColor ); break;
		case 26: GuiTextGradient( textured, texCoord, color, resultColor ); break;
		case 27: GuiAlienCommanderButtonHighlight( textured, texCoord, color, resultColor ); break;
		case 28: GuiAlienObjectiveDisplay( textured, texCoord, color, resultColor ); break;
		case 29: GuiAura( textured, texCoord, color, resultColor ); break;
		case 30: GuiBasic( textured, texCoord, color, resultColor ); break;
		case 31: GuiBasicSaturation( textured, texCoord, color, resultColor ); break;
		case 32: GuiColoredTextureLerp( textured, texCoord, color, resultColor ); break;
		case 33: GuiCrispyText( textured, texCoord, color, resultColor ); break;
		case 34: GuiGreyToAlpha( textured, texCoord, color, resultColor ); break;
		case 35: GuiHueShift( textured, texCoord, color, resultColor ); break;
		case 36: GuiMarineCommanderButtonHighlight( textured, texCoord, color, resultColor ); break;
		case 37: GuiMouseButtonsIcon( textured, texCoord, color, resultColor ); break;
		case 38: GuiMouseWheelIcon( textured, texCoord, color, resultColor ); break;
		case 39: GuiObjectiveDisplay( textured, texCoord, color, resultColor ); break;
		case 40: GuiPlayMenuBlur( textured, texCoord, color, resultColor ); break;
		case 41: GuiPlayMenuRollover( textured, texCoord, color, resultColor ); break;
		case 42: GuiPlayMenuScanlines( textured, texCoord, color, resultColor ); break;
		case 43: GuiPlayMenuScanlinesMult( textured, texCoord, color, resultColor ); break;
		case 44: GuiPlayMenuTextGlow( textured, texCoord, color, resultColor ); break;
		case 45: GuiSideBySideRgbaVideo( textured, texCoord, color, resultColor ); break;
		case 46: case 48: GuiSmoke( textured, texCoord, color, resultColor ); break;
		case 47: GuiSmokeAlpha( textured, texCoord, color, resultColor ); break;
		case 49: GuiSmokeSaturation( textured, texCoord, color, resultColor ); break;
		case 50: GuiWavy( textured, texCoord, color, resultColor ); break;
		case 51: GuiWavyHueShift( textured, texCoord, color, resultColor ); break;
		case 52: GuiWavyNoMask( textured, texCoord, color, resultColor ); break;
		case 53: GuiWavySaturation( textured, texCoord, color, resultColor ); break;
		case 54: GuiAirPurifierIcon( textured, texCoord, color, resultColor ); break;
		case 55: GuiNslOpenTournament2019Animated( textured, texCoord, color, resultColor ); break;
		default: GuiBasic( textured, texCoord, color, resultColor ); break;
	}
}

// The entry, in a header as the old ports' gui_output.hlsl had it: a pixel entry in the module's own text would also give
// it a generic (coverage) form, a second set of pixel stages the old ports never had
#include "gui_output.slangh"
#endif
