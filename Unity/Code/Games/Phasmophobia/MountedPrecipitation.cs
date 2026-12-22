using Sandbox;
using System;
using System.IO;
using UnityMount.Formats;
using UnityMount.Resources;

namespace UnityMount.Phasmophobia;

public sealed class MountedPrecipitation : Component, Component.ExecuteInEditor
{
	[ConVar( "phasmophobia_precipitation", Help = "Rain and snow density (0 off, 1 normal, 2 maximum)." )]
	public static float Density { get; set; } = 1;

	[Property] public ParticleEffect Effect { get; set; }
	[Property] public ParticleSpriteRenderer Renderer { get; set; }

	const float Unit = UnityCoordinates.UnitsPerMeter;
	const float Radius = 12 * Unit;
	const float Above = 8 * Unit;
	const float Below = 4 * Unit;
	const int Budget = 6000;

	UnityPrecipitation.Layer layer;
	UnityPrecipitation.Roof roof;
	PrecipitationCover cover;
	Asset? currentField;
	Vector3 center, half, truck, truckHalf, fieldCenter, fieldSize, first, second;
	Vector3 eye;
	float rate, fraction, ground, step, opacity;
	bool prime;
	float density;
	Transform transform;

	internal void StopEmission()
	{
		GameObject.Enabled = false;
		if ( Effect.IsValid() ) Effect.Clear();
	}

	internal void Select( UnityPrecipitation.Layer candidate, UnityWeather profile, float intensity, PrecipitationCover geometry )
	{
		StopEmission();
		if ( !Effect.IsValid() || !Renderer.IsValid() || Application.IsHeadless ) return;
		layer = candidate;
		cover = geometry;
		try
		{
			if ( currentField != layer.Field )
			{
				roof = UnityPrecipitation.ReadRoof( layer.Field );
				currentField = layer.Field;
			}
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			Log.Warning( $"Could not read precipitation collision field. {error.Message}" );
			return;
		}

		var path = VfxTextureLoader.ResourcePath( layer.Sprite, PhasmophobiaMount.SingleFrame, 0 );
		var texture = Texture.Load( $"mount://phasmophobia/{path}.vtex" );
		if ( !texture.IsValid() || texture.IsError ) return;
		Renderer.Sprite = Sprite.FromTexture( texture );
		center = UnityCoordinates.Position( layer.Center );
		half = UnityCoordinates.Size( layer.Size ) * 0.5f;
		truck = UnityCoordinates.Position( layer.Truck );
		truckHalf = UnityCoordinates.Size( layer.TruckSize ) * 0.5f;
		fieldCenter = UnityCoordinates.Position( layer.FieldCenter );
		fieldSize = UnityCoordinates.Size( layer.FieldSize );
		ground = layer.Ground * Unit;
		first = UnityCoordinates.Position( layer.Slow );
		second = UnityCoordinates.Position( layer.Fast );
		var color = profile.Color( layer.Snow ? "snowColor" : "rainColor" );
		var tint = color.X + color.Y + color.Z > 0 ? new Color( color.X, color.Y, color.Z ) : Color.White;
		opacity = layer.Alpha * (color.W > 0 ? color.W : 1);

		Effect.Lifetime = layer.Snow ? 7 : 1;
		Effect.MaxParticles = Budget;
		Effect.LocalSpace = 0;
		Effect.ApplyShape = true;
		Effect.InitialScale = new ParticleFloat( layer.Minimum * Unit, layer.Maximum * Unit );
		Effect.Scale = 1;
		Effect.ApplyColor = true;
		Effect.Tint = tint;
		Effect.ApplyAlpha = false;
		Effect.ApplyRotation = layer.Snow;
		Effect.InitialRoll = new ParticleFloat( 0, 360 );
		Effect.Roll = layer.Snow ? 120 : 0;
		Renderer.FaceVelocity = !layer.Snow;
		Renderer.Lighting = layer.Snow;
		Renderer.Additive = !layer.Snow;
		Renderer.Shadows = false;
		Renderer.CameraFadeNear = 0.25f * Unit;
		Renderer.CameraFadeFar = 0.85f * Unit;
		Renderer.DepthFeather = 0.08f * Unit;

		// Preserve density over the camera neighbourhood rather than
		// simulating the graph's entire map area on the CPU.
		rate = layer.Rate * intensity * MathF.PI * Radius * Radius / (4 * half.x * half.y);
		prime = true;
		fraction = 0;
		GameObject.Enabled = true;
	}

