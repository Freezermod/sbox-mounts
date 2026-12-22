using Sandbox;
using Sandbox.Mounting;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using UnityMount.Formats;
using UnityMount.Resources;

namespace UnityMount.Phasmophobia;

public sealed partial class PhasmophobiaMount
{
	internal sealed record SkyAssets( string Moon, string Stars, string Clouds, string Sun, Dictionary<string, UnityWeather> Profiles );
	readonly Dictionary<int, SkyAssets> skies = [];
	readonly HashSet<string> registeredSkyTextures = [];

	internal SkyAssets SkyFor( int index ) => skies.GetValueOrDefault( index );

	void RegisterSky( MountContext context, int index, UnityScene scene )
	{
		string Register( MountContext registry, Asset asset, bool reflection = false )
		{
			var path = SkyTextureLoader.ResourcePath( asset );
			if ( registeredSkyTextures.Add( path ) )
				registry.Add( ResourceType.Texture, path, new SkyTextureLoader( asset, reflection ) );
			return $"mount://{Ident}/{path}.vtex";
		}

		foreach ( var probe in scene.Probes )
			if ( Content.Resolve( scene.File, probe.Cube, UnityClass.Cubemap ) is { } cube )
				Register( context, cube, true );

		foreach ( var controller in scene.Behaviours.Values )
		{
			if ( controller.Type != "AzureSkyRenderController" || controller.Data.Length < 132 ||
				!scene.World( controller.Object ).Active ) continue;

			using var reader = controller.Open();
			reader.Skip( 84 ); // Two transforms, two materials and three shaders
			var sun = Content.Resolve( scene.File, reader.Reference(), UnityClass.Texture2D );
			if ( Content.Resolve( scene.File, reader.Reference(), UnityClass.Texture2D ) is not { } moon ||
				Content.Resolve( scene.File, reader.Reference(), UnityClass.Cubemap ) is not { } stars ||
				Content.Resolve( scene.File, reader.Reference(), UnityClass.Texture2D ) is not { } clouds ) continue;

			Dictionary<string, UnityWeather> profiles = null;
			try
			{
				profiles = UnityWeather.Read( Content, scene );
				UnityWeather.ReadLighting( Content, index, profiles );
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException or ArgumentException )
			{
				Log.Warning( $"Incomplete weather data for {scene.File.Name}. {error.Message}" );
			}
			skies[index] = new( Register( context, moon ), Register( context, stars ), Register( context, clouds ),
				sun is { } disk ? Register( context, disk ) : null, profiles );
			return;
		}
	}
}

public sealed class PhasmophobiaSky : Component, Component.ExecuteInEditor
{
	[Property] public string ResourcePrefix { get; set; }
	[Property] public Vector3 Moon { get; set; }
	[Property] public string SunPath { get; set; }
	[Property] public string MoonPath { get; set; }
	[Property] public string StarsPath { get; set; }
	[Property] public string CloudsPath { get; set; }
	[Property] public Vector3 Ambient { get; set; }
	[Property] public bool Night { get; set; }

	static readonly Sandbox.Diagnostics.Logger SkyLog = new( "PhasmophobiaSky" );

	GameObject sky;
	Texture texture;
	internal Material SkyMaterial { get; private set; }

	protected override void OnEnabled()
	{
		if ( string.IsNullOrEmpty( ResourcePrefix ) ) return;
		var material = Night && !string.IsNullOrEmpty( StarsPath ) ? CreateNightSky() : null;
		SkyMaterial = material;
		if ( material is null )
		{
			texture = CreateCube( ResourcePrefix, Moon, Night );
			material = Material.Create( $"{ResourcePrefix}/sky.vmat", "shaders/sky.shader" );
			material.Set( "g_tSkyTexture", texture );
		}

		// Recreate the runtime sky on scene load so it never depends on a disk material.
		sky = new GameObject( GameObject, false, "Sky" ) { Flags = GameObjectFlags.NotSaved, NetworkMode = NetworkMode.Never };
		var skybox = sky.AddComponent<SkyBox2D>();
		// A global sky cubemap leaks stars through ceilings outside local probe bounds.
		skybox.SkyIndirectLighting = false;
		skybox.SkyMaterial = material;
		sky.Enabled = true;
	}

