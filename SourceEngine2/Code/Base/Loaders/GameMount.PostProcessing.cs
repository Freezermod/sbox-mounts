using Sandbox;
using Sandbox.Volumes;
using System;
using System.Collections.Generic;

namespace SourceEngine2.Base;

abstract partial class GameMount
{
	protected virtual bool ClampToWhite => false;

	static void CreatePostProcessVolume( GameObject world, MapLoader.ObjectEntry entity )
	{
		var global = entity.TypeName == "post_processing_entity" || entity.GetValue<bool>( "master" );
		var shape = new SceneVolume { Type = SceneVolume.VolumeTypes.Infinite };
		if ( !global )
		{
			if ( entity.GetResource<Model>( "model" ) is not { IsError: false } model ) return;
			// Compiled trigger brushes usually only have collision shapes.
			shape = new SceneVolume { Box = model.Physics is null ? model.Bounds : model.PhysicsBounds };
		}

		var exposure = entity.GetValue<bool>( "enableexposure" );
		var profile = entity.GetResource<Material>( "postprocessing" );
		if ( !exposure && profile is not { IsError: false } ) return;

		var go = Create( world, entity );
		var volume = go.AddComponent<PostProcessVolume>();
		volume.SceneVolume = shape;
		volume.Priority = global ? 0 : 1;
		volume.BlendDistance = 0;

		var tone = go.AddComponent<Tonemapping>();
		tone.CurveMaterial = profile;
		tone.AutoExposureEnabled = exposure;
		if ( !exposure ) return;

		float Exposure( string linear, string log )
		{
			float value = entity.GetValue<float>( linear );
			return value > 0 ? value : MathF.Pow( 2, entity.GetValue<float>( log ) );
		}

		var min = Exposure( "minexposure", "minlogexposure" );
		var max = Exposure( "maxexposure", "maxlogexposure" );
		tone.MinimumExposure = MathF.Min( min, max );
		tone.MaximumExposure = MathF.Max( min, max );
		tone.ExposureCompensation = entity.GetValue<float>( "exposurecompensation" );
		tone.Rate = entity.GetValue( "exposurespeedup", 1f );
	}

	internal Material CreatePostProcessMaterial( string name, IReadOnlyDictionary<string, object> profile )
	{
		if ( profile.GetValueOrDefault( "m_bHasTonemapParams" ) is false
			|| profile.GetValueOrDefault( "m_toneMapParams" ) is not IReadOnlyDictionary<string, object> curve ) return null;

		float Read( string key, float fallback ) => curve.TryGetValue( key, out var value ) ? Convert.ToSingle( value ) : fallback;
		float shoulder = Read( "m_flShoulderStrength", 0.15f );
		float linear = Read( "m_flLinearStrength", 0.5f );
		float angle = Read( "m_flLinearAngle", 0.1f );
		float toe = Read( "m_flToeStrength", 0.2f );
		float numerator = Read( "m_flToeNum", 0.02f );
		float denominator = Read( "m_flToeDenom", 0.3f );
		float white = MathF.Pow( 2, Read( "m_flWhitePoint", 4 ) );

		// Factor the filmic curve before normalizing. Nearly linear curves lose precision when subtracting the toe offset.
		var coefficients = new Vector4( shoulder * (denominator - numerator), linear * (angle * denominator - numerator), shoulder, linear );
		float toeOffset = toe * denominator;
		float scale = (white * (white * shoulder + linear) + toeOffset) / (white * (white * coefficients.x + coefficients.y));
		if ( !float.IsFinite( scale ) || denominator <= 0 || toeOffset < 0 || (toeOffset == 0 && linear <= 0) ) return null;

		var material = Material.Create( name, "shaders/source2/post_processing.shader" );
		if ( material is null ) return null;
		material.Set( "Curve", coefficients );
		material.Set( "Range", new Vector4( toeOffset, ClampToWhite ? white : float.MaxValue, scale, 2.8f * MathF.Pow( 2, Read( "m_flExposureBias", 0 ) ) ) );

		// Older profiles omit the flag and store the grading volume directly.
		if ( profile.GetValueOrDefault( "m_bHasColorCorrection" ) is false ) return material;
		var size = Convert.ToInt32( profile.GetValueOrDefault( "m_nColorCorrectionVolumeDim" ) );
		if ( size > 0 && size <= short.MaxValue && profile.GetValueOrDefault( "m_colorCorrectionVolumeData" ) is byte[] rgba
			&& rgba.LongLength == 4L * size * size * size )
		{
			var grade = Texture.CreateVolume( size, size, size ).WithData( rgba ).Finish();
			material.Set( "g_tGradingVolume", grade );
			material.Set( "GradingUvTransform", new Vector2( 1 - 1f / size, 0.5f / size ) );
		}
		return material;
	}
}
