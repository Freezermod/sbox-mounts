// Source's WorldVertexTransition: a lightmapped surface blending two textures by the vertex blend, sharpened by a blend modulate texture.
// The generic shaders share generic_surface.slangh (module code) and generic_surface_body.slangh (the struct's methods);
// each declares the fields its code reads.
import sbox.surface.v1;

#define SOURCE_TRANSITION 1
#include "generic_surface.slangh"

[VertexLayout( VertexLayout.Common ), Stream( Stream.VertexPaintBlend ), Stream( Stream.Color ), Stream( Stream.SecondaryUv ),
	ShaderFlagIf( "bWantsFBCopyTexture", "SourceFramebuffer" )]
public struct WorldVertexTransition : ISurface
{
	typealias Varyings = SourceGenericVaryings;

	[Srgb, Opacity] Texture2D Color;
	[Srgb] Texture2D Color2;
	Texture2D Normal;
	Texture2D Normal2;
	Texture2D Detail;
	Texture2D EnvMask;
	Texture2D SelfIllumMask;
	Texture2D PhongExponent;
	Texture2D BlendModulate;
	[ParameterKey( "SourceLightmapHdr" )] Texture2D SourceLightmapLinear;
	[ParameterKey( "SourceLightmap" ), Srgb] Texture2D SourceLightmapSrgb;
	[ParameterKey( "SourceLightmapHdr1" )] Texture2D SourceLightmap1Linear;
	[ParameterKey( "SourceLightmap1" ), Srgb] Texture2D SourceLightmap1Srgb;
	[ParameterKey( "SourceLightmapHdr2" )] Texture2D SourceLightmap2Linear;
	[ParameterKey( "SourceLightmap2" ), Srgb] Texture2D SourceLightmap2Srgb;
	[ParameterKey( "SourceLightmapHdr3" )] Texture2D SourceLightmap3Linear;
	[ParameterKey( "SourceLightmap3" ), Srgb] Texture2D SourceLightmap3Srgb;
	[Srgb] TextureCube EnvCube;
	[Srgb] Texture2D EnvSphere;
	Texture2D SourcePropLightmap;
	Texture2D SourceProxyProgram;
	[Engine( EngineResource.FrameBufferCopy )] Texture2D SourceScene;

	// What were static combos
	// 0 none, 1 LDR (g_tSourceLightmap*, sRGB), 2 HDR (g_tSourceLightmapHdr*, linear)
	int SourceLightmap;
	[Feature] bool SourceProxies;
	[Feature] bool SourceFramebuffer;
	[Feature, AlphaTest] bool AlphaTest;
	[Feature, Blend( BlendMode.Alpha )] bool Translucent;
	[Feature, Blend( BlendMode.Additive )] bool AdditiveBlend;
	[Feature, TwoSided] bool RenderBackfaces;

	// Each texture's sampling (SourceSample), and the animated base texture's frames by bindless slot
	int ColorSampling;
	int Color2Sampling;
	int NormalSampling;
	int Normal2Sampling;
	int DetailSampling;
	int EnvMaskSampling;
	int SelfIllumMaskSampling;
	int PhongExponentSampling;
	int BlendModulateSampling;
	int EnvSphereSampling;
	int SourceColorFrames;

	[Attribute( "SourceWaterFog" )] float4 SourceWaterFog;
	[Attribute( "SourceWaterFogPlane" )] float4 SourceWaterFogPlane;
	[Attribute( "SourceWeaponColor" )] float3 SourceWeaponColorValue = -1;
	[Attribute( "SourceEntityHeat" )] float SourceEntityHeat;

	float SourceSeamlessScale;
	float SourceHasEnvSphere;

	float3 SourceBaseTransformU = float3( 1, 0, 0 );
	float3 SourceBaseTransformV = float3( 0, 1, 0 );
	float3 SourceBase2TransformU = float3( 1, 0, 0 );
	float3 SourceBase2TransformV = float3( 0, 1, 0 );
	float3 SourceNormalTransformU = float3( 1, 0, 0 );
	float3 SourceNormalTransformV = float3( 0, 1, 0 );
	float3 SourceNormal2TransformU = float3( 1, 0, 0 );
	float3 SourceNormal2TransformV = float3( 0, 1, 0 );
	float3 SourceDetailTransformU = float3( 1, 0, 0 );
	float3 SourceDetailTransformV = float3( 0, 1, 0 );
	float3 SourceEnvMaskTransformU = float3( 1, 0, 0 );
	float3 SourceEnvMaskTransformV = float3( 0, 1, 0 );
	float3 SourceBlendTransformU = float3( 1, 0, 0 );
	float3 SourceBlendTransformV = float3( 0, 1, 0 );
	float3 SourceBaseScroll = float3( 0, 0, 1 );
	float3 SourceBase2Scroll = float3( 0, 0, 1 );
	float3 SourceNormalScroll = float3( 0, 0, 1 );
	float3 SourceNormal2Scroll = float3( 0, 0, 1 );
	float3 SourceDetailScroll = float3( 0, 0, 1 );
	float3 SourceEnvMaskScroll = float3( 0, 0, 1 );
	float3 SourceBlendScroll = float3( 0, 0, 1 );

