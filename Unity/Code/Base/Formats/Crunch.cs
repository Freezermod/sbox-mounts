/*
 * C# decoder for Unity's variant of crunch, altered from crn_decomp.h. It covers the DXT1 and DXT5 formats only.
 *
 * Copyright (c) 2010-2016 Richard Geldreich, Jr. and Binomial LLC
 *
 * This software is provided 'as-is', without any express or implied warranty. In no event will the authors be held
 * liable for any damages arising from the use of this software.
 *
 * Permission is granted to anyone to use this software for any purpose, including commercial applications, and to alter
 * it and redistribute it freely, subject to the following restrictions:
 *
 * 1. The origin of this software must not be misrepresented; you must not claim that you wrote the original software. If
 *    you use this software in a product, an acknowledgment in the product documentation would be appreciated but is not
 *    required.
 *
 * 2. Altered source versions must be plainly marked as such, and must not be misrepresented as being the original
 *    software.
 *
 * 3. This notice may not be removed or altered from any source distribution.
 */

using System.Buffers.Binary;

namespace Unity;

/// <summary>Unpacks crunched textures to the DXT1 or DXT5 blocks they were made from, all mips in order.</summary>
internal static class Crunch
{
	sealed class Huffman
	{
		const int MaxLength = 16;

		readonly int[] first = new int[MaxLength + 1];
		readonly int[] count = new int[MaxLength + 1];
		readonly int[] offset = new int[MaxLength + 1];
		readonly ushort[] symbols;

		public Huffman( ReadOnlySpan<byte> lengths )
		{
			foreach ( var length in lengths ) count[length]++;
			count[0] = 0;

			int code = 0, used = 0;
			for ( int i = 1; i <= MaxLength; i++ )
			{
				first[i] = code;
				offset[i] = used;
				code = (code + count[i]) << 1;
				used += count[i];
			}

			symbols = new ushort[used];
			var next = offset.ToArray();
			for ( int i = 0; i < lengths.Length; i++ )
				if ( lengths[i] != 0 ) symbols[next[lengths[i]]++] = (ushort)i;
		}

		public uint Read( ref BitReader bits )
		{
			int code = 0;
			for ( int i = 1; i <= MaxLength; i++ )
			{
				code = code << 1 | (int)bits.Read( 1 );
				int index = code - first[i];
				if ( (uint)index < (uint)count[i] ) return symbols[offset[i] + index];
			}
			throw new InvalidDataException( "Crunched texture has an invalid code." );
		}
	}

	ref struct BitReader( ReadOnlySpan<byte> data )
	{
		readonly ReadOnlySpan<byte> data = data;
		int position;

		public uint Read( int count )
		{
			uint value = 0;
			for ( ; count > 0; count--, position++ )
			{
				int index = position >> 3;
				uint bit = index < data.Length ? (uint)data[index] >> (7 - (position & 7)) & 1 : 0;
				value = value << 1 | bit;
			}
			return value;
		}

		static ReadOnlySpan<byte> LengthOrder => [17, 18, 19, 20, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15, 16];

		public Huffman ReadModel()
		{
			var lengths = new byte[Read( 14 )];
			if ( lengths.Length == 0 ) return new( lengths );

			Span<byte> lengthLengths = stackalloc byte[21];
			int sent = (int)Read( 5 );
			for ( int i = 0; i < sent; i++ ) lengthLengths[LengthOrder[i]] = (byte)Read( 3 );
			var model = new Huffman( lengthLengths );

			for ( int i = 0; i < lengths.Length; )
			{
				uint code = model.Read( ref this );
				if ( code <= 16 )
				{
					lengths[i++] = (byte)code;
					continue;
				}

				int run = code switch
				{
					17 => (int)Read( 3 ) + 3,
					18 => (int)Read( 7 ) + 11,
					19 => (int)Read( 2 ) + 3,
					_ => (int)Read( 6 ) + 7
				};
				if ( code >= 19 ) lengths.AsSpan( i, run ).Fill( lengths[i - 1] );
				i += run;
			}
			return new( lengths );
		}
	}

