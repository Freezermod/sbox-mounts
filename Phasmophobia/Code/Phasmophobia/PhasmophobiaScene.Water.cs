using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityMount.Formats;
using UnityMount.Resources;
using NMatrix = System.Numerics.Matrix4x4;
using NVector3 = System.Numerics.Vector3;

namespace UnityMount.Phasmophobia;

internal sealed partial class PhasmophobiaScene
{
	sealed partial class SceneBuilder
	{
		readonly Dictionary<Asset, bool> waterMaterials = [];
		readonly HashSet<long> waterSurfaces = [];
		float? oceanElevation;
		readonly Dictionary<long, ModelRenderer> fountains = [];

		bool TryPlaceFountain( UnityScene.Renderer renderer, ObjectRef reference, NMatrix world )
		{
			if ( scene.Nodes[renderer.Object].Name != "Fountain water mesh" ) return false;
			var owner = scene.Parent( renderer.Object );
			var geometry = new UnityGeometry();
			PlaceRenderer( renderer, reference, world, geometry );
			if ( !geometry.HasGeometry ) return false;
			var obj = new GameObject( root, true, "Fountain flow" );
			Attach( obj, geometry, $"fountain_{owner}", false, ModelRenderer.ShadowRenderType.Off );
			fountains[owner] = obj.GetComponent<ModelRenderer>();
			return true;
		}

		bool TryPlaceWater( UnityScene.Renderer renderer, ObjectRef reference, NMatrix world )
		{
			if ( TryPlaceFountain( renderer, reference, world ) ) return true;
			if ( renderer.Materials.Length != 1 ||
				Content.Resolve( scene.File, renderer.Materials[0], UnityClass.Material ) is not { } material || !IsWaterMaterial( material ) ||
				Content.Resolve( scene.File, reference, UnityClass.Mesh ) is not { } asset || ReadMesh( asset ) is not { } mesh )
				return false;

			var axis = UnityCoordinates.Direction( NVector3.TransformNormal( NVector3.UnitX, world ) ).WithZ( 0 );
			if ( axis.LengthSquared < 0.001f ) return false;
			var rotation = Rotation.LookAt( axis.Normal );
			var inverse = rotation.Inverse;
			var batched = renderer.PartCount > 0;
			var matrix = batched ? NMatrix.Identity : world;
			var vertices = mesh.Positions.Select( point => inverse * UnityCoordinates.Position( NVector3.Transform( point, matrix ) ) ).ToArray();
			var first = batched ? renderer.FirstPart : 0;
			var count = batched ? Math.Min( renderer.PartCount, mesh.Parts.Length - first ) : mesh.Parts.Length;
			BBox? footprint = null;
			var area = 0.0;
			for ( var part = first; part < first + count; part++ )
			{
				var triangles = mesh.Triangles( mesh.Parts[part] );
				for ( var i = 0; i < triangles.Length; i += 3 )
				{
					var a = vertices[triangles[i]];
					var b = vertices[triangles[i + 1]];
					var c = vertices[triangles[i + 2]];
					var bounds = footprint ?? new BBox( a, a );
					footprint = bounds.AddPoint( a ).AddPoint( b ).AddPoint( c );
					area += Math.Abs( Vector3.Cross( b - a, c - a ).z ) * 0.5;
				}
			}
			// A native finite WaterBody has a rectangular footprint. Check that
			// adopting the bounds will not flood gaps or an irregular shoreline.
			if ( footprint is not { } box || box.Size.z > 0.5f || box.Size.x < 1 || box.Size.y < 1 ) return false;
			var rectangle = (double)box.Size.x * box.Size.y;
			if ( Math.Abs( area - rectangle ) > rectangle * 0.01 ) return false;

			var name = scene.Nodes[renderer.Object].Name;
			var width = Math.Min( box.Size.x, box.Size.y );
			var ocean = name.Contains( "Ocean", StringComparison.OrdinalIgnoreCase ) &&
				width > 1000 * UnityCoordinates.UnitsPerMeter;
			var waterObject = new GameObject( root, false, name )
			{
				LocalPosition = rotation * box.Center,
				LocalRotation = rotation
			};
			var water = waterObject.AddComponent<WaterBody>();
			water.Size = new Vector2( box.Size.x, box.Size.y );
			water.Ocean = ocean;
			// Keep the water volume for swimming, splashes and buoyancy. The
			// authored surface is a flat mesh with animated normals.
			if ( width > 10 * UnityCoordinates.UnitsPerMeter && Surfaces.Water( material, out var deep ) is { } surface )
			{
				var geometry = new UnityGeometry();
				for ( var part = first; part < first + count; part++ )
					geometry.AddVisual( mesh, mesh.Parts[part], surface, matrix, default );
				if ( geometry.HasGeometry )
				{
					var plane = new GameObject( root, true, $"{name} surface" );
					Attach( plane, geometry, $"water_{renderer.Object}", true, ModelRenderer.ShadowRenderType.Off );
					water.Waves = false;
					water.OverrideUnderwaterFogColor = true;
					water.UnderwaterFogColor = deep;
					waterObject.AddComponent<MountedWaterSurface>().Surface = plane.GetComponent<ModelRenderer>();
				}
			}
			if ( ocean ) oceanElevation = waterObject.LocalPosition.z;
			if ( ocean && scene.ViewDistance is > 0 and var viewDistance )
			{
				// A short camera far plane cuts the distant ocean off below the visible horizon.
				var view = root.GetComponent<MountedOceanView>() ?? root.AddComponent<MountedOceanView>();
				view.Distance = Math.Min( viewDistance * UnityCoordinates.UnitsPerMeter, 100000 );
			}
			// The source planes carry no fluid depth. Use shallower volumes for pools,
			// the engine's default limit for finite water and a deeper ocean volume.
			water.Depth = ocean ? 2048 : Math.Clamp( width * 0.2f, 16, water.Depth );
			waterObject.Enabled = true;
			waterSurfaces.Add( renderer.Object );
			return true;
		}

