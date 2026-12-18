using Sandbox.Rendering;

namespace Quake;

[Hide]
public sealed partial class LevelTransition : Component, ICameraModifier
{
	[Property] public bool CopperDamageTraces { get; set; }
	[Property] public MatchMode Mode { get; set; }
	public bool Deathmatch => Mode.IsDeathmatch();
	[Property, Sync( SyncFlags.FromHost )] public Skill Skill { get; set; } = Skill.Normal;
	[Property] public RuneProgress Runes { get; set; }
	[Property] public MapSecrets Secrets { get; set; }
	[Property, Sync( SyncFlags.FromHost )] public int TotalMonsters { get; set; }
	[Sync( SyncFlags.FromHost )] public int KilledMonsters { get; private set; }
	[Property] public string CompletionArt { get; set; }
	[Property] public Texture Charset { get; set; }
	[Property] public string FinaleArt { get; set; }
	[Property] public string EpisodeText { get; set; }
	[Property] public string FollowupText { get; set; }
	[Property] public string CutsceneText { get; set; }
	[Property] public string RuneText { get; set; }
	public enum Stage { Playing, Score, Episode, Runes, Cutscene, CutsceneStory, Followup }
	[Sync( SyncFlags.FromHost ), Change( nameof( OnStageChanged ) )] private Stage Phase { get; set; }
	internal bool Intermission => Phase != Stage.Playing;
	internal bool ShowingStory => Phase is Stage.Episode or Stage.Runes or Stage.CutsceneStory or Stage.Followup;
	private float InputDelay => Phase == Stage.Score ? 2 : 1;
	[Sync( SyncFlags.FromHost )] private TimeSince SinceExit { get; set; }
	[Sync( SyncFlags.FromHost )] private GameObject Viewpoint { get; set; }
	[Sync( SyncFlags.FromHost )] private int ElapsedSeconds { get; set; }
	private TimeSince levelAge;
	private string destination;
	private bool resetLoadout;
	private bool newGamePlus;
	[Sync( SyncFlags.FromHost )] private string EndingOverride { get; set; }
	private string Story => EndingOverride ?? EpisodeText;
	private Texture title, finale;
	private IntermissionView presentation;
	private System.IDisposable inputHook;

	protected override void OnStart() => levelAge = 0;

	internal void MonsterKilled() => KilledMonsters++;

	// Sandbox opens a mounted map as the scene itself. An embedded copy must never change the host's map.
	internal static GameObject MapRoot( Component component, bool requireLoaded = false )
	{
		if ( component.GetComponentInParent<MapInstance>() is { } map )
			return map.UseMapFromLaunch && (!requireLoaded || map.IsLoaded) ? map.GameObject : null;

		var scene = component.Scene;
		return scene.Source?.ResourcePath is { } path && path.StartsWith( "mount://quake/", System.StringComparison.OrdinalIgnoreCase )
			&& path.Equals( LaunchArguments.Map, System.StringComparison.OrdinalIgnoreCase ) ? scene : null;
	}

	internal bool BeginCutscene( GameObject camera )
	{
		if ( !Networking.IsHost || Phase is not (Stage.Playing or Stage.Cutscene) || !camera.IsValid()
			|| MapRoot( this ) is null ) return false;
		Viewpoint = camera;
		Phase = Stage.Cutscene;
		DamageRules.Get( Scene ).Intermission = this;
		return true;
	}

	public void FinishEpisode()
	{
		if ( !Networking.IsHost || Phase is not (Stage.Playing or Stage.Cutscene) || MapRoot( this ) is null ) return;
		SinceExit = 0;
		Phase = Phase == Stage.Cutscene ? Stage.CutsceneStory : Stage.Episode;
		DamageRules.Get( Scene ).Intermission = this;
	}

