using GoldSrc.Bsp;

namespace GoldSrc;

class WadTextureLoader( Wad wad, string lumpName, bool decal ) : ResourceLoader<GameMount>
{
	protected override object Load()
	{
		var texture = wad.ReadTexture( lumpName );
		if ( texture is not { HasPixels: true } ) return null;

		var palette = texture.Palette;
		var indexedAlpha = decal && !(palette[765] == 0 && palette[766] == 0 && palette[767] == 255);
		return MipTex.Create( texture, !indexedAlpha && lumpName.StartsWith( '{' ), indexedAlpha );
	}
}
