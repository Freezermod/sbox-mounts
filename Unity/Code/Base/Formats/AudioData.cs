namespace Unity;

/// <summary>Unity 2022 AudioClips reference a single-sample FSB5 bank.</summary>
internal static class AudioData
{
	// Other codecs require mount-specific setup coverage before registration.
	public static bool IsPcm( ObjectReader header )
	{
		header.Skip( 32 ); // settings
		header.SkipBytes(); // streaming resource
		header.Skip( 16 ); // offset, size
		return header.Int32() == 0;
	}

	public static Span<byte> ReadPcm( UnityData game, ObjectRef asset, out SoundFile.PcmOptions options )
	{
		var reader = asset.Open();
		reader.SkipBytes();
		reader.Skip( 4 ); // load type
		options = new() { Channels = reader.Int32(), Rate = reader.UInt32(), Bits = reader.Int32() };
		reader.Skip( 16 ); // length, load flags, subsound, flags
		var source = reader.String();
		var bank = game.Read( source, reader.Int64(), checked((int)reader.Int64()) ).AsSpan();

		var sample = FsbAudio.Parse( bank );
		if ( sample.Codec != 2 || options.Bits != 16 || options.Rate == 0 || options.Channels is not (1 or 2) )
			throw new InvalidDataException( $"Invalid PCM format in {source}." );
		if ( sample.LoopStart is { } start && sample.LoopEnd is { } end )
		{
			options.LoopStart = start;
			options.LoopEnd = end;
		}
		var bytes = (long)sample.Frames * options.Channels * sizeof( short );
		if ( bytes > sample.Length ) throw new InvalidDataException( $"Truncated PCM in {source}." );
		return bank.Slice( sample.Offset, (int)bytes );
	}
}
