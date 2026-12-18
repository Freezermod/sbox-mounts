using System;

namespace Quake;

// EF_DIMLIGHT and EF_BRIGHTLIGHT vary the radius each frame. Only the trail particles use palette colours.
[Hide]
public sealed class ProjectileLight : PointLight
{
	[Property] public bool Bright { get; set; }

	internal static void Attach( GameObject projectile, bool bright = false )
	{
		var source = bright ? new GameObject( projectile, true, "Plasma light" )
			{ WorldPosition = projectile.WorldPosition + Vector3.Up * 16 } : projectile;
		var light = source.AddComponent<ProjectileLight>();
		light.Bright = bright;
		light.Radius = bright ? 400 : 200;
		light.Shadows = false;
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( !Application.IsHeadless ) Radius = (Bright ? 400 : 200) + Game.Random.Int( 0, 31 );
	}
}

[Hide]
public sealed class TrailModelRenderer : ModelRenderer
{
	protected override void OnStart()
	{
		base.OnStart();
		MissileTrail.Attach( this );
	}
}

[Hide]
public sealed class MissileTrail : Component
{
	private enum Kind { Rocket = 1, Grenade = 2, Blood = 4, Scrag = 16, Flesh = 32, Knight = 64, Vore = 128 }
	private static readonly Kind[] Priority = [Kind.Blood, Kind.Flesh, Kind.Scrag, Kind.Knight, Kind.Rocket, Kind.Grenade, Kind.Vore];
	private Kind kind;
	private int emitted;
	private static readonly int[] Ramp = [109, 107, 6, 5, 4, 3];
	private static Sprite dot;
	private GameObject missile;
	private ParticleEffect particles;
	private PointLight light;
	private byte[] palette;
	private Vector3 last;
	private float carry;

	internal static void Attach( ModelRenderer source )
	{
		if ( Application.IsHeadless || source.Model is not { ResourcePath: { } path } ) return;
		if ( Sandbox.Mounting.Directory.Get( "quake" )?.GetByPath( path ) is not AliasModel model ) return;
		var kind = Array.Find( Priority, flag => (model.Effects & (int)flag) != 0 );
		if ( kind == 0 ) return;
		var go = new GameObject( false, "Missile trail" ) { NetworkMode = NetworkMode.Never, WorldPosition = source.WorldPosition };
		var trail = go.AddComponent<MissileTrail>();
		trail.last = source.WorldPosition;
		trail.missile = source.GameObject;
		trail.kind = kind;
		trail.palette = model.Palette;
		bool rocket = kind == Kind.Rocket;
		if ( rocket )
		{
			trail.light = go.AddComponent<PointLight>();
			trail.light.Radius = 200;
			trail.light.Shadows = false;
		}
		var effect = trail.particles = go.AddComponent<ParticleEffect>();
		effect.Lifetime = kind switch
		{
			Kind.Rocket => new ParticleFloat( 0.6f, 1.2f ),
			Kind.Grenade => new ParticleFloat( 0.2f, 0.8f ),
			Kind.Scrag or Kind.Knight => 0.5f,
			Kind.Vore => 0.3f,
			_ => 2f
		};
		effect.Force = kind is Kind.Rocket or Kind.Grenade or Kind.Blood or Kind.Flesh;
		effect.ForceDirection = Vector3.Up * (kind is Kind.Blood or Kind.Flesh ? -40 : 40);
		if ( kind is Kind.Rocket or Kind.Grenade ) effect.OnPostStep = trail.UpdateColors;
		var renderer = go.AddComponent<ParticleSpriteRenderer>();
		renderer.Sprite = dot ??= Sprite.FromTexture( Texture.White );
		renderer.Opaque = true;
		go.Enabled = true;
	}

	protected override void OnUpdate()
	{
		if ( !missile.IsValid() )
		{
			if ( light.IsValid() ) light.Enabled = false;
			if ( particles.ParticleCount == 0 ) GameObject.Destroy();
			return;
		}

		var position = missile.WorldPosition;
		var delta = position - last;
		float length = delta.Length;
		if ( length <= 0 ) return;
		WorldPosition = position;
		var direction = delta / length;
		for ( ; carry < length && !particles.IsFull; carry += kind == Kind.Flesh ? 6 : 3 )
		{
			int spread = kind switch { Kind.Vore => 8, Kind.Scrag or Kind.Knight => 0, _ => 3 };
			var point = last + direction * carry;
			if ( spread > 0 ) point += new Vector3( Game.Random.Int( -spread, spread - 1 ), Game.Random.Int( -spread, spread - 1 ), Game.Random.Int( -spread, spread - 1 ) );
			if ( particles.Emit( point, 0 ) is not { } p ) continue;
			p.Size = Vector3.One * 1.5f;
			if ( kind is Kind.Scrag or Kind.Knight )
			{
				p.Color = ColorAt( (kind == Kind.Scrag ? 52 : 230) + ((emitted & 4) << 1) );
				p.Velocity = new Vector3( direction.y, -direction.x, 0 ) * ((emitted++ & 1) == 0 ? 30 : -30);
			}
			else if ( kind is Kind.Rocket or Kind.Grenade ) SetColor( p );
			else p.Color = ColorAt( (kind == Kind.Vore ? 152 : 67) + Game.Random.Int( 0, 3 ) );
		}
		carry = Math.Max( 0, carry - length );
		last = position;
	}

	private void UpdateColors( float delta )
	{
		foreach ( var p in particles.Particles ) SetColor( p );
	}

	private void SetColor( Particle p )
	{
		int remaining = (int)MathF.Ceiling( (p.DeathTime - p.BornTime - p.Age) * 5 );
		p.Color = ColorAt( Ramp[Math.Clamp( Ramp.Length - remaining, 0, Ramp.Length - 1 )] );
	}

	private Color32 ColorAt( int index )
	{
		index *= 3;
		return new( palette[index], palette[index + 1], palette[index + 2], 255 );
	}
}
