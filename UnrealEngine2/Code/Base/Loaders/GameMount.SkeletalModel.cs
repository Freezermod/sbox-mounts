using Sandbox;
using Sandbox.Mounting;
using System;
using System.Collections.Generic;
using System.IO;
using UnrealEngine2.Formats;
using static UnrealEngine2.Formats.UnrealSkeletalMesh;

namespace UnrealEngine2.Base;

public abstract partial class GameMount
{
	internal void SetRagdoll( string path, KarmaRig rig )
	{
		if ( GetByPath( $"mount://{Ident}/{path}" ) is SkeletalModel model ) model.Rig = rig;
	}

	internal void SetBodySplit( string path, string bone )
	{
		if ( GetByPath( $"mount://{Ident}/{path}" ) is SkeletalModel model ) model.SplitBone = bone;
	}

	struct SkinVertex
	{
		[VertexLayout.Position] public Vector3 Position;
		[VertexLayout.Normal] public Vector3 Normal;
		[VertexLayout.Tangent] public Vector4 Tangent;
		[VertexLayout.TexCoord] public Vector2 Uv;
		[VertexLayout.BlendIndices] public Color32 Bones;
		[VertexLayout.BlendWeight] public Color32 Weights;
	}

	sealed partial class SkeletalModel( string file, UnrealPackage package, UnrealPackage.Export export ) : ResourceLoader<GameMount>
	{
		internal string SplitBone { get; set; }
		internal KarmaRig Rig { get; set; }

		protected override object Load() => Build( Path );

