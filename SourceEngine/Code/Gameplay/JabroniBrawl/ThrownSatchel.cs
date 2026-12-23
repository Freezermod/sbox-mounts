namespace Source1.JabroniBrawl;

public sealed class ThrownSatchel : SurfaceCharge
{
	// satchel_thrown.mdl faces +X with its back at X = -2.508.
	const float BackOffset = 2.508f;
	protected override Vector3 ContactAxis => Vector3.Forward;
	protected override float HullSize => 10;
	protected override float Gravity => 480;
	protected override string BlastSound => "JB.Projectile.Satchel.Explode";

	protected override void Hit( SceneTraceResult hit )
	{
		if ( hit.HasTag( "source1_sky" ) || hit.StartedSolid )
		{
			GameObject.Destroy();
			return;
		}
		Attach( ConfirmContactFace( hit ), BackOffset );
	}
}