	private void OnStageChanged( Stage previous, Stage current )
	{
		if ( current is Stage.Score or Stage.Episode or Stage.CutsceneStory && GetComponent<MapMusic>() is { } music )
			music.Play( current == Stage.Score ? music.IntermissionTrack : music.EpisodeTrack );
	}

	internal void Begin( LevelExit exit, GameObject user = null )
	{
		var alternate = exit.AlternateDestination is not null && Runes.IsValid() && (Runes.Collected & exit.RequiredFlags) == exit.RequiredFlags;
		Begin( alternate ? exit.AlternateDestination : exit.Destination, exit.Immediate, exit, user: user );
	}

	internal void Begin( string nextMap, bool immediate, LevelExit exit = null, string ending = null, bool restartCampaign = false, GameObject user = null )
	{
		if ( Intermission || destination is not null || nextMap is null
			|| MapRoot( this, requireLoaded: true ) is not { } map ) return;
		EndingOverride = ending ?? (exit.IsValid() ? exit.IntermissionText : null);
		newGamePlus = restartCampaign;
		resetLoadout = (exit.IsValid() && exit.ResetInventory) || ending is not null
			|| Runes.IsValid() && Runes.Collected != 0 && nextMap.EndsWith( "/start.bsp.scene", System.StringComparison.OrdinalIgnoreCase );
		destination = Mode switch
		{
			MatchMode.OneFlag => nextMap + "/oneflag.scene",
			MatchMode.CaptureTheFlag => nextMap + "/ctf.scene",
			MatchMode.Deathmatch => nextMap + "/deathmatch.scene",
			MatchMode.Cooperative => Difficulty.CooperativeDestination( nextMap, Skill ),
			_ => Difficulty.Destination( nextMap, Skill )
		};
		if ( exit.IsValid() ) exit.RunDoo( exit.OnExit, c => c.SetArgument( "user", user ) );
		if ( immediate ) LoadDestination();
		else
		{
			var views = map.GetAllObjects( false ).Where( go => go.Tags.Has( "map_preview" ) ).ToArray();
			Viewpoint = views.Length > 0 ? views[Game.Random.Int( 0, views.Length - 1 )]
				: map.GetComponentsInChildren<SpawnPoint>().FirstOrDefault( spawn => spawn.GameObject.Name == "info_player_start" )?.GameObject;
			if ( Deathmatch ) CollectRankings();
			ElapsedSeconds = (int)levelAge.Relative;
			SinceExit = 0;
			Phase = Stage.Score;
			DamageRules.Get( Scene ).Intermission = this;
		}
	}

	int ICameraModifier.CameraOrder => 300;
	void ICameraModifier.ModifyCamera( CameraComponent camera, ref CameraView view )
	{
		if ( camera != Scene.Camera ) return;
		presentation.SetCamera( Intermission ? camera : null );
		if ( !Intermission || !Viewpoint.IsValid() ) return;
		IntermissionView.Apply( Viewpoint, ref view );
	}

	protected override void OnUpdate()
	{
		if ( !Intermission || Application.IsHeadless || Scene.Camera is not { } camera ) return;
		inputHook ??= Scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 0, ReadInput, nameof( LevelTransition ), "Intermission input" );
		if ( Phase == Stage.Cutscene ) return;
		using var painter = camera.BeginOverlay();
		var bounds = painter.Bounds;
		var scale = System.MathF.Min( bounds.Width / 320, bounds.Height / 200 );
		if ( ShowingStory )
		{
			var text = Phase switch { Stage.Episode => Story, Stage.CutsceneStory => CutsceneText, Stage.Followup => FollowupText, _ => RuneText };
			if ( string.IsNullOrEmpty( text ) ) return;
			if ( FinaleArt is not null ) finale ??= Texture.Load( FinaleArt, false );
			if ( finale is { IsError: false } )
				painter.Texture( finale, new Rect( bounds.Center.x - finale.Width * scale / 2, bounds.Top + 16 * scale, finale.Width * scale, finale.Height * scale ), Color.White, FilterMode.Point );

			int visible = System.Math.Clamp( (int)(SinceExit * 8), 0, text.Length );
			Glyphs.Draw( painter, Charset, text[..visible], new Rect( bounds.Center.x - 156 * scale, bounds.Top + 48 * scale, 312 * scale, 152 * scale ), scale );
			return;
		}
		if ( CompletionArt is not null ) title ??= Texture.Load( CompletionArt, false );
		if ( title is { IsError: false } )
			painter.Texture( title, new Rect( bounds.Center.x - title.Width * scale / 2, bounds.Top + 24 * scale, title.Width * scale, title.Height * scale ), Color.White, FilterMode.Point );

