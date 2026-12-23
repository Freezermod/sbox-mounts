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

	[ConVar( "phasmophobia_texture_prefetch_mb", Help = "Extra compressed texture budget for close-ups and nearby streaming requests in MiB (0–512)." )]
	public static int PrefetchMb { get; set; } = 128;

	[ConVar( "phasmophobia_prop_resident_mb", Help = "Active map budget in MiB for movable prop textures (0 streams all, maximum 1024)." )]
	public static int PropResidentMb { get; set; } = 320;

	[ConVar( "phasmophobia_world_resident_mb", Help = "Active map budget in MiB for terrain and world textures (0 streams all, maximum 4096)." )]
	public static int WorldResidentMb { get; set; } = 1024;

	UnitySurfaces worldSurfaces;
	UnitySurfaces propSurfaces;
	readonly List<(Texture Texture, int Size)> requests = [];
	TimeUntil nextCheck;
	float probeScale = -1;
	Vector4 probeOptions;
	bool resizing;

	protected override void OnEnabled()
	{
		probeScale = -1;
		nextCheck = 0;
	}

	void ReleaseMaps()
	{
		worldSurfaces?.ReleaseResidentMaps( this );
		worldSurfaces = null;
		propSurfaces?.ReleaseResidentMaps( this );
		propSurfaces = null;
	}

	protected override void OnDisabled()
	{
		requests.Clear();
		ReleaseMaps();
	}

	protected override void OnUpdate()
	{
		if ( string.IsNullOrEmpty( ScenePath ) ) return;
		if ( nextCheck <= 0 || resizing ) Refresh();
		if ( !resizing )
		{
			// Spread transfers over frames so old GPU allocations can retire.
			worldSurfaces?.UploadResidentMaps( this, 16 * 1024 * 1024 );
			propSurfaces?.UploadResidentMaps( this, 6 * 1024 * 1024 );
		}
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
			ReleaseMaps();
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
		var world = Application.IsHeadless ? null : scene.WorldSurfaces;
		if ( world != worldSurfaces || props != propSurfaces )
		{
			ReleaseMaps();
			worldSurfaces = world;
			propSurfaces = props;
		}
		worldSurfaces?.PrepareResidentMaps( this, limit, Math.Clamp( WorldResidentMb, 0, 4096 ) * 1024L * 1024 );
		propSurfaces?.PrepareResidentMaps( this, limit, Math.Clamp( PropResidentMb, 0, 1024 ) * 1024L * 1024 );
		resizing = worldSurfaces?.UpdateResolution() == true;
		resizing |= propSurfaces?.UpdateResolution() == true;
		requests.Clear();
		if ( resizing ) return;
		if ( !Application.IsHeadless && PrefetchMb > 0 && Prefetch > 0 && Scene.Camera is { } camera && camera.IsValid() )
			scene.CollectMipRequests( Scene, camera, Math.Min( Prefetch, 20 ) * UnityCoordinates.UnitsPerMeter,
				Math.Min( PrefetchMb, 512 ) * 1024 * 1024, requests );
		worldSurfaces?.ApplyCloseups( this );
		propSurfaces?.ApplyCloseups( this );
	}
}
