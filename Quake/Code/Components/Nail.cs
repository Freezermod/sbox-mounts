namespace Quake;

[Hide]
public sealed class Nail : Component
{
	internal const string LavaDamageTag = "quake_lava_nail";
	internal const string SuperLavaDamageTag = "quake_super_lava_nail";

	internal static string[] RicochetSounds( GameMount mount, string game ) =>
		new[] { "tink1", "ric1", "ric2", "ric3" }.Select( name => mount.AssetPath( game, $"sound/weapons/{name}.wav", "vsnd" ) ).ToArray();

	internal static string Ricochet( string[] sounds )
	{
		if ( sounds is not { Length: 4 } ) return null;
		return Game.Random.Int( 0, 19 ) switch { < 16 => sounds[0], 16 => sounds[1], 17 => sounds[2], _ => sounds[3] };
	}

	private GameObject source;
	private GameObject weapon;
	private int damage;
	private float speed;
	private float lifetime;
	private string impactSound;
	private bool lava;
	private string immuneTag;
	internal enum ImpactKind { Default, Spike, SuperSpike, Knight, Scrag, Laser }
	private ImpactKind impact;
	private string modelPath;

	internal static void Launch( GameObject source, GameObject weapon, Model model, Transform transform,
		int damage, float speed = 1000f, float lifetime = 6f, string impactSound = null, bool lava = false, string immuneTag = null,
		ImpactKind impact = ImpactKind.Default )
	{
		if ( !Networking.IsHost || model is not { IsError: false } ) return;
		var go = new GameObject( true, "Nail" ) { WorldTransform = transform };
		go.AddComponent<TrailModelRenderer>().Model = model;
		if ( impact == ImpactKind.Laser ) ProjectileLight.Attach( go );
		var nail = go.AddComponent<Nail>();
		nail.source = source;
		nail.weapon = weapon;
		nail.damage = damage;
		nail.speed = speed;
		nail.lifetime = lifetime;
		nail.impactSound = impactSound;
		nail.lava = lava;
		nail.immuneTag = immuneTag;
		nail.impact = impact;
		nail.modelPath = model.ResourcePath;
		if ( Networking.IsActive ) go.NetworkSpawn();
	}
	private TimeSince age = 0;

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost ) return;
		if ( age >= lifetime ) { GameObject.Destroy(); return; }
		var start = WorldPosition;
		var hit = ProjectileTrace.Move( this, WorldRotation.Forward, speed * Time.Delta, source );
		if ( !hit.Hit && !hit.StartedSolid ) return;
		if ( hit.Surface?.HasTag( "sky" ) == true ) { GameObject.Destroy(); return; }
		var actor = hit.GameObject?.GetComponentInParent<IDamageable>() as Component;
		if ( impactSound is not null && (impact is ImpactKind.Default or ImpactKind.Laser || !actor.IsValid()) )
			MapAudio.Play( impactSound, hit.EndPosition, attenuation: impact == ImpactKind.Laser ? 3 : -1 );
		if ( impact != ImpactKind.Default ) ShowImpact( hit, actor.IsValid() );
		if ( actor.IsValid() && (immuneTag is null || !actor.GameObject.Tags.Has( immuneTag )) )
		{
			bool pierceArmor = lava && hit.GameObject.GetComponentInParent<PlayerController>().IsValid();
			((IDamageable)actor).OnDamage( new DamageInfo
			{
				Damage = lava && !pierceArmor ? damage * 5 / 3 : damage,
				Attacker = source.IsValid() ? source : GameObject, Weapon = weapon.IsValid() ? weapon : GameObject,
				Origin = start, Position = hit.HitPosition, Hitbox = hit.Hitbox,
				Tags = !pierceArmor ? ["bullet"] : impact == ImpactKind.SuperSpike
					? ["bullet", LavaDamageTag, SuperLavaDamageTag] : ["bullet", LavaDamageTag]
			} );
		}
		GameObject.Destroy();
	}

	private void ShowImpact( SceneTraceResult hit, bool blood )
	{
		if ( impact == ImpactKind.Laser )
		{
			var forward = WorldRotation.Forward;
			Splash.SpikeImpact( hit.EndPosition - forward * 8, blood ? forward * (speed * 0.3f) : Vector3.Zero,
				modelPath, blood ? 73 : 0, blood ? damage * 2 : 20 );
			return;
		}
		if ( blood )
		{
			var direction = WorldRotation.Forward + WorldRotation.Up * Game.Random.Float( -0.5f, 0.5f )
				+ WorldRotation.Right * Game.Random.Float( -0.5f, 0.5f );
			var spray = (direction.Normal + hit.Normal * 2) * 40;
			Splash.SpikeImpact( hit.EndPosition + spray * 0.01f, spray * 1.5f, modelPath, 73, damage * 2 );
			return;
		}
		var (color, count) = impact switch
		{
			ImpactKind.Knight => (226, 20), ImpactKind.Scrag => (20, 30),
			ImpactKind.SuperSpike => (0, 20), _ => (0, 10)
		};
		Splash.SpikeImpact( hit.EndPosition, Vector3.Zero, modelPath, color, count );
	}
}
