namespace Source1.Tf2;

public sealed partial class Mount : SourceGameMount
{
	protected override string ContentDirectory => "tf";
	public override string Ident => "tf2";
	public override string Title => "Team Fortress 2";
	public override long AppId => 440;
	// MvM robot voices live in separate sound banks outside the base game manifest.
	private protected override IEnumerable<string> AdditionalSoundScripts => ["scripts/game_sounds_vo_mvm.txt", "scripts/game_sounds_vo_mvm_mighty.txt"];

	protected override string WeaponScriptPrefix => "scripts/tf_weapon_";
	protected override string WeaponScriptKey => "E2NcUkG2";
	private protected override (string Title, int? Capacity) AmmoDefaults( string ammo ) =>
		ammo == "TF_AMMO_PRIMARY" ? ("Primary Ammo", 200) : base.AmmoDefaults( ammo );

	internal override void ApplyWeaponDefaults( BaseCombatWeapon weapon, WeaponSetup setup, string worldModel )
	{
		// Apply robot_giant.pop attributes after the weapon script has supplied the base values.
		if ( weapon.Holder is not Character npc || npc.GetComponent<Mercenary>() is not { Giant: true } ) return;
		switch ( weapon )
		{
			case Launcher { Round: Payload.Grenade }: weapon.PrimaryDelay *= 0.75f; break;
			case Minigun: setup.NpcDamageScale = 1.5f; break;
			case MediGun: setup.NpcDamageScale = 200; break;
		}
	}

	internal override Component CreateMapPoint( MapEntity entity, GameObject world, BspFile bsp, string contentRoot )
	{
		if ( entity.Get( "classname" ) != "filter_activator_tfteam" || entity.Get( "targetname" ) is not { Length: > 0 } name ) return null;

		var filter = new GameObject( world, true, name ).AddComponent<TeamFilter>();
		filter.Team = entity.Integer( "TeamNum" );
		filter.Negated = entity.Get( "Negated" ) is "1" or "Disallow entities that match criteria";
		return filter;
	}

	internal override void PlayNpcEvent( Sandbox.Npcs.BaseNpc npc, SourceModelSequenceData sequence, SourceModelSequenceData.Event evt, AnimationPlayer player )
	{
		if ( evt.Id == 7001 && npc is Character actor ) actor.PlayFootstep( evt.Options == "left" );
	}
}
