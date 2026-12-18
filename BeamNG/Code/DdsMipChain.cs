using System;
using System.Text;

namespace BeamNG;

internal static class DdsMipChain
{
	// Keep the original compressed blocks. Only trim single-surface 2D textures
	// with a known block layout and an exact match for the declared mip chain.
	public static byte[] Limit( byte[] data, int limit, bool strip = false )
	{
		if ( data.Length < 148 || Read( 0 ) != 0x20534444 || Read( 4 ) != 124 || Read( 112 ) != 0 ) return data;
		var height = Read( 12 );
		var width = Read( 16 );
		var count = Read( 28 );
		if ( width is < 1 or > 16384 || height is < 1 or > 16384 || count is < 2 or > 15 ||
			Math.Max( width, height ) <= limit ) return data;

		// A 128 x 4096 lane marking costs less than a 1024-square mask.
		// Keep its narrow axis intact within the same texel budget.
		if ( strip && Math.Max( width, height ) <= 4096 && width * height <= limit * limit ) return data;

		var format = Encoding.ASCII.GetString( data, 84, 4 );
		var header = format == "DX10" ? 148 : 128;
		if ( format == "DX10" && (Read( 132 ) != 3 || Read( 136 ) != 0 || Read( 140 ) != 1) ) return data;
		var block = format switch
		{
			"DXT1" or "BC4U" or "ATI1" => 8,
			"DXT3" or "DXT5" or "BC5U" or "ATI2" => 16,
			"DX10" when Read( 128 ) is 71 or 72 or 80 or 81 => 8,
			"DX10" when Read( 128 ) is 74 or 75 or 77 or 78 or 83 or 84 or 98 or 99 => 16,
			_ => 0
		};
		if ( block == 0 ) return data;

		int Size( int w, int h ) => ((w + 3) / 4) * ((h + 3) / 4) * block;
		var offset = header;
		while ( Math.Max( width, height ) > limit && count > 1 )
		{
			offset += Size( width, height );
			width = Math.Max( 1, width / 2 );
			height = Math.Max( 1, height / 2 );
			count--;
		}
		var end = offset;
		for ( int i = 0; i < count; i++ ) end += Size( Math.Max( 1, width >> i ), Math.Max( 1, height >> i ) );
		if ( end != data.Length ) return data;

		var result = new byte[header + data.Length - offset];
		data.AsSpan( 0, header ).CopyTo( result );
		data.AsSpan( offset ).CopyTo( result.AsSpan( header ) );
		Write( 12, height );
		Write( 16, width );
		Write( 20, Size( width, height ) );
		Write( 28, count );
		return result;

		int Read( int i ) => data[i] | data[i + 1] << 8 | data[i + 2] << 16 | data[i + 3] << 24;
		void Write( int i, int value )
		{
			for ( int j = 0; j < 4; j++ ) result[i + j] = (byte)(value >> (8 * j));
		}
	}
}
