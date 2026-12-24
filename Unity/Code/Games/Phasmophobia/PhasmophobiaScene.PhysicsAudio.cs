using Sandbox;
using Sandbox.Mounting;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityMount.Formats;
using UnityMount.Resources;

namespace UnityMount.Phasmophobia;

public sealed partial class PhasmophobiaMount
{
	// The player and map Footstep components serialize their banks in different orders.
	static readonly (string Name, string Basis, int PlayerBank, int MapBank)[] footstepBanks =
	[
		("fabric", "fabric", 0, 0),
		("default", "default", 2, 2),
		("wood", "wood", 4, 4),
		("stairs", "wood", -1, 6),
		("oldwood", "wood", 6, 7),
		("dirt", "dirt", 10, 9),
		("gravel", "dirt", 22, 23),
		("snow", "dirt", 12, 11),
		("truck", "metal", 14, 13),
		("wet", "default", 16, 15),
		// Keep grass physics and use the same compact-ground steps as dirt.
		("grass", "grass", 10, 9),
		("glass", "glass", 18, 19),
		("metal", "metal", 20, 21),
		("plastic", "plastic", 24, 25),
		("heavyconcrete", "default", 26, 27),
		("ceramic", "ceramic", -1, -1),
		("rubber", "rubber", -1, -1),
		("cardboard", "cardboard", -1, -1)
	];

	readonly HashSet<int> mountedFootsteps = [];
	readonly Dictionary<(int Level, long Object), string> impactOverrides = [];
	Asset[][] playerFootsteps;

	void ResetPhysicsAudio()
	{
		mountedFootsteps.Clear();
		impactOverrides.Clear();
		playerFootsteps = null;
	}

	static string FootstepResource( int level, string material ) => $"surfaces/level{level}/{material}.surface";

	internal string FootstepSurface( int level, string material )
	{
		if ( mountedFootsteps.Contains( level ) ) return $"mount://{Ident}/{FootstepResource( level, material )}";
		foreach ( var bank in footstepBanks )
			if ( bank.Name == material ) return bank.Basis;
		return material;
	}

	internal string CollisionSurface( int level, long obj, string material ) =>
		impactOverrides.TryGetValue( (level, obj), out var path ) ? path : FootstepSurface( level, material );

	void RegisterFootsteps( MountContext context, int level, UnityScene scene )
	{
		playerFootsteps ??= UnityAudio.ReadPlayerFootsteps( Content );
		IEnumerable<Asset> Bank( int player, int map )
		{
			if ( (uint)player < playerFootsteps.Length && playerFootsteps[player].Length > 0 ) return playerFootsteps[player];
			if ( (uint)map >= scene.FootstepClips.Length ) return [];
			return scene.FootstepClips[map].Select( clip => Content.Resolve( scene.File, clip, UnityClass.AudioClip ) ).OfType<Asset>();
		}

		var banks = new Dictionary<string, (string Basis, string Walk, string Run)>();
		foreach ( var (name, basis, playerBank, mapBank) in footstepBanks )
		{
			var path = $"sounds/footsteps/level{level}/{name}";
			var walk = RegisterSurfaceSound( context, path, Bank( playerBank, mapBank ) );
			// Stairs have a single map array. The other walking banks are
			// immediately followed by their jogging or sprinting variants.
			var run = playerBank < 0 ? null : RegisterSurfaceSound( context, $"{path}_run", Bank( playerBank + 1, mapBank + 1 ) );
			banks[name] = (basis, walk, run);
			context.Add( ResourceType.GameResource, FootstepResource( level, name ), new PhysicsAudioSurface( basis, walk, null, true, run ) );
		}

		PhasmophobiaSurfaces physics = null;
		foreach ( var input in scene.Behaviours.Values.Where( b => b.Type == "CollisionNoiseOverride" ) )
		{
			using var reader = input.Open();
			if ( UnityAudio.ReadClipArray( reader, input.Data.Length ) is not { Length: > 0 } clips ||
				reader.BaseStream.Position != input.Data.Length ) continue;
			if ( physics is null )
			{
				physics = new( Content, scene );
				physics.IndexRenderers();
			}
			if ( !banks.TryGetValue( physics.ForFootsteps( input.Object ), out var bank ) ) continue;
			var impact = RegisterSurfaceSound( context, $"sounds/impacts/level{level}/{input.Object}",
				clips.Select( clip => Content.Resolve( scene.File, clip, UnityClass.AudioClip ) ).OfType<Asset>() );
			if ( impact is null ) continue;
			var path = FootstepResource( level, $"impact_{input.Object}" );
			context.Add( ResourceType.GameResource, path, new PhysicsAudioSurface( bank.Basis, bank.Walk, impact, true, bank.Run ) );
			impactOverrides[(level, input.Object)] = $"mount://{Ident}/{path}";
		}
		mountedFootsteps.Add( level );
	}

	string RegisterPropImpact( MountContext context, PhasmophobiaProps.Model model )
	{
		var name = model.Path["models/".Length..];
		var sound = RegisterSurfaceSound( context, $"sounds/impacts/{name}", model.DropClips );
		if ( sound is null ) return null;
		var path = $"surfaces/impacts/{name}.surface";
		context.Add( ResourceType.GameResource, path, new PhysicsAudioSurface( model.Surface, null, sound, false ) );
		return $"mount://{Ident}/{path}";
	}

