using Sandbox;
using System;
using System.Collections.Generic;
using UnityMount.Resources;

namespace UnityMount.Phasmophobia;

public sealed class MountedTextureQuality : Component, Component.ExecuteInEditor
{
	[Property] public string ScenePath { get; set; }
	[Property] public Vector2 ProbeBias { get; set; }

	[ConVar( "phasmophobia_texture_prefetch", Help = "Request finer mips for nearby surfaces and props within this distance in metres (0 off, maximum 20)." )]
	public static float Prefetch { get; set; } = 8;

	[ConVar( "phasmophobia_texture_prefetch_mb", Help = "Approximate budget for nearby mip requests in MiB (0–512). The renderer manages actual residency." )]
	public static int PrefetchMb { get; set; } = 128;

	[ConVar( "phasmophobia_prop_resident_mb", Help = "Active map budget in MiB for small movable prop textures (0 streams all, maximum 128)." )]
	public static int PropResidentMb { get; set; } = 64;

	UnitySurfaces propSurfaces;
	readonly List<(Texture Texture, int Size)> requests = [];
	TimeUntil nextCheck;
	int appliedLimit;
	float probeScale = -1;
	Vector4 probeOptions;
	bool resizing;

	protected override void OnEnabled()
	{
		appliedLimit = 0;
		probeScale = -1;
		nextCheck = 0;
	}

	protected override void OnDisabled()
	{
		requests.Clear();
		propSurfaces?.ReleasePropMaps( this );
		propSurfaces = null;
	}

	protected override void OnUpdate()
	{
		if ( string.IsNullOrEmpty( ScenePath ) ) return;
		if ( nextCheck <= 0 || resizing ) Refresh();
		if ( !resizing ) propSurfaces?.UploadPropMap( this );
		foreach ( var (texture, size) in requests )
			if ( texture.IsValid() ) texture.MarkUsed( size );
	}

	void Refresh()
	{
		var refresh = nextCheck <= 0;
		if ( refresh ) nextCheck = 0.25f;
		if ( Sandbox.Mounting.Directory.Get( "phasmophobia" )?.GetByPath( ScenePath ) is not PhasmophobiaScene scene )
		{
			requests.Clear();
			propSurfaces?.ReleasePropMaps( this );
			propSurfaces = null;
			resizing = false;
			return;
		}

		if ( refresh ) scene.UpdateReflections();
		var scale = MountedPostProcessing.Limit( PhasmophobiaMount.ProbeLighting );
		if ( MountedWeather.WeatherProbes && GameObject.Components.TryGet<MountedWeather>( out var weather ) )
			scale *= weather.ProbeScale;
		var options = PhasmophobiaMount.ProbeOptions( ProbeBias );
		if ( probeScale != scale || probeOptions != options )
		{
			scene.SetProbeLighting( scale, options );
			probeOptions = options;
			probeScale = scale;
		}
		var limit = UnitySurfaces.TextureLimit();
		var props = Application.IsHeadless ? null : scene.MovableSurfaces;
		if ( props != propSurfaces || appliedLimit != limit )
		{
			propSurfaces?.ReleasePropMaps( this );
			propSurfaces = props;
		}
		if ( appliedLimit != limit || resizing )
		{
			resizing = scene.UpdateResolution( limit );
			appliedLimit = limit;
			requests.Clear();
			if ( resizing ) return;
			refresh = true;
		}
		if ( !refresh ) return;
		propSurfaces?.PreparePropMaps( this, Math.Clamp( PropResidentMb, 0, 128 ) * 1024 * 1024 );
		requests.Clear();
		if ( Application.IsHeadless || PrefetchMb <= 0 || !(Prefetch > 0) || Scene.Camera is not { } camera || !camera.IsValid() ) return;
		scene.CollectMipRequests( Scene, camera, Math.Min( Prefetch, 20 ) * UnityCoordinates.UnitsPerMeter,
			Math.Min( PrefetchMb, 512 ) * 1024 * 1024, requests );
	}
}
