using System;

namespace NS2;

internal static partial class Ns2Surfaces
{
	const string LitShader = "shaders/ns2/surfaces/lit.shader";

	// Lit1's effects with the field defaults its chunk was written against, where lit.shader's differ
	static void AddLit1( string surfaceShader, string shader, int effect, Action<Material> setup = null ) =>
		Add( surfaceShader, LitShader, effect, m => { Lit1Defaults( m ); setup?.Invoke( m ); } );

	static void Lit1Defaults( Material m )
	{
		m.Set( "g_flEmissiveStrength", 1f );
	}

	// Lit2's effects with the field defaults its chunk was written against, where lit.shader's differ
	static void AddLit2( string surfaceShader, string shader, int effect, Action<Material> setup = null ) =>
		Add( surfaceShader, LitShader, effect, m => { Lit2Defaults( m ); setup?.Invoke( m ); } );

	static void Lit2Defaults( Material m )
	{
		m.Set( "g_flWaveIntensity", 0.05f );
	}

	// Lit3's effects with the field defaults its chunk was written against, where lit.shader's differ
	static void AddLit3( string surfaceShader, string shader, int effect, Action<Material> setup = null ) =>
		Add( surfaceShader, LitShader, effect, m => { Lit3Defaults( m ); setup?.Invoke( m ); } );

	static void Lit3Defaults( Material m )
	{
		m.Set( "g_flWaveIntensity", 0.02f );
		m.Set( "g_flNumRows", 1f );
		m.Set( "g_flNumColumns", 1f );
	}

	// Lit4's effects with the field defaults its chunk was written against, where lit.shader's differ
	static void AddLit4( string surfaceShader, string shader, int effect, Action<Material> setup = null ) =>
		Add( surfaceShader, LitShader, effect, m => { Lit4Defaults( m ); setup?.Invoke( m ); } );

	static void Lit4Defaults( Material m )
	{
		m.Set( "g_flNumRows", 1f );
		m.Set( "g_flNumColumns", 1f );
	}

	// Lit5's effects with the field defaults its chunk was written against, where lit.shader's differ
	static void AddLit5( string surfaceShader, string shader, int effect, Action<Material> setup = null ) =>
		Add( surfaceShader, LitShader, effect, m => { Lit5Defaults( m ); setup?.Invoke( m ); } );

	static void Lit5Defaults( Material m )
	{
		m.Set( "g_flNumRows", 4f );
		m.Set( "g_flNumColumns", 4f );
	}

	// Lit6's effects with the field defaults its chunk was written against, where lit.shader's differ
	static void AddLit6( string surfaceShader, string shader, int effect, Action<Material> setup = null ) =>
		Add( surfaceShader, LitShader, effect, m => { Lit6Defaults( m ); setup?.Invoke( m ); } );

	static void Lit6Defaults( Material m )
	{
		m.Set( "g_flNumRows", 1f );
		m.Set( "g_flNumColumns", 3f );
	}
}
