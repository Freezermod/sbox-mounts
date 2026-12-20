namespace Source1.Tf2;

public abstract partial class Building
{
	TimeUntil _nextDrain, _downgrade;
	[Sync( SyncFlags.FromHost )] string Sapper { get; set; }
	protected bool Sapped => Sapper is not null;
	GameObject _spy, _sapperModel;
	SoundHandle _sapperTimer;
	int _sapperLevel;

	internal bool Sap( PlayerController spy, string variant )
	{
		if ( !Blue || Sapped ) return false;
		_spy = spy.GameObject;
		Sapper = variant switch
		{
			"red_tape_recorder" => "sd_sapper",
			"snack_attack" => "breadmonster_sapper",
			_ => "sapper"
		};
		_downgrade = 3;
		PlaySound( "Weapon_Sapper.Plant" );
		return true;
	}

	void Drain()
	{
		if ( _nextDrain > 0 ) return;
		_nextDrain = 0.1f;
		if ( Sapper != "sd_sapper" )
		{
			OnDamage( new DamageInfo( 2.5f, _spy.IsValid() ? _spy : null, null ) { Position = EyePosition } );
			return;
		}

		// The Red-Tape Recorder unwinds upgrades and construction instead of dealing damage.
		if ( Level == 1 )
		{
			State = BuildingState.Constructing;
			Progress = System.Math.Max( 0, Progress - 0.01f );
			if ( Progress <= 0 ) Demolish();
			return;
		}
		if ( _downgrade > 0 ) return;
		_downgrade = 3;
		Level--;
		State = BuildingState.Searching;
		Health = System.Math.Min( Health, MaxHealth );
		UpgradeMetal = 0;
		OnDowngraded();
	}

	void ShowSapper()
	{
		if ( _sapperLevel == Level && _sapperModel.IsValid() ) return;
		var anchor = Renderer.GetAttachmentObject( "build_point_0" );
		if ( !anchor.IsValid() ) return;
		if ( _sapperModel.IsValid() ) _sapperModel.Destroy();
		_sapperLevel = Level;
		_sapperModel = new GameObject( anchor, false, "Sapper" ) { NetworkMode = NetworkMode.Never };
		var loader = _sapperModel.AddComponent<MountedModel>();
		loader.MountName = "tf2";
		loader.ModelPath = Sapper == "breadmonster_sapper" ? "models/buildables/breadmonster_sapper_placed.mdl" : $"models/buildables/{Sapper}_{SapperModel}.mdl";
		loader.Renderer = _sapperModel.AddComponent<SkinnedModelRenderer>();
		_sapperModel.Enabled = true;
		MountedEffects.Attach( "sapped", _sapperModel, "tf2" );
		if ( _sapperTimer is null && Sounds.Sound( $"Weapon_{Sapper}.Timer", "tf2" ) is { } sound )
			_sapperTimer = GameObject.PlaySound( sound );
	}
}
