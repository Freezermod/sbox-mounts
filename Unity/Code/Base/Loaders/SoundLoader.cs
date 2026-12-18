namespace Unity;

internal sealed class SoundLoader( ObjectRef asset ) : ResourceLoader<GameMount>
{
	protected override object Load()
	{
		var pcm = AudioData.ReadPcm( Host.Data, asset, out var options );
		return SoundFile.FromPcm( Path, pcm, options );
	}
}
