using Sandbox;
using System;
using System.Collections.Generic;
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
		sealed record MirrorGroup( GameObject Owner, long Id, string Name, Vector3 Normal, Vector3 Point )
		{
			public UnityGeometry Glass { get; } = new();
			public List<Vector3> Centers { get; } = [];
		}

		readonly List<MirrorGroup> mirrors = [];

		// Bathroom fixtures share texture atlases. Select the glass faces using the
		// mesh-local axis of the polished side, independent of the prefab's rotation.
		bool TryPlaceMirror( UnityScene.Renderer renderer, ObjectRef reference, NMatrix world )
		{
			var id = renderer.Object;
			var name = scene.Nodes[id].Name;
			var parent = scene.Nodes.GetValueOrDefault( scene.Parent( id ) ).Name;
			var painting = name == "Painting" && parent?.StartsWith( "MirrorFrame", StringComparison.Ordinal ) == true;
			var toilet = name.StartsWith( "Toilet_Mirror", StringComparison.Ordinal );
			var shards = name.StartsWith( "Smashed_Mirror_Glass", StringComparison.Ordinal );
			if ( !painting && !toilet && !shards && name is not ("Mirror TGL" or "BathroomMirror.1" or
				"Wall Mirror Panels.1" or "Wall Mirror Disc.1" or "Gym Mirror_LOD" or "CabinetMirror.1" or
				"Mirror2_Bathroom" or "old mirror l0" or "Left_Mirror" or "Right_Mirror" or "Mirror_Middle" or
				"Mirror_Glass_fracturepart3" or "Lighthouse-Bathroom-Floor-Mirror" or "Bathroom-Wall-Mirror" or
				"Mirror" or "Mirror.1" or "Mirror.2" or "Mirror.3" or "Mirror_Pivot") ) return false;
			if ( renderer.PartCount != 0 || renderer.Materials.Length != 1 ||
				Content.Resolve( scene.File, renderer.Materials[0], UnityClass.Material ) is not { } material ||
				Content.Resolve( scene.File, reference, UnityClass.Mesh ) is not { } asset ||
				ReadMesh( asset ) is not { Parts.Length: 1 } mesh ) return false;

			using var reader = material.Open();
			var atlas = reader.Text();
			if ( name.StartsWith( "Mirror.", StringComparison.Ordinal ) || name == "Mirror" )
				if ( atlas is not ("DryerMirrorBin" or "LH Pictures 2") ) return false;

			var prop = objects.MovableOwner( id );
			var movable = placedProps.TryGetValue( prop, out var owner );
			NMatrix transform;
			UnityGeometry destination = null;
			if ( movable )
			{
				if ( name != "Mirror_Pivot" ) return false;
				var pose = NMatrix.CreateFromQuaternion( scene.WorldRotation( prop ) ) *
					NMatrix.CreateTranslation( scene.World( prop ).Matrix.Translation );
				if ( !NMatrix.Invert( pose, out var inverse ) ) return false;
				transform = world * inverse;
			}
			else
			{
				owner = doors.TryGetValue( DoorOwner( id ), out var door ) ? door.Object : root;
				destination = Destination( id, world, out transform );
			}
			if ( !NMatrix.Invert( transform, out var inv ) ) return false;
			var normalMatrix = NMatrix.Transpose( inv );
			var indices = mesh.Triangles( mesh.Parts[0] );
			var triangles = new List<(int Start, NVector3 Normal, NVector3 Point, float Area)>();
			NVector3 Vertex( int i ) => NVector3.Transform( mesh.Positions[indices[i]], transform );
			for ( var i = 0; i < indices.Length; i += 3 )
			{
				var a = Vertex( i );
				var cross = NVector3.Cross( Vertex( i + 1 ) - a, Vertex( i + 2 ) - a );
				var area = cross.Length();
				if ( area < 1e-8f ) continue;
				var normal = cross / area;
				if ( NVector3.Dot( normal, NVector3.TransformNormal( mesh.Normals[indices[i]], normalMatrix ) ) < 0 ) normal = -normal;
				triangles.Add( (i, normal, a, area) );
			}
			if ( triangles.Count == 0 ) return false;

			var axis = name switch
			{
				"Wall Mirror Panels.1" or "Wall Mirror Disc.1" or "BathroomMirror.1" or "Gym Mirror_LOD" => -NVector3.UnitZ,
				"CabinetMirror.1" or "Mirror_Pivot" => NVector3.UnitX,
				"Bathroom-Wall-Mirror" => -NVector3.UnitX,
				"old mirror l0" => -NVector3.UnitY,
				_ when shards || name == "Mirror_Glass_fracturepart3" || atlas == "LH Pictures 2" => NVector3.Zero,
				_ => NVector3.UnitZ
			};
			var direction = axis == NVector3.Zero ? triangles.MaxBy( t => t.Area ).Normal :
				NVector3.Normalize( NVector3.TransformNormal( axis, normalMatrix ) );
			var broken = toilet && !name.StartsWith( "Toilet_MirrorA", StringComparison.Ordinal );
			var surface = RendererMaterial( renderer, 0 );
			var glassTriangles = new HashSet<int>();

			bool AddFace( NVector3 normal )
			{
				// Broken toilet mirrors have a tessellated layer of shards over a solid backing.
				var parallel = triangles.Where( t => NVector3.Dot( t.Normal, normal ) > (shards ? 0.94f : 0.995f) );
				var plane = parallel.GroupBy( t => MathF.Round( NVector3.Dot( normal, t.Point ) * 1000 ) )
					.OrderByDescending( g => broken ? g.Count() : g.Sum( t => t.Area ) ).FirstOrDefault();
				if ( plane == null ) return false;
				var point = plane.First().Point;
				var glass = new List<int>();
				var min = point;
				var max = point;
				foreach ( var t in parallel )
				{
					if ( !shards && name != "old mirror l0" && Math.Abs( NVector3.Dot( normal, t.Point - point ) ) > 0.0015f ) continue;
					glassTriangles.Add( t.Start );
					for ( var j = t.Start; j < t.Start + 3; j++ )
					{
						glass.Add( indices[j] );
						min = NVector3.Min( min, Vertex( j ) );
						max = NVector3.Max( max, Vertex( j ) );
					}
				}

				// Rows of coplanar mirrors share one capture. Angled dressing-table panels need distinct views.
				var center = UnityCoordinates.Position( (min + max) * 0.5f );
				var facing = UnityCoordinates.Direction( normal );
				var group = mirrors.FirstOrDefault( g => g.Owner == owner && Vector3.Dot( g.Normal, facing ) > 0.99999f &&
					Math.Abs( Vector3.Dot( g.Point - center, facing ) ) < 0.2f && g.Point.Distance( center ) < 200 );
				if ( group == null ) mirrors.Add( group = new( owner, id, name, facing, center ) );
				group.Centers.Add( center );
				// A portable vanity mirror retains the original prop model underneath the live glass.
				var pose = movable ? transform * NMatrix.CreateTranslation( normal * 0.0005f ) : transform;
				group.Glass.AddVisual( mesh, glass.ToArray(), surface, pose, renderer.LightmapUv );
				return true;
			}

			if ( !AddFace( direction ) ) return false;
			if ( name == "Mirror_Pivot" ) AddFace( -direction );
			if ( !movable )
			{
				var rest = new List<int>();
				for ( var i = 0; i < indices.Length; i += 3 )
				{
					if ( glassTriangles.Contains( i ) ) continue;
					rest.Add( indices[i] );
					rest.Add( indices[i + 1] );
					rest.Add( indices[i + 2] );
				}
				destination.AddVisual( mesh, rest.ToArray(), surface, transform, renderer.LightmapUv );
			}
			return true;
		}

		void AttachMirrors()
		{
			for ( var i = 0; i < mirrors.Count; i++ )
			{
				var group = mirrors[i];
				var obj = new GameObject( group.Owner, false, group.Name );
				obj.Tags.Add( "phasmophobia_mirror" );
				var model = Attach( obj, group.Glass, $"mirror_{group.Id}_{i}", false );
				var mirror = obj.AddComponent<MountedMirror>();
				mirror.Glass = obj.GetComponent<ModelRenderer>( true );
				mirror.Center = model.Bounds.Center;
				mirror.Normal = group.Normal;
				mirror.Panels = group.Centers.ToArray();
				obj.Enabled = true;
			}
		}
	}
}
