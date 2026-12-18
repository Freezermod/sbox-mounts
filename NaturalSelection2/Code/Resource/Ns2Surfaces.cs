using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace NS2;

/// <summary>
/// Which shader draws a Spark <c>.surface_shader</c>. Most share a few NS2 surfaces (shaders/ns2/surfaces), told apart by
/// their <c>Effect</c>, a specialization constant: one compiled shader for many ported surface shaders.
/// Spark surface shaders without a binding are drawn as <c>shaders/model</c>.
/// </summary>
internal static partial class Ns2Surfaces
{
	/// <param name="Shader">The .shader that draws it</param>
	/// <param name="Effect">Its Effect in that shader (Material.Set "g_nEffect")</param>
	/// <param name="Setup">Its defaults: every texture field it reads (an unset texture field reads the error texture),
	/// its features and its values that differ from the field's own default</param>
	internal readonly record struct Binding( string Shader, int Effect, Action<Material> Setup );

	static readonly Dictionary<string, Binding> bindings = new( StringComparer.OrdinalIgnoreCase );

	static Ns2Surfaces()
	{
		RegisterLit1();
		RegisterLit2();
		RegisterLit3();
		RegisterLit4();
		RegisterLit5();
		RegisterLit6();
		RegisterEmissive1();
		RegisterEmissive2();
		RegisterEmissive3();
		RegisterEmissive4();
		RegisterEmissive5();
		RegisterEmissive6();
		RegisterTranslucent();
		RegisterGui();
	}

	static partial void RegisterLit1();
	static partial void RegisterLit2();
	static partial void RegisterLit3();
	static partial void RegisterLit4();
	static partial void RegisterLit5();
	static partial void RegisterLit6();
	static partial void RegisterEmissive1();
	static partial void RegisterEmissive2();
	static partial void RegisterEmissive3();
	static partial void RegisterEmissive4();
	static partial void RegisterEmissive5();
	static partial void RegisterEmissive6();
	static partial void RegisterTranslucent();
	static partial void RegisterGui();

	/// <summary>
	/// Binds the Spark surface shader <paramref name="surfaceShader"/> (its path below ns2/ without the extension,
	/// as <c>shaders/model</c> or <c>cinematics/vfx_materials/storm</c>) to <paramref name="effect"/> of <paramref name="shader"/>.
	/// </summary>
	static void Add( string surfaceShader, string shader, int effect, Action<Material> setup = null )
	{
		if ( !bindings.TryAdd( Key( surfaceShader ), new Binding( shader, effect, setup ) ) )
			throw new InvalidOperationException( $"NS2 surface shader '{surfaceShader}' is bound twice." );
	}

	/// <summary>The key of a material's <c>shader</c> value (<c>shaders/Model.surface_shader</c>): shaders/model.</summary>
	internal static string Key( string surfaceShader )
	{
		var key = surfaceShader.Replace( '\\', '/' ).ToLowerInvariant();
		if ( key.EndsWith( ".surface_shader", StringComparison.Ordinal ) ) key = key[..^".surface_shader".Length];
		if ( key.StartsWith( "ns2/", StringComparison.Ordinal ) ) key = key["ns2/".Length..];
		return key;
	}

	internal static bool TryGet( string surfaceShader, out Binding binding )
	{
		binding = default;
		return !string.IsNullOrEmpty( surfaceShader ) && bindings.TryGetValue( Key( surfaceShader ), out binding );
	}

	/// <summary>A material of <paramref name="binding"/> named <paramref name="name"/>, with its effect and defaults set.</summary>
	internal static Material Create( string name, Binding binding )
	{
		var material = Material.Create( name, binding.Shader, anonymous: false )
			?? throw new InvalidOperationException( $"Could not create NS2 material '{name}' using {binding.Shader}." );
		material.Set( "g_nEffect", binding.Effect );
		binding.Setup?.Invoke( material );
		return material;
	}

	static readonly ConcurrentDictionary<Color32, Texture> solids = new();

	/// <summary>A 1x1 texture of the raw texel (r, g, b, a) in 0..1: the value a field reads where nothing sets it.</summary>
	internal static Texture Solid( float r, float g, float b, float a = 1 )
	{
		var texel = new Color32( (byte)MathF.Round( r * 255 ), (byte)MathF.Round( g * 255 ), (byte)MathF.Round( b * 255 ), (byte)MathF.Round( a * 255 ) );
		return solids.GetOrAdd( texel, t => Texture.Create( 1, 1, ImageFormat.RGBA8888 )
			.WithData( new byte[] { t.r, t.g, t.b, t.a } )
			.WithStaticUsage()
			.Finish() );
	}

	internal static Texture White => Solid( 1, 1, 1, 1 );
	internal static Texture Black => Solid( 0, 0, 0, 1 );
	internal static Texture Clear => Solid( 0, 0, 0, 0 );
	internal static Texture FlatNormal => Solid( 0.5f, 0.5f, 1, 1 );

	/// <summary>Sets each texture field in <paramref name="textures"/> (g_t name, texture) on <paramref name="material"/>.</summary>
	internal static void Textures( Material material, params (string Name, Texture Texture)[] textures )
	{
		foreach ( var (name, texture) in textures )
			material.Set( name, texture );
	}
}