	readonly record struct Palette( int Offset, int Size, int Count )
	{
		public static Palette Read( ReadOnlySpan<byte> header ) =>
			new( UInt24( header ), UInt24( header[3..] ), BinaryPrimitives.ReadUInt16BigEndian( header[6..] ) );
	}

	static int UInt24( ReadOnlySpan<byte> data ) => data[0] << 16 | data[1] << 8 | data[2];

	public static byte[] Decode( ReadOnlySpan<byte> data )
	{
		int width = BinaryPrimitives.ReadUInt16BigEndian( data[12..] );
		int height = BinaryPrimitives.ReadUInt16BigEndian( data[14..] );
		int levels = data[16], faces = data[17], format = data[18];
		if ( BinaryPrimitives.ReadUInt16BigEndian( data ) != 0x4878 || faces != 1 || format is not (0 or 2) )
			throw new NotSupportedException( $"Crunched texture format {format} with {faces} faces is not supported." );
		bool hasAlpha = format == 2;

		var bits = new BitReader( data.Slice( UInt24( data[67..] ), BinaryPrimitives.ReadUInt16BigEndian( data[65..] ) ) );
		var references = bits.ReadModel();
		var colorEndpointDeltas = bits.ReadModel();
		var colorSelectorCodes = bits.ReadModel();
		var alphaEndpointDeltas = hasAlpha ? bits.ReadModel() : null;
		var alphaSelectorCodes = hasAlpha ? bits.ReadModel() : null;

		var colorEndpoints = ColorEndpoints( data, Palette.Read( data[33..] ) );
		var colorSelectors = ColorSelectors( data, Palette.Read( data[41..] ) );
		var alphaEndpoints = hasAlpha ? AlphaEndpoints( data, Palette.Read( data[49..] ) ) : null;
		var alphaSelectors = hasAlpha ? AlphaSelectors( data, Palette.Read( data[57..] ) ) : null;

		int blockSize = hasAlpha ? 16 : 8, total = 0;
		for ( int i = 0; i < levels; i++ ) total += Blocks( width >> i ) * Blocks( height >> i ) * blockSize;
		var output = new byte[total];
		var target = output.AsSpan();

		for ( int level = 0; level < levels; level++ )
		{
			int start = BinaryPrimitives.ReadInt32BigEndian( data[(70 + level * 4)..] );
			int end = level + 1 < levels ? BinaryPrimitives.ReadInt32BigEndian( data[(74 + level * 4)..] ) : data.Length;
			bits = new( data[start..end] );
			int columns = Blocks( width >> level ), rows = Blocks( height >> level );

			// Blocks are coded in pairs of two rows, so odd sizes carry blocks that are left out of the result. Each block
			// either moves on to new endpoints, or repeats the block to the left or above.
			int codedColumns = (columns + 1) & ~1, codedRows = (rows + 1) & ~1;
			var above = new (uint Reference, int Color, int Alpha)[codedColumns];
			int color = 0, alpha = 0;
			uint group = 0;
			for ( int y = 0; y < codedRows; y++ )
			{
				for ( int x = 0; x < codedColumns; x++ )
				{
					if ( (y & 1) == 0 && (x & 1) == 0 ) group = references.Read( ref bits );
					ref var column = ref above[x];
					uint reference;
					if ( (y & 1) != 0 )
						reference = column.Reference;
					else
					{
						reference = group & 3;
						column.Reference = group >> 2 & 3;
						group >>= 4;
					}

					if ( reference == 0 )
					{
						color = (color + (int)colorEndpointDeltas.Read( ref bits )) % colorEndpoints.Length;
						if ( hasAlpha ) alpha = (alpha + (int)alphaEndpointDeltas.Read( ref bits )) % alphaEndpoints.Length;
					}
					if ( reference < 2 )
						(column.Color, column.Alpha) = (color, alpha);
					else
						(color, alpha) = (column.Color, column.Alpha);

					uint colorSelector = colorSelectors[colorSelectorCodes.Read( ref bits )];
					ulong alphaSelector = hasAlpha ? alphaSelectors[alphaSelectorCodes.Read( ref bits )] : 0;
					if ( x >= columns || y >= rows ) continue;

					var block = target.Slice( (y * columns + x) * blockSize, blockSize );
					if ( hasAlpha )
					{
						BinaryPrimitives.WriteUInt64LittleEndian( block, alphaEndpoints[alpha] | alphaSelector << 16 );
						block = block[8..];
					}
					BinaryPrimitives.WriteUInt32LittleEndian( block, colorEndpoints[color] );
					BinaryPrimitives.WriteUInt32LittleEndian( block[4..], colorSelector );
				}
			}
			target = target[(columns * rows * blockSize)..];
		}
		return output;
	}

