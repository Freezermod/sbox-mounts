using Sandbox;
using Sandbox.Rendering;
using System;
using System.Collections.Generic;
using UnityMount.Formats;
using UnityMount.Resources;
using NVector4 = System.Numerics.Vector4;

namespace UnityMount.Phasmophobia;

public sealed class MountedWeatherTarget
{
	[Property] public GameObject Object { get; set; }
	[Property] public int Mask { get; set; }
	[Property] public bool RainGlass { get; set; }
}

public sealed class MountedWeather : Component, Component.ExecuteInEditor
{
	[ConVar( "phasmophobia_weather", Help = "Weather profile: dark_night (default), foggy, rain, heavy_rain, snow, wind, sunrise, blood_moon." )]
	public static string Weather { get; set; } = UnityWeather.DarkNight;

	[ConVar( "phasmophobia_weather_probes", Help = "Apply relative baked probe intensity changes from map weather settings." )]
	public static bool WeatherProbes { get; set; } = true;

	[ConVar( "phasmophobia_weather_light", Help = "Directional weather light multiplier (0–6). Does not change sky or ambient exposure." )]
	public static float LightScale { get; set; } = 1;

	[ConVar( "phasmophobia_shadow_cascades", Help = "Sun and moon shadow cascades (1–3, default 2). Higher counts improve distant shadows at extra GPU cost. Limited by game settings." )]
	public static int ShadowCascades { get; set; } = 2;
	internal static int CascadeCount => Math.Clamp( ShadowCascades, 1, 3 );

	[ConVar( "phasmophobia_window_rain", Help = "Show weather-controlled rain streaks on windows." )]
	public static bool WindowRain { get; set; } = true;

	internal float ProbeScale { get; private set; } = 1;
	[Property] public int Map { get; set; }
	[Property] public PhasmophobiaSky Sky { get; set; }
	[Property] public AmbientLight Ambient { get; set; }
	[Property] public DirectionalLight KeyLight { get; set; }

	[ConVar( "phasmophobia_weather_wind", Help = "Vegetation motion multiplier (0–2). Does not affect weather audio or fixtures." )]
	public static float WindScale { get; set; } = 1;

	[Property] public List<ModelRenderer> Vegetation { get; set; } = [];
	[Property] public List<MountedWeatherTarget> Targets { get; set; } = [];
	[Property] public Dictionary<string, MountedAmbientLoop> Loops { get; set; } = [];
	[Property] public List<MountedPrecipitation> Precipitation { get; set; } = [];
	[ConVar( "phasmophobia_horizon_fog", Min = 0, Max = 3, Help = "Distant fog multiplier when the weather activates the map fog volume. Zero keeps only the base weather haze." )]
	public static float HorizonScale { get; set; } = 1;
	[Property] public int HorizonMask { get; set; }
	[Property] public Fog DistanceFog { get; set; }
	Color originalFog;
	float originalDistance;
	float originalSkyAffect;
	float appliedHorizon;

	static void SetActive( GameObject obj, bool enabled )
	{
		if ( !enabled && obj.Components.TryGet<MountedAmbientLoop>( out var loop ) )
			loop.StopLoop();
		obj.Enabled = enabled;
	}

	Vector4 wind;
	float appliedWind;

	void UpdateWind()
	{
		appliedWind = WindScale;
		var value = wind;
		value.z *= float.IsFinite( WindScale ) ? Math.Clamp( WindScale, 0, 2 ) : 1;
		foreach ( var renderer in Vegetation )
			if ( renderer.IsValid() ) renderer.Attributes.Set( "UnityWind", value );
	}

