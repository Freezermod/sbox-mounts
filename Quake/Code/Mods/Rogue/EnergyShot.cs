namespace Quake.Mods.Rogue;

[Hide]
public sealed class EnergyShot : Component
{
	private GameObject owner;
	private Vector3 direction;
	private float speed;
	private bool plasma;
	private TimeSince age;
	private Color32[] colors;
	private string impact, arcSound;
	private Model arc;

	internal static void Launch( Dragon dragon, bool plasma, Vector3 origin, Vector3 direction )
	{
		Launch( dragon.GameObject, origin, direction, plasma, plasma ? dragon.Plasma : dragon.Fireball,
			plasma ? dragon.PlasmaColors : dragon.FireColors, plasma ? dragon.PlasmaImpact : dragon.FireImpact, plasma ? dragon.PlasmaFlight : null, dragon.Arc, dragon.ArcSound );
	}

	internal static void Launch( GameObject owner, Vector3 origin, Vector3 direction, bool plasma, Model model, Color32[] colors, string impact, string flight, Model arc, string arcSound )
	{
		if ( model is not { IsError: false } ) return;
		var go = new GameObject( false, plasma ? "Plasma" : "Dragon fireball" )
			{ WorldPosition = origin, WorldRotation = Rotation.LookAt( direction ) };
		go.Tags.Add( "projectile" );
		go.AddComponent<TrailModelRenderer>().Model = model;
		if ( plasma ) ProjectileLight.Attach( go, bright: true );
		var shot = go.AddComponent<EnergyShot>();
		shot.owner = owner;
		shot.plasma = plasma;
		shot.direction = plasma ? direction.Normal : direction;
		shot.speed = plasma ? 1250 : Game.Random.Float( 900, 1200 );
		shot.colors = colors;
		shot.impact = impact;
		shot.arc = arc;
		shot.arcSound = arcSound;
		shot.age = 0;
		go.Enabled = true;
		if ( Networking.IsActive ) go.NetworkSpawn();
		if ( flight is not null ) MapAudio.Play( flight, origin );
	}

	private void GroundOut( Vector3 origin )
	{
		var targets = Scene.FindInPhysics( new Sphere( origin, 320 ) )
			.Select( go => go.GetComponentInParent<IDamageable>() ).OfType<Component>().Distinct();
		int count = 0;
		foreach ( var actor in targets )
		{
			if ( !actor.IsValid() || actor.GameObject == owner || ((IDamageable)actor).Health <= 0 ) continue;
			if ( !actor.GameObject.Tags.Has( "npc" ) && !actor.GetComponent<PlayerController>().IsValid() ) continue;
			var end = actor.GetComponent<Collider>()?.GetWorldBounds().Center ?? actor.WorldPosition;
			if ( origin.DistanceSquared( end ) > 320 * 320 || Scene.Trace.Ray( origin, end )
				.IgnoreGameObjectHierarchy( actor.GameObject ).WithoutTags( "npc", "player", "projectile", "trigger", "playerclip" ).Run().Hit ) continue;
			LightningBeam.DamageAlong( this, origin, end, 50, owner );
			if ( arc.IsValid() ) PlasmaArc.Show( origin, end, arc.ResourcePath );
			if ( arcSound is not null ) MapAudio.Play( arcSound, origin );
			if ( ++count == 5 ) break;
		}
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost ) return;
		if ( age >= (plasma ? 5.1f : 6) ) { GameObject.Destroy(); return; }
		if ( plasma && age < 0.1f ) return;
		var hit = ProjectileTrace.Move( this, direction, speed * Time.Delta, owner, true );
		if ( !hit.Hit && !hit.StartedSolid ) return;
		if ( hit.Surface?.HasTag( "sky" ) != true )
		{
			var attacker = owner.IsValid() ? owner : GameObject;
			var direct = hit.GameObject?.GetComponentInParent<IDamageable>();
			if ( plasma && direct is { Health: > 0 } )
				direct.OnDamage( new DamageInfo( Game.Random.Float( 80, 100 ) * (direct is Shambler ? 0.5f : 1), attacker, GameObject )
					{ Origin = hit.StartPosition, Position = WorldPosition } );
			Blast.Damage( this, attacker, WorldPosition, plasma ? 70 : 90, plasma ? direct : owner.IsValid() ? owner.GetComponent<IDamageable>() : null );
			if ( impact is not null ) MapAudio.Play( impact, WorldPosition );
			PaletteBurst.Show( WorldPosition, colors );
			if ( plasma ) GroundOut( hit.EndPosition - direction * 0.125f );
		}
		GameObject.Destroy();
	}
}