	Material CreateNightSky()
	{
		const string shader = "shaders/unity/phasmophobia_sky.shader";
		// The renderer searches mount asset paths even when the active game's
		// FileSystem.Mounted cannot see their compiled shaders.
		var stars = Texture.Load( StarsPath );
		var moon = Texture.Load( MoonPath );
		var clouds = Texture.Load( CloudsPath );
		if ( !stars.IsValid() || stars.IsError || !moon.IsValid() || moon.IsError || !clouds.IsValid() || clouds.IsError )
		{
			SkyLog.Warning( $"Using fallback sky for {ResourcePrefix}. Could not load all three sky textures." );
			return null;
		}

		var material = Material.Create( $"{ResourcePrefix}/night.vmat", shader );
		if ( material is null || material.IsError || material.Shader is not { IsValid: true } )
		{
			SkyLog.Warning( $"Using fallback sky for {ResourcePrefix}. Could not load {shader}." );
			return null;
		}
		material.Set( "g_tSkyTexture", stars );
		material.Set( "g_tMoon", moon );
		if ( !string.IsNullOrEmpty( SunPath ) && Texture.Load( SunPath ) is { IsError: false } sun )
			material.Set( "g_tSun", sun );
		material.Set( "g_vWeather", Vector4.Zero );
		material.Set( "g_tClouds", clouds );
		material.Set( "g_vMoonDirection", new Vector4( Moon.x, Moon.y, Moon.z, 0 ) );
		material.Set( "g_vSkyAmbient", new Vector4( Ambient.x, Ambient.y, Ambient.z, 1 ) );
		return material;
	}

	protected override void OnDisabled()
	{
		sky?.Destroy();
		sky = null;
		texture = null;
		SkyMaterial = null;
	}

	static Texture CreateCube( string path, Vector3 moon, bool night )
	{
		const int Size = 128;
		var pixels = new byte[Size * Size * 6 * 8];
		var horizon = night ? new Vector3( 0.014f, 0.021f, 0.038f ) : new Vector3( 0.45f, 0.52f, 0.63f );
		var zenith = night ? new Vector3( 0.002f, 0.005f, 0.013f ) : new Vector3( 0.09f, 0.21f, 0.39f );
		var offset = 0;
		for ( var face = 0; face < 6; face++ )
		for ( var y = 0; y < Size; y++ )
		for ( var x = 0; x < Size; x++ )
		{
			var u = 2f * (x + 0.5f) / Size - 1;
			var v = 2f * (y + 0.5f) / Size - 1;
			var dir = Direction( face, u, v ).Normal;
			var height = Math.Clamp( dir.z, 0, 1 );
			var color = Vector3.Lerp( horizon, zenith, MathF.Sqrt( height ) );
			if ( dir.z < 0 ) color *= 1 + 0.75f * dir.z;
			if ( night )
			{
				var towardMoon = Math.Max( 0, Vector3.Dot( dir, moon ) );
				var glow = 0.11f * MathF.Pow( towardMoon, 24 ) + 0.42f * MathF.Pow( towardMoon, 7000 );
				color += new Vector3( 0.64f, 0.78f, 1 ) * glow;
			}

			BinaryPrimitives.WriteHalfLittleEndian( pixels.AsSpan( offset ), (Half)color.x );
			BinaryPrimitives.WriteHalfLittleEndian( pixels.AsSpan( offset + 2 ), (Half)color.y );
			BinaryPrimitives.WriteHalfLittleEndian( pixels.AsSpan( offset + 4 ), (Half)color.z );
			BinaryPrimitives.WriteHalfLittleEndian( pixels.AsSpan( offset + 6 ), (Half)1 );
			offset += 8;
		}

		return Texture.CreateCube( Size, Size, ImageFormat.RGBA16161616F )
			.WithName( $"{path}/sky.vtex" ).WithStaticUsage().WithData( pixels ).Finish();
	}

	// Direct3D cube face order and texel directions.
	static Vector3 Direction( int face, float u, float v ) => face switch
	{
		0 => new( 1, -v, -u ),
		1 => new( -1, -v, u ),
		2 => new( u, 1, v ),
		3 => new( u, -1, -v ),
		4 => new( u, -v, 1 ),
		_ => new( -u, -v, -1 )
	};
}
