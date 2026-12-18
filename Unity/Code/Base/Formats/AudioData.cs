using System.Buffers.Binary;

namespace Unity;

/// <summary>Unity 2022 AudioClips reference a single-sample FSB5 bank.</summary>
internal static class AudioData
{
	// Vorbis banks reference external setup packets. Only advertise independently decodable clips.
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

		const int pcm16 = 2;
		static int Int32( ReadOnlySpan<byte> data ) => BinaryPrimitives.ReadInt32LittleEndian( data );

		if ( bank.Length < 68 || !bank.StartsWith( "FSB5"u8 ) || Int32( bank[4..] ) != 1
			|| Int32( bank[8..] ) != 1 || Int32( bank[24..] ) != pcm16 )
			throw new InvalidDataException( $"Expected a single PCM16 sample in {source}." );

		var sample = bank.Slice( 60, Int32( bank[12..] ) );
		var data = bank.Slice( checked(60 + sample.Length + Int32( bank[16..] )), Int32( bank[20..] ) );
		ulong header = BinaryPrimitives.ReadUInt64LittleEndian( sample );
		sample = sample[8..];
		for ( bool more = (header & 1) != 0; more; )
		{
			uint chunk = (uint)Int32( sample );
			more = (chunk & 1) != 0;
			int length = (int)(chunk >> 1 & 0xFFFFFF);
			if ( chunk >> 25 == 3 ) // loop points in samples
			{
				var loop = sample.Slice( 4, length );
				options.LoopStart = Int32( loop );
				options.LoopEnd = Int32( loop[4..] );
				break;
			}
			sample = sample[(4 + length)..];
		}

		if ( options.Bits != 16 || options.Rate == 0 || options.Channels is not (1 or 2) )
			throw new InvalidDataException( $"Invalid PCM format in {source}." );
		int offset = checked((int)(header >> 7 & 0x7FFFFFF) * 32);
		int bytes = checked((int)(header >> 34) * options.Channels * sizeof( short ));
		return data.Slice( offset, bytes );
	}
}
