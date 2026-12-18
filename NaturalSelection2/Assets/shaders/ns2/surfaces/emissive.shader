// NS2 emissive surface: every ported Spark surface shader of the class, one Effect each (a specialization constant,
// so each folds to its own pipeline). Ns2Surfaces.Emissive*.cs binds them; the effects are in emissive<n>_effects.slangh.
import sbox.surface.v1;
#include "ns2_surface.slangh"

// --- Emissive4
// big_arrow_broken's flicker: a short spike once per period
float Emissive4Flicker( float t, float frequency )
{
	float phase = frequency * t;
	return saturate( 24 * abs( phase - floor( phase + 0.5 ) ) - 10 );
}

// --- Emissive5
// Spark's emissive pass: SrcBlend SRC_ALPHA, DstBlend ONE, no depth write. Unlit: only emission and opacity are written.

public struct Ns2EmissiveVaryings
{
	public float4 Color : COLOR0;             // the mesh's vertex colour
	public float3 Emissive1SparkPosition;     // boneshield: the object-space position in Spark's axes, in metres (Vertex)
	public float3 Emissive2SparkPosition;        // the mesh's object-space position in Spark's axes and metres, set by Vertex
	public float3 SparkPosition;    // Spark's object-space position (metres, y up): v.vPositionOs.yzx / 40, set in Vertex
	public float3 Emissive4SparkPosition;        // the mesh's object-space position in Spark's axes and metres, set by Vertex
	public float Emissive6ObjectHeight;      // Spark's object-space height in metres (vPositionOs.z / 40), set by Vertex
}

[Stream( Stream.Color ), Blend( BlendMode.Additive )]
public struct Ns2Emissive : ISurface
{
	typealias Varyings = Ns2EmissiveVaryings;

	[Specialize] int Effect;
	[BlendMap( BlendMode.Additive, BlendMode.Alpha, BlendMode.Premultiplied, BlendMode.Multiply, BlendMode.Opaque )] int Blend;
	[Feature, TwoSided] bool RenderBackfaces;
	Texture2D EmissiveMap1;
	Texture2D EmissiveMap2;
	Texture2D EmissiveMap;
	Texture2D MaskMap;
	Texture2D RefractMap;
	Texture2D NoiseMap;
	Texture2D NormalMap;
	Texture2D AlbedoMap;
	Texture2D ScanMap;
	Texture2D CircuitMap;
	Texture2D GlowcircuitMap;
	Texture2D Glowpoints;
	Texture2D CloudMap;
	float4 Tint;
	float4 Color;
	float4 Em1Coord;
	float4 Em2Coord;
	float4 MaskCoord;
	float4 NormCoord;
	float4 Norm2Coord;
	float NormIntensity = 0.1;
	float AddBlending;
	float Intensity;
	float EmissiveMod = 1;
	float MaskOpacity;
	float FadeInTime;
	float FadeOutTime;
	float FadeInInfluence = 1;
	float FadeOutInfluence;
	float Speed = 1;
	float NoiseScale = 1;
	float NumFrames = 1;
	float FramesPerSecond = 30;
	float ScaleFactor = 1;
	float CloakAmount;
	float TimeDetected = 1;
	Texture2D SeqMask;
	Texture2D GreebMap;
	Texture2D Particles;
	float TimeLastHealed;
	[Attribute( "Ns2HealAge" )] float HealAge = -1;
	[Attribute( "Ns2BlinkAmount" )] float BlinkAmount;
	Texture2D MaskMap2;
	Texture2D MaskMap3;
	Texture2D OverlayMap;
	Texture2D ScanMap2;
	float DefIntensity = 0.01;
	float Distance = 2;
	float Edge = 3;
	float ElecAmount;
	float FresnelPower = 1;
	float Frequency = 1;
	float SpawnProgress;
	float StartTime;
	float4 GlowColor = float4( 1, 1, 1, 0 );
	Texture2D GlowMap;
	Texture2D ScanLinesMap;
	Texture2D FlickerMap;
	float DarkenGround;
	float Scale;
	float XScroll;
	float YScroll;
	float ScanlineScale = 10;
	float HiddenAmount;
	float TextureIndex;
	float NumRows;
	float NumColumns;
	float Opacity = 1;
	float Fade = 0.5;
	float FlickerSpeed;
	float4 Color1;
	float4 Color2;
	float4 OsOrigin;
	float4 TintColor = float4( 1, 1, 1, 1 );
	Texture2D WelcomeEmissiveMap;
	Texture2D LockedEmissiveMap;
	float State = 1;
	float EmissiveStrength;
	float OpacityStrength = 1;
	float Translucency;
	Texture2D AlternateMap;
	Texture2D NoEntryMap;
	Texture2D Noisetex;
	Texture2D Lcdtex;
	float GlitchSpeed = 2;
	float Animationspeed = 1;
	float HorizontalFrames = 1;
	float VerticalFrames = 1;
	float SmoothBlending = 1;
	float DistortionIntensity = 0.01;
	float ScanlineIntensity = 0.8;
	float BaseIsArm;
	float AlternateIsArm;
	float BaseDarkenFactor = 0.85;
	float MaxDarkenFactor = 0.95;

