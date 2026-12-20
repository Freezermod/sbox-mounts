namespace Source1.Portal;

[Library]
public static class TestChamber
{
	[Entities.Definitions]
	public static IEnumerable<EntityDefinition> All()
	{
		foreach ( var game in new[] { "portal", "portal2" } )
		{
			yield return Item( game, "radio", "Aperture Radio", "props/radio_reference", p => p.Root.AddComponent<Radio>() );
			yield return Item( game, "storage_cube", "Weighted Storage Cube", "props/metal_box" );
			yield return Item( game, "companion_cube", "Weighted Companion Cube", "props/metal_box", skin: 1 );
			yield return Item( game, "sphere", "Edgeless Safety Cube", game == "portal" ? "props/sphere" : "props_gameplay/mp_ball" );
			yield return Item( game, "cube_dropper", "Cube Dispenser", "props/box_dropper", p =>
			{
				p.Root.GetComponent<Rigidbody>( true ).MotionEnabled = false;
				p.Root.AddComponent<CubeDispenser>().Cover = Part( p, "models/props/box_dropper_cover.mdl" );
			} ) with { RequiredPrefabs = ["entities/items/storage_cube.prefab"] };
			yield return Item( game, "pedestal_button", "Pedestal Button", "props/switch001", p =>
			{
				p.Root.AddComponent<ButtonAnimation>().Pedestal = p.Root.AddComponent<PedestalButton>();
			} );
			yield return Item( game, "turret_floor", "Aperture Sentry Turret",
				game == "portal" ? "props/turret_01" : "npcs/turret/turret",
				p => p.Root.AddComponent<Sentry>().Renderer = p.Renderer, bones: true );
		}

		yield return Button( "portal", "floor_button", "Super Button", "props/button_base_reference" );

		const string core = "props_bts/glados_ball_reference";
		yield return Core( "portal", "morality", "Morality Core", core, 0, "look_02", null );
		yield return Core( "portal", "curiosity", "Curiosity Core", core, 1, "look_02", "portal.glados_core.curiosity_" );
		yield return Core( "portal", "intelligence", "Intelligence Core", core, 3, "look_04", "portal.glados_core.crazy_" );
		yield return Core( "portal", "anger", "Anger Core", core, 2, "look_03", "portal.glados_core.aggressive_" );
	}

	internal static EntityDefinition Item( string game, string name, string title, string model,
		System.Action<EntityPrefab> configure = null, int skin = 0, bool bones = false ) =>
		new( game, EntityKind.Building, name, title, $"models/{model}.mdl", null )
		{
			Build = p =>
			{
				p.Root.NetworkMode = NetworkMode.Object;
				p.AddModel( p.Root, bones );
				if ( skin > 0 ) p.Renderer.MaterialGroup = $"Skin {skin}";
				p.Model.Collider = p.Root.AddComponent<ModelCollider>();
				p.Model.PropBody = p.Root.AddComponent<Rigidbody>();
				configure?.Invoke( p );
			}
		};

	internal static EntityDefinition Core( string game, string name, string title, string model, int skin, string idle, string voice ) =>
		Item( game, name, title, model, p =>
		{
			p.Root.AddComponent<CoreAnimation>().Idle = idle;
			if ( voice is null ) return;
			var core = p.Root.AddComponent<PersonalityCore>();
			core.Voice = voice;
			core.DisplayName = title;
		}, skin );

	internal static SkinnedModelRenderer Part( EntityPrefab p, string path )
	{
		var part = new GameObject( p.Root, true, path );
		var model = part.AddComponent<MountedModel>();
		model.MountName = p.Model.MountName;
		model.ModelPath = path;
		model.Renderer = part.AddComponent<SkinnedModelRenderer>( false );
		model.Renderer.UseAnimGraph = false;
		return model.Renderer;
	}

	internal static EntityDefinition Button( string game, string name, string title, string model, bool underground = false ) =>
		new( game, EntityKind.Building, name, title, $"models/{model}.mdl", game == "portal" ? "idle" : underground ? "release_idle" : "BindPose" )
		{
			Build = p =>
			{
				p.Root.NetworkMode = NetworkMode.Object;
				p.AddModel( p.Root );
				// The two articulated collision parts are in bone space. Keep a level base under the animated plunger.
				var basePlate = p.Root.AddComponent<HullCollider>();
				basePlate.Type = HullCollider.PrimitiveType.Cylinder;
				basePlate.Radius = underground ? 51 : 62;
				basePlate.Height = 8;
				basePlate.Center = Vector3.Up * 4;
				var animation = p.Root.AddComponent<ButtonAnimation>();
				animation.Floor = Trigger<FloorButton>( p, new( 60, 60, 16 ), 8 );
				animation.Underground = underground;
				if ( game == "portal" )
					animation.Plunger = Part( p, "models/props/button_top_reference.mdl" ).GameObject;
			}
		};

	internal static T Trigger<T>( EntityPrefab p, Vector3 size, float bottom ) where T : PlayerTrigger, new()
	{
		p.Root.AddComponent<Rigidbody>().MotionEnabled = false;
		var sensor = new GameObject( p.Root, true, "Sensor" );
		sensor.Tags.Add( "trigger" );
		var box = sensor.AddComponent<BoxCollider>();
		box.IsTrigger = true;
		box.Scale = size;
		box.Center = Vector3.Up * (bottom + size.z / 2);
		var trigger = p.Root.AddComponent<T>();
		trigger.ActorFlags = PlayerTrigger.Actors.Physics | PlayerTrigger.Actors.Players | PlayerTrigger.Actors.Npcs;
		return trigger;
	}
}
