// NS2 lit surface: every ported Spark surface shader of the class, one Effect each (a specialization constant,
// so each folds to its own pipeline). Ns2Surfaces.Lit*.cs binds them; the effects are in lit<n>_effects.slangh.
import sbox.surface.v1;
#include "ns2_surface.slangh"

// --- Lit1
// paramSlow( x, p ) of Spark's alien_frag / hive_chunks / hive_frag: 1 - |x - 1|^p
float Lit1ParamSlow( float x, float p )
{
	return 1.0 - pow( abs( x - 1.0 ), p );
}

// RS_Monitorscreen's distanceblend over the view distance in metres
float Lit1DistanceBlend( float range, float offset, float distanceMetres )
{
	return saturate( ( distanceMetres - offset ) / range );
}

// --- Lit2
// The RS monitor screens' fade between near and far detail, over distances in metres
float Lit2DistanceBlend( float range, float offset, float distanceMetres )
{
	return saturate( ( distanceMetres - offset ) / range );
}

// --- Lit3
// paramSlow( x, p ) of Spark's alien family (the *_atlased, cyst, fade, lerk): 1 - |x - 1|^p
float Lit3ParamSlow( float x, float p )
{
	return 1.0 - pow( abs( x - 1.0 ), p );
}

public struct Ns2LitVaryings
{
	public float4 Color : COLOR0;            // the mesh's vertex colour
	public float3 Lit1ObjectPosition;        // the mesh's object-space position (Spark's osPosition), set by Vertex
	public float3 Lit3ObjectPosition;        // the mesh's object-space position (Spark's osPosition), set by Vertex
	public float3 Lit4SparkPosition;         // big_arrow_alien_tentacles: the object-space position in Spark's axes, metres
	public float3 ObjectPosition;       // the mesh's object-space position (s&box units and axes), set by Vertex
}

[Stream( Stream.Color )]
public struct Ns2Lit : ISurface
{
	typealias Varyings = Ns2LitVaryings;

	[Specialize] int Effect;
	[Feature, AlphaTest] bool AlphaTest;
	[Feature, TwoSided] bool RenderBackfaces;
	Texture2D AlbedoMap;
	Texture2D NormalMap;
	Texture2D SpecularMap;
	Texture2D EmissiveMap;
	Texture2D FireglowMap;
	Texture2D BlendMap;
	Texture2D OverlayMap;
	Texture2D OpacityMap;
	Texture2D ShaderMask;
	Texture2D NoiseMap;
	Texture2D ScanMap;
	Texture2D CircuitMap;
	Texture2D GlowcircuitMap;
	Texture2D MaskMap;
	Texture2D RefractMap;
	Texture2D Noisetex;
	Texture2D Lcdtex;
	float HiddenAmount;
	float GlowIntensity = 1;
	float EndTime;
	float Scale;
	float HealTime;
	float Speed = 0.03;
	float SpeedY = 0.01;
	float HeatingValue;
	float StartTime;
	float EmissiveStrength;
	float EmissiveMod = 1;
	float AlbedoStrength = 1;
	float DistortionIntensity = 0.01;
	float ScanlineIntensity = 0.8;
	float4 Tint = float4( 1, 1, 1, 1 );
	float4 FlashColor = float4( 1, 1, 1, 1 );
	float4 HighlightColor = float4( 0, 0.5, 1, 1 );
	[Attribute( "ShaderParam" )] float4 ShaderParam;
	Texture2D Masktex;
	Texture2D Uvtex;
	Texture2D Albedo;
	Texture2D LavaTexture;
	Texture2D NoiseTexture;
	Texture2D SubUVMap;
	float Animationspeed = 1;
	float HorizontalFrames = 1;
	float VerticalFrames = 1;
	float SmoothBlending = 1;
	float GlowAlpha = 1;
	float Offset;
	float Intensity = 1;
	float NumFrames = 1;
	float FramesPerSecond = 30;
	float AttackTime;
	float Amount;
	float MaxRadius;
	float Scroll;
	float ScrollSpeedMultiplier = 1;
	float WaveIntensity;
	float4 GlowColor = float4( 1, 1, 1, 1 );
	float4 Origin;
	float4 SurfaceTint = float4( 0.1, 0.02, 0, 0 );
	float4 SurfaceTintDark;
	Texture2D GooTexture;
	Texture2D NormalTexture;
	Texture2D SpecularTexture;
	Texture2D FlowmapTexture;
	Texture2D FlowmapNoise;
	Texture2D UnconnectedAlbedoMap;
	Texture2D UnconnectedEmissiveMap;
	Texture2D SmokeMap;
	Texture2D GlowMap;
	Texture2D ScanLinesMap;
	float FlowSpeed = 0.5;
	float SurfaceScale = 0.25;
	float TextureIndex;
	float NumRows;
	float NumColumns;
	float Connected = 1;
	float Maturity;
	float KillWarning;
	float Fade = 1;
	float4 PulseColor = float4( 1, 0.7333, 0.3569, 0 );
	float4 TintColor = float4( 1, 1, 1, 1 );
	[Attribute( "Ns2Dissolve" )] float Ns2Dissolve;
	Texture2D CloudMap;
	Texture2D InfestMap;
	Texture2D ElecMap;
	float Darken;
	Texture2D FlickerMap;
	Texture2D HeatMap;
	Texture2D ExoMap;
	Texture2D ScanlinesMap;
	Texture2D LightMap;
	Texture2D Atlas;
	Texture2D MaterialAlbedoMap;
	float SwayAmp = 9.8425;
	float SwayFrequency = 0.18;
	float FlickerSpeed;
	float HeatAmountleft;
	float HeatAmountright;
	float DissolveAmount;
	float CloseAmount;
	float PatchIndex;
	Texture2D TwinkleMap;
	Texture2D ScrollingMask;
	Texture2D MaterialNormalMap;
	Texture2D MaterialSpecularMap;
	Texture2D BloodMap;
	float EmissiveAmount = 1;
	float Ammo = 6;
	float TwinkleSpeed = 1;

