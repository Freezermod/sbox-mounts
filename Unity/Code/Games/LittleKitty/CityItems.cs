namespace Unity.LittleKitty;

/// <summary>Something to pick up or play with.</summary>
/// <param name="Object">The name of the object that has its model.</param>
/// <param name="Build">Adds what it does.</param>
internal sealed record CityItem( string Name, string Title, string Object, Action<GameObject> Build );

internal static class CityItems
{
	static CityItem Food( string name, string title, string model, float health ) => new( name, title, model, go => go.AddComponent<CityFood>().Healing = health );
	static CityItem Toy( string name, string title, string model, string sound ) => new( name, title, model, go => go.AddComponent<SqueakyToy>().Squeak = sound );
	static CityItem Treasure( string name, string title, string model, string sound ) => new( name, title, model, go => go.AddComponent<CityTreasure>().PickupSound = sound );

	static readonly CityItem[] All =
	[
		Food( "fish", "Fish", "SM_Food_Fishy_Red", 25 ),
		Food( "milk", "Milk", "SM_Food_MilkBottle_Hiccup", 20 ),
		Food( "chicken_leg", "Chicken Leg", "SM_Food_ChickenLeg_Spicy", 20 ),
		Food( "hotdog", "Hotdog", "SM_Food_HotDog", 20 ),
		Food( "shrimp_skewer", "Shrimp Skewer", "SM_Food_Shrimp_Sneeze", 15 ),
		Food( "squid_on_a_stick", "Squid-On-A-Stick", "SM_Food_Squid_Dizzy", 15 ),
		Food( "sandwich", "Sandwich", "SM_Food_Sandwich_Peds", 15 ),
		Food( "bagel", "Bagel", "SM_Prop_Food_Bagel_01", 10 ),
		Food( "bread", "Bread", "SM_Food_Bread_01", 10 ),
		Food( "apple", "Apple", "SM_Prop_Food_Apple_01", 10 ),
		Food( "banana", "Banana", "SM_Prop_Banana_01", 10 ),
		Treasure( "shiny", "Shiny", "Shiny_Model_Coin_Cat", "hud_shiny_collect" ),
		Treasure( "blue_feather", "Blue Feather", "Item_Feather_Blue", "sfx_smallBird_feather_pickUp" ),
		Treasure( "orange_feather", "Orange Feather", "Item_Feather_Orange", "sfx_smallBird_feather_pickUp" ),
		new( "gacha_capsule", "Gacha Capsule", "GachaCapsule", go => go.AddComponent<GachaCapsule>() ),
		new( "balloon", "Balloon", "BirthdayBalloon_NoString_Breakable_1", go => go.AddComponent<CityBalloon>() ),
		Toy( "rubber_duck", "Rubber Duck", "Toy_RubberDuck", "RubberDuck_Pickup_temp" ),
		Toy( "bird_plush", "Bird Plush", "SM_Prop_Plush_SnackoNobuJr", "sfx_birdPlush" )
	];

	internal static readonly Dictionary<string, CityItem> ByObject = All.ToDictionary( i => i.Object );
}

/// <summary>An item that does something when a player uses it.</summary>
[Hide]
public abstract class CityUsable : Component, Component.IPressable
{
	protected abstract (string Title, string Icon) Action { get; }

	/// <summary>Called on the host.</summary>
	protected abstract void OnUse( GameObject player );

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) => new( Action.Title, Action.Icon, GameObject.Name );

	bool IPressable.Press( IPressable.Event e )
	{
		Use( e.Source.GameObject );
		return true;
	}

	[Rpc.Host]
	void Use( GameObject player )
	{
		if ( player.IsValid() && player.WorldPosition.Distance( WorldPosition ) < 200 ) OnUse( player );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	protected void PlaySound( string name, Vector3 position ) => CitySounds.Play( name, position );
}

/// <summary>Food that makes whoever eats it feel better.</summary>
[Hide]
public sealed class CityFood : CityUsable
{
	[Property] public float Healing { get; set; }
	protected override (string, string) Action => ("Eat", "restaurant");

