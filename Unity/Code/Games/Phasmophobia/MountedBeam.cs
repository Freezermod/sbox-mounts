using Sandbox;

namespace UnityMount.Phasmophobia;

public sealed class MountedBeam : Component
{
	[Property] public SpotLight Source { get; set; }
	[Property] public ModelRenderer Volume { get; set; }
	[Property] public Vector3 Pivot { get; set; }
	[Property] public Vector3 Start { get; set; }
	[Property] public Rotation Orientation { get; set; }
	[Property] public float Speed { get; set; }
	[Property] public float Length { get; set; }
	[Property] public float Radius { get; set; }

	protected override void OnPreRender()
	{
		if ( !Volume.IsValid() || !Source.IsValid() ) return;
		Volume.Enabled = Source.Enabled && Source.Intensity > 0;
		if ( !Volume.Enabled ) return;
		if ( Speed != 0 )
		{
			var turn = Rotation.FromYaw( -Speed * Time.Now );
			LocalPosition = Pivot + turn * (Start - Pivot);
			LocalRotation = turn * Orientation;
		}
		Volume.Attributes.Set( "BeamOrigin", new Vector4( WorldPosition, Length ) );
		Volume.Attributes.Set( "BeamAxis", new Vector4( WorldRotation.Forward, Radius ) );
	}
}