		bool IsWaterMaterial( Asset asset )
		{
			if ( waterMaterials.TryGetValue( asset, out var water ) ) return water;
			try
			{
				var input = SurfaceAsset.Read( asset );
				// These properties identify the authored body-of-water shader.
				// Glass, spills and liquid inside props use different materials.
				water = input.Textures.ContainsKey( "_WaterNormal" ) &&
					input.Floats.ContainsKey( "_WaterDepth" ) &&
					input.Floats.ContainsKey( "_WaterReflectionEnable" );
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException or ArgumentOutOfRangeException )
			{
				water = false;
			}
			return waterMaterials[asset] = water;
		}
	}
}

public sealed class MountedWaterSurface : Component
{
	[Property] public ModelRenderer Surface { get; set; }
	ModelRenderer native;

	protected override void OnUpdate()
	{
		if ( !native.IsValid() )
			native = GetComponentsInChildren<ModelRenderer>( true, true ).FirstOrDefault( x => x.GameObject.Tags.Has( "water-surface" ) );
		if ( native.IsValid() ) native.Enabled = !Surface.IsValid() || !Surface.Enabled;
	}

	protected override void OnDisabled()
	{
		if ( native.IsValid() ) native.Enabled = true;
	}
}

public sealed class MountedOceanView : Component
{
	[Property] public float Distance { get; set; }

	CameraComponent adjusted;
	float previousDistance;
	float appliedDistance;

	protected override void OnUpdate()
	{
		var camera = Scene.Camera;
		if ( camera != adjusted ) Restore();
		if ( !camera.IsValid() || camera.Orthographic || camera.ZFar >= Distance ) return;

		adjusted = camera;
		previousDistance = camera.ZFar;
		appliedDistance = camera.ZFar = Distance;
	}

	protected override void OnDisabled() => Restore();

	void Restore()
	{
		if ( adjusted.IsValid() && adjusted.ZFar == appliedDistance ) adjusted.ZFar = previousDistance;
		adjusted = null;
	}
}
