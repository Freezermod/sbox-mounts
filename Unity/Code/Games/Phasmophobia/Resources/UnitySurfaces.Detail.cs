using Sandbox;
using System.Collections.Generic;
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

	Dictionary<Asset, int> textureSizes = [];

	public void SelectDetail( UnityScene scene, PhasmophobiaObjects objects )
	{
		var limit = TextureLimit();
		textureSizes = SurfaceDetail.Select( content, scene, objects, limit,
			PhasmophobiaMount.SurfaceBudgetMb, PhasmophobiaMount.NormalBudgetMb );
	}
}
