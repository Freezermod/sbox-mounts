namespace Source1.Tf2;

[Hide]
public sealed class TeamFilter : ActivatorFilter
{
	[Property] public int Team { get; set; }

	protected override bool? Matches( GameObject actor )
	{
		if ( !actor.IsValid() ) return false;

		// Sandbox players have no TF team. Let them use either base's player triggers.
		if ( actor.GetComponent<PlayerController>().IsValid() ) return Team is 2 or 3;
		if ( actor.GetComponent<Character>() is { } npc ) return Team == (npc.Blue ? 3 : 2);
		if ( actor.GetComponent<Building>() is { } building ) return Team == (building.Blue ? 3 : 2);
		return false;
	}
}
