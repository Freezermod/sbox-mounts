using System;
using System.Buffers.Binary;
using System.Text;

namespace Source1;

/// <summary>Reads sound summaries and facial choreography from scenes.image using the CRC of each VCD path.</summary>
internal sealed class SourceSceneSounds
{
	readonly Dictionary<uint, (string Sound, float Duration)> _sounds = [];
	readonly Dictionary<uint, (int Offset, int Size)> _entries = [];
	readonly byte[] _data;
	readonly string[] _strings;
	readonly int _entriesOffset;

	internal SourceSceneSounds( Stream input )
	{
		using var buffer = new MemoryStream();
		input.CopyTo( buffer );
		_data = buffer.ToArray();
		int Int( int offset ) => BinaryPrimitives.ReadInt32LittleEndian( _data.AsSpan( offset, 4 ) );
		if ( _data.Length < 20 || Int( 0 ) != 0x46495356 || Int( 4 ) is not (2 or 3) ) return;
		// Version 3 inserts the end time of the last speech before the sound count.
		int countOffset = Int( 4 ) == 3 ? 8 : 4;
		int scenes = Int( 8 ), strings = Int( 12 ), entries = Int( 16 );
		if ( scenes < 0 || strings < 0 || 20L + 4L * strings > entries || entries + 16L * scenes > _data.Length ) return;

		_strings = new string[strings];
		_entriesOffset = entries;
		for ( int i = 0; i < scenes; i++ )
		{
			int entry = entries + i * 16;
			int offset = Int( entry + 4 ), size = Int( entry + 8 );
			if ( offset >= 0 && size > 0 && (long)offset + size <= _data.Length )
				_entries[unchecked((uint)Int( entry ))] = (offset, size);
			int summary = Int( entry + 12 );
			if ( summary < 0 || summary > _data.Length - countOffset - 8 || Int( summary + countOffset ) != 1 ) continue;
			if ( StringAt( Int( summary + countOffset + 4 ) ) is { Length: > 0 } sound )
				_sounds[unchecked((uint)Int( entry ))] = (sound, Int( summary ) / 1000f);
		}
	}

	internal string Find( string path ) => _sounds.GetValueOrDefault( PathCrc( path ) ).Sound;
	internal bool Contains( string path ) => _entries.ContainsKey( PathCrc( path ) );
	internal float Duration( string path ) => _sounds.GetValueOrDefault( PathCrc( path ) ).Duration;

	internal FaceScene ReadFace( string path )
	{
		if ( !_entries.TryGetValue( PathCrc( path ), out var entry ) ) return null;
		string RequiredString( int id ) => StringAt( id ) ?? throw new InvalidDataException( "Invalid scene string." );
		using var stream = new MemoryStream( _data, entry.Offset, entry.Size, writable: false );
		if ( entry.Size >= 17 && _data.AsSpan( entry.Offset, 4 ).SequenceEqual( "LZMA"u8 ) )
		{
			int size = BitConverter.ToInt32( _data, entry.Offset + 4 );
			int packed = BitConverter.ToInt32( _data, entry.Offset + 8 );
			stream.Position = 17;
			using var expanded = new MemoryStream( LzmaDecoder.Decode( stream, packed, size, _data.AsSpan( entry.Offset + 12, 5 ) ) );
			return FaceScene.Read( expanded, RequiredString );
		}
		return FaceScene.Read( stream, RequiredString );
	}

	string StringAt( int id )
	{
		if ( (uint)id >= _strings.Length ) return null;
		if ( _strings[id] is { } cached ) return cached;
		int start = BitConverter.ToInt32( _data, 20 + id * 4 );
		if ( (uint)start >= _entriesOffset ) return null;
		int end = Array.IndexOf( _data, (byte)0, start, _entriesOffset - start );
		return end < 0 ? null : _strings[id] = Encoding.UTF8.GetString( _data, start, end - start );
	}

	static uint PathCrc( string path )
	{
		uint crc = uint.MaxValue;
		foreach ( byte value in Encoding.UTF8.GetBytes( path.ToLowerInvariant().Replace( '/', '\\' ) ) )
		{
			crc ^= value;
			for ( int bit = 0; bit < 8; bit++ )
				crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0);
		}
		return ~crc;
	}
}
