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
		if ( options.y < 0 ) options.y = (layers & (firstLayer | secondLayer)) != 0 ? 1 : 0;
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

	bool TryBindLit( Material material, Asset asset, SurfaceAsset saved, uint? layers )
	{
		if ( content.Resolve( asset.File, saved.Shader, UnityClass.Shader ) is not { } shader ) return false;
		var family = content.ShaderName( shader );
		if ( family is not ("Shader Graphs/Lit - Opaque No Clipping" or "Shader Graphs/Lit - Opaque with Clipping"
			or "Shader Graphs/Lit - Transparency" or "Shader Graphs/Lit With UV Sets") ) return false;

		if ( !declarations.TryGetValue( shader, out var properties ) )
		{
			try
			{
				properties = SurfaceProperties.Read( shader );
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				warn( $"Using generic surface for {family}. {error.Message}" );
			}
			declarations[shader] = properties;
		}
		if ( properties is null ) return false;

		var input = properties.Resolve( saved );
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
		if ( layers is { } mask )
		{
			litMaterials.Add( (material, mask) );
			if ( probeTexture is not null ) BindProbes( material, mask );
		}
		if ( !uvSets )
			material.Set( "g_flUnityMetallicScale", input.Floats.GetValueOrDefault( "_Metallic", 1 ) );

		if ( uvSets || input.Keywords.Contains( "_AO_ADJUSTMENTS" ) )
		{
			var map = input.Textures.GetValueOrDefault( uvSets ? "_Occlusion_Map" : "_AO_Map" );
			var strength = input.Floats.GetValueOrDefault( uvSets ? "_AO_Intensity" : "_AO_Multiplier", 1 );
			if ( strength > 0 && content.Resolve( asset.File, map.Texture, UnityClass.Texture2D ) is { } image &&
				Texture( image ).Texture is { IsError: false } texture )
			{
				BindTexture( material, "g_tUnityOcclusion", texture );
				material.Set( "g_flUnityOcclusion", Math.Clamp( strength, 0, 1 ) );
			}
		}
		return true;
	}
}
