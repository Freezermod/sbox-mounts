using System;
using System.Globalization;

namespace Source1;

/// <summary>
/// Source's env_tonemap_controller at runtime. The loader applies logic_auto inputs up front;
/// this takes the ones fired later by triggers and relays (Portal 2 raises its exposure cap this way).
/// </summary>
public sealed class MapTonemapController : Component, IMapInput
{
	[Property] public List<Tonemapping> Tonemappers { get; set; } = [];
	[Property] public List<Bloom> Blooms { get; set; } = [];

	const float DefaultMinimum = 0.5f, DefaultMaximum = 2;

	public void SetAutoExposureMin( float value )
	{
		if ( value <= 0 ) value = DefaultMinimum;
		foreach ( var tonemapping in Tonemappers.Where( x => x.IsValid() ) )
		{
			tonemapping.MinimumExposure = value;
			tonemapping.MaximumExposure = Math.Max( value, tonemapping.MaximumExposure );
		}
	}

	public void SetAutoExposureMax( float value )
	{
		if ( value <= 0 ) value = DefaultMaximum;
		foreach ( var tonemapping in Tonemappers.Where( x => x.IsValid() ) )
			tonemapping.MaximumExposure = Math.Max( tonemapping.MinimumExposure, value );
	}

	public void UseDefaultAutoExposure()
	{
		foreach ( var tonemapping in Tonemappers.Where( x => x.IsValid() ) )
		{
			tonemapping.MinimumExposure = DefaultMinimum;
			tonemapping.MaximumExposure = DefaultMaximum;
		}
	}

	public void SetTonemapRate( float value )
	{
		foreach ( var tonemapping in Tonemappers.Where( x => x.IsValid() ) )
			tonemapping.Rate = Math.Max( 0, value );
	}

	public void SetBloomScale( float value )
	{
		foreach ( var bloom in Blooms.Where( x => x.IsValid() ) )
			bloom.Strength = Math.Max( 0, value );
	}

	Doo.Block IMapInput.BuildInput( string input, string parameter, bool hasUser )
	{
		var method = input.ToLowerInvariant() switch
		{
			"setautoexposuremin" => nameof( SetAutoExposureMin ),
			"setautoexposuremax" => nameof( SetAutoExposureMax ),
			"settonemaprate" => nameof( SetTonemapRate ),
			"setbloomscale" => nameof( SetBloomScale ),
			"usedefaultautoexposure" => nameof( UseDefaultAutoExposure ),
			"usedefaultbloomscale" => nameof( SetBloomScale ),
			_ => null
		};
		if ( method is null ) return null;
		if ( method == nameof( UseDefaultAutoExposure ) ) return this.Call( method );
		float value = 1;
		if ( !input.Equals( "usedefaultbloomscale", StringComparison.OrdinalIgnoreCase )
			&& (!float.TryParse( parameter, NumberStyles.Float, CultureInfo.InvariantCulture, out value ) || !float.IsFinite( value )) ) return null;
		return this.Call( method, new Doo.LiteralExpression { LiteralValue = value } );
	}
}
