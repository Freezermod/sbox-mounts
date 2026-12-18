// Unreal Engine 2's fixed-function materials as one surface: bitmaps, combiners (two layers, masked overlays and stage
// chains), shaders with self-illumination, opacity and detail inputs, and environment maps (TexEnvMap alone or as a
// shader's specular stage). FinalBlend's frame-buffer blending is the Blending feature; what were static combos are
// fields read by uniform branches. Layers and IsEnvironment are specialised, since most materials are plain bitmaps.
import sbox.surface.v1;
#include "sbox/engine.slangh"
#include "sbox/classes/bindless.slangh"

// The bitmap's clamp modes (BitmapAddress: bit 0 clamps u, bit 1 clamps v)
SamplerState UE2Wrap < Filter( ANISOTROPIC ); MaxAniso( 8 ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState UE2ClampU < Filter( ANISOTROPIC ); MaxAniso( 8 ); AddressU( CLAMP ); AddressV( WRAP ); >;
SamplerState UE2ClampV < Filter( ANISOTROPIC ); MaxAniso( 8 ); AddressU( WRAP ); AddressV( CLAMP ); >;
SamplerState UE2ClampUV < Filter( ANISOTROPIC ); MaxAniso( 8 ); AddressU( CLAMP ); AddressV( CLAMP ); >;
SamplerState UE2Cube < Filter( TRILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); AddressW( CLAMP ); >;
SamplerState UE2Lightmap < Filter( TRILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

// TextureAnimationFrame's clocks: each animated texture's current frame. Editor previews without game systems have none.
[Attribute( "UE2FrameClockCount" )] uint UE2FrameClockCount;
[Attribute( "UE2TextureFrames" )] StructuredBuffer<uint> UE2TextureFrames;

// A texture coordinate with its screen gradients, so transformed reads pick the mip the fixed-function stage did
struct UE2Coord
{
	float2 Uv;
	float2 Dx;
	float2 Dy;
};

UE2Coord UE2Move( UE2Coord c, float4 transform, float2 scroll, float time )
{
	UE2Coord o;
	o.Uv = c.Uv * transform.xy + transform.zw + time * scroll;
	o.Dx = c.Dx * transform.xy;
	o.Dy = c.Dy * transform.xy;
	return o;
}

float4 UE2Read( MaterialTexture2D image, UE2Coord c, SamplerState s )
{
	return image.SampleGrad( s, c.Uv, c.Dx, c.Dy );
}

float4 UE2CombineStage( float4 a, float4 b, float mask, float colorOp, float alphaOp, float modulate )
{
	float3 rgb = colorOp == 0 ? a.rgb : b.rgb;
	if ( colorOp == 2 ) rgb = a.rgb * b.rgb * modulate;
	if ( colorOp == 3 ) rgb = a.rgb + b.rgb;
	if ( colorOp == 5 ) rgb = lerp( a.rgb, b.rgb, mask );
	float alpha = alphaOp == 3 ? a.a : b.a;
	if ( alphaOp == 0 ) alpha = mask;
	if ( alphaOp == 1 ) alpha = a.a * b.a;
	if ( alphaOp == 2 ) alpha = a.a + b.a;
	return saturate( float4( rgb, alpha ) );
}

float2 UE2RotateUV( float2 uv, float4 rotation, float2 pivot, float time )
{
	// UE2 takes the upper 14 bits of a 16-bit turn for its sine table.
	float t = rotation.w == 0 ? 1 : time;
	float3 angles = (int3( t * rotation.xyz ) & 65532) * (6.28318530718 / 65536.0);
	float3 p = float3( uv - pivot, 1 );
	float s, c;
	if ( rotation.x != 0 || rotation.z != 0 )
	{
		sincos( angles.z, s, c );
		p.yz = float2( c * p.y + s * p.z, c * p.z - s * p.y );
		sincos( angles.x, s, c );
		p.xz = float2( c * p.x - s * p.z, s * p.x + c * p.z );
	}
	sincos( angles.y, s, c );
	return float2( c * p.x - s * p.y, s * p.x + c * p.y ) + pivot * p.z;
}

public struct UnrealVaryings
{
	public float4 MeshColor : COLOR0;
	public float4 Layers;          // the diffuse uv (with the material's transform), the second layer's
	public float4 Inputs;          // the self-illumination's uv, the opacity's
	public float3 Reflection;      // per vertex, as the fixed-function stage generates it
}

[Features( FeatureSet.None ), Stream( Stream.Color ), Stream( Stream.SecondaryUv )]
public struct UnrealMaterial : ISurface
{
	typealias Varyings = UnrealVaryings;

	// Render state. Blending is FinalBlend's FrameBufferBlending: overwrite, modulate, alpha blend, alpha modulate,
	// translucent, darken, brighten, invisible (Composite gives the factors the vocabulary lacks)
	[Feature, Range( 0, 7 ), BlendMap( BlendMode.Opaque, BlendMode.Mod2x, BlendMode.Alpha, BlendMode.Premultiplied, BlendMode.Premultiplied, BlendMode.Multiply, BlendMode.Premultiplied, BlendMode.Premultiplied )] int Blending;
	[Feature, DepthWrite] bool WriteDepth = true;
	[Feature, TwoSided] bool RenderBackfaces;
	[Feature, AlphaTest] bool AlphaTest;
	[Feature] bool Translucent;
	float AlphaTestReference = 0.5;

	// What were the shaders and combos: environment.shader's materials, and F_UE2_LAYERS (0 a bitmap, 1 two layers, 2 a
	// stage chain)
	[Specialize] bool IsEnvironment;
	[Specialize] int Layers;

	[Srgb, Opacity] Texture2D Color;
	int BitmapAddress;
	int Combiner;
	int AnimatedLayer;

	// The material's own transform, tint and fade
	float2 TexCoordScale = 1;
	float2 TexCoordOffset;
	float2 TexCoordScrollSpeed;
	[Color] float3 ColorTint = 1;
	float OpacityScale = 1;
	bool VertexLighting;

	// TexRotator and TexOscillator (uv_motion)
	int UVMotion;
	float4 MotionInput = float4( 1, 1, 0, 0 );
	float2 MotionInputScroll;
	float4 UVRotation;
	float2 UVPivot;
	float4 WaveRatePhase = float4( 1, 1, 0, 0 );
	float4 WaveAmplitudeMode = float4( 0.1, 0.1, 0, 0 );
	float2 WavePivot;
	bool MoveOpacity;
	bool MoveIllumination;
	bool MoveSecondLayer;
	bool UseSecondRotation;
	float4 SecondRotation;
	float2 SecondPivot;
	float4 SecondInput = float4( 1, 1, 0, 0 );
	float2 SecondScroll;
	float4 OuterRotation;
	float2 OuterPivot;

	// An animated bitmap's frames (a texture array, by its bindless slot) and its clock
	int FramesSlot;
	float4 FrameTiming = float4( 1, 1, 0, 0 );
	float FrameClock;

	// Combiner
	[Srgb] Texture2D Layer2;
	float4 Layer1UV = float4( 1, 1, 0, 0 );
	float4 Layer2UV = float4( 1, 1, 0, 0 );
	float4 LayerScroll;
	float ColorOperation;
	float AlphaOperation;
	float Modulate = 1;
	float MaskSource;
	bool InvertMask;
	Texture2D LayerMask;
	float4 MaskUV = float4( 1, 1, 0, 0 );
	float2 MaskScroll;
	float SpecularLayer;
	[Srgb] Texture2D Overlay;
	float4 OverlayUV = float4( 1, 1, 0, 0 );
	float2 OverlayScroll;
	bool InvertOverlayMask;
	float OverlayAlpha;

	// A chain of combiners: its stages past the first two
	float LastStage = 2;
	[Srgb] Texture2D Stage3;
	float4 StageUV3 = float4( 1, 1, 0, 0 );
	float4 StageParams3;
	[Srgb] Texture2D Stage4;
	float4 StageUV4 = float4( 1, 1, 0, 0 );
	float4 StageParams4;
	[Srgb] Texture2D Stage5;
	float4 StageUV5 = float4( 1, 1, 0, 0 );
	float4 StageParams5;
	[Srgb] Texture2D Stage6;
	float4 StageUV6 = float4( 1, 1, 0, 0 );
	float4 StageParams6;
	[Srgb] Texture2D Stage7;
	float4 StageUV7 = float4( 1, 1, 0, 0 );
	float4 StageParams7;
	[Srgb] Texture2D Stage8;
	float4 StageUV8 = float4( 1, 1, 0, 0 );
	float4 StageParams8;

	// Detail
	[Srgb] Texture2D UE2Detail;
	float DetailScale = 1;
	bool UseDetail;

	// Self-illumination: 1 all of it, 2 by the diffuse alpha, 3 by a mask, 4 by an animated mask
	float IlluminationMode;
	[Srgb] Texture2D IlluminationColor;
	bool IlluminationTexture;
	float4 IlluminationUV = float4( 1, 1, 0, 0 );
	float2 IlluminationScroll;
	Texture2D IlluminationMask;
	int IlluminationFramesSlot;
	float4 IlluminationTiming = float4( 1, 1, 0, 0 );
	float IlluminationClock;

	// Opacity
	Texture2D Opacity;
	bool UseOpacity;
	bool VertexOpacity;
	float4 OpacityUV = float4( 1, 1, 0, 0 );
	float2 OpacityScroll;

	// The BSP's lightmap atlas, from the mesh's second uv
	bool UseBspLightmap;
	Texture2D BspLightmap;

	// Environment: 0 the map alone (TexEnvMap), 1 specular over the diffuse, 2 masked by its alpha, 3 by a specularity mask,
	// 4 combined with a bitmap, 5 through a mask, 6 a combined reflection over a base colour
	int EnvironmentMode;
	int DiffuseInput;
	[Srgb] Texture2D Environment;
	[Srgb] TextureCube EnvironmentCube;
	bool Cube;
	bool CameraSpace = true;
	bool BitmapCoordinates;
	float4 SpecularUV = float4( 1, 1, 0, 0 );
	float2 SpecularScroll;
	float3 EnvironmentTint = 1;
	bool VertexSpecular;
	bool ReflectSecond;
	bool UseDiffuseMaskUV;
	[Srgb] Texture2D BaseColor;
	Texture2D SpecularityMask;

#include "finalblend_methods.slangh"
}