		if ( Deathmatch ) DrawRankings( painter, bounds, scale );
		else
		{
			Glyphs.Draw( painter, Charset, $"Time  {ElapsedSeconds / 60}:{ElapsedSeconds % 60:00}", new Rect( bounds.Left, bounds.Center.y - 18 * scale, bounds.Width, 16 * scale ), scale, centered: true );
			if ( Secrets.IsValid() )
				Glyphs.Draw( painter, Charset, $"Secrets  {Secrets.Found} / {Secrets.Total}", new Rect( bounds.Left, bounds.Center.y, bounds.Width, 16 * scale ), scale, centered: true );
			Glyphs.Draw( painter, Charset, $"Monsters  {KilledMonsters} / {TotalMonsters}", new Rect( bounds.Left, bounds.Center.y + 18 * scale, bounds.Width, 16 * scale ), scale, centered: true );
		}
		if ( SinceExit < 2 ) return;
		Glyphs.Draw( painter, Charset, "Press jump or fire to continue", new Rect( bounds.Left, bounds.Bottom - 34 * scale, bounds.Width, 16 * scale ), scale, centered: true );
	}

	private void ReadInput()
	{
		if ( !Intermission ) return;
		if ( SinceExit >= InputDelay && (Input.Pressed( "jump" ) || Input.Pressed( "attack1" ) || Input.Pressed( "use" )) ) Continue();
		Input.AnalogMove = Vector3.Zero;
		Input.Clear( "attack1" );
		Input.Clear( "attack2" );
		Input.Clear( "use" );
		Input.Clear( "jump" );
	}

	protected override void OnDisabled()
	{
		presentation.SetCamera( null );
		inputHook?.Dispose();
		inputHook = null;
	}

	[Rpc.Host]
	private void Continue()
	{
		if ( !Intermission || SinceExit < InputDelay ) return;
		if ( Phase is Stage.Episode or Stage.CutsceneStory && !string.IsNullOrEmpty( FollowupText ) )
		{
			SinceExit = 0;
			Phase = Stage.Followup;
			return;
		}
		if ( destination is null ) return;
		SinceExit = 0;
		if ( Phase == Stage.Score && !Deathmatch && !string.IsNullOrEmpty( Story ) ) Phase = Stage.Episode;
		else if ( Phase == Stage.Episode && Runes.IsValid() && (Runes.Collected & 15) == 15 && !string.IsNullOrEmpty( RuneText ) ) Phase = Stage.Runes;
		else
		{
			Phase = Stage.Playing;
			LoadDestination();
		}
	}

	private void LoadDestination()
	{
		if ( !Deathmatch && (!resetLoadout || newGamePlus) ) GetComponent<CampaignLoadout>()?.CarryTo( destination, newGamePlus );
		if ( !Deathmatch && Runes.IsValid() ) Runes.CarryTo( destination );
		var current = LaunchArguments.Map;
		LaunchArguments.Map = destination;
		if ( GetComponentInParent<MapInstance>() is null )
		{
			if ( !Game.ChangeScene( destination ) )
			{
				LaunchArguments.Map = current;
				destination = null;
			}
			return;
		}

		Game.Load( Game.Ident, keepClients: true );
	}
}