	void SelectTargets( UnityWeather profile )
	{
		// Azure stores heading in turns. Unity forward maps to +X and right to -Y.
		var angle = (profile?.Scalar( "windDirection" ) ?? 0) * MathF.Tau;
		// Wind loading varies with dynamic pressure. A light breeze should
		// barely bend the foliage even when the wind zone is active.
		var speed = Math.Clamp( profile?.Scalar( "windSpeed" ) ?? 0, 0, 1 );
		wind = new Vector4( MathF.Cos( angle ), -MathF.Sin( angle ),
			speed * speed, 1 / UnityCoordinates.UnitsPerMeter );
		UpdateWind();
		var active = 0;
		if ( profile is not null && Sandbox.Mounting.Directory.Get( "phasmophobia" ) is PhasmophobiaMount mount &&
			mount.PrecipitationFor( Map ) is { } precipitation )
		{
			var scene = Components.TryGet<MountedTextureQuality>( out var quality )
				? mount.GetByPath( quality.ScenePath ) as PhasmophobiaScene : null;
			foreach ( var layer in precipitation.Layers )
			{
				var intensity = profile.Scalar( layer.Intensity );
				if ( !float.IsFinite( intensity ) || intensity <= 0 || active >= Precipitation.Count ) continue;
				var emitter = Precipitation[active++];
				if ( emitter.IsValid() ) emitter.Select( layer, profile, intensity, scene?.Cover );
			}
		}
		for ( int i = active; i < Precipitation.Count; i++ )
			if ( Precipitation[i].IsValid() ) Precipitation[i].StopEmission();
		var mask = profile is null ? UnityWeather.DefaultMask : UnityWeather.Mask( profile.Name );
		foreach ( var (channel, loop) in Loops )
		{
			if ( !loop.IsValid() ) continue;
			loop.Volume = Math.Clamp( profile?.Scalar( channel ) ?? 0, 0, 1 );
			SetActive( loop.GameObject, loop.Volume > 0 );
		}
		activeMask = mask;
		UpdateTargets( false );
	}

	int activeMask = UnityWeather.DefaultMask;
	bool appliedWindowRain;

	void UpdateTargets( bool windowsOnly )
	{
		appliedWindowRain = WindowRain;
		foreach ( var target in Targets )
		{
			if ( windowsOnly && !target.RainGlass ) continue;
			if ( target.Object.IsValid() )
				SetActive( target.Object, (target.Mask & activeMask) != 0 && (!target.RainGlass || WindowRain) );
		}
	}

	string applied;
	float appliedScale;
	Material lastSky;
	Color originalAmbient, originalLight;
	float originalIntensity;
	Rotation originalRotation;
	bool captured;

	protected override void OnUpdate()
	{
		if ( KeyLight.IsValid() && KeyLight.ShadowCascadeCount != CascadeCount )
			KeyLight.ShadowCascadeCount = CascadeCount;
		if ( captured && !appliedWind.Equals( WindScale ) ) UpdateWind();
		if ( captured && WindowRain != appliedWindowRain ) UpdateTargets( true );
		if ( Application.IsHeadless || !Sky.IsValid() || !Ambient.IsValid() || !KeyLight.IsValid() ||
			Sky.SkyMaterial is not { IsError: false } material || (applied == Weather && appliedScale.Equals( LightScale ) && appliedHorizon.Equals( HorizonScale ) && lastSky == material) ) return;
		if ( Sandbox.Mounting.Directory.Get( "phasmophobia" ) is not PhasmophobiaMount mount ||
			mount.SkyFor( Map )?.Profiles is not { } profiles ) return;

		if ( !captured )
		{
			originalAmbient = Ambient.Color;
			originalLight = KeyLight.LightColor;
			originalIntensity = KeyLight.Intensity;
			originalRotation = KeyLight.LocalRotation;
			if ( DistanceFog.IsValid() )
			{
				originalFog = DistanceFog.Color;
				originalDistance = DistanceFog.AttenuationDistance;
				originalSkyAffect = DistanceFog.SkyAffect;
			}
			captured = true;
		}

		lastSky = material;
		appliedScale = LightScale;
		appliedHorizon = HorizonScale;
		var name = Weather?.Trim() ?? "";
		if ( !profiles.TryGetValue( name, out var profile ) && profiles.TryGetValue( UnityWeather.DarkNight, out profile ) )
		{
			Log.Warning( $"Weather '{name}' unavailable. Using {profile.Name}. Available profiles: {string.Join( ", ", profiles.Keys )}" );
			Weather = profile.Name;
		}
		applied = Weather;
		if ( profile is not null ) Apply( material, profile );
		else Restore(); // Scenes without authored weather retain their own lighting.
	}

	protected override void OnDisabled()
	{
		if ( captured ) Restore();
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
		SelectTargets( null );
		if ( DistanceFog.IsValid() )
		{
			DistanceFog.Color = originalFog;
			DistanceFog.AttenuationDistance = originalDistance;
			DistanceFog.SkyAffect = originalSkyAffect;
		}
	}

	static Vector3 Rgb( NVector4 c ) => new( c.X, c.Y, c.Z );
	static Color Tint( Vector3 c ) => new( c.x, c.y, c.z );

