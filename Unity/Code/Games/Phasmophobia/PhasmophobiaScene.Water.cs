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
		readonly List<(BBox Box, Rotation Rotation)> waterPlanes = [];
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
			var materials = renderer.Materials.Select( reference => Content.Resolve( scene.File, reference, UnityClass.Material ) ).ToArray();
			if ( !materials.Any( asset => asset is { } material && IsWaterMaterial( material ) ) ||
				Content.Resolve( scene.File, reference, UnityClass.Mesh ) is not { } source || ReadMesh( source ) is not { } mesh ) return false;

			var batched = renderer.PartCount > 0;
			var matrix = batched ? NMatrix.Identity : world;
			var first = batched ? renderer.FirstPart : 0;
			var count = batched ? Math.Min( renderer.PartCount, mesh.Parts.Length - first ) : mesh.Parts.Length;
			var visual = new UnityGeometry();
			var waterParts = new List<UnityMesh.Part>();
			Color deep = default;
			for ( var slot = 0; slot < count; slot++ )
			{
				var part = mesh.Parts[first + slot];
				if ( materials[Math.Min( slot, materials.Length - 1 )] is { } asset && IsWaterMaterial( asset ) &&
					Surfaces.Water( asset, out var tint ) is { } surface )
				{
					visual.AddVisual( mesh, part, surface, matrix, default );
					waterParts.Add( part );
					deep = tint;
				}
			}
			if ( !visual.HasGeometry ) return false;

			// Water in one slot must leave the neighboring dry parts on the
			// usual visual and collision paths.
			if ( waterParts.Count == count ) waterSurfaces.Add( renderer.Object );
			else
			{
				var destination = Destination( renderer.Object, world, out var transform );
				if ( batched ) transform = doors.TryGetValue( DoorOwner( renderer.Object ), out var door ) ? door.Inverse : NMatrix.Identity;
				for ( var slot = 0; slot < count; slot++ )
					if ( !waterParts.Contains( mesh.Parts[first + slot] ) )
						destination.AddVisual( mesh, mesh.Parts[first + slot], RendererMaterial( renderer, slot ), transform, renderer.LightmapUv );
			}

			var name = scene.Nodes[renderer.Object].Name;
			var plane = new GameObject( root, true, $"{name} surface" );
			Attach( plane, visual, $"water_{renderer.Object}", true, ModelRenderer.ShadowRenderType.Off );
			if ( WaterRectangle( mesh, waterParts, matrix, world ) is not { } footprint ) return true;

			var (box, rotation) = footprint;
			waterPlanes.Add( (box, rotation) );
			var width = Math.Min( box.Size.x, box.Size.y );
			var ocean = width > 1000 * UnityCoordinates.UnitsPerMeter;
			var waterObject = new GameObject( root, false, name )
			{
				LocalPosition = rotation * box.Center,
				LocalRotation = rotation
			};
			var water = waterObject.AddComponent<WaterBody>();
			water.Size = new Vector2( box.Size.x, box.Size.y );
			water.Ocean = ocean;
			water.Waves = false;
			water.OverrideUnderwaterFogColor = true;
			water.UnderwaterFogColor = deep;
			waterObject.AddComponent<MountedWaterSurface>().Surface = plane.GetComponent<ModelRenderer>();
			if ( ocean ) oceanElevation = waterObject.LocalPosition.z;
			if ( ocean && scene.ViewDistance is > 0 and var viewDistance )
			{
				// A short camera far plane cuts the distant ocean off below the visible horizon.
				var view = root.GetComponent<MountedOceanView>() ?? root.AddComponent<MountedOceanView>();
				view.Distance = Math.Min( viewDistance * UnityCoordinates.UnitsPerMeter, 100000 );
			}
			// The source planes carry no fluid volume or bottom elevation.
			water.Depth = ocean ? 2048 : Math.Clamp( width * 0.2f, 16, water.Depth );
			waterObject.Enabled = true;
			return true;
		}

		// Animated reveals can be authored against a displaced water surface.
		// Fit the loop to the mounted plane only when the rise crosses that plane.
		void AlignWaterReveal( MountedFixtureTrack track, UnityGeometry geometry )
		{
			if ( !track.Player.RevealVolume.IsValid() || track.ClosingPositions.Length == 0 ) return;
			var start = track.Positions[0];
			var end = track.ClosingPositions[0];
			foreach ( var (box, rotation) in waterPlanes )
			{
				var point = rotation.Inverse * end;
				var level = box.Center.z;
				if ( start.z >= level || end.z <= level || !box.Contains( point.WithZ( level ) ) ) continue;
				var (bottom, top) = geometry.VerticalRange( track.ClosingRotations[0] );
				if ( end.z + bottom <= level || top <= bottom ) continue;

				// Leave the upper face visible and immerse the lower third.
				var offset = level - end.z - bottom - (top - bottom) / 3;
				for ( var i = 0; i < track.Positions.Length; i++ )
					track.Positions[i].z += offset * Math.Clamp( (track.Positions[i].z - start.z) / (end.z - start.z), 0, 1 );
				for ( var i = 0; i < track.ClosingPositions.Length; i++ )
					track.ClosingPositions[i].z += offset;
				break;
			}
		}

		static (BBox Bounds, Rotation Rotation)? WaterRectangle( UnityMesh mesh, List<UnityMesh.Part> parts, NMatrix matrix, NMatrix world )
		{
			var axis = UnityCoordinates.Direction( NVector3.TransformNormal( NVector3.UnitX, world ) ).WithZ( 0 );
			if ( axis.LengthSquared < 0.001f ) return null;
			var rotation = Rotation.LookAt( axis.Normal );
			var inverse = rotation.Inverse;
			var vertices = mesh.Positions.Select( point => inverse * UnityCoordinates.Position( NVector3.Transform( point, matrix ) ) ).ToArray();
			BBox? footprint = null;
			var area = 0.0;
			foreach ( var part in parts )
			{
				var triangles = mesh.Triangles( part );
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
			// A finite WaterBody has a rectangular footprint. Preserve the
			// render mesh even when a rectangle would flood the shoreline.
			if ( footprint is not { } box || box.Size.z > 0.5f || box.Size.x < 1 || box.Size.y < 1 ) return null;
			var rectangle = (double)box.Size.x * box.Size.y;
			return Math.Abs( area - rectangle ) <= rectangle * 0.01 ? (box, rotation) : null;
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
