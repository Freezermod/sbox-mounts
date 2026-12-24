using Sandbox;
using Sandbox.Mounting;
using System;
using System.IO;
using System.Linq;
using UnityMount.Formats;
using UnityMount.Phasmophobia;
using NVector3 = System.Numerics.Vector3;

namespace UnityMount.Resources;

internal sealed class MovablePropLoader( PhasmophobiaProps.Model source, UnitySurfaces surfaces, string impactSurface ) : ResourceLoader<PhasmophobiaMount>
{
	protected override object Load()
	{
		try
		{
			var geometry = new UnityGeometry();
			foreach ( var piece in source.Pieces )
			{
				if ( surfaces.Mesh( piece.Mesh ) is not { } mesh ) return null;
				for ( var i = 0; i < mesh.Parts.Length; i++ )
				{
					var material = piece.Materials.Length > 0 ? piece.Materials[Math.Min( i, piece.Materials.Length - 1 )] : null;
					geometry.AddVisual( mesh, mesh.Parts[i], surfaces.Material( material, renderingLayers: piece.RenderingLayers, receiver: piece.Receiver ), piece.Transform, default );
				}
			}

			return geometry.HasGeometry ? geometry.Build( Path, buildPhysics: BuildPhysics ) : null;
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException or ArgumentOutOfRangeException )
		{
			Log.Warning( $"Could not import movable prop {Path}. {error.Message}" );
			return null;
		}
		finally
		{
			surfaces.ClearMeshes();
		}
	}

	bool BuildPhysics( ModelBuilder builder )
	{
		var surface = impactSurface is null ? null : GameResource.Load<Surface>( impactSurface );
		builder.WithMass( source.Mass ).WithSurface( surface?.ResourcePath ?? source.Surface );
		var hasShape = false;
		foreach ( var shape in source.Shapes )
			hasShape |= AddShape( builder, shape );
		return hasShape;
	}

	bool AddShape( ModelBuilder builder, PhasmophobiaProps.Shape shape )
	{
		var collider = shape.Collider;
		switch ( collider.Kind )
		{
			case UnityClass.BoxCollider when collider.Size.X > 0 && collider.Size.Y > 0 && collider.Size.Z > 0:
				Span<Vector3> corners = stackalloc Vector3[8];
				for ( var i = 0; i < corners.Length; i++ )
					corners[i] = UnityGeometry.BoxCorner( collider.Center, collider.Size, shape.Transform, i );
				builder.AddCollisionHull( corners );
				return true;

			case UnityClass.MeshCollider when shape.Mesh is { } sourceMesh && surfaces.Mesh( sourceMesh ) is { } mesh:
				var vertices = mesh.Positions.Distinct()
					.Select( position => UnityCoordinates.Position( NVector3.Transform( position, shape.Transform ) ) ).ToList();
				if ( vertices.Count < 4 ) return false;
				builder.AddCollisionHull( vertices );
				return true;

			case UnityClass.SphereCollider:
			case UnityClass.CapsuleCollider:
				if ( UnityGeometry.GetRoundCollider( collider, shape.Transform ) is not { } round ) return false;
				round.AddTo( builder );
				return true;
			default:
				return false;
		}
	}
}