	static int Blocks( int pixels ) => (Math.Max( pixels, 1 ) + 3) / 4;

	static uint[] ColorEndpoints( ReadOnlySpan<byte> data, Palette palette )
	{
		var bits = new BitReader( data.Slice( palette.Offset, palette.Size ) );
		var fiveBit = bits.ReadModel();
		var sixBit = bits.ReadModel();
		var endpoints = new uint[palette.Count];
		uint r0 = 0, g0 = 0, b0 = 0, r1 = 0, g1 = 0, b1 = 0;
		for ( int i = 0; i < endpoints.Length; i++ )
		{
			r0 = r0 + fiveBit.Read( ref bits ) & 31;
			g0 = g0 + sixBit.Read( ref bits ) & 63;
			b0 = b0 + fiveBit.Read( ref bits ) & 31;
			r1 = r1 + fiveBit.Read( ref bits ) & 31;
			g1 = g1 + sixBit.Read( ref bits ) & 63;
			b1 = b1 + fiveBit.Read( ref bits ) & 31;
			endpoints[i] = b0 | g0 << 5 | r0 << 11 | b1 << 16 | g1 << 21 | r1 << 27;
		}
		return endpoints;
	}

	static uint[] ColorSelectors( ReadOnlySpan<byte> data, Palette palette )
	{
		var bits = new BitReader( data.Slice( palette.Offset, palette.Size ) );
		var model = bits.ReadModel();
		var selectors = new uint[palette.Count];
		uint value = 0;
		for ( int i = 0; i < selectors.Length; i++ )
		{
			for ( int shift = 0; shift < 32; shift += 4 ) value ^= model.Read( ref bits ) << shift;
			selectors[i] = (value ^ value << 1) & 0xAAAAAAAA | value >> 1 & 0x55555555;
		}
		return selectors;
	}

	static ushort[] AlphaEndpoints( ReadOnlySpan<byte> data, Palette palette )
	{
		var bits = new BitReader( data.Slice( palette.Offset, palette.Size ) );
		var model = bits.ReadModel();
		var endpoints = new ushort[palette.Count];
		uint low = 0, high = 0;
		for ( int i = 0; i < endpoints.Length; i++ )
		{
			low = low + model.Read( ref bits ) & 255;
			high = high + model.Read( ref bits ) & 255;
			endpoints[i] = (ushort)(low | high << 8);
		}
		return endpoints;
	}

	static ReadOnlySpan<byte> AlphaFromLinear => [0, 2, 3, 4, 5, 6, 7, 1];

	static ulong[] AlphaSelectors( ReadOnlySpan<byte> data, Palette palette )
	{
		var bits = new BitReader( data.Slice( palette.Offset, palette.Size ) );
		var model = bits.ReadModel();
		var selectors = new ulong[palette.Count];
		ulong value = 0;
		for ( int i = 0; i < selectors.Length; i++ )
		{
			for ( int shift = 0; shift < 48; shift += 6 ) value ^= (ulong)model.Read( ref bits ) << shift;
			for ( int shift = 0; shift < 48; shift += 3 )
				selectors[i] |= (ulong)AlphaFromLinear[(int)(value >> shift & 7)] << shift;
		}
		return selectors;
	}
}
