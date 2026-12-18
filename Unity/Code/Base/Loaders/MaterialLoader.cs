namespace Unity;

internal sealed class MaterialLoader( ObjectRef asset ) : ResourceLoader<GameMount>
{
	protected override object Load() => Host.CreateMaterial( Path, new( asset.Open() ) );
}

/// <summary>Materials that use the shaders that come with Unity.</summary>
internal static class StandardMaterial
{
	static readonly string[] UnlitShaders = ["Unlit", "Particles", "GUI/", "UI/", "Sprites/", "TextMeshPro/", "LensFlare"];

	public static Material Create( GameMount mount, string path, MaterialData data )
	{
		var shader = mount.ShaderName( data.Shader );
		if ( shader == "Skybox/Cubemap" ) return CreateSky( mount, path, data );
		var material = Material.Create( path, "shaders/unity/standard.shader" );
		bool unlit = UnlitShaders.Any( s => shader.Contains( s, StringComparison.OrdinalIgnoreCase ) );
		bool additive = shader.Contains( "Additive", StringComparison.OrdinalIgnoreCase ) || data.Float( "_DstBlend" ) == 1;
		bool translucent = additive || data.RenderQueue >= 3000 || shader.StartsWith( "Legacy Shaders/Particles" ) || shader.StartsWith( "Mobile/Particles" )
			|| data.Keywords.Overlaps( ["_SURFACE_TYPE_TRANSPARENT", "_ALPHABLEND_ON", "_ALPHAPREMULTIPLY_ON"] );
		material.Set( "g_bUnlit", unlit );
		material.SetFeature( "F_TRANSLUCENT", translucent ? 1 : 0 );
		material.SetFeature( "F_ADDITIVE", additive ? 1 : 0 );
		material.SetFeature( "F_ALPHA_TEST", !translucent && data.Keywords.Contains( "_ALPHATEST_ON" ) ? 1 : 0 );
		material.SetFeature( "F_RENDER_BACKFACES", unlit || data.Float( "_Cull", 2 ) == 0 ? 1 : 0 );

		var slot = data.Textures.ContainsKey( "_BaseMap" ) ? "_BaseMap" : "_MainTex";
		material.SetTexture( mount, "g_tColor", data, slot );
		material.SetTransform( data, slot );
		var color = data.Color( "_BaseColor", data.Color( "_Color", Color.White ) );
		if ( data.Colors.TryGetValue( "_TintColor", out var tint ) ) color = (tint * 2).WithAlpha( tint.a * 2 );
		material.Set( "g_vMainColor", color.ToLinear() );
		material.Set( "g_flAlphaTestReference", data.Float( "_Cutoff", 0.5f ) );
		material.Set( "g_flMetalness", data.Float( "_Metallic" ) );
		material.Set( "g_flRoughness", 1 - data.Float( "_Smoothness", data.Float( "_Glossiness", 0.5f ) ) );

		if ( material.SetTexture( mount, "g_tNormal", data, "_BumpMap" ) )
			material.Set( "g_flNormalStrength", data.Float( "_BumpScale", 1 ) );
		if ( data.Keywords.Contains( "_EMISSION" ) )
		{
			material.SetTexture( mount, "g_tEmission", data, "_EmissionMap" );
			material.Set( "g_vEmissionColor", data.Color( "_EmissionColor", Color.Black ).ToVector() );
		}
		return material;
	}

	static Material CreateSky( GameMount mount, string path, MaterialData data )
	{
		var material = Material.Create( path, "shaders/unity/sky.shader" );
		material.SetTexture( mount, "g_tSkyTexture", data, "_Tex" );
		// A tint of middle grey leaves the sky as it is.
		var tint = data.Color( "_Tint", new( 0.5f, 0.5f, 0.5f ) ).ToLinear();
		material.Set( "g_vExposure", new Vector3( tint.x, tint.y, tint.z ) * 4.59479f * data.Float( "_Exposure", 1 ) );
		return material;
	}

	/// <summary>Returns whether the slot has a texture. Without one it's white, like in the game, as it would be black otherwise.</summary>
	public static bool SetTexture( this Material material, GameMount mount, string name, MaterialData data, string slot )
	{
		var texture = mount.LoadTexture( data.Texture( slot ) );
		material.Set( name, texture ?? Texture.White );
		return texture is not null;
	}

	public static void SetTransform( this Material material, MaterialData data, string slot )
	{
		if ( data.Textures.TryGetValue( slot, out var texture ) )
			material.Set( "g_vTexCoordTransform", new Vector4( texture.Scale.x, texture.Scale.y, texture.Offset.x, texture.Offset.y ) );
	}

	/// <summary>Colours are stored as they look in the editor. Only those that can be brighter than white are linear.</summary>
	public static Vector4 ToLinear( this Color color )
	{
		static float Linear( float c ) => c <= 0.04045f ? c / 12.92f : MathF.Pow( (c + 0.055f) / 1.055f, 2.4f );
		return new( Linear( color.r ), Linear( color.g ), Linear( color.b ), color.a );
	}

	public static Vector3 ToVector( this Color color ) => new( color.r, color.g, color.b );
}
