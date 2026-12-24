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
		sealed record ClothDoor( GameObject Closed, UnityGeometry Geometry, NMatrix Inverse );
		readonly Dictionary<long, ClothDoor> clothDoors = [];
		readonly Dictionary<long, ClothDoor> clothOwners = [];
		readonly HashSet<long> clothGrabObjects = [];

		void PlaceStrands( UnityScene.Skin skin )
		{
			var renderer = skin.Renderer;
			if ( skin.Bones.Length != 0 || !scene.Cloth.ContainsKey( renderer.Object ) ||
				objects.Role( renderer.Object ) != ObjectRole.World ||
				Content.Resolve( scene.File, skin.Mesh, UnityClass.Mesh ) is not { } asset ||
				ReadMesh( asset ) is not { Parts.Length: 1 } mesh ) return;

			// Disjoint width intervals identify independent strips even where
			// UV seams split their vertex indices. Ignore continuous sheets.
			var points = mesh.Positions;
			var triangles = mesh.Triangles( mesh.Parts[0] );
			var spans = new List<(float Min, float Max, int Index)>();
			for ( var i = 0; i + 2 < triangles.Length; i += 3 )
			{
				var a = points[triangles[i]].Z;
				var b = points[triangles[i + 1]].Z;
				var c = points[triangles[i + 2]].Z;
				spans.Add( (Math.Min( a, Math.Min( b, c ) ), Math.Max( a, Math.Max( b, c ) ), i) );
			}
			var strips = new List<List<int>>();
			var edge = float.NegativeInfinity;
			foreach ( var span in spans.OrderBy( x => x.Min ) )
			{
				if ( span.Min > edge + 0.0001f ) strips.Add( [] );
				edge = Math.Max( edge, span.Max );
				for ( var i = 0; i < 3; i++ ) strips[^1].Add( triangles[span.Index + i] );
			}
			if ( strips.Count is < 3 or > 128 ) return;
			var bounds = strips.Select( indices => (Min: indices.Select( i => points[i] ).Aggregate( NVector3.Min ),
				Max: indices.Select( i => points[i] ).Aggregate( NVector3.Max )) ).ToArray();
			if ( bounds.Any( b => b.Max.Y - b.Min.Y < 10 * Math.Max( b.Max.Z - b.Min.Z, b.Max.X - b.Min.X ) ) ) return;

			var world = scene.World( renderer.Object ).Matrix;
			if ( !NMatrix.Decompose( world, out var scale, out var rotation, out _ ) ) return;
			var top = bounds.Max( b => b.Max.Y );
			var group = new GameObject( root, false, scene.Nodes[renderer.Object].Name )
			{
				LocalPosition = UnityCoordinates.Position( NVector3.Transform( new NVector3( 0, top, 0 ), world ) ),
				LocalRotation = UnityCoordinates.Orientation( rotation )
			};
			var local = NMatrix.CreateTranslation( 0, -top, 0 ) * NMatrix.CreateScale( scale );
			if ( ReadClothPanel( skin, scene.Cloth[renderer.Object], [], local ) is not { } panel )
			{
				group.Destroy();
				return;
			}
			// Weld UV seams, then keep each cross-section together while the
			// vertical links bend. The source mesh determines the resolution.
			var links = new List<MountedStrandLink>();
			foreach ( var strip in strips )
			{
				var parent = -1;
				foreach ( var row in strip.Select( i => panel.VertexMap[i] ).Distinct()
					.GroupBy( i => panel.Rest[i].z ).OrderByDescending( row => row.Key ) )
				{
					links.Add( new() { Parent = parent, Particles = row.ToArray() } );
					parent = links.Count - 1;
				}
			}
			var curtain = group.AddComponent<MountedStrandCurtain>();
			curtain.Panel = panel;
			curtain.Links = links.ToArray();
			group.Enabled = true;
		}


		void PrepareClothDoor( UnityScene.Behaviour behaviour )
		{
			// The derived ClothDoor fields follow the base Door's interaction data.
			if ( behaviour.Data.Length < 68 ) return;
			using var reader = new UnityReader( new MemoryStream( behaviour.Data, writable: false ) );
			reader.BaseStream.Position = behaviour.Data.Length - 68;
			var moving = reader.Reference();
			var closed = reader.Reference();
			if ( moving.File != 0 || closed.File != 0 || moving.Id == 0 || !scene.World( closed.Id ).Active ) return;
			try
			{
				var grabBones = reader.References()
					.Where( reference => reference.File == 0 && scene.RigidBodyOwners.ContainsKey( reference.Id ) )
					.Select( reference => scene.RigidBodyOwners[reference.Id] ).ToArray();
				var anchor = scene.TransformOwner( reader.Reference() );
				var reach = reader.ReadSingle();
				var grab = behaviour.Object;
				if ( anchor == 0 || grabBones.Length == 0 || !float.IsFinite( reach ) || reach <= 0 ||
					!IsWithin( grab, scene.Parent( closed.Id ) ) ) return;

				var origin = scene.World( closed.Id ).Matrix.Translation;
				var inverse = NMatrix.CreateTranslation( -origin );
				var anchorPoint = scene.World( anchor ).Matrix.Translation - origin;

				var panels = new List<MountedClothPanel>();
				foreach ( var skin in scene.SkinnedRenderers( includeInactive: true ) )
				{
					if ( !IsWithin( skin.Renderer.Object, moving.Id ) ||
						!scene.Cloth.TryGetValue( skin.Renderer.Object, out var cloth ) ) continue;
					if ( ReadClothPanel( skin, cloth, grabBones, inverse ) is not { } panel ) return;
					panels.Add( panel );
				}
				if ( panels.Count == 0 ) return;

				var control = new GameObject( root, true, "Tent flap" ) { LocalPosition = UnityCoordinates.Position( origin ) };
				var stationary = new GameObject( control, true, scene.Nodes[closed.Id].Name );
				var flap = control.AddComponent<MountedClothDoor>();
				flap.ClosedPanel = stationary;
				var audio = ReadDoorAudio( behaviour );
				flap.OpenSamples = AudioPaths( audio.Open );
				flap.CloseSamples = AudioPaths( audio.Close );
				flap.CloseVolume = audio.CloseVolume;
				flap.Emitter = Emitter( control, UnityAudio.NoiseSource( scene, audio.Noise ) );
				flap.MovementSound = DoorMovementSound( control, audio.LoopSource, flap.Emitter );
				flap.Panels = panels.ToArray();
				var bounds = GrabBounds( grab, inverse, panels );
				flap.GrabPoint = bounds.Center;
				flap.AnchorPoint = UnityCoordinates.Position( anchorPoint );
				flap.GrabReach = Math.Max( reach * UnityCoordinates.UnitsPerMeter, (flap.AnchorPoint - flap.GrabPoint).Length );
				var handle = control.AddComponent<BoxCollider>();
				handle.Center = flap.GrabPoint;
				handle.Scale = Vector3.Max( bounds.Size + new Vector3( 10, 10, 5 ), new Vector3( 12 ) );
				handle.IsTrigger = true;
				handle.Static = true;
				flap.Handle = handle;

				clothDoors.Add( closed.Id, new( stationary, new(), inverse ) );
				clothGrabObjects.Add( grab );
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				// Leave the authored closed mesh and collider in the map if cloth data is unavailable.
			}
		}

		BBox GrabBounds( long grab, NMatrix inverse, List<MountedClothPanel> panels )
		{
			// The joint may be down at a corner or even outside the mesh. Use Unity's
			// interaction volume and include the whole moving seam for re-grabbing.
			BBox? bounds = null;
			void Include( Vector3 point ) => bounds = bounds?.AddPoint( point ) ?? new BBox( point, point );
			foreach ( var panel in panels )
			for ( var i = 0; i < panel.Rest.Length; i++ )
				if ( panel.MaxDistances[i] == 0 && panel.GrabWeights[i] > 0.5f ) Include( panel.Rest[i] );

			foreach ( var box in scene.Colliders )
			{
				if ( box.Kind != UnityClass.BoxCollider || scene.Parent( box.Object ) != grab ||
					!scene.Nodes[box.Object].Name.Replace( " ", "" ).Contains( "lookat", StringComparison.OrdinalIgnoreCase ) )
					continue;
				clothGrabObjects.Add( box.Object );
				var matrix = scene.World( box.Object ).Matrix * inverse;
				for ( var i = 0; i < 8; i++ )
				{
					var corner = new NVector3( i & 1, (i >> 1) & 1, (i >> 2) & 1 ) - new NVector3( 0.5f );
					Include( UnityCoordinates.Position( NVector3.Transform( box.Center + box.Size * corner, matrix ) ) );
				}
			}
			var pivot = UnityCoordinates.Position( (scene.World( grab ).Matrix * inverse).Translation );
			return bounds ?? new BBox( pivot, pivot );
		}

		MountedClothPanel ReadClothPanel( UnityScene.Skin skin, ObjectEntry cloth, long[] grabBones, NMatrix inverse )
		{
			if ( skin.Renderer.PartCount != 0 || (skin.Bones.Length == 0 && grabBones.Length > 0) ||
				Content.Resolve( scene.File, skin.Mesh, UnityClass.Mesh ) is not { } asset ||
				ReadMesh( asset ) is not { } mesh || mesh.BindPoses.Length != skin.Bones.Length || cloth.Size < 88 ) return null;

			using var reader = scene.File.Open();
			reader.At( cloth );
			reader.Skip( 25 );
			var gravity = reader.ReadBoolean();
			reader.Align();
			var damping = reader.ReadSingle();
			if ( !float.IsFinite( damping ) ) return null;
			reader.Skip( 52 ); // Remaining native Cloth settings before the per-particle coefficients
			var count = reader.Count( 8 );
			if ( count > mesh.Positions.Length || 88L + 8L * count > cloth.Size ) return null;
			var maxDistances = new float[count];
			for ( var i = 0; i < count; i++ )
			{
				var distance = reader.ReadSingle();
				if ( !float.IsFinite( distance ) ) return null;
				maxDistances[i] = distance >= float.MaxValue / UnityCoordinates.UnitsPerMeter
					? float.MaxValue : Math.Max( 0, distance ) * UnityCoordinates.UnitsPerMeter;
				reader.Skip( 4 ); // Collision sphere distance
			}

			var bones = new NMatrix[skin.Bones.Length];
			var movingBones = new bool[bones.Length];
			for ( var i = 0; i < bones.Length; i++ )
			{
				var bone = scene.TransformOwner( skin.Bones[i] );
				if ( bone == 0 ) continue; // Some rigs retain an unused root-bone slot.
				bones[i] = mesh.BindPoses[i] * scene.World( bone ).Matrix * inverse;
				movingBones[i] = grabBones.Any( grab => IsWithin( bone, grab ) );
			}

			var weld = new Dictionary<NVector3, int>();
			var positions = new Vector3[count];
			var weights = new float[count];
			var vertexMap = new int[mesh.Positions.Length];
			var uvs = new Vector2[vertexMap.Length];
			for ( var v = 0; v < vertexMap.Length; v++ )
			{
				var position = mesh.Positions[v];
				uvs[v] = new( mesh.Uvs[v].X, mesh.Uvs[v].Y );
				if ( weld.TryGetValue( position, out var particle ) )
				{
					vertexMap[v] = particle;
					continue;
				}
				particle = weld.Count;
				if ( particle >= count ) return null;
				weld.Add( position, particle );
				vertexMap[v] = particle;

				if ( bones.Length == 0 )
				{
					positions[particle] = UnityCoordinates.Position( NVector3.Transform( position, inverse ) );
					continue;
				}
				var indices = mesh.BoneIndices?[v] ?? new System.Numerics.Vector4( mesh.RigidBones?[v] ?? 0, 0, 0, 0 );
				var blend = mesh.BoneWeights?[v] ?? System.Numerics.Vector4.UnitX;
				var skinned = NVector3.Zero;
				for ( var j = 0; j < 4; j++ )
				{
					if ( blend[j] <= 0 ) continue;
					var bone = (int)indices[j];
					if ( (uint)bone >= bones.Length || bones[bone] == default ) return null;
					skinned += NVector3.Transform( position, bones[bone] ) * blend[j];
					if ( movingBones[bone] ) weights[particle] += blend[j];
				}
				positions[particle] = UnityCoordinates.Position( skinned );
				// Tiny paint spill from the opposing bone must not skew a rigid seam.
				if ( maxDistances[particle] == 0 ) weights[particle] = weights[particle] >= 0.5f ? 1 : 0;
			}

			if ( weld.Count != count || !maxDistances.Any( value => value == 0 ) || (bones.Length != 0 && !weights.Any( weight => weight > 0.5f )) ) return null;
			var parts = new MountedClothSurface[mesh.Parts.Length];
			var materials = new Material[parts.Length];
			var template = new UnityGeometry();
			var flip = scene.World( skin.Renderer.Object ).Matrix.GetDeterminant() >= 0;
			for ( var i = 0; i < parts.Length; i++ )
			{
				var indices = mesh.Triangles( mesh.Parts[i] );
				if ( indices.Length == 0 ) return null;
				materials[i] = RendererMaterial( skin.Renderer, i );
				template.AddVisual( mesh, indices, materials[i], NMatrix.Identity, skin.Renderer.LightmapUv );
				if ( flip )
					for ( var j = 0; j < indices.Length; j += 3 )
						(indices[j + 1], indices[j + 2]) = (indices[j + 2], indices[j + 1]);
				parts[i] = new() { Indices = indices };
			}

			// Material references live in a generated model so they survive the scene snapshot.
			var model = template.Build( $"{host.ResourcePrefix}/cloth_materials_{skin.Renderer.Id}.vmdl" );
			var modelMaterials = model.Materials.ToArray();
			for ( var i = 0; i < parts.Length; i++ )
			{
				parts[i].MaterialIndex = Array.IndexOf( modelMaterials, materials[i] );
				if ( parts[i].MaterialIndex < 0 ) return null;
			}
			host.models.Add( model );
			return new()
			{
				Rest = positions, MaxDistances = maxDistances, GrabWeights = weights, VertexMap = vertexMap,
				Gravity = gravity, Damping = damping,
				Uvs = uvs, Surfaces = parts, MaterialSource = model
			};
		}

		bool IsWithin( long obj, long parent )
		{
			if ( parent == 0 ) return false;
			for ( var depth = 0; obj != 0 && depth < 128; depth++, obj = scene.Parent( obj ) )
				if ( obj == parent ) return true;
			return false;
		}

		ClothDoor ClothOwner( long obj )
		{
			if ( obj == 0 || clothDoors.Count == 0 ) return null;
			if ( clothOwners.TryGetValue( obj, out var entry ) ) return entry;
			clothOwners[obj] = null;
			return clothOwners[obj] = clothDoors.GetValueOrDefault( obj ) ?? ClothOwner( scene.Parent( obj ) );
		}
	}
}
