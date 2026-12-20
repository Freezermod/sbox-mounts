using static Source1.Portal.TestChamber;

namespace Source1.Portal2;

[Library]
public static class TestChamber
{
	[Entities.Definitions]
	public static IEnumerable<EntityDefinition> All()
	{
		const string cores = "npcs/personality_sphere/personality_sphere_skins";
		yield return Core( "portal2", "wheatley", "Wheatley", "npcs/personality_sphere/personality_sphere", 0, "sphere_idle_neutral", "sphere03.demosphereintro" );
		yield return Core( "portal2", "space", "Space Core", cores, 2, "core01_idle", "core01.space" );
		yield return Core( "portal2", "fact", "Fact Core", cores, 3, "core03_idle", "core02.fact" );
		yield return Core( "portal2", "adventure", "Adventure Core", cores, 1, "core02_idle", "core03.babble" );

		yield return Item( "portal2", "antique_cube", "Antique Weighted Cube", "props_underground/underground_weighted_cube" );
		yield return Item( "portal2", "reflection_cube", "Laser Redirection Cube", "props/reflection_cube", p => p.Root.AddComponent<ReflectionCube>() );
		yield return Item( "portal2", "laser_emitter", "Thermal Discouragement Beam", "props/laser_emitter", p =>
		{
			p.Root.GetComponent<Rigidbody>( true ).MotionEnabled = false;
			p.Root.AddComponent<LaserEmitter>();
		} );
		yield return Item( "portal2", "laser_catcher", "Laser Catcher", "props/laser_catcher", p =>
		{
			p.Root.GetComponent<Rigidbody>( true ).MotionEnabled = false;
			p.Root.AddComponent<LaserCatcher>();
		} );
		yield return Button( "portal2", "floor_button", "Super Button", "props/portal_button" );
		yield return Button( "portal2", "underground_button", "Underground Floor Button", "props_underground/underground_floor_button", true );
		yield return Plate( "faith_plate", "Aerial Faith Plate", false );
		yield return Plate( "faith_plate_vertical", "Vertical Aerial Faith Plate", true );
	}

	static EntityDefinition Plate( string name, string title, bool vertical ) =>
		new( "portal2", EntityKind.Building, name, title, "models/props/faith_plate.mdl", "idle" )
		{
			Build = p =>
			{
				p.Root.NetworkMode = NetworkMode.Object;
				p.AddModel( p.Root );
				var plate = p.Root.AddComponent<BoxCollider>();
				plate.Scale = new( 128, 64, 8 );
				plate.Center = Vector3.Up * 3;
				Trigger<FaithPlate>( p, new( 120, 56, 16 ), 7 ).Vertical = vertical;
			}
		};
}