	string RegisterSurfaceSound( MountContext context, string path, IEnumerable<Asset> clips )
	{
		var samples = new List<string>();
		foreach ( var clip in clips )
		{
			RegisterSound( context, clip, false );
			samples.Add( $"mount://{Ident}/{AudioLoader.ResourcePath( clip, false )}.vsnd" );
		}
		if ( samples.Count == 0 ) return null;
		context.Add( ResourceType.GameResource, $"{path}.sound", new PhysicsAudioEvent( samples.ToArray() ) );
		return $"mount://{Ident}/{path}.sound";
	}

	sealed class PhysicsAudioEvent( string[] samples ) : ResourceLoader
	{
		protected override object Load()
		{
			if ( Application.IsHeadless ) return null;
			var files = samples.Select( SoundFile.Load ).Where( file => file is { IsValid: true } ).ToList();
			return files.Count > 0 ? new SoundEvent { Sounds = files, Volume = 1, Pitch = 1 } : null;
		}
	}

	sealed class PhysicsAudioSurface( string basis, string footsteps, string impact, bool mapSurface, string running = null ) : ResourceLoader
	{
		protected override object Load()
		{
			var native = GameResource.Load<Surface>( $"surfaces/{basis}.surface" ) ?? Surface.FindByName( basis ) ??
				GameResource.Load<Surface>( "surfaces/default.surface" ) ?? Surface.FindByName( "default" );
			// Mounted maps can load before the engine's surface library is populated.
			native ??= new Surface { Friction = 0.8f, Elasticity = 0.05f, Density = 2000 };
			var sounds = native.SoundCollection;
			if ( mapSurface )
			{
				// Melee weapons use ImpactHard before falling back to their own
				// hit sound. Core fabric and dirt define no hard or bullet event.
				var impactMaterial = basis switch { "fabric" => "cloth", "grass" => "grass", "dirt" => "dirt", _ => null };
				if ( impactMaterial is not null )
				{
					sounds.ImpactHard = GameResource.Load<SoundEvent>( $"sounds/impacts/melee/impact-melee-{impactMaterial}.sound" ) ?? sounds.ImpactHard;
					var bulletMaterial = basis == "grass" ? "dirt" : impactMaterial;
					sounds.Bullet = GameResource.Load<SoundEvent>( $"sounds/impacts/bullets/impact-bullet-{bulletMaterial}.sound" ) ?? sounds.Bullet;
				}
				sounds.ImpactSoft = sounds.ScrapeRough = sounds.ScrapeSmooth = null;
			}
			if ( footsteps is not null && GameResource.Load<SoundEvent>( footsteps ) is { } walking )
				sounds.FootLeft = sounds.FootRight = walking;
			if ( impact is not null && GameResource.Load<SoundEvent>( impact ) is { } drop )
				sounds.ImpactHard = sounds.ImpactSoft = drop;
			Surface Create() => new()
			{
				BaseSurface = native.ResourcePath ?? $"surfaces/{basis}.surface",
				Tags = native.Tags,
				Friction = native.Friction,
				Elasticity = native.Elasticity,
				Density = native.Density,
				RollingResistance = native.RollingResistance,
				BounceThreshold = native.BounceThreshold,
				FluidLinearDrag = native.FluidLinearDrag,
				FluidAngularDrag = native.FluidAngularDrag,
				AudioSurface = native.AudioSurface,
				PrefabCollection = native.PrefabCollection,
				ScrapeEffects = native.ScrapeEffects,
				Splatter = native.Splatter,
				SoundCollection = sounds
			};
			var surface = Create();
			if ( running is not null && GameResource.Load<SoundEvent>( running ) is { } sprint )
			{
				sounds.FootLeft = sounds.FootRight = sprint;
				MountedFootsteps.Register( surface, Create() );
			}
			return surface;
		}
	}
}

// The native controller chooses FootLeft or FootRight at animation time.
// Select a private variant on that controller only. Never change the shared
// collision surface or replace the game's volume, mixer or animation events.
public sealed class MountedFootsteps : Component
{
	sealed record Pair( Surface Walk, Surface Run );
	static readonly ConditionalWeakTable<Surface, Pair> variants = new();

	internal static void Register( Surface walk, Surface run )
	{
		var pair = new Pair( walk, run );
		variants.Add( walk, pair );
		variants.Add( run, pair );
	}

	protected override void OnUpdate() => Select( true );
	protected override void OnDisabled() => Select( false );

	void Select( bool enabled )
	{
		if ( Application.IsHeadless || !Scene.IsValid() ) return;
		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
		{
			if ( player.GroundSurface is not { } surface || !variants.TryGetValue( surface, out var pair ) ) continue;
			var running = enabled && player.RunSpeed > player.WalkSpeed &&
				player.WishVelocity.WithZ( 0 ).Length > (player.WalkSpeed + player.RunSpeed) * 0.5f;
			var selected = running ? pair.Run : pair.Walk;
			if ( surface != selected ) player.GroundSurface = selected;
		}
	}
}