	#include "lit1_effects.slangh"
	#include "lit2_effects.slangh"
	#include "lit3_effects.slangh"
	#include "lit4_effects.slangh"
	#include "lit5_effects.slangh"
	#include "lit6_effects.slangh"

	// --- Lit1: Effects 0..16
	void Lit1Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		switch ( Effect )
		{
			case 2: // bilebomb_exoview
			case 3: // decals/alien_blood
				values.Lit1ObjectPosition = v.ObjectPosition;
				break;
		}
	}

	void Lit1Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		switch ( Effect )
		{
			case 0: AlienFrag( i, o ); break;
			case 1: Bilebomb( i, o ); break;
			case 2: BilebombExoview( i, o ); break;
			case 3: AlienBlood( i, o ); break;
			case 4: Electrified( i, o ); break;
			case 5: ElectrifiedView( i, o ); break;
			case 6: Enzyme( i, o ); break;
			case 7: Ghoststructure( i, o ); break;
			case 8: HealView( i, o ); break;
			case 9: HiveChunks( i, o ); break;
			case 10: HiveFrag( i, o ); break;
			case 11: MaterialScroll( i, o ); break;
			case 12: MinigunOverheat( i, o ); break;
			case 13: Modelmousefx( i, o ); break;
			case 14: Mucousshield( i, o ); break;
			case 15: Parasited( i, o ); break;
			case 16: RsMonitorscreen( i, o ); break;
		}
	}

	// --- Lit2: Effects 17..32
	// rupture, storm, infestation and the two lavas move their vertices
	void Lit2Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		switch ( Effect )
		{
			case 19: RuptureVertex( v ); break;
			case 21: StormVertex( v ); break;
			case 28: InfestationVertex( v ); break;
			case 30: OriginLavaVertex( v ); break;
			case 31: RefineryLavaVertex( v ); break;
		}
	}

	void Lit2Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		switch ( Effect )
		{
			case 17: RsMonitorscreenAnimated( i, o ); break;
			case 18: RsMonitorscreenBroken( i, o ); break;
			case 19: Rupture( i, o ); break;
			case 20: Shiner( i, o ); break;
			case 21: Storm( i, o ); break;
			case 22: TentacleAnimated( i, o ); break;
			case 23: Waterfall( i, o ); break;
			case 24: WhipEnzyme( i, o ); break;
			case 25: ViewBlood( i, o ); break;
			case 26: ViewOil( i, o ); break;
			case 27: ViewSpit( i, o ); break;
			case 28: Infestation( i, o ); break;
			case 29: Conveyor( i, o ); break;
			case 30: OriginLava( i, o ); break;
			case 31: RefineryLava( i, o ); break;
			case 32: RsSubuv( i, o ); break;
		}
	}

	// --- Lit3: Effects 33..47
	void Lit3Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		switch ( Effect )
		{
			case 34: // unearthed_goop: material.wsOffset = wsNormal * (sin(time * 0.4) * WaveIntensity), in metres
				v.Position += v.Normal * ( sin( v.Time * 0.4 ) * WaveIntensity * NS2_METRE );
				break;
			case 46: // alien_ghost_building_guide: sunk a little into the ground
				v.Position.z -= 0.4;
				break;
			case 47: // big_arrow: input.osPosition
				values.Lit3ObjectPosition = v.ObjectPosition;
				break;
		}
	}

	void Lit3Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		switch ( Effect )
		{
			case 33: UnearthedGoofall( i, o ); break;
			case 34: UnearthedGoop( i, o ); break;
			case 35: RootModel( i, o ); break;
			case 36: Alien( i, o ); break;
			case 37: AlienAlpha( i, o ); break;
			case 38: AlienAlphaAtlased( i, o ); break;
			case 39: AlienAtlased( i, o ); break;
			case 40: BabblerBall( i, o ); break;
			case 41: BabblerBallAtlased( i, o ); break;
			case 42: Cyst( i, o ); break;
			case 43: AlienFade( i, o ); break;   // fade.surface_shader: Fade is big_arrow's field
			case 44: HydraAtlased( i, o ); break;
			case 45: Lerk( i, o ); break;
			case 46: AlienGhostBuildingGuide( i, o ); break;
			case 47: BigArrow( i, o ); break;
		}
	}

	// --- Lit4: Effects 48..65
	// big_arrow_alien_tentacles' vertex shader: Spark's object-space position (vPositionOs.yzx / 40)
	void Lit4Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		switch ( Effect )
		{
			case 49: values.Lit4SparkPosition = v.ObjectPosition.yzx / NS2_METRE; break;
		}
	}

	void Lit4Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		switch ( Effect )
		{
			case 48: BigArrowAlienCyst( i, o ); break;
			case 49: BigArrowAlienTentacles( i, o ); break;
			case 50: Crystals( i, o ); break;
			case 51: WeaponviewAxeEmissive( i, o ); break;
			case 52: Exosuit( i, o ); break;
			case 53: Hmg( i, o ); break;
			case 54: Marine( i, o ); break;
			case 55: MarineAtlased( i, o ); break;
			case 56: MarineDark( i, o ); break;
			case 57: MarineNoemissive( i, o ); break;
			case 58: WeaponviewRifleEmissive( i, o ); break;
			case 59: DescentSkyboxPlanet( i, o ); break;
			case 60: DescentSkyboxPlanetAsteroids( i, o ); break;
			case 61: BiodomeFoliageTreeLeaves( i, o ); break;
			case 62: DigitalInfestation( i, o ); break;
			case 63: DockingGenerator01( i, o ); break;
			case 64: TanithSkyboxPlanet( i, o ); break;
			case 65: UnearthedTreeLeaves( i, o ); break;
		}
	}

	// --- Lit5: Effects 66..82
	void Lit5Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		switch ( Effect )
		{
			case 66: UnearthedTreeVinesVertex( v ); break;
			case 68:
			case 70:
			case 71:
			case 72: values.ObjectPosition = v.ObjectPosition; break;
		}
	}

	void Lit5Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		switch ( Effect )
		{
			case 66: UnearthedTreeVines( i, o ); break;
			case 67: Evilpumpkin( i, o ); break;
			case 68: SnowSplat( i, o ); break;
			case 69: LightsXmas( i, o ); break;
			case 70: Ns2Decal( i, o ); break;
			case 71: Exominigunview( i, o ); break;
			case 72: Exoscreen( i, o ); break;
			case 73: Exoview( i, o ); break;
			case 74: Exoweapon( i, o ); break;
			case 75: Lit5Infestation( i, o ); break;
			case 76: Level( i, o ); break;
			case 77: LevelAlpha( i, o ); break;
			case 78: LevelEmissive( i, o ); break;
			case 79: Marinepatch( i, o ); break;
			case 80: Model( i, o ); break;
			case 81: ModelAlpha( i, o ); break;
			case 82: ModelAlphaDouble( i, o ); break;
		}
	}

	// --- Lit6: Effects 83..99
	void Lit6Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		switch ( Effect )
		{
			case 83: ModelDouble( i, o ); break;
			case 84: ModelEmissive( i, o ); break;
			case 85: ModelEmissiveAlpha( i, o ); break;
			case 86: ModelEmissiveAlphaPowered( i, o ); break;
			case 87: PowernodeEmissive( i, o ); break;
			case 88: ShotgunlightsEmissive( i, o ); break;
			case 89: Skulkview( i, o ); break;
			case 90: Skybox( i, o ); break;
			case 91: SkyboxDark( i, o ); break;
			case 92: SkyboxDarkTwinkle( i, o ); break;
			case 93: StrobeGrad( i, o ); break;
			case 94: SuperEmissive( i, o ); break;
			case 95: Terrain( i, o ); break;
			case 96: Viewmodel( i, o ); break;
			case 97: ViewmodelEmissive( i, o ); break;
			case 98: Weaponview( i, o ); break;
			case 99: WeaponviewEmissive( i, o ); break;
		}
	}

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		if ( Effect >= 0 && Effect <= 16 ) Lit1Vertex( v, values );
		if ( Effect >= 17 && Effect <= 32 ) Lit2Vertex( v, values );
		if ( Effect >= 33 && Effect <= 47 ) Lit3Vertex( v, values );
		if ( Effect >= 48 && Effect <= 65 ) Lit4Vertex( v, values );
		if ( Effect >= 66 && Effect <= 82 ) Lit5Vertex( v, values );
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		if ( Effect <= 16 ) Lit1Evaluate( i, o );
		else if ( Effect <= 32 ) Lit2Evaluate( i, o );
		else if ( Effect <= 47 ) Lit3Evaluate( i, o );
		else if ( Effect <= 65 ) Lit4Evaluate( i, o );
		else if ( Effect <= 82 ) Lit5Evaluate( i, o );
		else if ( Effect <= 99 ) Lit6Evaluate( i, o );
	}
}
