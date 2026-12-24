using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
using UnityMount.Formats;
using UnityMount.Phasmophobia;
using NVector2 = System.Numerics.Vector2;

namespace UnityMount.Resources;

internal sealed partial class UnitySurfaces
{
	readonly Dictionary<Asset, Unity.ShaderProperties> declarations = [];

	Texture probeTexture;
	internal bool HasProbes => probeTexture is { IsError: false };
	Vector4 probeGrid;
	float probeScale = MountedPostProcessing.Limit( PhasmophobiaMount.ProbeLighting );
	Vector4 probeOptions;
	uint firstLayer, secondLayer;
	readonly List<(Material Material, uint Layers)> litMaterials = [];

	internal void SetProbes( ProbeVolume probes, Texture texture )
	{
		probeTexture = texture;
		firstLayer = probes.FirstLayer;
		secondLayer = probes.SecondLayer;
		var first = probes.FirstCell;
		probeGrid = new( first.X, first.Y, first.Z, 1 / (probes.CellSize * UnityCoordinates.UnitsPerMeter) );
		foreach ( var (material, layers) in litMaterials )
			if ( material.IsValid() ) BindProbes( material, layers );
	}

	internal void SetProbeLighting( float scale, Vector4 options )
	{
		if ( probeScale == scale && probeOptions == options ) return;
		probeOptions = options;
		probeScale = scale;
		if ( probeTexture is null ) return;
		foreach ( var (material, layers) in litMaterials )
		{
			if ( !material.IsValid() ) continue;
			material.Set( "g_flUnityProbeScale", scale );
			material.Set( "g_vUnityProbeOptions", OptionsFor( layers ) );
		}
	}

	Vector4 OptionsFor( uint layers )
	{
		// Unassigned renderers combine both masks. Warping their coordinates can
		// introduce seams across otherwise uniform surfaces.
		var options = probeOptions;
		if ( options.y < 0 ) options.y = (layers & (firstLayer | secondLayer)) != 0 ? 1 : -1;
		return options;
	}

	void BindProbes( Material material, uint layers )
	{
		// URP combines all validity layers for unassigned renderers.
		var mask = ((layers & firstLayer) != 0 ? 1 : 0) | ((layers & secondLayer) != 0 ? 2 : 0);
		material.Set( "g_flUnityProbeLayers", mask == 0 ? 3f : (float)mask );
		material.Set( "g_vUnityProbeOptions", OptionsFor( layers ) );
		material.Set( "g_tUnityProbes", probeTexture );
		material.Set( "g_vUnityProbeGrid", probeGrid );
		material.Set( "g_flUnityProbeScale", probeScale );
	}

	SurfaceAsset ResolveSurface( Asset shader, SurfaceAsset saved )
	{
		if ( !declarations.TryGetValue( shader, out var properties ) )
		{
			try
			{
				properties = SurfaceProperties.Read( shader );
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				warn( $"Using generic surface for {content.ShaderName( shader )}. {error.Message}" );
			}
			declarations[shader] = properties;
		}
		return properties?.Resolve( saved );
	}

	Material Reveal( string name, Asset file, SurfaceAsset input )
	{
		var material = Sandbox.Material.Create( name, "shaders/unity/phasmophobia_uv.shader" );
		material.SetFeature( "F_TRANSLUCENT", 1 );
		material.SetFeature( "F_DOUBLE_SIDED", 1 );
		var mask = input.Textures.GetValueOrDefault( "_MainTex" );
		if ( content.Resolve( file.File, mask.Texture, UnityClass.Texture2D ) is not { } image ||
			Texture( image ).Texture is not { IsError: false } texture ||
			!input.Colors.TryGetValue( "_UV_Color", out var color ) )
		{
			material.Set( "g_vRevealTint", Vector4.Zero );
			return material;
		}

		var light = PhasmophobiaScene.LightTint( color );
		var peak = Math.Max( 0.00001f, Math.Max( light.r, Math.Max( light.g, light.b ) ) );
		var tint = input.Colors.GetValueOrDefault( "_Color", System.Numerics.Vector4.One );
		var f = input.Floats;
		BindTexture( material, "g_tReveal", texture );
		material.Set( "g_vRevealUv", new Vector4( mask.Scale.X, mask.Scale.Y, mask.Offset.X, mask.Offset.Y ) );
		material.Set( "g_vRevealLight", new Vector4( light.r / peak, light.g / peak, light.b / peak, f.GetValueOrDefault( "_ChargeAmount" ) ) );
		material.Set( "g_vRevealTint", new Vector4( tint.X, tint.Y, tint.Z, tint.W ) );
		material.Set( "g_vRevealOptions", new Vector4( f.GetValueOrDefault( "_Use_Diffuse_Lighting_Normals" ),
			f.GetValueOrDefault( "_Two_Sided_Diffuse" ), f.GetValueOrDefault( "_Intensity", 1 ), 0 ) );
		return material;
	}

