using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityMount.Formats;
using UnityMount.Phasmophobia;

namespace UnityMount.Resources;

internal sealed partial class UnitySurfaces
{
	// Generated textures bypass the streaming system. Observe the same maximum
	// resident mip at load time, without changing the player's video settings.
	static int TextureLimit()
	{
		var setting = ConsoleSystem.GetValue( "r_texture_stream_max_resolution" );
		return int.TryParse( setting, out var size ) && size > 0 ? size : int.MaxValue;
	}

	readonly HashSet<Asset> detailedNormals = [];

	// One extra BC3/BC7 level up to 2048 square costs at most 4 MiB.
	// Rank shared maps once before the first fixture requests a material.
	public void SelectNormalDetail( UnityScene scene, PhasmophobiaObjects objects, int budgetMb )
	{
		var slots = Math.Clamp( budgetMb, 0, 256 ) / 4;
		if ( slots == 0 || TextureLimit() <= 1024 ) return;
		var usage = new Dictionary<Asset, int>();
		foreach ( var (renderer, _) in scene.Renderers() )
		{
			if ( objects.Role( renderer.Object ) != ObjectRole.World ) continue;
			foreach ( var reference in renderer.Materials )
				if ( content.Resolve( scene.File, reference, UnityClass.Material ) is { } material )
					usage[material] = usage.GetValueOrDefault( material ) + 1;
		}

		var normals = new Dictionary<Asset, int>();
		foreach ( var (material, count) in usage )
		{
			try
			{
				var input = SurfaceAsset.Read( material );
				var map = input.Textures.GetValueOrDefault( "_BumpMap" );
				if ( map.Texture.Id == 0 ) map = input.Textures.GetValueOrDefault( "_Normal_Map" );
				if ( content.Resolve( material.File, map.Texture, UnityClass.Texture2D ) is { } texture )
					normals[texture] = normals.GetValueOrDefault( texture ) + count;
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				// The material loader reports invalid assets when actually drawn.
			}
		}
		foreach ( var (texture, _) in normals.OrderByDescending( pair => pair.Value ) )
		{
			try
			{
				using var reader = texture.Open();
				reader.SkipBlob();
				reader.Skip( 4 );
				var (width, height, format, levels) = TextureAsset.ReadDimensions( reader );
				if ( Math.Max( width, height ) <= 1024 || format is not (12 or 25) || levels <= 1 ) continue;
				detailedNormals.Add( texture );
				if ( detailedNormals.Count == slots ) break;
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				// Leave truncated textures on the ordinary fallback path.
			}
		}
	}
}