	float3 SourceColorTint = 1;
	float SourceBlendTintByBaseAlpha;
	float SourceBlendTintColorOverBase;
	float SourceAlphaTestReference = 0.5;
	float SourceUseBaseAlpha = 1;
	float4 SourceTextureAlphaPresence = 1;
	float SourceDetailAlphaPresent = 1;
	float SourceVertexColor;
	float SourceVertexAlpha;
	float SourceHasNormal;
	float SourceHasNormal2;
	float SourceNormalScale = 1;
	float SourceNormal2Scale = 1;
	float SourceNormalYSign = 1;
	int SourceNormalEncoding;
	int SourceNormal2Encoding;
	float SourceSsBump;
	float SourceSsBump2;
	float SourceHasBlendModulate;
	float SourceBlendFactor = 1;

	float SourceHasDetail;
	int SourceDetailMode;
	float SourceDetailBlendFactor = 1;
	float3 SourceDetailTint = 1;
	float SourceDetailSrgb;

	float SourceSelfIllum;
	float SourceReceiveDecals = 1;
	float SourceHasSelfIllumMask;
	bool SourceWeaponColor;
	float3 SourceSelfIllumTint = 1;
	float SourceSelfIllumFresnel;
	[ParameterKey( "SourceSelfIllumFresnel" )] float3 SelfIllumFresnelParams = float3( 0, 1, 1 );

	float SourceSkin;
	float SourcePhong;
	float SourcePhongExponent;
	float SourcePhongExponentFactor;
	float SourceHasPhongExponent;
	float SourcePhongBoost = 1;
	float3 SourcePhongTint;
	float SourcePhongAlbedoTint;
	int SourcePhongMask = 2;
	float SourcePhongMaskInvert;
	float3 SourcePhongFresnelRanges = float3( 0, 0.5, 1 );
	float SourcePhongAlbedoBoost = 1;

	float SourceEnvMap;
	float SourceHasEnvCube;
	float SourceHasEnvMask;
	int SourceEnvMask;
	float SourceEnvMaskInvert;
	float3 SourceEnvTint = 1;
	float3 SourceEnvContrast;
	float3 SourceEnvSaturation = 1;
	float SourceEnvRoughness;
	float4 SourceEnvOrigin;
	float3 SourceEnvMins;
	float3 SourceEnvMaxs;
	float SourceEnvMip;
	float SourceEnvFresnel;
	float SourceFresnelReflection = 1;
	float SourceLightmappedGeneric;
	float SourceLightmapScale = 1;
	float SourceHasBumpLightmap;
	float SourceDiffuseBumpLighting = 1;
	float SourceDirectLightScale = 1;
	int SourcePropLighting;
	bool SourceBakedSunShadows;
	float3 SourceBakedShadowTint = float3( 0.73333333, 0.73333333, 0.73333333 );
	bool FogEnabled = true;

	float3 SourcePropAmbient0;
	float3 SourcePropAmbient1;
	float3 SourcePropAmbient2;
	float3 SourcePropAmbient3;
	float3 SourcePropAmbient4;
	float3 SourcePropAmbient5;
	float4 SourcePropLightPosition0 = float4( 0, 0, 0, -1 );
	float4 SourcePropLightPosition1 = float4( 0, 0, 0, -1 );
	float4 SourcePropLightPosition2 = float4( 0, 0, 0, -1 );
	float4 SourcePropLightPosition3 = float4( 0, 0, 0, -1 );
	float4 SourcePropLightColor0 = float4( 0, 0, 0, 1 );
	float4 SourcePropLightColor1 = float4( 0, 0, 0, 1 );
	float4 SourcePropLightColor2 = float4( 0, 0, 0, 1 );
	float4 SourcePropLightColor3 = float4( 0, 0, 0, 1 );
	float4 SourcePropLightDirection0;
	float4 SourcePropLightDirection1;
	float4 SourcePropLightDirection2;
	float4 SourcePropLightDirection3;
	float4 SourcePropLightAttenuation0 = float4( 1, 0, 0, 0 );
	float4 SourcePropLightAttenuation1 = float4( 1, 0, 0, 0 );
	float4 SourcePropLightAttenuation2 = float4( 1, 0, 0, 0 );
	float4 SourcePropLightAttenuation3 = float4( 1, 0, 0, 0 );

	// alpha.hlsl's and frames.hlsl's: a wave with a period (x) waves the alpha; more than one frame (y) animates the base
	float SourceAlpha = 1;
	float4 SourceAlphaSine;
	float4 SourceTextureAnimation;

	float SourceProxyCount;
	float SourceAlphaProxy = -1;
	float SourceFrameProxy = -1;
	float SourceDetailBlendProxy = -1;
	float3 SourceColorTintProxy = -1;
	float3 SourceEnvTintProxy = -1;
	float3 SourceSelfIllumTintProxy = -1;
	float3 SourceBaseProxyU = -1;
	float3 SourceBaseProxyV = -1;
	float3 SourceBase2ProxyU = -1;
	float3 SourceBase2ProxyV = -1;
	float3 SourceNormalProxyU = -1;
	float3 SourceNormalProxyV = -1;
	float3 SourceNormal2ProxyU = -1;
	float3 SourceNormal2ProxyV = -1;
	float3 SourceDetailProxyU = -1;
	float3 SourceDetailProxyV = -1;
	float3 SourceEnvMaskProxyU = -1;
	float3 SourceEnvMaskProxyV = -1;
	float3 SourceBlendProxyU = -1;
	float3 SourceBlendProxyV = -1;

#include "generic_surface_body.slangh"
}
