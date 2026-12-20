namespace Source1.Portal;

[Title( "Aperture Radio" )]
public sealed class Radio : Device
{
	[Sync( SyncFlags.FromHost ), Change( nameof( OnPowerChanged ) )]
	public bool Playing { get; private set; } = true;

	SoundHandle _music;
	protected override IPressable.Tooltip Prompt => new( Playing ? "Turn off radio" : "Turn on radio", "radio", null );
	protected override void Use() => Playing = !Playing;

	protected override void OnEnabled() => UpdateMusic();
	protected override void OnDisabled() => _music?.Stop();
	void OnPowerChanged( bool previous, bool current ) => UpdateMusic();

	void UpdateMusic()
	{
		_music?.Stop();
		if ( Active && Playing && !Application.IsDedicatedServer )
			_music = GameObject.PlaySound( Sounds.Sound( "Portal.room1_Radio", Mount ) );
	}
}
