using System;
using System.Buffers;
using System.IO.Compression;
using System.Text;

namespace Source1;

internal sealed class BspPakArchive : IContentArchive
{
	private readonly Func<Stream> _open;
	private readonly long _pakOffset;
	private readonly long _pakLength;
	private readonly record struct PakEntry( string Name, long Length, long CompressedLength, long HeaderOffset, ushort Method, uint Crc );
	private readonly Dictionary<string, PakEntry> _files = new( StringComparer.OrdinalIgnoreCase );
	private readonly object _lock = new();
	private bool _disposed;

	public BspPakArchive( Stream stream, Func<Stream> open, BspHeader header, string mapPath )
	{
		_open = open;
		var start = header.Start;
		var lump = header.Lumps[40];
		var offset = lump.offset;
		var length = lump.length;
		if ( lump.version != 0 || lump.uncompressedSize != 0 )
			throw new NotSupportedException( "Versioned or LZMA-compressed BSP pak lumps are not supported." );
		if ( length == 0 )
			return;

		_pakOffset = start + offset;
		_pakLength = length;
		using var pak = ArchiveFile.OpenSlice( stream, _pakOffset, _pakLength );
		ReadDirectory( pak, mapPath );
	}

	public IEnumerable<string> GetFilePaths() => _files.Keys;
	public bool Contains( string path ) => _files.ContainsKey( path );
	public (uint Crc, long Length)? GetChecksum( string path ) =>
		_files.TryGetValue( path, out var entry ) ? (entry.Crc, entry.Length) : null;
	public Stream OpenFile( string path ) => OpenFile( path, null );
	public Stream OpenFileHeader( string path, int length )
	{
		ArgumentOutOfRangeException.ThrowIfNegative( length );
		return OpenFile( path, length );
	}

	private Stream OpenFile( string path, int? prefixLength )
	{
		lock ( _lock )
		{
			ObjectDisposedException.ThrowIf( _disposed, this );
			if ( !_files.TryGetValue( path.Replace( '\\', '/' ), out var entry ) )
				throw new FileNotFoundException( $"BSP pak entry '{path}' was not found.", path );
			if ( entry.Length > Array.MaxLength )
				throw new InvalidDataException( $"BSP pak entry '{path}' is too large to load into memory." );
			using var source = _open();
			using var pak = ArchiveFile.OpenSlice( source, _pakOffset, _pakLength );
			if ( entry.Method == 14 )
				return new MemoryStream( ReadLzmaEntry( pak, entry, prefixLength ), false );
			var data = new byte[(int)Math.Min( entry.Length, prefixLength ?? entry.Length )];
			if ( entry.HeaderOffset < 0 || entry.Method is not (0 or 8) )
			{
				// Let the framework handle uncommon methods and ZIP64 entry offsets on demand.
				using var archive = new ZipArchive( pak, ZipArchiveMode.Read, leaveOpen: true );
				var zipEntry = archive.GetEntry( entry.Name ) ?? throw new InvalidDataException( $"BSP pak entry '{entry.Name}' is no longer in the archive." );
				using var stream = zipEntry.Open();
				stream.ReadExactly( data );
			}
			else
			{
				var offset = GetDataOffset( pak, entry );
				using var compressed = ArchiveFile.OpenSlice( pak, offset, entry.CompressedLength );
				if ( entry.Method == 0 )
					compressed.ReadExactly( data );
				else
				{
					using var stream = new DeflateStream( compressed, CompressionMode.Decompress );
					stream.ReadExactly( data );
				}
			}
			return new MemoryStream( data, false );
		}
	}

	// The central directory already contains every offset and size used for random access.
	// Avoid constructing a second ZIP object graph for each map.
	private void ReadDirectory( Stream pak, string mapPath )
	{
		var (offset, size, count) = GetDirectory( pak );
		const int maxEntrySize = 46 + 3 * ushort.MaxValue;
		var buffer = ArrayPool<byte>.Shared.Rent( Math.Min( size, 1024 * 1024 ) );
		try
		{
			Span<byte> directory = default;
			IReadOnlyList<ZipArchiveEntry> extended = null;
			string firstDuplicate = null;
			_files.EnsureCapacity( count );
			for ( int i = 0; i < count; i++ )
			{
				if ( directory.Length < Math.Min( size, maxEntrySize ) )
				{
					pak.Position = offset;
					directory = buffer.AsSpan( 0, Math.Min( size, buffer.Length ) );
					pak.ReadExactly( directory );
				}
				if ( directory.Length < 46 || BitConverter.ToUInt32( directory ) != 0x02014B50 )
					throw new InvalidDataException( "Invalid BSP pak ZIP directory entry." );
				var method = BitConverter.ToUInt16( directory[10..] );
				var crc = BitConverter.ToUInt32( directory[16..] );
				long compressed = BitConverter.ToUInt32( directory[20..] );
				long length = BitConverter.ToUInt32( directory[24..] );
				var nameSize = BitConverter.ToUInt16( directory[28..] );
				var extraSize = BitConverter.ToUInt16( directory[30..] ) + BitConverter.ToUInt16( directory[32..] );
				var headerOffset = BitConverter.ToUInt32( directory[42..] );
				var entrySize = 46 + nameSize + extraSize;
				if ( entrySize > directory.Length )
					throw new InvalidDataException( "BSP pak ZIP directory entry is truncated." );
				if ( method == 14 && headerOffset > pak.Length - 30 )
					throw new InvalidDataException( "BSP pak LZMA entry has an invalid local header offset." );

				if ( length == uint.MaxValue || compressed == uint.MaxValue )
				{
					if ( extended is null )
					{
						using var archive = new ZipArchive( pak, ZipArchiveMode.Read, leaveOpen: true );
						extended = archive.Entries;
					}
					length = extended[i].Length;
					compressed = extended[i].CompressedLength;
				}
				var name = Encoding.UTF8.GetString( directory.Slice( 46, nameSize ) );
				directory = directory[entrySize..];
				offset += entrySize;
				size -= entrySize;
				var path = name.Replace( '\\', '/' ).TrimStart( '/' );
				if ( path.EndsWith( '/' ) ) continue;
				var entry = new PakEntry( name, length, compressed, headerOffset == uint.MaxValue ? -1 : headerOffset, method, crc );

				// Source sorts by hash with no tie-breaker. Keep the first entry, as ZipArchive.GetEntry does.
				if ( !_files.TryAdd( path, entry ) )
					firstDuplicate ??= path;
			}

			if ( firstDuplicate is not null )
				Log.Trace( $"{mapPath}: Duplicate BSP pak entry '{firstDuplicate}'. Keeping the first entry for each path." );
		}
		finally
		{
			ArrayPool<byte>.Shared.Return( buffer );
		}
	}

