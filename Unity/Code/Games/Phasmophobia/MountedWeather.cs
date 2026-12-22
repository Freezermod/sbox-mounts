using Sandbox;
using System;
using System.Collections.Generic;
using UnityMount.Formats;
using UnityMount.Resources;
using NVector4 = System.Numerics.Vector4;

namespace UnityMount.Phasmophobia;

// Presentation only. Leave event scripts, precipitation emitters and audio alone.
public sealed class MountedWeather : Component, Component.ExecuteInEditor
{
	[ConVar( "phasmophobia_weather", Help = "Sky and lighting profile: default, dark_night, foggy, rain, heavy_rain, snow, wind, sunrise, blood_moon." )]
	public static string Weather { get; set; } = "default";

	[ConVar( "phasmophobia_weather_probes", Help = "Apply relative baked probe intensity changes from map weather settings." )]
	public static bool WeatherProbes { get; set; } = true;

	internal float ProbeScale { get; private set; } = 1;
	[Property] public int Map { get; set; }
	[Property] public PhasmophobiaSky Sky { get; set; }
	[Property] public AmbientLight Ambient { get; set; }
	[Property] public DirectionalLight KeyLight { get; set; }

	readonly List<(VolumetricFogVolume Fog, Color Tint, float Strength)> volumes = [];
	string applied;
	Material lastSky;
	Color originalAmbient, originalLight;
	float originalIntensity;
	Rotation originalRotation;
	bool captured;

	protected override void OnUpdate()
	{
		if ( Application.IsHeadless || !Sky.IsValid() || !Ambient.IsValid() || !KeyLight.IsValid() ||
			Sky.SkyMaterial is not { IsError: false } material || (applied == Weather && lastSky == material) ) return;
		if ( Sandbox.Mounting.Directory.Get( "phasmophobia" ) is not PhasmophobiaMount mount ||
			mount.SkyFor( Map )?.Profiles is not { } profiles ) return;

		if ( !captured )
		{
			originalAmbient = Ambient.Color;
			originalLight = KeyLight.LightColor;
			originalIntensity = KeyLight.Intensity;
			originalRotation = KeyLight.LocalRotation;
			foreach ( var fog in GameObject.GetComponentsInChildren<VolumetricFogVolume>( true ) )
				volumes.Add( (fog, fog.Color, fog.Strength) );
			captured = true;
		}

		lastSky = material;
		applied = Weather;
		var name = Weather?.Trim() ?? "default";
		if ( profiles.TryGetValue( name, out var profile ) )
			Apply( material, profile, profiles.GetValueOrDefault( "dark_night" ) );
		else
		{
			if ( !name.Equals( "default", StringComparison.OrdinalIgnoreCase ) )
				Log.Warning( $"Weather '{name}' unavailable. Using default. Available profiles: {string.Join( ", ", profiles.Keys )}" );
			Restore();
		}
	}

	protected override void OnDisabled()
	{
		if ( captured ) Restore();
		volumes.Clear();
		captured = false;
		lastSky = null;
		applied = null;
	}

	void Restore()
	{
		ProbeScale = 1;
		if ( Ambient.IsValid() ) Ambient.Color = originalAmbient;
		if ( KeyLight.IsValid() )
		{
			KeyLight.LightColor = originalLight;
			KeyLight.Intensity = originalIntensity;
			KeyLight.LocalRotation = originalRotation;
		}
		if ( Sky.IsValid() && lastSky.IsValid() )
		{
			lastSky.Set( "g_vWeather", Vector4.Zero );
			lastSky.Set( "g_vMoonDirection", new Vector4( Sky.Moon, 0 ) );
			lastSky.Set( "g_vSkyAmbient", new Vector4( Sky.Ambient, 1 ) );
		}
		foreach ( var (fog, tint, strength) in volumes )
		{
			if ( !fog.IsValid() ) continue;
			fog.Color = tint;
			fog.Strength = strength;
		}
	}

	static Vector3 Rgb( NVector4 c ) => new( c.X, c.Y, c.Z );
	static Color Tint( Vector3 c ) => new( c.x, c.y, c.z );

