using Sandbox;
using Sandbox.Mounting;
using System.Collections.Generic;
using UnityMount.Formats;
using UnityMount.Phasmophobia;
using NMatrix = System.Numerics.Matrix4x4;

namespace UnityMount.Resources;

internal sealed class PropLoader( int level, Asset asset ) : ResourceLoader<PhasmophobiaMount>
{
	// Keep the generated material textures alive with the model resource.
	UnitySurfaces surfaces;

	protected override object Load()
	{
		var scene = Host.PropMaterials( level );
		surfaces = new( Host.Content, Path, message => Log.Warning( message ) );
		var mesh = surfaces.Mesh( asset );
		if ( mesh is null ) return null;
		var model = new UnityGeometry();
		var materials = scene.GetValueOrDefault( asset );
		for ( var i = 0; i < mesh.Parts.Length; i++ )
		{
			var material = materials is { Length: > 0 } ? materials[System.Math.Min( i, materials.Length - 1 )] : null;
			model.AddVisual( mesh, mesh.Parts[i], surfaces.Material( material ), NMatrix.Identity, default );
		}
		surfaces.ClearMeshes();
		return model.HasGeometry ? model.Build( Path, collisionBox: true ) : null;
	}

	protected override void Shutdown() => surfaces = null;
}
