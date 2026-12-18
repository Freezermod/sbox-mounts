using System;
using Doom.Wad;

namespace Doom;

/// <summary>
/// A paletted picture (flat, wall texture or sprite) as an RGBA texture. Surfaces are always
/// texture arrays, one slice per animation frame, because the Doom shader cycles through slices.
/// </summary>
public sealed class PictureTextureLoader( Lazy<Palette> palette, Func<Picture>[] frames, bool array ) : ResourceLoader<GameMount>
{
	public PictureTextureLoader( Palette palette, Func<Picture>[] frames, bool array ) : this( new Lazy<Palette>( palette ), frames, array ) { }

	protected override object Load() => Build( indexed: false );

	internal Texture Build( bool indexed )
	{
		var pictures = frames.Select( f => f() ).ToArray();
		if ( pictures.Length == 0 || pictures[0] is null )
			return null;

		int width = pictures[0].Width;
		int height = pictures[0].Height;
		if ( !array && !indexed )
		{
			var picture = pictures[0];
			var colors = palette.Value;
			return Texture.Create( width, height ).WithName( Path )
				.WithPixelSource( pixels => picture.WriteRgba( colors, pixels ) ).WithMips().Finish();
		}

		var format = indexed ? ImageFormat.R16 : ImageFormat.RGBA8888;
		int slice = width * height * (indexed ? 2 : 4);
		var data = new byte[slice * pictures.Length];

		for ( int f = 0; f < pictures.Length; f++ )
		{
			// Every frame of an animation has to match the first in size; Doom has the same rule.
			var picture = pictures[f] is { } p && p.Width == width && p.Height == height ? p : pictures[0];
			var pixels = data.AsSpan( f * slice, slice );
			if ( indexed )
			{
				for ( int i = 0; i < picture.Pixels.Length; i++ )
				{
					pixels[i * 2] = picture.Pixels[i];
					pixels[i * 2 + 1] = picture.Opaque is null || picture.Opaque[i] ? (byte)1 : (byte)0;
				}
			}
			else picture.WriteRgba( palette.Value, pixels );
		}

		return Texture.CreateArray( width, height, pictures.Length, format )
			.WithName( indexed ? $"{Path}.indices" : Path )
			.WithData( data )
			.WithStaticUsage()
			.Finish();
	}
}
