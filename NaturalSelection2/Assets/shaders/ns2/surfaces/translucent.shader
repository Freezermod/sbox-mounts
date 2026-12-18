// NS2 translucent surface, chunk Translucent: ported Spark surface shaders, one Effect each (Ns2Surfaces.Translucent.cs)
//
// Three kinds share it, told apart by Blend (set per effect in Setup):
//  - refractors (Blend 0, Opaque): Spark's ssDistortion/transmissionColor, resolved here against the frame-buffer copy
//    with the depth-validated warp (ns2_refract.hlsl's Ns2Refract). They replace their pixels (the old ports' ONE/ZERO),
//    unlit and unfogged, as the ports returned the composite raw. The lit refractors (model_translucent, the exo shield)
//    are lit glass with the refracted scene added to their emission, also replacing their pixels.
//  - lit additive glass (Blend 1, Additive at opacity 1 = ONE/ONE): Spark's translucent ForwardShadingProbe composite,
//    ns2.hlsl's Ns2ApplyTranslucentGlass: no diffuse, only the specular reflection and the emissive, added.
//  - lit alpha-blended (Blend 2, Alpha): name_decals and Model_blend, shaded normally and blended by their opacity.
// Everything draws in the translucent layer and writes no depth, as every old port did. Refract (F_REFRACT) asks the
// scene for the frame-buffer copy only where an effect reads it.
import sbox.surface.v1;
#include "ns2_surface.slangh"
#include "sbox/classes/depth.slangh"

public struct Ns2TranslucentVaryings
{
	public float4 Color : COLOR0;   // the mesh's vertex colour (Spark's input.color)
}

SamplerState TranslucentTrilinearMirror < Filter( TRILINEAR ); AddressU( MIRROR ); AddressV( MIRROR ); >;

[Stream( Stream.Color ), Translucent, NoDepthWrite, ShaderFlagIf( "bWantsFBCopyTexture", "Refract" )]
public struct Ns2Translucent : ISurface
{
	typealias Varyings = Ns2TranslucentVaryings;

	[Specialize] int Effect;
	[BlendMap( BlendMode.Opaque, BlendMode.Additive, BlendMode.Alpha )] int Blend;
	[Feature, TwoSided] bool RenderBackfaces;
	[Feature] bool Refract;

	[Engine( EngineResource.FrameBufferCopy )] Texture2D TranslucentFrameBuffer;

	Texture2D NormalMap;
	Texture2D EmissiveMap;
	Texture2D EmissiveMap1;
	Texture2D EmissiveMap2;
	Texture2D OpacityMap;
	Texture2D AlbedoMap;
	Texture2D SpecularMap;
	Texture2D Noisetex;
	Texture2D AlphaTexture;

	float4 TransmissionColor = float4( 1, 1, 1, 1 );
	float4 Tint = float4( 1, 1, 1, 1 );
	float4 Em1Coord = float4( 1, 1, 0, 0 );
	float4 Em2Coord = float4( 1, 1, 0, 0 );
	float4 NormCoord = float4( 1, 1, 0, 0 );
	float4 Norm1Coord = float4( 1, 1, 0, 0 );
	float4 Norm2Coord = float4( 1, 1, 0, 0 );
	float NormIntensity = 0.1;
	float Speed = 1;
	float MaxRange = 0;
	float DistortAmount = 0;
	float4 LaserColor = float4( 40, 1, 0, 0 );
	float4 GlowCorrection = float4( 0.7126, 0.1152, 0.0722, 0 );
	float4 NoiseColor = float4( 1, 0.02, 0, 0 );
	float NoiseScale = 0.4;
	float DistortionIntensity = 0.015;
	float NoiseMidpoint = 0.75;
	float LaserDistance = 0.2;
	float SpecularScale = 6;
	float Gloss = 0.25;
	float4 Specular = float4( 2, 2, 2, 0 );
	float4 Emissive = float4( 0.001, 0.001, 0.001, 0 );
	float4 DecalColor = float4( 1, 1, 1, 1 );
	float NoVisDist = 5;
	float FullVisDist = 2.5;
	float EmissiveMod = 1;
	float WsOffset = -0.06;
	float ScanlineScale = 10;
	float Opacity = 0.5;
	float DistortionScale = 0.01;
	float Scale1 = 0.01;
	float Scale2 = 0.01;
	float Speed1 = 0.1;
	float Speed2 = 0.1;

	#include "translucent_effects.slangh"

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		switch ( Effect )
		{
			// model_translucent's wsOffset: along its own normal, inwards (inches: -0.0015 m authored)
			case 14: v.Position += v.Normal * WsOffset; break;
		}
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		switch ( Effect )
		{
			case 0: TwoEmOneNormScrollDistortVtxcolor( i, o ); break;
			case 1: TwoEmOneNormScrollDistortVtxcolorSpeed( i, o ); break;
			case 2: Distort( i, o ); break;
			case 3: RefractNormal( i, o ); break;
			case 4: RsForcefield( i, o ); break;
			case 5: WindowRain( i, o ); break;
			case 6: AyumiIce01( i, o ); break;
			case 7: BiodomeGlass( i, o ); break;
			case 8: BiodomeGlassLowgloss( i, o ); break;
			case 9: NameDecals( i, o ); break;
			case 10: WebDistort( i, o ); break;
			case 11: DerelictGlass( i, o ); break;
			case 12: RefineryGlassGreasy( i, o ); break;
			case 13: TanithGlassGreasy( i, o ); break;
			case 14: ModelTranslucent( i, o ); break;
			case 15: UnearthedHologram( i, o ); break;
			case 16: Webs( i, o ); break;
			case 17: BiodomeGlassDouble( i, o ); break;
			case 18: ExoshieldHexagonKindatomuch( i, o ); break;
			case 19: ExoshieldHexagonNice( i, o ); break;
			case 20: GlassRefract( i, o ); break;
			case 21: ModelBlend( i, o ); break;
			case 22: WaterRefract( i, o ); break;
		}
	}
}
