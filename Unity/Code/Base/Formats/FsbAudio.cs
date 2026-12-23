using Sandbox;
using System;
using System.Buffers.Binary;
using System.IO;

namespace Unity;

internal static class FsbAudio
{
	// Only single-sample banks are stored in the Unity AudioClip resources.
	internal readonly record struct Sample( uint Codec, int Frames, int Offset, int Length, int? LoopStart, int? LoopEnd, uint? Setup );

	internal static Sample Parse( ReadOnlySpan<byte> bank )
	{
		if ( bank.Length < 68 || !bank[..4].SequenceEqual( "FSB5"u8 ) || U32( bank[8..] ) != 1 )
			throw new InvalidDataException( "Unsupported Unity audio bank." );

		var headerSize = U32( bank[4..] ) switch
		{
			0 => 64,
			1 => 60,
			_ => throw new InvalidDataException( "Unsupported FSB5 version." )
		};
		var sampleHeaderSize = U32( bank[12..] );
		var dataStart = headerSize + (long)sampleHeaderSize + U32( bank[16..] );
		var dataSize = U32( bank[20..] );
		if ( sampleHeaderSize < 8 || dataStart + dataSize > bank.Length )
			throw new InvalidDataException( "Invalid FSB5 data range." );

		var header = bank.Slice( headerSize, (int)sampleHeaderSize );
		var flags = BinaryPrimitives.ReadUInt64LittleEndian( header );
		var samples = (int)(flags >> 34);
		var offset = (int)((flags >> 7 & 0x7ffffff) << 5);
		if ( samples <= 0 || offset < 0 || offset >= dataSize )
			throw new InvalidDataException( "Invalid FSB5 sample range." );

		int? start = null, end = null;
		uint? setup = null;
		var extras = header[8..];
		for ( bool more = (flags & 1) != 0; more; )
		{
			if ( extras.Length < 4 ) throw new InvalidDataException( "Missing FSB5 chunk." );
			var tag = U32( extras );
			more = (tag & 1) != 0;
			var length = (int)(tag >> 1 & 0xffffff);
			extras = extras[4..];
			if ( length > extras.Length ) throw new InvalidDataException( "Truncated FSB5 chunk." );
			switch ( tag >> 25 )
			{
				case 3 when length >= 8:
					start = (int)U32( extras );
					end = (int)U32( extras[4..] );
					break;
				case 11 when length >= 4:
					setup = U32( extras );
					break;
			}
			extras = extras[length..];
		}

		return new( U32( bank[24..] ), samples, (int)dataStart + offset, (int)dataSize - offset, start, end, setup );
	}

	public static SoundFile Load( string path, ReadOnlySpan<byte> bank, int rate, int channels, bool loop )
	{
		if ( rate <= 0 || channels is < 1 or > 2 ) throw new InvalidDataException( "Invalid audio format." );
		var sample = Parse( bank );
		var data = bank.Slice( sample.Offset, sample.Length );
		var samples = sample.Frames;
		var codec = sample.Codec;
		if ( codec == 15 )
		{
			if ( sample.Setup is not { } crc ) throw new InvalidDataException( "FSB5 Vorbis setup is missing." );
			if ( !FsbVorbisSetups.Profiles.TryGetValue( crc, out var setup ) )
				throw new InvalidDataException( $"Unknown FSB5 Vorbis setup {crc:x8}." );
			var ogg = ToOgg( data, setup, rate, channels, samples );
			return SoundFile.FromOgg( path, ogg, new SoundFile.LoadOptions { Loop = loop } );
		}

		var options = new SoundFile.PcmOptions { Rate = (uint)rate, Channels = channels, Bits = 16, Loop = loop };
		if ( samples > int.MaxValue / (channels * sizeof(short)) ) throw new InvalidDataException( "FSB5 PCM is too large." );
		var pcmLength = samples * channels * sizeof(short);
		return codec switch
		{
			2 when data.Length >= pcmLength => SoundFile.FromPcm( path, data[..pcmLength].ToArray(), options ),
			7 => SoundFile.FromPcm( path, DecodeIma( data, samples, channels ), options ),
			_ => throw new InvalidDataException( $"Unsupported FSB5 codec or PCM length ({codec})." )
		};
	}

	static byte[] ToOgg( ReadOnlySpan<byte> data, FsbVorbisSetups.Setup setup, int rate, int channels, int samples )
	{
		using var output = new MemoryStream( data.Length );
		var ogg = new OggWriter( output );
		Span<byte> identification = stackalloc byte[30];
		identification.Clear();
		"\x01vorbis"u8.CopyTo( identification );
		identification[11] = (byte)channels;
		BinaryPrimitives.WriteInt32LittleEndian( identification[12..], rate );
		identification[28] = 0xb8; // FMOD uses 256- and 2048-sample Vorbis blocks.
		identification[29] = 1;
		ogg.Packet( identification, 0 );
		ogg.Flush( 2 ); // The identification packet must be on a page by itself.
		ogg.Packet( "\x03vorbis\0\0\0\0\0\0\0\0\x01"u8, 0 );
		ogg.Packet( setup.Packet, 0 );
		ogg.Flush( 0 );

		var previousBlock = 0;
		long granule = 0;
		var modeMask = (1 << setup.ModeBits) - 1;
		while ( data.Length >= 2 )
		{
			var length = BinaryPrimitives.ReadUInt16LittleEndian( data );
			if ( length == 0 ) break;
			data = data[2..];
			if ( length > data.Length || (data[0] & 1) != 0 )
				throw new InvalidDataException( "Invalid FSB5 Vorbis packet." );

			var mode = data[0] >> 1 & modeMask;
			var block = (setup.LongModes & (1UL << mode)) != 0 ? 2048 : 256;
			if ( previousBlock != 0 ) granule += (previousBlock + block) / 4;
			ogg.Packet( data[..length], Math.Min( granule, samples ) );
			data = data[length..];
			previousBlock = block;
		}

		if ( previousBlock == 0 ) throw new InvalidDataException( "Empty FSB5 Vorbis stream." );
		ogg.Flush( 4 );
		return output.ToArray();
	}

