using System;
using System.IO;
using System.Text;

namespace GoldSrc.Bsp;

/// <summary>
/// GoldSrc miptex with a 256-colour palette and either embedded indices or a WAD source.
/// Textures that live in an external WAD arrive here with no pixel data until they get resolved.
/// </summary>
internal sealed class BspTexture
{
	public string Name { get; init; } = "";
	public int Width { get; init; }
	public int Height { get; init; }

	/// <summary>
	/// One palette index per pixel, or null when the pixels live in an external WAD.
	/// </summary>
	public byte[] Indices => Mips?[0];
	internal sealed record WadSource( Func<Stream> Open, long[] Offsets );
	internal WadSource Source { get; set; }
	public byte[][] Mips { get; set; }

	/// <summary>
	/// 256 RGB triples, or null when the pixels live in an external WAD.
	/// </summary>
	public byte[] Palette { get; set; }

	public bool HasPixels => (Source is not null || Mips is not null) && Palette is not null;

	/// <summary>
	/// Animated ("+0name") and random-tiling ("-0name") textures carry a two character prefix in
	/// front of the name that actually decides how the surface is drawn.
	/// </summary>
	private ReadOnlySpan<char> BaseName => Name.AsSpan( Name.Length > 2 && Name[0] is '+' or '-' ? 2 : 0 );

	/// <summary>
	/// Sky brushes are drawn by the skybox rather than as world geometry.
	/// </summary>
	public bool IsSky => BaseName.StartsWith( "sky", StringComparison.OrdinalIgnoreCase );

	/// <summary>
	/// Liquids are named "!water", "!lava" etc, though a handful of maps drop the prefix.
	/// </summary>
	public bool IsLiquid => BaseName is ['!', ..]
		|| BaseName.StartsWith( "water", StringComparison.OrdinalIgnoreCase )
		|| BaseName.StartsWith( "laser", StringComparison.OrdinalIgnoreCase );

	/// <summary>
	/// A leading '{' means palette index 255 is punched out.
	/// </summary>
	public bool IsMasked => BaseName is ['{', ..];

	/// <summary>
	/// A leading '~' marks a light emitting texture, which we render unlit at full brightness.
	/// </summary>
	public bool IsEmissive => BaseName is ['~', ..];

	private static readonly HashSet<string> ToolTextures = new( StringComparer.OrdinalIgnoreCase )
	{
		"aaatrigger", "clip", "clipbevel", "clipbevelbrush", "cliphull1", "cliphull2", "cliphull3",
		"contentwater", "hint", "null", "origin", "skip", "solidhint", "bevel", "boundingbox",
	};

	/// <summary>
	/// Editor-only brush faces (triggers, clip brushes, hints) which should never be drawn.
	/// </summary>
	public bool IsTool => ToolTextures.Contains( Name );

	public static BspTexture Missing( int index ) => new()
	{
		Name = $"__missing_{index}",
		Width = 1,
		Height = 1,
		Mips = [new byte[1]],
		Palette = new byte[768],
	};
}

/// <summary>
/// Reader for the miptex_t block shared by BSP texture lumps and WAD3 lumps.
/// </summary>
internal static class MipTex
{
	public const int HeaderSize = 40;

	/// <summary>
	/// Reads a miptex header (and its pixels/palette when they're present) from
	/// <paramref name="baseOffset"/>, which must be the absolute stream position of the header.
	/// </summary>
	public static BspTexture Read( BinaryReader reader, long baseOffset, Func<Stream> open = null, long end = long.MaxValue )
	{
		var stream = reader.BaseStream;
		end = Math.Min( end, stream.Length );
		if ( baseOffset < 0 || baseOffset + HeaderSize > end )
			return null;

		stream.Seek( baseOffset, SeekOrigin.Begin );

		var name = ReadName( reader );
		var width = reader.ReadInt32();
		var height = reader.ReadInt32();

		if ( width <= 0 || height <= 0 || width > 4096 || height > 4096 )
			return null;

		var offsets = new long[4];
		for ( var i = 0; i < 4; ++i )
			offsets[i] = baseOffset + reader.ReadUInt32();

		var texture = new BspTexture { Name = name, Width = width, Height = height };

		// Zero offsets mean the pixels live in an external WAD.
		if ( offsets[0] < baseOffset + HeaderSize || offsets[0] + width * height > end )
			return texture;

		var paletteOffset = offsets[3] + width * height / 64;
		if ( paletteOffset < offsets[0] + width * height || paletteOffset + 2 + 768 > end )
			return texture;

		stream.Position = paletteOffset;
		if ( reader.ReadUInt16() != 256 ) return texture;
		texture.Palette = new byte[768];
		stream.ReadExactly( texture.Palette );

		// Preserve the four authored levels (including corrected masked edges) where present.
		for ( int i = 1; i < 4; ++i )
		{
			if ( (width >> i) == 0 || (height >> i) == 0 || offsets[i] < baseOffset + HeaderSize ||
				offsets[i] + (width >> i) * (height >> i) > paletteOffset )
			{
				offsets = [offsets[0]];
				break;
			}
		}

		if ( open is not null )
		{
			texture.Source = new( open, offsets );
			return texture;
		}

		// Embedded BSP pixels outlive the map reader.
		texture.Mips = new byte[offsets.Length][];
		for ( int i = 0; i < offsets.Length; ++i )
		{
			stream.Position = offsets[i];
			texture.Mips[i] = new byte[(width >> i) * (height >> i)];
			stream.ReadExactly( texture.Mips[i] );
		}
		return texture;
	}

	public static BspTexture Read( byte[] data )
	{
		if ( data is null || data.Length < HeaderSize )
			return null;

		using var stream = new MemoryStream( data, false );
		using var reader = new BinaryReader( stream );
		return Read( reader, 0 );
	}

	internal static Texture Create( BspTexture texture, bool masked, bool indexedAlpha = false )
	{
		var levels = texture.Mips;
		var source = texture.Source;
		var palette = texture.Palette;
		return Texture.Create( texture.Width, texture.Height )
			.WithMipSource( source?.Offsets.Length ?? levels.Length, request =>
			{
				using var stream = source?.Open();
				foreach ( var mip in request.Mips )
				{
					if ( stream is null )
					{
						WriteRgba( levels[mip.Level], palette, masked, mip.Data, indexedAlpha );
						continue;
					}

					stream.Position = source.Offsets[mip.Level];
					var indices = mip.Data[..(mip.Width * mip.Height)];
					stream.ReadExactly( indices );
					WriteRgba( indices, palette, masked, mip.Data, indexedAlpha );
				}
			} ).WithMips().Finish();
	}

	internal static void WriteRgba( ReadOnlySpan<byte> indices, byte[] palette, bool masked, Span<byte> rgba, bool indexedAlpha = false )
	{
		// Expand backwards so the indices can occupy the start of the output.
		for ( int i = indices.Length - 1; i >= 0; --i )
		{
			var index = indices[i];
			if ( masked && index == 255 )
			{
				rgba.Slice( i * 4, 4 ).Clear();
				continue;
			}

			int src = indexedAlpha ? 765 : index * 3;
			rgba[i * 4] = palette[src];
			rgba[i * 4 + 1] = palette[src + 1];
			rgba[i * 4 + 2] = palette[src + 2];
			rgba[i * 4 + 3] = indexedAlpha ? index : (byte)255;
		}
	}

	private static string ReadName( BinaryReader reader )
	{
		var bytes = reader.ReadBytes( 16 );
		var length = Array.IndexOf( bytes, (byte)0 );
		return Encoding.ASCII.GetString( bytes, 0, length < 0 ? bytes.Length : length );
	}
}