	protected override void OnUse( GameObject player )
	{
		if ( player.Root.Components.GetAll<IDamageable>().FirstOrDefault( d => d.MaxHealth > 0 ) is { Health: > 0 } eater )
			eater.Health = Math.Max( eater.Health, Math.Min( eater.Health + Healing, eater.MaxHealth ) );
		PlaySound( "Food Eat", WorldPosition );
		GameObject.Destroy();
	}
}

/// <summary>Shiny things and feathers, which are picked up by walking into them.</summary>
[Hide]
public sealed class CityTreasure : CityUsable, Component.ICollisionListener
{
	[Property] public string PickupSound { get; set; }
	protected override (string, string) Action => ("Pick up", "back_hand");

	protected override void OnUse( GameObject player )
	{
		PlaySound( PickupSound, WorldPosition );
		GameObject.Destroy();
	}

	void ICollisionListener.OnCollisionStart( Collision collision )
	{
		if ( Networking.IsHost && collision.Other.GameObject?.Root is { } other && other.Tags.Has( "player" ) ) OnUse( other );
	}
}

/// <summary>A capsule from a vending machine, with a surprise hat.</summary>
[Hide]
public sealed class GachaCapsule : CityUsable
{
	/// <summary>Hats are modelled at all kinds of sizes.</summary>
	const float HatSize = 11;

	protected override (string, string) Action => ("Open", "redeem");

	protected override void OnUse( GameObject player )
	{
		PlaySound( "sfx_gachaBall_open", WorldPosition );
		var hats = Mount.Current?.Hats;
		if ( hats is { Length: > 0 } && Model.Load( Game.Random.FromArray( hats ).Path ) is { IsError: false } model )
		{
			var size = model.Bounds.Size;
			var hat = new GameObject( true, "Hat" ) { WorldPosition = WorldPosition, WorldRotation = Rotation.FromYaw( WorldRotation.Yaw() ), NetworkMode = NetworkMode.Object };
			hat.Tags.Add( "removable" );
			hat.WorldScale = HatSize / Math.Max( size.x, Math.Max( size.y, size.z ) );
			hat.AddComponent<ModelRenderer>().Model = model;
			var box = hat.AddComponent<BoxCollider>();
			box.Center = model.Bounds.Center;
			box.Scale = size;
			hat.AddComponent<Rigidbody>().Velocity = Vector3.Up * 120;
			hat.NetworkSpawn( null );
		}
		GameObject.Destroy();
	}
}

/// <summary>A toy that makes a noise when it's squeezed or dropped.</summary>
[Hide]
public sealed class SqueakyToy : CityUsable, Component.ICollisionListener
{
	const float SqueakSpeed = 120;

	[Property] public string Squeak { get; set; }
	protected override (string, string) Action => ("Squeeze", "toys");
	TimeUntil next;

	protected override void OnUse( GameObject player ) => PlaySound( Squeak, WorldPosition );

	void ICollisionListener.OnCollisionStart( Collision collision )
	{
		if ( !Networking.IsHost || !next || Math.Abs( collision.Contact.NormalSpeed ) < SqueakSpeed ) return;
		next = 0.3f;
		PlaySound( Squeak, WorldPosition );
	}
}

/// <summary>Floats up slowly, and pops when something hurts it.</summary>
[Hide]
public sealed class CityBalloon : Component, Component.IDamageable
{
	const float Lift = -0.04f;

	protected override void OnStart()
	{
		var body = GetComponent<Rigidbody>();
		body.GravityScale = Lift;
		body.LinearDamping = 1;
		body.AngularDamping = 1;
	}

	void IDamageable.OnDamage( in DamageInfo damage )
	{
		if ( !Networking.IsHost || GameObject.IsDestroyed ) return;
		Pop( WorldPosition );
		GameObject.Destroy();
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void Pop( Vector3 position ) => CitySounds.Play( "sfx_balloon_pop", position );
}