	void Apply( Material material, UnityWeather profile )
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
		else if ( profile.ClockDirection is { } directionFromClock )
			source = UnityCoordinates.Direction( directionFromClock );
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
		// Keep the profile's RGB energy instead of scaling every map against
		// the placeholder directional light in the default environment.
		KeyLight.LocalRotation = Rotation.LookAt( -source );
		KeyLight.LightColor = Tint( light / peak );
		var gain = float.IsFinite( LightScale ) ? Math.Clamp( LightScale, 0, 6 ) : 1;
		// The profile supplies the directional colour and atmospheric density
		// separately. Use the same cloud extinction for sky and direct light.
		var density = Math.Max( 0, profile.Scalar( "dynamicCloudsDensity" ) );
		var transmission = MathF.Exp( -density );
		KeyLight.Intensity = profile.Scalar( "intensity" ) * peak * gain * transmission;

		var scatter = Rgb( profile.Color( "rayleighColor" ) ) * profile.Scalar( "rayleigh" );
		var haze = Rgb( profile.Color( "mieColor" ) ) * profile.Scalar( "mie" );
		var ambient = Rgb( profile.Color( "environmentAmbientColor" ) );
		var horizon = Rgb( profile.Fog ) + Rgb( profile.Color( "environmentEquatorColor" ) ) * 2 + haze * 0.03f;
		// Ambient irradiance lights surfaces. Only atmospheric scattering lights the sky.
		var zenith = scatter * 0.035f;
		Ambient.Color = Tint( (ambient + zenith * 0.15f) * profile.Scalar( "environmentIntensity" ) * transmission );

		material.Set( "g_vWeather", new Vector4( 1, sun, moon, profile.Scalar( "starsIntensity" ) ) );
		material.Set( "g_vWeatherLight", new Vector4( light, profile.Scalar( "milkyWayIntensity" ) ) );
		material.Set( "g_vMoonDirection", new Vector4( source, 0 ) );
		material.Set( "g_vSkyAmbient", new Vector4( zenith, 1 ) );
		material.Set( "g_vWeatherHorizon", new Vector4( horizon, 1 ) );
		var direction = profile.Scalar( "dynamicCloudsDirection" ) * 2 * MathF.PI;
		var speed = profile.Scalar( "dynamicCloudsSpeed" ) * 0.1f;
		material.Set( "g_vCloudMotion", new Vector4( MathF.Sin( direction ) * speed, -MathF.Cos( direction ) * speed,
			profile.Scalar( "dynamicCloudsDensity" ), profile.Scalar( "dynamicCloudsAltitude" ) ) );
		var cloudLight = (zenith + horizon) * (0.5f * transmission);
		material.Set( "g_vCloudShade", new Vector4( Rgb( profile.Color( "dynamicCloudsColor1" ) ) * cloudLight, 1 ) );
		material.Set( "g_vCloudLight", new Vector4( Rgb( profile.Color( "dynamicCloudsColor2" ) ) * cloudLight, 1 ) );

		SelectTargets( profile );
		if ( !DistanceFog.IsValid() ) return;
		DistanceFog.Color = Tint( Rgb( profile.Fog ) );
		if ( DistanceFog.Mode != FogMode.Exponential ) return;

		// Azure's base haze and the weather-controlled horizon pass both
		// attenuate light. Add their extinction coefficients, not distances.
		var scale = (HorizonMask & activeMask) != 0 && float.IsFinite( HorizonScale )
			? Math.Clamp( HorizonScale, 0, 3 ) : 0;
		var hazeDensity = profile.Density / UnityCoordinates.UnitsPerMeter;
		var distantDensity = originalDistance > 0 ? scale / originalDistance : 0;
		var extinction = Math.Max( hazeDensity + distantDensity, 0.000001f / UnityCoordinates.UnitsPerMeter );
		DistanceFog.AttenuationDistance = 1 / extinction;
		DistanceFog.SkyAffect = originalSkyAffect;
		if ( distantDensity > 0 )
		{
			DistanceFog.Color = Color.Lerp( DistanceFog.Color, originalFog, distantDensity / extinction );
			DistanceFog.SkyAffect = 1 - (1 - originalSkyAffect) * MathF.Exp( -DistanceFog.StartDistance * distantDensity );
		}
	}
}
