namespace Quake;

// TE_EXPLOSION and TE_EXPLOSION2 have the same light, independent of the sprite or particle lifetime.
[Hide]
public sealed class ExplosionLight : PointLight
{
	private TimeSince age = 0;

	internal static void Spawn( Vector3 position )
	{
		var go = new GameObject( true, "Explosion light" ) { NetworkMode = NetworkMode.Never, WorldPosition = position };
		var light = go.AddComponent<ExplosionLight>();
		light.Shadows = false;
		light.Radius = 350;
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( age >= 0.5f ) GameObject.Destroy();
		else Radius = 350 - 300 * age;
	}
}

internal static partial class Blast
{
	private static Sprite dot;

	[Rpc.Broadcast( NetFlags.HostOnly )]
	internal static void PlayEffects( Vector3 position, string path, float volume, float attenuation, bool particles )
	{
		if ( Application.IsHeadless ) return;
		MapAudio.PlayLocal( path, position, volume, attenuation: attenuation );
		if ( !particles ) return;
		ExplosionLight.Spawn( position );
		var go = new GameObject( true, "Explosion particles" ) { NetworkMode = NetworkMode.Never, WorldPosition = position };
		var effect = go.AddComponent<ParticleEffect>();
		effect.Force = true;
		effect.ForceDirection = Vector3.Down * 40;
		var renderer = go.AddComponent<ParticleSpriteRenderer>();
		renderer.Sprite = dot ??= Sandbox.Sprite.FromTexture( Texture.White );
		for ( int i = 0; i < 1024; i++ )
		{
			var p = effect.Emit( position + Vector3.Random * 16, 0 );
			p.Velocity = Vector3.Random * Game.Random.Float( 0, 256 );
			p.Color = Color.Lerp( Color.Yellow, Color.Red, Game.Random.Float() );
			p.Size = Vector3.One * 1.5f;
			p.DeathTime = p.BornTime + Game.Random.Float( 0.2f, 0.8f );
		}
		go.AddComponent<TemporaryEffect>().DestroyAfterSeconds = 0.8f;
	}
}
