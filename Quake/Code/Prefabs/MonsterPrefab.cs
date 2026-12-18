using Sandbox.Animation;
using Sandbox.Npcs;
using Sandbox.Npcs.Layers;

namespace Quake;

internal abstract class MonsterPrefab( string game, string modelFile, string title, float speed, float walkSpeed, int radius = 16, int height = 64, string walkSequence = "walk", FlyingLayer.FlyingBounds? flight = null ) : EntityPrefab( game, modelFile, title )
{
	protected override void Build( GameObject go, Model model, string path )
	{
		go.Tags.Add( "passaudio" );
		var hull = go.AddComponent<BoxCollider>();
		hull.Center = Vector3.Up * (height * 0.5f);
		hull.Scale = new Vector3( radius * 2, radius * 2, height );
		var body = go.AddComponent<Rigidbody>();
		body.Locking = new() { Roll = true, Pitch = true };
		body.EnableImpactDamage = false;
		// Quake starts moving at the requested pace within one 10 Hz think.
		float acceleration = speed / 0.1f;
		if ( flight is { } bounds )
		{
			var movement = bounds == FlyingLayer.FlyingBounds.WaterOnly ? go.AddComponent<SwimLayer>() : go.AddComponent<FlyingLayer>();
			movement.Bounds = bounds;
			movement.RunSpeed = speed;
			movement.Acceleration = acceleration;
			movement.HoverHeight = bounds == FlyingLayer.FlyingBounds.WaterOnly ? 0 : height;
		}
		else
		{
			var agent = go.AddComponent<NavMeshAgent>();
			agent.Height = height;
			agent.Radius = radius;
			agent.Acceleration = acceleration;
			go.AddComponent<MonsterNavigation>().RunSpeed = speed;
		}
		var eyes = go.AddComponent<SensesLayer>();
		eyes.SightRange = 2048;
		eyes.FieldOfView = 180;
		var visual = new GameObject( go, true, "Body" ) { LocalPosition = Vector3.Up * 24 };
		var renderer = visual.AddComponent<SkinnedModelRenderer>();
		renderer.Model = model;
		renderer.UseAnimGraph = true;
		Configure( go, renderer, path, GameDirectory );
		if ( go.GetComponent<BaseInventoryComponent>( true ) is null ) go.AddComponent<BaseNpcInventory>();
		go.GetComponent<Monster>( true ).Walk ??= Graph.Load( $"{path}/{walkSequence}.loop.ag" );
		go.GetComponent<MovementLayer>( true ).WalkSpeed = walkSpeed;
	}

	protected static void ConfigureMonster( Monster monster, SkinnedModelRenderer renderer, float health, Graph idle, Graph run )
	{
		monster.DisplayName = monster.GameObject.Name;
		monster.Health = monster.MaxHealth = health;
		// HuntTarget starts pursuit on the next 10 Hz think.
		monster.ReactionTimeRelaxed = monster.ReactionTimeAlert = new Vector2( 0.1f, 0.1f );
		monster.SpeedVariation = 0;
		monster.Renderer = renderer;
		monster.Idle = renderer.Animation.Graph = idle;
		monster.Run = run;
	}

	protected static T AddAttack<T>( GameObject owner, string name, float range, float delay, float restMax = 0 ) where T : BaseCombatWeapon, new()
	{
		var weapon = new GameObject( owner, true, name ).AddComponent<T>();
		weapon.UsesAmmo = weapon.UsesClips = false;
		weapon.PrimaryDelay = delay;
		weapon.Npc = new() { MaxRange = range, BurstMin = 1, BurstMax = 1, RestMin = 0, RestMax = restMax };
		return weapon;
	}

	protected abstract void Configure( GameObject go, SkinnedModelRenderer renderer, string path, string game );
}
