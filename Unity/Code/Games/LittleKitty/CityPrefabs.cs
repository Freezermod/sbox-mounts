using Sandbox.Npcs.Layers;

namespace Unity.LittleKitty;

internal abstract class CityPrefab( string title, string model, string pose ) : ResourceLoader<GameMount>
{
	PrefabFile prefab;

	protected abstract void Build( GameObject root, Model model );

	protected override object Load()
	{
		var builder = new PrefabBuilder().WithName( Path ).WithMetadata( "Title", title ).WithMetadata( "Group", Host.Title ).WithMetadata( "PreviewModel", model );
		if ( pose is not null ) builder.WithMetadata( "PreviewSequence", pose );
		using ( builder.Scope() )
		{
			Game.ActiveScene.Enabled = false;
			var root = new GameObject( true, title ) { NetworkMode = NetworkMode.Object };
			root.Tags.Add( "removable" );
			Build( root, Model.Load( model ) );
		}
		return prefab = builder.Create();
	}

	protected override void Shutdown()
	{
		PrefabBuilder.Destroy( prefab );
		prefab = null;
		base.Shutdown();
	}
}

internal sealed class CityNpcPrefab( CastMember who, string model ) : CityPrefab( who.Title, model, who.Species.Idles[0].TrimEnd( '*' ) )
{
	protected override void Build( GameObject root, Model model )
	{
		var species = who.Species;
		root.Tags.Add( "npc" );
		var visual = new GameObject( root, true, "Model" ).AddComponent<SkinnedModelRenderer>();
		visual.Model = model;
		visual.UseAnimGraph = false;
		visual.Sequence.Name = species.Idles[0].TrimEnd( '*' );
		visual.Sequence.Blending = true;

		var size = species.Hull * who.Size;
		var surface = Surface.FindByName( "flesh" );
		float radius = Math.Min( size.x, size.y ) / 2;
		if ( size.z > Math.Max( size.x, size.y ) * 2 )
		{
			var hull = root.AddComponent<CapsuleCollider>();
			hull.Surface = surface;
			hull.Radius = radius;
			hull.Start = Vector3.Up * radius;
			hull.End = Vector3.Up * (size.z - radius);
		}
		else
		{
			var hull = root.AddComponent<BoxCollider>();
			hull.Surface = surface;
			hull.Center = Vector3.Up * size.z / 2;
			hull.Scale = size;
		}

		var body = root.AddComponent<Rigidbody>();
		body.AngularDamping = 2;
		body.Locking = new() { Pitch = true, Roll = true };

		MovementLayer movement;
		if ( species.Flies )
		{
			var flight = root.AddComponent<FlyingLayer>();
			flight.HoverHeight = species.Hover;
			movement = flight;
		}
		else
		{
			var agent = root.AddComponent<NavMeshAgent>();
			agent.Radius = radius;
			agent.Height = size.z;
			var navigation = root.AddComponent<NavigationLayer>();
			// They only run when they have a reason to.
			navigation.RunDistance = float.MaxValue;
			movement = navigation;
		}
		movement.WalkSpeed = species.WalkSpeed * who.Size;
		movement.RunSpeed = species.RunSpeed * who.Size;

		var senses = root.AddComponent<SensesLayer>();
		senses.SightRange = species.Sight;
		senses.HearingRange = species.Sight;

		var npc = root.AddComponent<CityNpc>();
		npc.Character = who.Name;
		npc.DisplayName = who.Title;
		npc.Renderer = visual;
		npc.Health = npc.MaxHealth = species.Health;
		npc.EyeHeight = size.z * 0.85f;
	}
}

internal sealed class CityItemPrefab( CityItem item, string model ) : CityPrefab( item.Title, model, null )
{
	protected override void Build( GameObject root, Model model )
	{
		root.AddComponent<ModelRenderer>().Model = model;
		if ( model.Physics is { Parts.Count: > 0 } )
			root.AddComponent<ModelCollider>().Model = model;
		else
		{
			var box = root.AddComponent<BoxCollider>();
			box.Center = model.Bounds.Center;
			box.Scale = model.Bounds.Size;
		}
		root.AddComponent<Rigidbody>();
		item.Build( root );
	}
}
