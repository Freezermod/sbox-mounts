using System;
using GoldSrc.Bsp;

namespace GoldSrc.Maps;

partial class MapBuilder
{
	private Texture[] _textures;
	private int[] _alternateTextures;
	private Texture _blackTexture;
	private Texture _whiteTexture;

	/// <summary>
	/// Textures with no embedded pixels are pulled out of the WAD3 files the map names in its
	/// worldspawn "wad" key, falling back to any WAD the mount found.
	/// </summary>
	private void ResolveExternalTextures( BspFile bsp, bool[] used )
	{
		var missing = bsp.Textures.Where( (texture, index) => used[index] && !texture.HasPixels ).ToList();
		if ( missing.Count == 0 )
			return;

		foreach ( var wad in OrderedWads( bsp ) )
		{
			for ( var i = missing.Count - 1; i >= 0; --i )
			{
				var decoded = wad.ReadTexture( missing[i].Name );
				if ( decoded is null || !decoded.HasPixels )
					continue;

				if ( missing[i].Width != decoded.Width || missing[i].Height != decoded.Height ) continue;
				missing[i].Source = decoded.Source;
				missing[i].Mips = decoded.Mips;
				missing[i].Palette = decoded.Palette;
				missing.RemoveAt( i );
			}

			if ( missing.Count == 0 )
				return;
		}

		foreach ( var texture in missing )
			Log.Trace( $"{FilePath}: texture '{texture.Name}' was not found in the map's WADs; using black." );
	}

	/// <summary>
	/// The WADs worldspawn asks for first, then everything else as a fallback.
	/// </summary>
	private IEnumerable<Wad> OrderedWads( BspFile bsp )
	{
		var wads = Host.Wads;
		var seen = new HashSet<string>( StringComparer.OrdinalIgnoreCase );

		var worldspawn = bsp.Entities.FirstOrDefault( e => e.ClassName == "worldspawn" );
		var wadKey = worldspawn?.GetString( "wad" );

		if ( !string.IsNullOrWhiteSpace( wadKey ) )
		{
			foreach ( var entry in wadKey.Split( ';', StringSplitOptions.RemoveEmptyEntries ) )
			{
				var name = System.IO.Path.GetFileNameWithoutExtension( entry.Trim().Replace( '\\', '/' ) );
				if ( string.IsNullOrEmpty( name ) || !seen.Add( name ) )
					continue;

				if ( wads.TryGetValue( name, out var wad ) )
					yield return wad;
			}
		}

		foreach ( var (name, wad) in wads )
		{
			if ( seen.Add( name ) )
				yield return wad;
		}
	}

	private void BuildTextures( BspFile bsp )
	{
		_blackTexture = Texture.Create( 1, 1, ImageFormat.RGBA8888 ).WithData( new byte[] { 0, 0, 0, 255 } ).Finish();

		var count = bsp.Textures.Length;
		var used = new bool[count];
		foreach ( var face in bsp.Faces )
		{
			int index = (int)bsp.TexInfos[face.TextureInfo].MipTex;
			var texture = bsp.Textures[index];
			if ( !texture.IsTool && !texture.IsSky )
				used[index] = true;
		}
		// A switched brush skin need not appear on any face in the BSP.
		var frames = new Dictionary<string, int>( StringComparer.OrdinalIgnoreCase );
		for ( int i = 0; i < count; ++i )
			if ( bsp.Textures[i].Name is ['+', _, ..] name ) frames.TryAdd( name, i );

		_alternateTextures = new int[count];
		Array.Fill( _alternateTextures, -1 );
		foreach ( var (name, index) in frames )
		{
			if ( !used[index] ) continue;
			var other = (char.IsAsciiDigit( name[1] ) ? "+A" : "+0") + name[2..];
			if ( !frames.TryGetValue( other, out var alternate ) ) continue;
			_alternateTextures[index] = alternate;
			used[alternate] = true;
		}
		ResolveExternalTextures( bsp, used );
		_textures = new Texture[count];
		Sandbox.Utility.Parallel.For( 0, count, i =>
		{
			if ( !used[i] ) return;
			var texture = bsp.Textures[i];
			_textures[i] = texture.HasPixels ? MipTex.Create( texture, texture.IsMasked ) : _blackTexture;
		} );
	}

	private static Texture CreateWhiteTexture()
		=> Texture.Create( 1, 1, ImageFormat.RGBA8888 ).WithData( new byte[] { 255, 255, 255, 255 } ).Finish();
}
