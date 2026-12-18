using System.Buffers.Binary;
using Sandbox.Compression;

namespace Unity;

/// <summary>UnityFS puts files in a logical address space split into independently compressed blocks.</summary>
internal sealed class AssetBundle
{
	readonly record struct Block( long Offset, long Start, uint Size, uint Packed, int Codec );
	internal readonly record struct Entry( string Name, long Offset, long Size, bool Serialized );

	readonly Stream stream;
	readonly Block[] blocks;
	public Entry[] Files { get; }

	// Object headers tend to share a block. Keep only the last one, never the entire bundle.
	byte[] decoded;
	int previous = -1;

	public AssetBundle( Stream source )
	{
		stream = source;
		var prefix = new byte[Math.Min( stream.Length, 128 )];
		stream.ReadExactly( prefix );
		var header = new ObjectReader( null, prefix, 0, prefix.Length );
		if ( header.CString() != "UnityFS" || UInt32( header ) is not (7 or 8) )
			throw new NotSupportedException( "Expected a UnityFS 7 or 8 bundle." );
		header.CString(); // player version
		header.CString(); // editor revision
		long length = Int64( header );
		uint packed = UInt32( header ), size = UInt32( header ), flags = UInt32( header );
		if ( length != stream.Length || size > 64 << 20 || packed > 64 << 20 )
			throw new InvalidDataException( "Invalid UnityFS directory size." );

		long start = Align( prefix.Length - header.Remaining );
		bool atEnd = (flags & 0x80) != 0;
		long directory = atEnd ? length - packed : start;
		if ( !atEnd ) start += packed;
		if ( (flags & 0x200) != 0 ) start = Align( start );

		var bytes = Decode( directory, packed, size, (int)flags & 63 );
		var reader = new ObjectReader( null, bytes, 0, bytes.Length );
		reader.Skip( 16 ); // hash
		blocks = new Block[Count( reader, 10 )];
		long offset = 0;
		for ( int i = 0; i < blocks.Length; i++ )
		{
			uint raw = UInt32( reader ), stored = UInt32( reader );
			int codec = BinaryPrimitives.ReadUInt16BigEndian( reader.Take( 2 ) ) & 63;
			if ( raw == 0 || stored == 0 || codec == 0 && raw != stored || start + stored > (atEnd ? directory : length) )
				throw new InvalidDataException( "Invalid UnityFS block." );
			blocks[i] = new( offset, start, raw, stored, codec );
			offset += raw;
			start += stored;
		}

		Files = new Entry[Count( reader, 21 )];
		for ( int i = 0; i < Files.Length; i++ )
		{
			long position = Int64( reader ), count = Int64( reader );
			if ( position < 0 || count < 0 || position > offset - count )
				throw new InvalidDataException( "Invalid UnityFS file range." );
			bool serialized = (UInt32( reader ) & 4) != 0;
			Files[i] = new( reader.CString(), position, count, serialized );
		}
	}

	static long Align( long n ) => (n + 15) & ~15L;
	static long Int64( ObjectReader reader ) => BinaryPrimitives.ReadInt64BigEndian( reader.Take( 8 ) );
	static uint UInt32( ObjectReader reader ) => BinaryPrimitives.ReadUInt32BigEndian( reader.Take( 4 ) );

	static int Count( ObjectReader reader, int stride )
	{
		uint count = UInt32( reader );
		if ( count > reader.Remaining / stride ) throw new InvalidDataException( "Invalid UnityFS entry count." );
		return (int)count;
	}

	byte[] Decode( long start, uint packed, uint size, int codec )
	{
		if ( codec is not (0 or 2 or 3) ) throw new NotSupportedException( $"Unsupported UnityFS compression {codec}." );
		if ( size > 64 << 20 || packed > 64 << 20 ) throw new InvalidDataException( "Oversized UnityFS compressed block." );
		stream.Position = start;
		var input = new byte[packed];
		stream.ReadExactly( input );
		if ( codec == 0 && packed == size ) return input;
		var output = new byte[size];
		if ( codec == 0 || LZ4.DecompressBlock( input, output ) != size )
			throw new InvalidDataException( "Invalid UnityFS block length." );
		return output;
	}

	public void Read( long position, Span<byte> destination )
	{
		// Find the first overlapping block. An uncompressed block can span gigabytes.
		int first = 0, end = blocks.Length;
		while ( first < end )
		{
			int mid = (first + end) / 2;
			if ( blocks[mid].Offset + blocks[mid].Size <= position ) first = mid + 1;
			else end = mid;
		}

		lock ( stream )
		{
			for ( int i = first; !destination.IsEmpty; i++ )
			{
				var block = blocks[i];
				long skip = position - block.Offset;
				int count = (int)Math.Min( block.Size - skip, destination.Length );
				if ( block.Codec == 0 )
				{
					stream.Position = block.Start + skip;
					stream.ReadExactly( destination[..count] );
				}
				else
				{
					if ( previous != i )
					{
						decoded = Decode( block.Start, block.Packed, block.Size, block.Codec );
						previous = i;
					}
					decoded.AsSpan( (int)skip, count ).CopyTo( destination );
				}
				position += count;
				destination = destination[count..];
			}
		}
	}
}