	protected override void OnEnabled()
	{
		if ( !Effect.IsValid() || Application.IsHeadless ) return;
		Effect.OnPreStep += Emit;
		Effect.OnStep += Advance;
	}

	protected override void OnDisabled()
	{
		if ( !Effect.IsValid() ) return;
		Effect.OnPreStep -= Emit;
		Effect.OnStep -= Advance;
	}

	float Surface( Vector3 p )
	{
		var h = Math.Max( ground, cover?.Height( p ) ?? ground );
		var uv = (p - fieldCenter) / fieldSize;
		var top = roof.Height( 0.5f - uv.y, 0.5f + uv.x );
		if ( top >= 0 ) h = Math.Max( h, fieldCenter.z + (top - 0.5f) * fieldSize.z );
		if ( Math.Abs( p.x - truck.x ) <= truckHalf.x && Math.Abs( p.y - truck.y ) <= truckHalf.y )
			h = Math.Max( h, truck.z + truckHalf.z );
		return h + layer.Maximum * Unit * 0.5f;
	}

	void Emit( float elapsed )
	{
		if ( roof is null || elapsed <= 0 || !Scene.Camera.IsValid() ) return;
		transform = WorldTransform;
		var camera = transform.PointToLocal( Scene.Camera.WorldPosition );
		if ( eye.Distance( camera ) > Radius ) prime = true;
		eye = camera;
		step = elapsed;
		density = float.IsFinite( Density ) ? Math.Clamp( Density, 0, 2 ) : 1;
		if ( density == 0 )
		{
			prime = true;
			return;
		}

		var top = Math.Min( eye.z + Above, center.z + half.z );
		var bottom = Math.Max( eye.z - Below, ground );
		if ( top <= bottom ) return;
		var speed = Math.Max( 1, -(first.z + second.z) * 0.5f );
		var duration = (top - bottom) / speed;
		// Apply the user multiplier after limiting the base rate so lower
		// settings still reduce work when slow flakes saturate the budget.
		var perSecond = Math.Min( rate, Budget / duration ) * density;
		fraction += perSecond * (prime ? duration : Math.Min( elapsed, 0.1f ));
		var count = Math.Min( (int)fraction, Budget - Effect.ParticleCount );
		fraction -= MathF.Floor( fraction );

		for ( int i = 0; i < count; i++ )
		{
			var angle = Random.Shared.NextSingle() * MathF.Tau;
			var r = Radius * MathF.Sqrt( Random.Shared.NextSingle() );
			var p = new Vector3( eye.x + r * MathF.Cos( angle ), eye.y + r * MathF.Sin( angle ), top );
			var velocity = first + (second - first) * new Vector3( Random.Shared.NextSingle(), Random.Shared.NextSingle(), Random.Shared.NextSingle() );
			p.z -= Random.Shared.NextSingle() * (prime ? top - bottom : -velocity.z * elapsed);
			if ( Math.Abs( p.x - center.x ) > half.x || Math.Abs( p.y - center.y ) > half.y ||
				p.z < bottom || p.z <= Surface( p ) ) continue;
			var particle = Effect.Emit( transform.PointToWorld( p ), elapsed );
			particle.Velocity = transform.Rotation * velocity;
			particle.Alpha = opacity;
		}
		prime = false;
	}

	void Advance( Particle particle, float _ )
	{
		if ( layer.Snow )
		{
			var phase = particle.Age * 3 + particle.Rand( 791, 100 ) * MathF.Tau;
			particle.Position += new Vector3( MathF.Sin( phase ), MathF.Cos( phase * 1.3f ), 0 ) * (step * Unit * 0.4f);
		}

		// OnStep precedes native velocity integration. Test the position that
		// will be drawn, or fast drops penetrate the roof for one frame.
		var p = transform.PointToLocal( particle.Position + particle.Velocity * step );
		var distance = (p - eye).WithZ( 0 ).LengthSquared;
		if ( density == 0 || distance > Radius * Radius || p.z < eye.z - Below ||
			Math.Abs( p.x - center.x ) > half.x || Math.Abs( p.y - center.y ) > half.y || p.z <= Surface( p ) )
		{
			particle.Alpha = 0;
			particle.Velocity = Vector3.Zero;
			particle.Kill();
			return;
		}
		particle.Alpha = opacity * Math.Clamp( (1 - distance / (Radius * Radius)) * 3, 0, 1 );
	}
}