	private static (long Offset, int Size, int Count) GetDirectory( Stream stream )
	{
		Span<byte> end = stackalloc byte[22];
		if ( stream.Length < end.Length )
			throw new InvalidDataException( "BSP pak ZIP end record is truncated." );
		stream.Position = stream.Length - end.Length;
		stream.ReadExactly( end );
		if ( BitConverter.ToUInt32( end[..4] ) != 0x06054B50 || BitConverter.ToUInt16( end[20..] ) != 0 )
		{
			var tail = new byte[(int)Math.Min( stream.Length, ushort.MaxValue + end.Length )];
			stream.Position = stream.Length - tail.Length;
			stream.ReadExactly( tail );
			int position = tail.Length - end.Length;
			while ( position >= 0 && (BitConverter.ToUInt32( tail, position ) != 0x06054B50 || BitConverter.ToUInt16( tail, position + 20 ) != tail.Length - position - end.Length) )
				position--;
			if ( position < 0 )
				throw new InvalidDataException( "BSP pak ZIP end record was not found." );
			tail.AsSpan( position, end.Length ).CopyTo( end );
		}

		var count = BitConverter.ToUInt16( end[10..] );
		var size = BitConverter.ToUInt32( end[12..] );
		var offset = BitConverter.ToUInt32( end[16..] );
		if ( offset == uint.MaxValue || size == uint.MaxValue )
			throw new NotSupportedException( "ZIP64 BSP paks are not supported." );
		if ( BitConverter.ToUInt32( end[4..] ) != 0 || BitConverter.ToUInt16( end[8..] ) != count )
			throw new NotSupportedException( "Multi-disk BSP paks are not supported." );
		var endOffset = stream.Length - end.Length - BitConverter.ToUInt16( end[20..] );
		if ( offset > endOffset - size || count * 46 > size )
			throw new InvalidDataException( "BSP pak ZIP directory is outside its data range." );
		return (offset, (int)size, count);
	}

	private static long GetDataOffset( Stream pak, PakEntry entry )
	{
		Span<byte> header = stackalloc byte[30];
		if ( entry.HeaderOffset < 0 || entry.HeaderOffset > pak.Length - header.Length )
			throw new InvalidDataException( $"BSP pak entry '{entry.Name}' has an invalid local header offset." );
		pak.Position = entry.HeaderOffset;
		pak.ReadExactly( header );
		if ( BitConverter.ToUInt32( header[..4] ) != 0x04034B50 || BitConverter.ToUInt16( header.Slice( 8, 2 ) ) != entry.Method )
			throw new InvalidDataException( $"BSP pak entry '{entry.Name}' has an invalid ZIP header." );
		if ( (BitConverter.ToUInt16( header.Slice( 6, 2 ) ) & 1) != 0 )
			throw new NotSupportedException( "Encrypted BSP pak entries are not supported." );
		long offset = pak.Position + BitConverter.ToUInt16( header.Slice( 26, 2 ) ) + BitConverter.ToUInt16( header.Slice( 28, 2 ) );
		if ( offset > pak.Length || entry.CompressedLength > pak.Length - offset )
			throw new InvalidDataException( $"BSP pak entry '{entry.Name}' has an invalid compressed data range." );
		return offset;
	}

	private static byte[] ReadLzmaEntry( Stream pak, PakEntry entry, int? prefixLength )
	{
		pak.Position = GetDataOffset( pak, entry );
		long length = entry.CompressedLength;
		if ( length < 14 || length > Array.MaxLength )
			throw new InvalidDataException( $"BSP pak entry '{entry.Name}' has an invalid compressed data range." );
		Span<byte> data = stackalloc byte[9];
		pak.ReadExactly( data );
		if ( BitConverter.ToUInt16( data[2..] ) != 5 )
			throw new InvalidDataException( $"BSP pak entry '{entry.Name}' has invalid LZMA properties." );
		if ( prefixLength is not null && prefixLength < entry.Length )
			return LzmaDecoder.Decode( pak, length - data.Length, (int)entry.Length, data[4..], prefixLength );
		var compressed = new byte[(int)length - data.Length];
		pak.ReadExactly( compressed );
		return LzmaDecoder.Decode( compressed, 0, (int)entry.Length, data[4..] );
	}

	public void Dispose()
	{
		lock ( _lock )
		{
			_disposed = true;
		}
	}
}
