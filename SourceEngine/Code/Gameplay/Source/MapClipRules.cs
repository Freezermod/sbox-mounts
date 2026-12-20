using Sandbox.Physics;

namespace Source1;

public sealed class MapClipRules : Component
{
	internal const string PlayerClip = "source1_playerclip";
	internal const string NpcClip = "source1_npcclip";
	internal const string ActorClip = "source1_actorclip";
	internal const string Debris = "source1_debris";
	internal const string CableKnot = "source1_cableknot";
	internal const string WeaponPickup = "source1_weapon";

	protected override void OnEnabled() => Ensure( Scene );

	internal static void Ensure( Scene scene )
	{
		var world = scene.PhysicsWorld;
		if ( world?.CollisionRules is {} rules && rules is not Rules )
			world.CollisionRules = new Rules( rules );
	}

	private sealed class Rules : CollisionRules
	{
		public Rules( CollisionRules original )
		{
			// PlayerController sweeps with every tag on the player. A default of Ignore
			// would let an unrelated tag veto the player's collision with the ramp.
			Defaults = new()
			{
				[PlayerClip] = Result.Collide,
				[ActorClip] = Result.Collide
			};
			foreach ( var (tag, result) in original.Defaults )
				Defaults.TryAdd( tag, result );
			Defaults[CableKnot] = Defaults[NpcClip] = Result.Ignore;

			Pairs = new( original.Pairs );
			// Restrict the clips to the actor types in the BSP mask. Use the game's
			// collision groups so custom weapons and projectiles obey the same rules.
			foreach ( var tag in original.Tags.Append( Debris ).Append( WeaponPickup ) )
				Pairs[(PlayerClip, tag)] = Pairs[(ActorClip, tag)] = Result.Ignore;
			Pairs[(PlayerClip, "player")] = Pairs[(ActorClip, "player")] = Result.Collide;
			Pairs[(PlayerClip, "npc")] = Result.Ignore;
			Pairs[(NpcClip, "npc")] = Pairs[(ActorClip, "npc")] = Result.Collide;
			// Source break debris can pass through other debris as the pieces separate.
			Pairs[(Debris, Debris)] = Result.Ignore;
			// A weapon can touch the player for pickup without pushing either physics body.
			Pairs[(WeaponPickup, "player")] = Result.Trigger;
			OnValidate();
		}
	}
}