	// Xbox IMA uses 36 bytes per channel per block, with 64 output samples.
	static byte[] DecodeIma( ReadOnlySpan<byte> data, int samples, int channels )
	{
		var blockSize = 36 * channels;
		if ( (samples + 63L) / 64 * blockSize > data.Length )
			throw new InvalidDataException( "Incomplete FSB5 ADPCM blocks." );

		var output = new byte[checked(samples * channels * sizeof(short))];
		for ( var sample = 0; sample < samples; sample += 64 )
		{
			var block = data.Slice( sample / 64 * blockSize, blockSize );
			var count = Math.Min( 64, samples - sample );
			for ( var channel = 0; channel < channels; channel++ )
			{
				var header = block[(4 * channel)..];
				var value = (int)BinaryPrimitives.ReadInt16LittleEndian( header );
				var index = Math.Clamp( (int)(sbyte)header[2], 0, 88 );
				BinaryPrimitives.WriteInt16LittleEndian( output.AsSpan( (sample * channels + channel) * 2 ), (short)value );

				for ( var i = 1; i < count; i++ )
				{
					var nibble = i - 1;
					var packed = block[4 * (channels + channel + nibble / 8 * channels) + nibble % 8 / 2];
					var code = packed >> (4 * (nibble & 1)) & 15;
					var step = ImaSteps[index];
					var delta = step >> 3;
					if ( (code & 4) != 0 ) delta += step;
					if ( (code & 2) != 0 ) delta += step >> 1;
					if ( (code & 1) != 0 ) delta += step >> 2;
					value = Math.Clamp( value + ((code & 8) != 0 ? -delta : delta), short.MinValue, short.MaxValue );
					index = Math.Clamp( index + ImaIndex[code & 7], 0, 88 );
					BinaryPrimitives.WriteInt16LittleEndian( output.AsSpan( ((sample + i) * channels + channel) * 2 ), (short)value );
				}
			}
		}
		return output;
	}

	static readonly int[] ImaIndex = [ -1, -1, -1, -1, 2, 4, 6, 8 ];
	static readonly int[] ImaSteps =
	[
		7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45,
		50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253,
		279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166,
		1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026,
		4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635,
		13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767
	];

	static uint U32( ReadOnlySpan<byte> data ) => BinaryPrimitives.ReadUInt32LittleEndian( data );

	sealed class OggWriter( Stream output )
	{
		const int Header = 27;
		const int Segments = 255;
		readonly byte[] page = new byte[Header + Segments + Segments * 255];
		int segments;
		int payload;
		int pageNumber;
		long granule;
		bool continuation;

		public void Packet( ReadOnlySpan<byte> packet, long position )
		{
			if ( segments == Segments ) Flush( 0 );
			while ( packet.Length >= 255 )
			{
				WriteSegment( packet[..255] );
				packet = packet[255..];
				if ( segments != Segments ) continue;
				Flush( 0 );
				continuation = true;
				granule = -1;
			}
			WriteSegment( packet );
			granule = position;
		}

		void WriteSegment( ReadOnlySpan<byte> data )
		{
			page[Header + segments++] = (byte)data.Length;
			data.CopyTo( page.AsSpan( Header + Segments + payload ) );
			payload += data.Length;
		}

		public void Flush( byte flags )
		{
			"OggS"u8.CopyTo( page );
			page[4] = 0;
			page[5] = (byte)(flags | (continuation ? 1 : 0));
			BinaryPrimitives.WriteInt64LittleEndian( page.AsSpan( 6 ), granule );
			BinaryPrimitives.WriteInt32LittleEndian( page.AsSpan( 14 ), 1 ); // Logical stream serial
			BinaryPrimitives.WriteInt32LittleEndian( page.AsSpan( 18 ), pageNumber++ );
			page.AsSpan( 22, 4 ).Clear();
			page[26] = (byte)segments;
			var header = page.AsSpan( 0, Header + segments );
			var body = page.AsSpan( Header + Segments, payload );
			var crc = Crc( body, Crc( header, 0 ) );
			BinaryPrimitives.WriteUInt32LittleEndian( page.AsSpan( 22 ), crc );
			output.Write( header );
			output.Write( body );
			segments = payload = 0;
			granule = -1;
			continuation = false;
		}

		static uint Crc( ReadOnlySpan<byte> bytes, uint crc )
		{
			foreach ( var value in bytes ) crc = (crc << 8) ^ CrcTable[(crc >> 24) ^ value];
			return crc;
		}

		static readonly uint[] CrcTable = MakeCrcTable();

		static uint[] MakeCrcTable()
		{
			var table = new uint[256];
			for ( var i = 0; i < table.Length; i++ )
			{
				var value = (uint)i << 24;
				for ( var bit = 0; bit < 8; bit++ ) value = (value << 1) ^ ((value & 0x80000000) != 0 ? 0x04c11db7u : 0);
				table[i] = value;
			}
			return table;
		}
	}
}
