using Sandbox;
using Sandbox.Mounting;
using System.Collections.Generic;
using System.Linq;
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
	Asset[][] playerFootsteps;

	void ResetPhysicsAudio()
	{
		mountedFootsteps.Clear();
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

	void RegisterFootsteps( MountContext context, int level, UnityScene scene )
	{
		playerFootsteps ??= UnityAudio.ReadPlayerFootsteps( Content );
		foreach ( var (name, basis, playerBank, mapBank) in footstepBanks )
		{
			var clips = playerBank >= 0 && playerBank < playerFootsteps.Length && playerFootsteps[playerBank].Length > 0
				? playerFootsteps[playerBank]
				: mapBank >= 0 && mapBank < scene.FootstepClips.Length
					? scene.FootstepClips[mapBank].Select( clip => Content.Resolve( scene.File, clip, UnityClass.AudioClip ) ).OfType<Asset>()
					: [];
			var sound = RegisterSurfaceSound( context, $"sounds/footsteps/level{level}/{name}", clips );
			context.Add( ResourceType.GameResource, FootstepResource( level, name ), new PhysicsAudioSurface( basis, sound, null, true ) );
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
		foreach ( var clip in clips.Distinct() )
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

	sealed class PhysicsAudioSurface( string basis, string footsteps, string impact, bool mapSurface ) : ResourceLoader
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
			return new Surface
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
		}
	}
}