		public Model Build( string path, WeaponViewPrefab.Part part = null, bool? upperHalf = null )
		{
			using var stream = Host.files.OpenRead( file );
			var source = UnrealSkeletalMesh.Read( stream, package, export );
			var builder = Model.Builder.WithName( path );
			const float degrees = 360f / 65536;
			var basis = Rotation.From( -source.Rotation.Pitch * degrees, -source.Rotation.Yaw * degrees, source.Rotation.Roll * degrees );
			space = new( source.Origin, source.Scale, basis, Host.UnitsToInches );
			var names = new string[source.Bones.Length];
			var bindPose = new Transform[source.Bones.Length];
			var used = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
			for ( int i = 0; i < names.Length; i++ )
			{
				var bone = source.Bones[i];
				bool root = bone.Parent == i || bone.Parent < 0;
				if ( !root && bone.Parent >= i ) throw new InvalidDataException( "Invalid bone hierarchy." );
				names[i] = used.Add( bone.Name ) ? bone.Name : $"{bone.Name}_{i}";
				var local = space.BoneTransform( bone.Position, bone.Rotation, root );
				if ( !root && !space.Uniform )
					local.Position = MeshSpace.ScaleOffset( local.Position, basis.Inverse * bindPose[bone.Parent].Rotation, source.Scale );
				// Runtime meshes build their inverse bind matrices from model-space transforms.
				var bind = bindPose[i] = root ? local : bindPose[bone.Parent].ToWorld( local );
				builder.AddBone( names[i], bind.Position, bind.Rotation, root ? null : names[bone.Parent] );
			}
			bool[] included = null;
			int seam = -1;
			if ( upperHalf.HasValue )
			{
				seam = Array.FindIndex( names, n => n.Equals( SplitBone, StringComparison.OrdinalIgnoreCase ) );
				if ( seam < 0 ) return null;
				included = new bool[names.Length];
				for ( int i = 0; i < names.Length; i++ )
				{
					int parent = source.Bones[i].Parent;
					included[i] = i == seam || (parent >= 0 && parent < i && included[parent]);
				}
				if ( !upperHalf.Value )
				{
					for ( int i = 0; i < included.Length; i++ ) included[i] = !included[i];
					seam = source.Bones[seam].Parent;
				}
			}
			int partBone = part is null ? -1 : Array.FindIndex( names, n => n.Equals( part.Socket, StringComparison.OrdinalIgnoreCase ) );
			var partOffset = Transform.Zero;
			foreach ( var attachment in source.Attachments )
			{
				var position = ToEngine( attachment.Origin * source.Scale ) * space.UnitsToInches;
				var rotation = Rotation.LookAt( ToEngine( attachment.XAxis ), ToEngine( attachment.ZAxis ) );
				builder.AddAttachment( attachment.Alias, position, rotation, attachment.Bone );
				if ( part is not null && attachment.Alias.Equals( part.Socket, StringComparison.OrdinalIgnoreCase ) )
				{
					partBone = Array.FindIndex( names, n => n.Equals( attachment.Bone, StringComparison.OrdinalIgnoreCase ) );
					partOffset = new Transform( position, rotation );
				}
			}

			string owner = System.IO.Path.GetFileNameWithoutExtension( file );
			if ( source.Animation != 0 ) Host.TryResolve( Host.animations, package, package.ObjectPath( source.Animation, owner ), out animation );
			var materials = new Material[source.Textures.Length];
			SetLodDistances( builder, source, space.UnitsToInches );
			for ( int i = 0; i < source.Levels.Length; i++ )
			{
				var level = source.Levels[i];
				if ( level.RigidSections.Length != 0 ) throw new InvalidDataException( "Unsupported rigid skeletal render section." );
				var vertices = DecodeVertices( level, source, basis, space.UnitsToInches );
				if ( included is not null )
				{
					// Collapse discarded skin influences onto the waist, keeping UVs and material slots intact.
					for ( int j = 0; j < vertices.Length; j++ )
					{
						ref var vertex = ref vertices[j];
						var b = vertex.Bones;
						var w = vertex.Weights;
						int kept = (included[b.r] ? w.r : 0) + (included[b.g] ? w.g : 0) + (included[b.b] ? w.b : 0) + (included[b.a] ? w.a : 0);
						if ( kept == 255 ) continue;
						vertex.Position = Vector3.Lerp( bindPose[seam].Position, vertex.Position, kept / 255f );
						byte anchor = (byte)seam;
						vertex.Bones = new( included[b.r] ? b.r : anchor, included[b.g] ? b.g : anchor, included[b.b] ? b.b : anchor, included[b.a] ? b.a : anchor );
					}
				}
				foreach ( var section in level.SoftSections )
				{
					if ( section.FaceCount == 0 ) continue;
					int min = section.MinVertex, max = section.MaxVertex;
					if ( min > max || max >= vertices.Length || (section.FirstFace + section.FaceCount) * 6 > level.SoftIndices.Length )
						throw new InvalidDataException( "Skeletal section exceeds its render buffers." );
					var indices = new int[section.FaceCount * 3];
					for ( int j = 0; j < indices.Length; j++ )
					{
						int index = BitConverter.ToUInt16( level.SoftIndices, (section.FirstFace * 3 + j) * 2 );
						if ( index < min || index > max ) throw new InvalidDataException( "Invalid skeletal section vertex index." );
						indices[j] = index - min;
					}
					var range = vertices.AsSpan( min, max - min + 1 );
					var bounds = BBox.FromPositionAndSize( range[0].Position, 0 );
					foreach ( var vertex in range ) bounds = bounds.AddPoint( vertex.Position );
					// A section can specify a skin slot beyond the mesh's default materials.
					var texture = section.Material < source.MaterialSlots.Length ? source.MaterialSlots[section.Material] : -1;
					var material = texture < 0 ? Host.LoadMaterial( package, 0, owner ) : materials[texture] ??= Host.LoadMaterial( package, source.Textures[texture], owner );
					var mesh = new Mesh( material ) { Bounds = bounds };
					mesh.CreateVertexBuffer<SkinVertex>( range.Length, range );
					mesh.CreateIndexBuffer( indices.Length, indices );
					builder.AddMesh( mesh, i );
				}
			}
			if ( part is not null )
			{
				if ( partBone < 0 || Host.GetByPath( $"mount://{Host.Ident}/{part.Model}" ) is not StaticModel rigid ) return null;
				var bind = bindPose[partBone].ToWorld( partOffset.WithScale( part.Scale ) );
				rigid.Build( builder, partBone, bind, part.Skins );
			}
			Rig?.Build( builder, names, bindPose, Host.UnitsToInches * source.Scale.x, included );
			return builder.Create();
		}

		static void SetLodDistances( ModelBuilder builder, UnrealSkeletalMesh source, float unitsToInches )
		{
			if ( source.Levels.Length < 2 ) return;
			// UE2 normalizes detail at a 640-pixel viewport. s&box uses 50 / projected half-unit width.
			float complexity = 0.25f + 0.75f * source.Levels[0].SoftWedges / 250f;
			float scale = (100f / 640f) * 420f * unitsToInches * source.LodModelScale;
			int lod = 1;
			for ( ; lod < source.Levels.Length; lod++ )
			{
				float factor = source.Levels[lod - 1].DistanceFactor;
				if ( source.LodStrength <= 0 || factor <= 0 ) break;
				builder.WithLodDistance( lod, scale / (complexity * source.LodStrength * factor) );
			}
			// The renderer tests unused slots too. Zero skips them during automatic selection.
			for ( ; lod < 8; lod++ ) builder.WithLodDistance( lod, 0 );
		}

