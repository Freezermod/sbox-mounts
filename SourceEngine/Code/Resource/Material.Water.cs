using System;

namespace Source1;

internal sealed partial class SourceMaterialBuilder
{
	private Material CreateWater( VmtParameters parameters, TextureTransforms transforms, MaterialAlpha alpha, TextureAnimation? animation, string resourceName )
	{
		var material = CreateShaderMaterial( "shaders/source1/water.shader", resourceName, translucent: true );
		material.SetFeature( "F_RENDER_BACKFACES", parameters.Boolean( "$nocull" ) ? 1 : 0 );
		var aboveWater = parameters.Boolean( "$abovewater", true );
		var normal = parameters.String( "$normalmap" );
		SurfaceTexture normalTexture = null;
		if ( !string.IsNullOrWhiteSpace( normal ) )
		{
			normalTexture = LoadSurfaceTexture( normal, parameters.Integer( "$bumpframe" ), animation );
			normalTexture.Bind( material, "g_tNormal" );
			normalTexture.BindFrames( material, "g_tNormal" );
		}

		(animation ?? new TextureAnimation( 0 )).Bind( material, normalTexture );
		Bind( "$normalmap2", "$bumpframe2", "g_tNormal2", "g_flSourceHasNormal2" );
		Bind( "$refracttinttexture", "$refracttinttextureframe", "g_tSourceTint", "g_flSourceHasTint" );
		// SHADER_PARAM texture defaults are tool hints. CShaderSystem leaves absent textures undefined.
		var environment = parameters.String( "$envmap" );
		var sceneReflection = environment?.Equals( "env_cubemap", StringComparison.OrdinalIgnoreCase ) == true;
		if ( !string.IsNullOrWhiteSpace( environment ) && !sceneReflection )
		{
			LoadEnvironmentTexture( environment, parameters.Integer( "$envmapframe" ) ).Bind( material, "g_tSourceEnvCube" );
			material.Set( "g_flSourceHasEnvCube", true );
		}
		var needsReflectionProbe = aboveWater && string.IsNullOrWhiteSpace( environment )
			&& !string.IsNullOrWhiteSpace( parameters.String( "$reflecttexture" ) );
		material.Set( "g_flSourceSceneReflection", sceneReflection || needsReflectionProbe );
		SetColor( "g_vSourceRefractTint", parameters.Vector( "$refracttint", Vector3.One ) );
		SetColor( "g_vSourceReflectTint", parameters.Vector( "$reflecttint", Vector3.One ) );
		// DrawCheapWater uploads REFLECTTINT without gamma conversion (unlike the expensive pass).
		material.Set( "g_vSourceCheapReflectTint", parameters.Vector( "$reflecttint", Vector3.One ) );
		SetColor( "g_vSourceFogColor", parameters.Vector( "$fogcolor", new Vector3( 1, 0, 0 ) ) );
		material.Set( "g_flSourceRefractAmount", parameters.Float( "$refractamount", 0.0f ) );
		material.Set( "g_flSourceReflectAmount", parameters.Float( "$reflectamount", 0 ) );
		alpha.Bind( material );
		material.Set( "g_flSourceFogStart", parameters.Float( "$fogstart" ) );
		material.Set( "g_flSourceFogEnd", parameters.Float( "$fogend" ) );
		material.Set( "g_flSourceBlur", parameters.Float( "$bluramount" ) );
		material.Set( "g_flSourceFresnel", !parameters.Boolean( "$nofresnel" ) );
		material.Set( "g_flSourceAboveWater", aboveWater );
		material.Set( "g_flSourceCheapWater", parameters.Boolean( "$forcecheap" ) );
		material.Set( "g_vSourceCheapWaterDistances", new Vector2( parameters.Float( "$cheapwaterstartdistance", 500 ), parameters.Float( "$cheapwaterenddistance", 1000 ) ) );
		material.Set( "g_flSourceWaterBlend", parameters.Float( "$reflectblendfactor", 1 ) );
		material.Set( "g_flSourceBlurRefract", parameters.Boolean( "$blurrefract" ) );
		foreach ( var key in new[] { "$flowmap", "$basetexture", "$lightmapwaterfog" } )
			if ( parameters.Contains( key ) )
				Log.Trace( $"{FullPath}: water {key} is not represented; rendering normal-map water without that input." );

		transforms.Get( transforms.Contains( "$bumptransform" ) ? "$bumptransform" : "$normalmaptransform" ).Bind( material, "Normal" );
		var scroll1 = parameters.Pair( "$scroll1", Vector2.Zero );
		var scroll2 = parameters.Pair( "$scroll2", Vector2.Zero );
		material.Set( "g_flSourceWaterMultiTexture", scroll1.x != 0 && !parameters.Contains( "$basetexture" ) && !parameters.Contains( "$flowmap" ) );
		material.Set( "g_vSourceNormalLayerScroll", new Vector4( scroll1.x, scroll1.y, scroll2.x, scroll2.y ) );
		return material;
		void Bind( string key, string frameKey, string input, string enabled )
		{
			var path = parameters.String( key );
			if ( string.IsNullOrWhiteSpace( path ) )
				return;
			LoadSurfaceTexture( path, parameters.Integer( frameKey ) ).Bind( material, input );
			material.Set( enabled, true );
		}

		void SetColor( string input, Vector3 color )
		{
			material.Set( input, new Vector3( Linear( color.x ), Linear( color.y ), Linear( color.z ) ) );
		}

		static float Linear( float value ) => value > 1 ? value : value >= 0.95f ? 1 : MathF.Pow( MathF.Round( Math.Max( value, 0 ) * 255 ) / 255, 2.2f );
	}
}
