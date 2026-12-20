using Sandbox;
using Sandbox.Mounting;

namespace UnrealEngine2.Base;

public abstract partial class GameMount
{
	// Bind a rigid weapon part to the hand skeleton so both receive the same first-person projection.
	internal sealed class RigidWeaponModel( string arms, WeaponViewPrefab.Part part ) : ResourceLoader<GameMount>
	{
		protected override object Load() => (Host.GetByPath( $"mount://{Host.Ident}/{arms}" ) as SkeletalModel)?.Build( Path, part );
	}

	struct RigidVertex( Vertex vertex, Transform bind, byte bone )
	{
		[VertexLayout.Position] public Vector3 Position = bind.PointToWorld( vertex.Position );
		[VertexLayout.Normal] public Vector3 Normal = bind.Rotation * vertex.Normal;
		[VertexLayout.Tangent] public Vector4 Tangent = new( bind.Rotation * (Vector3)vertex.Tangent, vertex.Tangent.w );
		[VertexLayout.Color] public Color32 Color = vertex.Color;
		[VertexLayout.TexCoord] public Vector4 Uv = vertex.TexCoord0;
		[VertexLayout.TexCoord] public Vector4 Uv1 = vertex.TexCoord1;
		[VertexLayout.BlendIndices] public Color32 Bones = new( bone, 0, 0, 0 );
		[VertexLayout.BlendWeight] public Color32 Weights = new( 255, 0, 0, 0 );
	}
}