	void Apply( Material material, UnityWeather profile, UnityWeather baseline )
	{
		var sun = profile.Scalar( "sunTextureIntensity" );
		var moon = profile.Scalar( "moonTextureIntensity" );
		var source = Sky.Moon;
		ProbeScale = profile.ProbeScale;
		if ( profile.LightAngles is { } angles )
		{
			var rotation = UnityCoordinates.Euler( angles );
			var forward = System.Numerics.Vector3.Transform( System.Numerics.Vector3.UnitZ, rotation );
			source = -UnityCoordinates.Direction( forward );
		}
		else if ( sun > moon )
		{
			// Approximate the solar arc from the profile clock and the scene's
			// moon axis until the calendar-based Azure transform is available.
			var angle = (profile.Hour - 6) * MathF.PI / 12;
			var east = source.z > 0.999f ? Vector3.Forward : new Vector3( -source.x, -source.y, 0 ).Normal;
			source = east * MathF.Cos( angle ) + Vector3.Up * MathF.Sin( angle );
		}
		var light = Rgb( profile.Color( "color" ) );
		var peak = Math.Max( 0.001f, Math.Max( light.x, Math.Max( light.y, light.z ) ) );
		// Match the existing directional light units while retaining the
		// relative RGB energy of the Unity light across profiles.
		KeyLight.LocalRotation = Rotation.LookAt( -source );
		KeyLight.LightColor = Tint( light / peak );
		var reference = baseline?.Color( "color" ) ?? NVector4.One;
		var referencePeak = Math.Max( reference.X, Math.Max( reference.Y, reference.Z ) );
		var referenceEnergy = (baseline?.Scalar( "intensity" ) ?? 1) * referencePeak;
		KeyLight.Intensity = referenceEnergy > 0
			? originalIntensity * profile.Scalar( "intensity" ) * peak / referenceEnergy
			: originalIntensity;

		var scatter = Rgb( profile.Color( "rayleighColor" ) ) * profile.Scalar( "rayleigh" );
		var haze = Rgb( profile.Color( "mieColor" ) ) * profile.Scalar( "mie" );
		var ambient = Rgb( profile.Color( "environmentAmbientColor" ) );
		var horizon = Rgb( profile.Fog ) + Rgb( profile.Color( "environmentEquatorColor" ) ) * 2 + haze * 0.03f;
		var zenith = ambient * 0.5f + scatter * 0.035f;
		Ambient.Color = Tint( ambient + zenith * (0.15f * profile.Scalar( "environmentIntensity" )) );

		material.Set( "g_vWeather", new Vector4( 1, sun, moon, profile.Scalar( "starsIntensity" ) ) );
		material.Set( "g_vWeatherLight", new Vector4( light / peak, profile.Scalar( "milkyWayIntensity" ) ) );
		material.Set( "g_vMoonDirection", new Vector4( source, 0 ) );
		material.Set( "g_vSkyAmbient", new Vector4( zenith, 1 ) );
		material.Set( "g_vWeatherHorizon", new Vector4( horizon, 1 ) );
		var direction = profile.Scalar( "dynamicCloudsDirection" ) * 2 * MathF.PI;
		var speed = profile.Scalar( "dynamicCloudsSpeed" ) * 0.1f;
		material.Set( "g_vCloudMotion", new Vector4( MathF.Sin( direction ) * speed, -MathF.Cos( direction ) * speed,
			profile.Scalar( "dynamicCloudsDensity" ), profile.Scalar( "dynamicCloudsAltitude" ) ) );
		var cloudLight = (zenith + horizon) * 0.5f;
		material.Set( "g_vCloudShade", new Vector4( Rgb( profile.Color( "dynamicCloudsColor1" ) ) * cloudLight, 1 ) );
		material.Set( "g_vCloudLight", new Vector4( Rgb( profile.Color( "dynamicCloudsColor2" ) ) * cloudLight, 1 ) );

		// Keep the map's authored fog cutouts. Map Unity extinction onto the
		// native volume strength without filling rooms with global fog.
		var fogColor = Rgb( profile.Fog );
		var maximum = Math.Max( fogColor.x, Math.Max( fogColor.y, fogColor.z ) );
		foreach ( var (fog, tint, strength) in volumes )
		{
			if ( !fog.IsValid() ) continue;
			fog.Color = maximum > 0 ? Tint( fogColor / maximum ) : tint;
			fog.Strength = Math.Clamp( strength * MathF.Sqrt( profile.Density / 0.001f ), 0, 1 );
		}
	}
}
