namespace Unity.LittleKitty;

internal static class CitySounds
{
	const float Distance = 1000;

	/// <summary>Plays one of the game's sounds that are numbered after the same name.</summary>
	public static void Play( string name, Vector3 position, GameObject parent = null )
	{
		if ( name is null || Application.IsHeadless ) return;
		if ( Mount.Current?.SoundPath( name ) is not { } path || SoundFile.Load( path ) is not { IsError: false } file ) return;
		var sound = Sound.PlayFile( file );
		if ( !sound.IsValid() ) return;
		sound.Position = position;
		sound.Distance = Distance;
		if ( !parent.IsValid() ) return;
		sound.Parent = parent;
		sound.FollowParent = true;
	}
}
