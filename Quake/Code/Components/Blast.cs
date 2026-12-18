namespace Quake;

internal interface IBlastResistance
{
	float BlastDamageScale { get; }
}

[Library]
internal static partial class Blast
{
	internal static float ScaleDamage( Component target, float amount ) =>
		target is IBlastResistance resistance ? amount * resistance.BlastDamageScale : amount;

	internal static void Damage( Component source, GameObject attacker, Vector3 origin, float damage, Component.IDamageable ignore = null, bool discharge = false )
	{
		var targets = source.Scene.FindInPhysics( new Sphere( origin, damage + 40 ) )
			.Select( obj => obj.GetComponentInParent<Component.IDamageable>() ).OfType<Component>().Distinct().ToArray();
		bool copper = source.Scene.GetAllComponents<LevelTransition>().Any( level => level.CopperDamageTraces
			&& LevelTransition.MapRoot( level ) is not null );
		foreach ( var target in targets )
		{
			if ( !target.IsValid() || ReferenceEquals( target, ignore ) ) continue;
			if ( discharge && target.GetComponent<Mods.Hipnotic.Wetsuit>() is { Effective: true } ) continue;
			var player = target.GetComponent<PlayerController>();
			var center = player.IsValid() ? player.WorldPosition + Vector3.Up * 28
				: target.GetComponent<Collider>()?.GetWorldBounds().Center ?? target.WorldPosition;
			float distance = center.Distance( origin );
			float amount = damage - distance * 0.5f;
			if ( distance > damage + 40 || amount <= 0 ) continue;
			if ( target.GameObject == attacker ) amount *= 0.5f;
			amount = ScaleDamage( target, amount );
			if ( !DamageRules.CanDamage( source, origin, target.GameObject, copper ) ) continue;
			PushPlayer( player, origin, DamageRules.FromAttacker( amount, attacker ) );
			((Component.IDamageable)target).OnDamage( new DamageInfo( amount, attacker, source.GameObject )
			{ Origin = origin, Position = center, Tags = ["explosion", "quake_blast"] } );
		}
	}

	internal static void PushPlayer( PlayerController player, Vector3 origin, float damage )
	{
		if ( !player.IsValid() ) return;
		var velocity = (player.WorldPosition + Vector3.Up * 24 - origin).Normal * (damage * 8);
		if ( player.IsProxy && player.Network.Owner is { } owner )
		{
			using var recipient = Rpc.FilterInclude( owner );
			PushOwner( player, velocity );
		}
		else Push( player, velocity );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void PushOwner( PlayerController player, Vector3 velocity )
	{
		if ( player.IsValid() && !player.IsProxy ) Push( player, velocity );
	}

	private static void Push( PlayerController player, Vector3 velocity )
	{
		if ( !player.Body.IsValid() ) return;
		if ( velocity.z > 0 ) player.PreventGrounding( 0.1f );
		player.Body.Velocity += velocity;
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	internal static void Show( string path, Vector3 position, float framesPerSecond = 0, bool flash = false )
	{
		if ( Application.IsHeadless ) return;
		if ( flash ) ExplosionLight.Spawn( position );
		if ( path is null || GameResource.Load<Sprite>( path ) is not { } sprite ) return;
		var go = new GameObject( true, "Explosion" ) { NetworkMode = NetworkMode.Never, WorldPosition = position };
		var renderer = go.AddComponent<SpriteRenderer>();
		renderer.Sprite = sprite;
		var animation = sprite.Animations[0];
		if ( framesPerSecond <= 0 ) framesPerSecond = animation.FrameRate;
		renderer.PlaybackSpeed = framesPerSecond / animation.FrameRate;
		var texture = animation.Frames[0].Texture;
		renderer.Size = new Vector2( System.Math.Max( texture.Width, texture.Height ) );
		renderer.Shadows = false;
		go.AddComponent<TemporaryEffect>().DestroyAfterSeconds = animation.Frames.Count / framesPerSecond;
	}
}
