using System;
using System.Buffers.Binary;

namespace Quake;

internal sealed class TextureLoader( string game, string file ) : ResourceLoader<GameMount>
{
	protected override object Load()
	{
		if ( Host.PaletteColors( game ) is not { } palette ) return null;
		var (width, height, transparent, data) = Host.ReadFile( game, file, ReadPicture );
		if ( data is null ) return null;

		bool skin = file.StartsWith( "progs/", StringComparison.OrdinalIgnoreCase );
		var texture = Texture.Create( width, height ).WithName( Path )
			.WithPixelSource( pixels => WriteRgba( data, palette, pixels, transparent, fullbrightMask: skin ) );
		// Keep the console font's 8x8 cells intact when the HUD scales the atlas.
		return file.Equals( "wad/conchars.lmp", StringComparison.OrdinalIgnoreCase )
			? texture.Finish() : texture.WithMips().Finish();
	}

	internal static void WriteRgba( byte[] indices, Color32[] palette, Span<byte> pixels, int transparent = -1, bool cutout = false, bool fullbrightMask = false )
	{
		for ( int i = 0; i < indices.Length; ++i )
		{
			var color = cutout && indices[i] == 255 ? default : palette[indices[i]];
			pixels[i * 4] = color.r;
			pixels[i * 4 + 1] = color.g;
			pixels[i * 4 + 2] = color.b;
			// Opaque model skins use alpha for Quake's fullbright palette range.
			pixels[i * 4 + 3] = fullbrightMask
				? (byte)(indices[i] >= 224 ? 255 : 0)
				: indices[i] == transparent ? (byte)0 : color.a;
		}
	}

	private (int Width, int Height, int Transparent, byte[] Pixels) ReadPicture( Stream stream, long length )
	{
		if ( length < 8 ) return default;
		bool charset = length == 128 * 128 && file.Equals( "wad/conchars.lmp", StringComparison.OrdinalIgnoreCase );
		bool mark = length == 256 && (file.Equals( "gfx/pop.lmp", StringComparison.OrdinalIgnoreCase )
			|| file.Equals( "gfx/community.lmp", StringComparison.OrdinalIgnoreCase ));
		int width = charset ? 128 : mark ? 16 : 0;
		int height = width;
		if ( width == 0 )
		{
			Span<byte> header = stackalloc byte[8];
			stream.ReadExactly( header );
			width = BinaryPrimitives.ReadInt32LittleEndian( header );
			height = BinaryPrimitives.ReadInt32LittleEndian( header[4..] );
			length -= header.Length;
		}
		long count = (long)width * height;
		if ( width <= 0 || height <= 0 || count > 4096 * 4096 || count > length ) return default;
		var pixels = new byte[(int)count];
		stream.ReadExactly( pixels );
		return (width, height, charset ? 0 : 255, pixels);
	}
}
