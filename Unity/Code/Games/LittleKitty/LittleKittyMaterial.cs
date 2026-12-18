namespace Unity.LittleKitty;

/// <summary>Fills in s&amp;box materials from the game's own shaders.</summary>
internal static class LittleKittyMaterial
{
	public static Material Create( GameMount mount, string path, MaterialData data )
	{
		bool Has( string keyword ) => data.Keywords.Contains( keyword );
		bool sways = Has( "S_FOLIAGE" ) && data.Float( "_ShakeDisplacement", 1 ) != 0;
		var material = Material.Create( path, sways ? "shaders/unity/littlekitty_foliage.shader" : "shaders/unity/littlekitty.shader" );
		void Float( string name, string property, float fallback ) => material.Set( name, data.Float( property, fallback ) );
		void Color( string name, string property ) => material.Set( name, data.Color( property, global::Color.White ).ToVector() );
		Vector3 Linear( string property, Color fallback )
		{
			var color = data.Color( property, fallback ).ToLinear();
			return new( color.x, color.y, color.z );
		}

		bool eyes = Has( "S_EYES" );
		bool translucent = Has( "_ALPHABLEND_ON" ) || Has( "_ALPHAPREMULTIPLY_ON" );
		material.SetFeature( "F_TRANSLUCENT", translucent ? 1 : 0 );
		material.SetFeature( "F_ALPHA_TEST", !translucent && Has( "_ALPHATEST_ON" ) ? 1 : 0 );
		material.SetFeature( "F_RENDER_BACKFACES", data.Float( "_Cull", 2 ) == 0 ? 1 : 0 );
		material.Set( "g_bTriplanar", Has( "S_UV_TRIPLANAR" ) );
		material.Set( "g_bEyes", eyes );

		material.SetTexture( mount, "g_tColor", data, "_MainTex" );
		material.SetTransform( data, "_MainTex" );
		var tint = data.Color( "_InstanceTint", global::Color.White );
		material.Set( "g_vMainColor", data.Color( "_MainColor", global::Color.White ).ToVector() * tint.ToVector() );
		Color( "g_vHighlightColor", "_HighlightColor" );
		Color( "g_vShadowColor", "_SelfShadowRealTimeShadowColor" );
		Float( "g_flShadowIntensity", "_SelfShadowRealtimeShadowIntensity", 0.8f );
		Float( "g_flSaturation", "_Saturation", 1 );
		Float( "g_flOpacity", "_OpacityScale", 0.5f );
		material.Set( "g_bFadeHighlights", Has( "_ALPHABLEND_ON" ) );
		// Leaves are the only ones without an outline.
		material.Set( "g_bOutline", data.Float( "_AngleCutoff" ) <= 0 );
		Float( "g_flAlphaTestReference", "_Cutoff", 0.5f );
		Float( "g_flTriplanarScale", "_TriplanarScale", 0.15f );

		if ( Has( "S_OVERLAY" ) && material.SetTexture( mount, "g_tOverlay", data, "_OverlayTex" ) )
		{
			Float( "g_flOverlayAmount", "_OverlayTexValue", 1 );
			Float( "g_flOverlayScale", "_OverlayTexScale", 0.15f );
			Float( "g_flOverlayScroll", "_OverlayTexScrollSpeed", 0 );
		}
		if ( Has( "S_SPECULAR" ) )
		{
			Color( "g_vGlossColor", "_GlossColor" );
			Float( "g_flGlossIntensity", "_GlossIntensity", 1 );
			Float( "g_flGlossiness", "_Glossiness", 0.6f );
			Float( "g_flGlossSoftness", "_GlossSoftness", 0 );
			material.SetTexture( mount, "g_tGlossMask", data, Has( "S_GLOSSTEXTURE" ) ? "_MaskGloss" : "" );
		}
		if ( Has( "S_SPECULAR_CUBE_MAP" ) )
		{
			material.Set( "g_flReflection", data.Float( "_ReflectionIntensity", 1 ) * Math.Max( 1 - 1.045f * data.Float( "_RefMetallic" ), 0 ) );
			Float( "g_flReflectionRoughness", "_ReflectionRoughtness", 0 );
			material.SetTexture( mount, "g_tReflectionMask", data, "_MaskReflection" );
		}
		if ( Has( "S_RIMLIGHT" ) )
		{
			Color( "g_vRimColor", "_RimLightColor" );
			Float( "g_flRimUnfill", "_RimLightUnfill", 1.5f );
			Float( "g_flRimSoftness", "_RimLightSoftness", 1 );
		}
		if ( Has( "S_EMISSION" ) )
		{
			material.SetTexture( mount, "g_tEmission", data, "_EmissionMap" );
			material.Set( "g_vEmissionColor", Linear( "_EmissionColor", global::Color.Black ) );
		}
		if ( Has( "S_NORMALMAP" ) && material.SetTexture( mount, "g_tNormal", data, "_NormalMap" ) )
			Float( "g_flNormalStrength", "_NormalMapIntensity", 1 );
		if ( sways )
		{
			Float( "g_flShakeDisplacement", "_ShakeDisplacement", 1 );
			Float( "g_flShakeTime", "_ShakeTime", 0.5f );
		}

		if ( eyes )
		{
			var sclera = data.Color( "_ScleraPosition", default );
			var pupil = data.Color( "_PupilPosition", default );
			material.Set( "g_vSclera", new Vector4( sclera.r, sclera.g, data.Float( "_ScleraRadius", 0.25f ), data.Float( "_ScleraSqueeze" ) ) );
			material.Set( "g_vIris", new Vector4( pupil.r, pupil.g, data.Float( "_IrisRadius", 0.5f ), data.Float( "_IrisSqueeze" ) ) );
			Float( "g_flScleraAngle", "_ScleraAngle", 0 );
			Float( "g_flIrisAngle", "_IrisAngle", 0 );
			Float( "g_flPupilRadius", "_PupilRadius", 0.4f );
			material.Set( "g_vEyelids", new Vector4( data.Float( "_EyelidBias" ), data.Float( "_EyelidOpen", 0.8f ),
				data.Float( "_ThirdEyelidBias", -1 ), data.Float( "_ThirdEyelidOpen", 1 ) ) );
			material.Set( "g_vBackgroundColor", Linear( "_BackgroundColor", global::Color.White ) );
			material.Set( "g_vScleraColor", Linear( "_ScleraColor", global::Color.White ) );
			material.Set( "g_vIrisColor", Linear( "_IrisColor", global::Color.White ) );
			material.Set( "g_vPupilColor", Linear( "_PupilColor", global::Color.Black ) );
			material.Set( "g_vEyelidColor", Linear( "_EyelidColor", global::Color.Black ) );
			material.Set( "g_vInnerEyelidColor", data.Color( "_ThirdEyelidColor", default ).ToLinear() );
		}
		return material;
	}

	public static Material CreateWater( GameMount mount, string path, MaterialData data )
	{
		var material = Material.Create( path, "shaders/unity/standard.shader" );
		material.Set( "g_bWater", true );
		material.SetFeature( "F_TRANSLUCENT", 1 );
		material.SetFeature( "F_RENDER_BACKFACES", 1 );
		material.Set( "g_vMainColor", data.Color( "_Color", Color.White ).ToLinear() );
		material.Set( "g_vDepthColor", data.Color( "_DepthColor", Color.Black ).ToLinear() );
		material.Set( "g_flRoughness", 0.05f );
		if ( material.SetTexture( mount, "g_tNormal", data, "_NormalMapA" ) ) material.Set( "g_flNormalStrength", 0.3f );
		return material;
	}
}
