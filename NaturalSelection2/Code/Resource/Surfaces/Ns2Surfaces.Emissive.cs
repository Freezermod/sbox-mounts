using System;

namespace NS2;

internal static partial class Ns2Surfaces
{
	const string EmissiveShader = "shaders/ns2/surfaces/emissive.shader";

	// Emissive1's effects with the field defaults its chunk was written against, where emissive.shader's differ
	static void AddEmissive1( string surfaceShader, string shader, int effect, Action<Material> setup = null ) =>
		Add( surfaceShader, EmissiveShader, effect, m => { Emissive1Defaults( m ); setup?.Invoke( m ); } );

	static void Emissive1Defaults( Material m )
	{
		m.Set( "g_vTint", new Vector4( 1f, 1f, 1f, 1f ) );
		m.Set( "g_vColor", new Vector4( 1f, 1f, 1f, 1f ) );
		m.Set( "g_vEm1Coord", new Vector4( 1f, 1f, 0f, 0f ) );
		m.Set( "g_vEm2Coord", new Vector4( 1f, 1f, 0f, 0f ) );
		m.Set( "g_vMaskCoord", new Vector4( 1f, 1f, 0f, 0f ) );
		m.Set( "g_vNormCoord", new Vector4( 1f, 1f, 0f, 0f ) );
		m.Set( "g_vNorm2Coord", new Vector4( 1f, 1f, 0f, 0f ) );
		m.Set( "g_flIntensity", 1f );
		m.Set( "g_flFadeInTime", 1f );
		m.Set( "g_flFadeOutTime", 1f );
		m.Set( "g_flFadeOutInfluence", 1f );
	}

	// Emissive2's effects with the field defaults its chunk was written against, where emissive.shader's differ
	static void AddEmissive2( string surfaceShader, string shader, int effect, Action<Material> setup = null ) =>
		Add( surfaceShader, EmissiveShader, effect, m => { Emissive2Defaults( m ); setup?.Invoke( m ); } );

	static void Emissive2Defaults( Material m )
	{
	}

	// Emissive3's effects with the field defaults its chunk was written against, where emissive.shader's differ
	static void AddEmissive3( string surfaceShader, string shader, int effect, Action<Material> setup = null ) =>
		Add( surfaceShader, EmissiveShader, effect, m => { Emissive3Defaults( m ); setup?.Invoke( m ); } );

	static void Emissive3Defaults( Material m )
	{
		m.Set( "g_vEm1Coord", new Vector4( 1f, 1f, 0f, 0f ) );
		m.Set( "g_vEm2Coord", new Vector4( 1f, 1f, 0f, 0f ) );
		m.Set( "g_vNormCoord", new Vector4( 1f, 1f, 0f, 0f ) );
		m.Set( "g_flElecAmount", 1f );
	}

	// Emissive4's effects with the field defaults its chunk was written against, where emissive.shader's differ
	static void AddEmissive4( string surfaceShader, string shader, int effect, Action<Material> setup = null ) =>
		Add( surfaceShader, EmissiveShader, effect, m => { Emissive4Defaults( m ); setup?.Invoke( m ); } );

	static void Emissive4Defaults( Material m )
	{
		m.Set( "g_flNumRows", 1f );
		m.Set( "g_flNumColumns", 2f );
	}

	// Emissive5's effects with the field defaults its chunk was written against, where emissive.shader's differ
	static void AddEmissive5( string surfaceShader, string shader, int effect, Action<Material> setup = null ) =>
		Add( surfaceShader, EmissiveShader, effect, m => { Emissive5Defaults( m ); setup?.Invoke( m ); } );

	static void Emissive5Defaults( Material m )
	{
		m.Set( "g_flElecAmount", 0.5f );
		m.Set( "g_flNumRows", 2f );
		m.Set( "g_flNumColumns", 1f );
		m.Set( "g_flEmissiveStrength", 1f );
	}

	// Emissive6's effects with the field defaults its chunk was written against, where emissive.shader's differ
	static void AddEmissive6( string surfaceShader, string shader, int effect, Action<Material> setup = null ) =>
		Add( surfaceShader, EmissiveShader, effect, m => { Emissive6Defaults( m ); setup?.Invoke( m ); } );

	static void Emissive6Defaults( Material m )
	{
	}
}
