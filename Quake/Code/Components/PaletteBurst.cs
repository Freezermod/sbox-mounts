namespace Quake;

internal static class PaletteBurst
{
	internal static Color32[] Colors( byte[] palette, int start, int count ) =>
		palette is { Length: >= 768 } ? Enumerable.Range( start, count )
			.Select( i => new Color32( palette[i * 3], palette[i * 3 + 1], palette[i * 3 + 2] ) ).ToArray() : [];

	[Rpc.Broadcast( NetFlags.HostOnly )]
	internal static void Show( Vector3 position, Color32[] colors )
	{
		if ( Application.IsHeadless ) return;
		ExplosionLight.Spawn( position );
		if ( colors is not { Length: > 0 } ) return;
		var effect = Splash.Create( "Palette explosion", position, 0.3f );
		for ( int i = 0; i < 512; i++ )
		{
			var p = effect.Emit( position + RandomVector( 16 ), 0 );
			p.Velocity = RandomVector( 256 );
			p.Color = colors[i % colors.Length];
			p.Size = Vector3.One * 1.5f;
			p.DeathTime = p.BornTime + 0.3f;
		}

	}

	private static Vector3 RandomVector( int range ) => new( Game.Random.Int( -range, range - 1 ),
		Game.Random.Int( -range, range - 1 ), Game.Random.Int( -range, range - 1 ) );
}
