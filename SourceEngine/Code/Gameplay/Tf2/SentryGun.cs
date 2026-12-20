namespace Source1.Tf2;

[Title( "Engineer Sentry Gun" )]
[Category( "Team Fortress 2" )]
public sealed partial class SentryGun : Building
{
	public override Vector3 EyePosition => WorldTransform.PointToWorld( Vector3.Up * (Level switch { 1 => 32, 2 => 40, _ => 46 }) );
	[Sync( SyncFlags.FromHost )] public int Shells { get; private set; }
	[Sync( SyncFlags.FromHost )] public int Rockets { get; private set; }
	int ShellCapacity => Level == 1 ? 150 : 200;
	BaseInventoryComponent _inventory;
	Equipment Wrangler
	{
		get
		{
			if ( Blue || Builder is null || !Builder.IsActive ) return null;
			if ( !_inventory.IsValid() )
				_inventory = Scene.GetAllComponents<PlayerController>().FirstOrDefault( player => player.Network.Owner == Builder )?.GetComponent<BaseInventoryComponent>();
			return _inventory?.ActiveItem is Equipment { ActionType: Tool.Wrangler } device ? device : null;
		}
	}
	TimeUntil _shield;
	protected override bool Shielded => _shield > 0 && !Sapped;

	[Entities.Definitions]
	public static IEnumerable<EntityDefinition> Definitions()
	{
		foreach ( var blue in new[] { false, true } )
			yield return Prefab<SentryGun>( "sentrygun", "Sentry Gun", "sentry1_heavy", "sentry1", "idle_off", new Vector3( 40, 40, 66 ), blue );
	}

	protected override string ModelName => $"sentry{Level}{(Constructing ? "_heavy" : "")}";
	protected override string SapperModel => $"sentry{Level}";
	protected override string ExplosionSound => "Building_Sentry.Explode";
	protected override string Label => "sentry";
	protected override float BuildTime => 10;
	protected override string Status => $"Resupply sentry ({Shells}/{ShellCapacity} shells, {Rockets}/20 rockets)";
	protected override string DamageEffect => "sentrydamage";
	protected override string DamageAttachment => Level == 3 ? "sentrydamage" : "build_point_0";
	protected override string Idle => "idle_off";
	protected override (string, bool)[] Sequences => [("idle_off", true), ("aim_nat", true)];

	protected override void ConfigureAnimation( Dictionary<string, IReadOnlyList<string>> layers )
	{
		_animation.Gestures = ["fire", "fire_empty"];
		if ( !Constructing && Level == 3 ) layers["rockets"] = ["fire_rocket"];
	}

	protected override void OnBuilt()
	{
		Shells = ShellCapacity;
		if ( Level == 3 ) Rockets = 20;
		PlaySound( "Building_Sentrygun.Built" );
	}

	protected override void OnDowngraded()
	{
		Rockets = 0;
		Shells = System.Math.Min( Shells, ShellCapacity );
	}

	protected override bool Resupply()
	{
		var useful = Shells < ShellCapacity || (Level == 3 && Rockets < 20);
		Shells = System.Math.Min( ShellCapacity, Shells + 40 );
		if ( Level == 3 ) Rockets = System.Math.Min( 20, Rockets + 8 );
		return useful;
	}
}