		static SkinVertex[] DecodeVertices( Lod level, UnrealSkeletalMesh source, Rotation basis, float unitsToInches )
		{
			if ( level.SoftWedges < 0 || level.SoftWedges > level.SkinStream.Length / 12 ) throw new InvalidDataException( "Invalid skin vertex count." );
			var vertices = new SkinVertex[level.SoftWedges];
			var shared = new int[level.SkinPoints.Length / 16];
			int saved = 0, point = 0, offset = 0;
			Span<uint> influences = stackalloc uint[8];
			for ( int i = 0; i < vertices.Length; i++ )
			{
				uint header = BitConverter.ToUInt32( level.SkinStream, offset );
				int kind = (int)(header >> 28);
				ref var vertex = ref vertices[i];
				if ( kind == 15 )
				{
					// UV seams reuse an earlier skinned point, addressed in six-float records.
					uint slot = (header & 0x0FFFFFFF) / 6;
					if ( slot >= saved ) throw new InvalidDataException( "Invalid shared skin vertex." );
					vertex = vertices[shared[slot]];
					offset += 4;
				}
				else
				{
					if ( (kind & 8) != 0 ) shared[saved++] = i;
					var data = level.SkinPoints;
					var position = new Vector3( BitConverter.ToSingle( data, point ), BitConverter.ToSingle( data, point + 4 ), BitConverter.ToSingle( data, point + 8 ) );
					uint n = BitConverter.ToUInt32( data, point + 12 );
					var normal = new Vector3( (n & 1023) - 511f, ((n >> 10) & 1023) - 511f, ((n >> 20) & 1023) - 511f );
					vertex.Position = basis * ToEngine( (position - source.Origin) * source.Scale ) * unitsToInches;
					(vertex.Normal, vertex.Tangent) = VertexFrame( basis * ToEngine( normal / source.Scale ).Normal );
					point += 16;
					int count = (kind & 7) + 1;
					for ( int j = 0; j < count; j++, offset += 4 )
						influences[j] = BitConverter.ToUInt32( level.SkinStream, offset ) & 0x0FFFFFFF;
					SetWeights( ref vertex, influences[..count], source.Bones.Length );
				}
				vertex.Uv = new( BitConverter.ToSingle( level.SkinStream, offset ), BitConverter.ToSingle( level.SkinStream, offset + 4 ) );
				offset += 8;
			}
			if ( point != level.SkinPoints.Length || offset + 4 != level.SkinStream.Length || BitConverter.ToUInt32( level.SkinStream, offset ) != uint.MaxValue )
				throw new InvalidDataException( "Invalid skin stream terminator." );
			return vertices;
		}

		static void SetWeights( ref SkinVertex vertex, Span<uint> values, int boneCount )
		{
			if ( values.Length == 1 )
			{
				vertex.Bones = new( BoneIndex( values[0], boneCount ), 0, 0, 0 );
				vertex.Weights = new( 255, 0, 0, 0 );
				return;
			}
			if ( values.Length > 4 )
			{
				values.Sort();
				values = values[^4..];
			}
			Span<byte> bones = stackalloc byte[4];
			Span<byte> weights = stackalloc byte[4];
			bones.Clear();
			weights.Clear();
			int total = 0;
			foreach ( uint value in values ) total += (int)(value >> 12);
			if ( total == 0 ) throw new InvalidDataException( "Unweighted skin point." );
			int sum = 0, largest = 0;
			for ( int i = 0; i < values.Length; i++ )
			{
				bones[i] = BoneIndex( values[i], boneCount );
				weights[i] = (byte)(((values[i] >> 12) * 255 + total / 2) / total);
				if ( weights[i] > weights[largest] ) largest = i;
				sum += weights[i];
			}
			weights[largest] = (byte)(weights[largest] + 255 - sum);
			vertex.Bones = new( bones[0], bones[1], bones[2], bones[3] );
			vertex.Weights = new( weights[0], weights[1], weights[2], weights[3] );
		}

		static byte BoneIndex( uint value, int count )
		{
			int slot = (int)(value & 4095);
			int bone = slot / 6;
			if ( slot % 6 != 0 || bone >= count ) throw new InvalidDataException( "Invalid skin bone offset." );
			return checked((byte)bone);
		}
	}
}