	#include "emissive1_effects.slangh"
	#include "emissive2_effects.slangh"
	#include "emissive3_effects.slangh"
	#include "emissive4_effects.slangh"
	#include "emissive5_effects.slangh"
	#include "emissive6_effects.slangh"

	// --- Emissive1: Effects 0..14
	void Emissive1Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		switch ( Effect )
		{
			// boneshield: Spark's osPosition (yzx, metres) for the front mask; pushed 0.05 m out along the normal
			case 7:
				values.Emissive1SparkPosition = v.ObjectPosition.yzx / NS2_METRE;
				v.Position += v.Normal * ( NS2_METRE * 0.05 );
				break;
			// burning: pushed 0.03 m out along the normal
			case 9: v.Position += v.Normal * ( NS2_METRE * 0.03 ); break;
			// burning_view: pushed 0.001 m out along the normal
			case 10: v.Position += v.Normal * ( NS2_METRE * 0.001 ); break;
		}
	}

	void Emissive1Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		o.Unlit = true;
		o.Albedo = 0;

		switch ( Effect )
		{
			case 0: TwoEmOneMaskOneNormScrollRefractTint( i, o ); break;
			case 1: TwoEmOneNormScrollRefractTint( i, o ); break;
			case 2: TwoEmOneNormScrollRefractTintOpaque( i, o ); break;
			case 3: TwoEmScrollVtxcolor( i, o ); break;
			case 4: Ambusher( i, o ); break;
			case 5: AnimatedModel( i, o ); break;
			case 6: Babblers( i, o ); break;
			case 7: Boneshield( i, o ); break;
			case 8: Build( i, o ); break;
			case 9: Burning( i, o ); break;
			case 10: BurningView( i, o ); break;
			case 11: Cloaked( i, o ); break;
			case 12: DescentGravity( i, o ); break;
			case 13: Detected( i, o ); break;
			case 14: Drips( i, o ); break;
		}
	}

	// --- Emissive2: Effects 15..35
	// exo_plating and exo_plating_view push the shell out along the normal; the view ones read the object position
	void Emissive2Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		switch ( Effect )
		{
			case 20: ExoPlatingVertex( v, values ); break;
			case 21: ExoPlatingViewVertex( v, values ); break;
			case 29: HealExoViewVertex( v, values ); break;
		}
	}

	void Emissive2Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		o.Unlit = true;
		o.Albedo = 0;

		switch ( Effect )
		{
			case 15: ElecTrails( i, o ); break;
			case 16: EmissiveGlow( i, o ); break;
			case 17: EnergyFlow( i, o ); break;
			case 18: EnergyFlowRed( i, o ); break;
			case 19: EnzymeView( i, o ); break;
			case 20: ExoPlating( i, o ); break;
			case 21: ExoPlatingView( i, o ); break;
			case 22: FadeBlink( i, o ); break;
			case 23: Forcefield( i, o ); break;
			case 24: FusionTanith( i, o ); break;
			case 25: Ghoststructurenobuild( i, o ); break;
			case 26: Hallucination( i, o ); break;
			case 27: HealAlien( i, o ); break;
			case 28: HealAlienView( i, o ); break;
			case 29: HealExoView( i, o ); break;
			case 30: HealMarine( i, o ); break;
			case 31: HealMarineView( i, o ); break;
			case 32: Highlightmodel( i, o ); break;
			case 33: HivesightFriendly( i, o ); break;
			case 34: HivesightFriendlyattacked( i, o ); break;
			case 35: HivesightParasited( i, o ); break;
		}
	}

	// --- Emissive3: Effects 36..52
	void Emissive3Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		switch ( Effect )
		{
			case 36: HivesightSightedVertex( v ); break;
			case 38: LavafallVertex( v ); break;
			case 39: LavapoolVertex( v ); break;
			case 41: MarineIpSpawnVertex( v, values ); break;
			case 44: NanoshieldVertex( v ); break;
			case 45: NanoshieldExoviewVertex( v, values ); break;
			case 46: NanoshieldViewVertex( v ); break;
			case 48: PulseGreElecVertex( v ); break;
			case 52: StormViewVertex( v ); break;
		}
	}

	void Emissive3Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		o.Unlit = true;
		o.Albedo = 0;

		switch ( Effect )
		{
			case 36: HivesightSighted( i, o ); break;
			case 37: JetpackThruster( i, o ); break;
			case 38: Lavafall( i, o ); break;
			case 39: Lavapool( i, o ); break;
			case 40: MarineHighlight( i, o ); break;
			case 41: MarineIpSpawn( i, o ); break;
			case 42: MucousshieldView( i, o ); break;
			case 43: Nanobuild( i, o ); break;
			case 44: Nanoshield( i, o ); break;
			case 45: NanoshieldExoview( i, o ); break;
			case 46: NanoshieldView( i, o ); break;
			case 47: PlacementValid( i, o ); break;
			case 48: PulseGreElec( i, o ); break;
			case 49: Pulseglow( i, o ); break;
			case 50: RefractEmissiveNormal( i, o ); break;
			case 51: Sprinklers( i, o ); break;
			case 52: StormView( i, o ); break;
		}
	}

	// --- Emissive4: Effects 53..74
	// umbra and umbra_red push the shell out along the normal; wet, powered_decal, ghost_building_guide and dev_axes
	// read the object position in Spark's axes (y up) and metres
	void Emissive4Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		switch ( Effect )
		{
			case 54:
			case 55: v.Position += v.Normal * ( NS2_METRE * 0.08 ); break;
			case 58:
			case 64:
			case 72:
			case 73: values.Emissive4SparkPosition = v.ObjectPosition.yzx / NS2_METRE; break;
		}
	}

	void Emissive4Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		o.Unlit = true;
		o.Albedo = 0;

		switch ( Effect )
		{
			case 53: TanithEnergyBarrier( i, o ); break;
			case 54: Umbra( i, o ); break;
			case 55: UmbraRed( i, o ); break;
			case 56: UmbraView( i, o ); break;
			case 57: Vortex( i, o ); break;
			case 58: Wet( i, o ); break;
			case 59: Emissive( i, o ); break;
			case 60: DerelictDust( i, o ); break;
			case 61: Billboard( i, o ); break;
			case 62: EditorBackground( i, o ); break;
			case 63: EditorSelection( i, o ); break;
			case 64: PoweredDecal( i, o ); break;
			case 65: GuideLine( i, o ); break;
			case 66: HoloEmissive( i, o ); break;
			case 67: AlienEmissive( i, o ); break;
			case 68: Web( i, o ); break;
			case 69: Ball( i, o ); break;
			case 70: SkulkHologram( i, o ); break;
			case 71: BigArrowBroken( i, o ); break;
			case 72: GhostBuildingGuide( i, o ); break;
			case 73: DevAxes( i, o ); break;
			case 74: Hologram( i, o ); break;
		}
	}

	// --- Emissive5: Effects 75..91
	void Emissive5Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		switch ( Effect )
		{
			case 88: PurplefallVertex( v ); break;
		}
	}

	void Emissive5Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		o.Unlit = true;
		o.Albedo = 0;

		switch ( Effect )
		{
			case 75: HologramTwoSided( i, o ); break;
			case 76: HealthIndicator( i, o ); break;
			case 77: CommandStationDisplay( i, o ); break;
			case 78: CommandStationDisplayAtlased( i, o ); break;
			case 79: DropshipFxThrusters( i, o ); break;
			case 80: PlasmaEffect( i, o ); break;
			case 81: DescentSkyboxPlanetRing( i, o ); break;
			case 82: DockingShowerFx01( i, o ); break;
			case 83: DockingShowerFxPuddle( i, o ); break;
			case 84: OriginLavapool( i, o ); break;
			case 85: DockingGenerator01Anim( i, o ); break;
			case 86: AsteroidBelt( i, o ); break;
			case 87: UndercityFakeatmospherics( i, o ); break;
			case 88: Purplefall( i, o ); break;
			case 89: Basic( i, o ); break;
			case 90: Editorselection( i, o ); break;
			case 91: ShadersEmissive( i, o ); break;
		}
	}

	// --- Emissive6: Effects 92..104
	void Emissive6Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		switch ( Effect )
		{
			// Spark's input.osPosition: (x, y, z) Spark = (y, z, x) s&box over the metre scale; .y is s&box's z
			case 103: values.Emissive6ObjectHeight = v.ObjectPosition.z / NS2_METRE; break;
		}
	}

	void Emissive6Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		o.Unlit = true;
		o.Albedo = 0;

		switch ( Effect )
		{
			case 92: GlitchHologram( i, o ); break;
			case 93: GlitchHologramFlipbook( i, o ); break;
			case 94: HideForcefield( i, o ); break;
			case 95: InWorldGui( i, o ); break;
			case 96: MixedExoIcons( i, o ); break;
			case 97: MixedExoStatus( i, o ); break;
			case 98: ProximityForcefield( i, o ); break;
			case 99: ProximityForcefieldNoentry( i, o ); break;
			case 100: RsHologramAnimated( i, o ); break;
			case 101: SatField( i, o ); break;
			case 102: TranslucentWeaponDisplay( i, o ); break;
			case 103: TutAlienCommanderMoveRangeCircle( i, o ); break;
			case 104: Wetmap( i, o ); break;
		}
	}

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		if ( Effect >= 0 && Effect <= 14 ) Emissive1Vertex( v, values );
		if ( Effect >= 15 && Effect <= 35 ) Emissive2Vertex( v, values );
		if ( Effect >= 36 && Effect <= 52 ) Emissive3Vertex( v, values );
		if ( Effect >= 53 && Effect <= 74 ) Emissive4Vertex( v, values );
		if ( Effect >= 75 && Effect <= 91 ) Emissive5Vertex( v, values );
		if ( Effect >= 92 && Effect <= 104 ) Emissive6Vertex( v, values );
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		o.Unlit = true;
		o.Albedo = 0;
		if ( Effect <= 14 ) Emissive1Evaluate( i, o );
		else if ( Effect <= 35 ) Emissive2Evaluate( i, o );
		else if ( Effect <= 52 ) Emissive3Evaluate( i, o );
		else if ( Effect <= 74 ) Emissive4Evaluate( i, o );
		else if ( Effect <= 91 ) Emissive5Evaluate( i, o );
		else if ( Effect <= 104 ) Emissive6Evaluate( i, o );
	}
}