	bool TryBindLit( Material material, Asset asset, SurfaceAsset saved, uint? layers )
	{
		if ( content.Resolve( asset.File, saved.Shader, UnityClass.Shader ) is not { } shader ) return false;
		var family = content.ShaderName( shader );
		const string urp = "Universal Render Pipeline/Lit";
		const string simple = "Universal Render Pipeline/Simple Lit";
		const string opaque = "Shader Graphs/Lit - Opaque No Clipping";
		const string twoSided = opaque + " (Two Sided)";
		const string specular = opaque + " (Specular)";
		if ( family is not (urp or simple or opaque or twoSided or specular or "Shader Graphs/Lit - Opaque with Clipping"
			or "Shader Graphs/Lit - Transparency" or "Shader Graphs/Lit With UV Sets") ) return false;

		var input = ResolveSurface( shader, saved );
		if ( input is null ) return false;
		var pipeline = family is urp or simple;
		if ( pipeline )
		{
			// Unity can keep textures assigned after disabling their shader keywords.
			if ( !input.Keywords.Contains( "_NORMALMAP" ) ) input.Textures.Remove( "_BumpMap" );
			if ( !input.Keywords.Contains( "_METALLICSPECGLOSSMAP" ) ) input.Textures.Remove( "_MetallicGlossMap" );
			if ( !input.Keywords.Contains( "_METALLICSPECGLOSSMAP" ) && !input.Keywords.Contains( "_SPECGLOSSMAP" ) )
				input.Textures.Remove( "_SpecGlossMap" );
		}
		var uvSets = family == "Shader Graphs/Lit With UV Sets";
		var albedo = uvSets ? "_Base_Map" : "_BaseMap";
		var binding = input.Textures.GetValueOrDefault( albedo, new( default, NVector2.One, default ) );
		if ( !uvSets && input.Colors.TryGetValue( "_Tiling", out var tile ) )
			binding = binding with { Scale = new( tile.X, tile.Y ) };
		input.Textures[albedo] = binding;

		// The transparency graph has a separate alpha multiplier and clip threshold.
		if ( family == "Shader Graphs/Lit - Transparency" )
		{
			var tint = input.Colors["_BaseColor"];
			tint.W *= input.Floats.GetValueOrDefault( "_Alpha_mult", 1 );
			input.Colors["_BaseColor"] = tint;
			input.Floats["_Cutoff"] = input.Floats.GetValueOrDefault( "_Alpha_Clip_Threshold" );
		}

		material.SetFeature( "F_UNITY_LIT", 1 );
		BindSurface( material, asset, input );
		// These graphs shade both sides with the mesh normal. Neither
		// fragment program consumes SV_IsFrontFace.
		if ( family is "Shader Graphs/Lit - Opaque with Clipping" or "Shader Graphs/Lit - Transparency" )
			material.Set( "g_flUnityKeepNormals", 1f );
		if ( family == simple || input.Keywords.Contains( "_ENVIRONMENTREFLECTIONS_OFF" ) )
			material.Set( "g_flUnityReflections", 0f );
		if ( input.Keywords.Contains( "_RECEIVE_SHADOWS_OFF" ) || input.Floats.GetValueOrDefault( "_ReceiveShadows", 1 ) == 0 )
			material.Set( "g_flUnityReceiveShadows", 0f );

		// Without alpha clipping the graph's ShadowCaster pass writes solid depth
		// even though the colour pass blends. s&box skips translucent casters.
		if ( material.GetFeature( "F_TRANSLUCENT" ) != 0 && material.GetFeature( "F_ALPHA_TEST" ) == 0 &&
			input.Floats.GetValueOrDefault( "_CastShadows" ) == 1 && !saved.DisabledPasses.Contains( "ShadowCaster" ) )
			transparentCasters.Add( material );
		if ( family == twoSided ) material.SetFeature( "F_DOUBLE_SIDED", 1 );
		if ( family == specular ) material.Set( "g_flUnitySpecularScale", input.Floats.GetValueOrDefault( "_Specular", 1 ) );
		if ( layers is { } mask )
		{
			litMaterials.Add( (material, mask) );
			if ( probeTexture is not null ) BindProbes( material, mask );
		}
		if ( uvSets && input.Floats.GetValueOrDefault( "_POM_Amplitude" ) is > 0 and var centimeters &&
			content.Resolve( asset.File, input.Textures.GetValueOrDefault( "_Height_Map" ).Texture, UnityClass.Texture2D ) is { } height &&
			Texture( height ).Texture is { IsError: false } relief )
		{
			BindTexture( material, "g_tUnityHeight", relief );
			// Shader Graph reports height in centimetres.
			var depth = centimeters * UnityCoordinates.UnitsPerMeter / 100;
			reliefMaterials.Add( (material, depth) );
			material.Set( "g_flUnityHeight", depth * reliefScale );
		}
		if ( pipeline )
		{
			var keywords = input.Keywords;
			var spec = keywords.Contains( "_SPECULAR_COLOR" ) || keywords.Contains( "_SPECULAR_SETUP" );
			if ( (spec || family == simple) && material.GetVector4( "g_flUnityPbrMode" ).x == 0 )
			{
				var color = spec ? input.Colors.GetValueOrDefault( "_SpecColor" ) : default;
				var linear = PhasmophobiaScene.LightTint( color );
				material.Set( "g_flUnityPbrMode", 5f );
				material.Set( "g_vUnitySpecular", new Vector4( linear.r, linear.g, linear.b, 1 ) );
				if ( family == simple ) material.Set( "g_flUnityRoughness", 1 - color.W );
			}
			if ( keywords.Contains( "_GLOSSINESS_FROM_BASE_ALPHA" ) || keywords.Contains( "_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A" ) )
				material.Set( "g_flUnityBaseGloss", family == simple ? 1f : input.Floats.GetValueOrDefault( "_Smoothness", 1 ) );
			if ( keywords.Contains( "_SPECULARHIGHLIGHTS_OFF" ) ) material.Set( "g_flUnityHighlights", 0f );
		}
		else if ( !uvSets )
			material.Set( "g_flUnityMetallicScale", input.Floats.GetValueOrDefault( "_Metallic", 1 ) );

		if ( uvSets || input.Keywords.Contains( pipeline ? "_OCCLUSIONMAP" : "_AO_ADJUSTMENTS" ) )
		{
			var map = input.Textures.GetValueOrDefault( pipeline ? "_OcclusionMap" : uvSets ? "_Occlusion_Map" : "_AO_Map" );
			var strength = input.Floats.GetValueOrDefault( pipeline ? "_OcclusionStrength" : uvSets ? "_AO_Intensity" : "_AO_Multiplier", 1 );
			if ( family == "Shader Graphs/Lit - Transparency" )
			{
				// The graph uses a multiplier even without an assigned map.
				material.Set( "g_flUnityAoMultiplier", Math.Max( 0, strength ) );
				strength = 1;
			}
			if ( strength > 0 && content.Resolve( asset.File, map.Texture, UnityClass.Texture2D ) is { } image &&
				Texture( image ).Texture is { IsError: false } texture )
			{
				BindTexture( material, "g_tUnityOcclusion", texture );
				if ( pipeline ) material.Set( "g_flUnityAoGreen", 1f );
				material.Set( "g_flUnityOcclusion", Math.Clamp( strength, 0, 1 ) );
			}
		}
		return true;
	}
}
