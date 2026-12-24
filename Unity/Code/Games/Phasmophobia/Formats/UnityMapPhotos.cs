using System;
using System.Collections.Generic;
using System.IO;

namespace UnityMount.Formats;

internal static class UnityMapPhotos
{
	public static Dictionary<string, Asset> Read( Workspace content, Action<string> warn )
	{
		var photos = new Dictionary<string, Asset>( StringComparer.OrdinalIgnoreCase );
		if ( content.GetFile( "resources.assets" ) is not { } file ) return photos;
		using var reader = file.Open();
		foreach ( var entry in file.Objects.Values )
		{
			if ( entry.Class != UnityClass.MonoBehaviour || entry.Size < 32 ) continue;
			try
			{
				reader.At( entry );
				reader.Skip( 16 );
				if ( content.ScriptName( file, reader.Reference() ) != "Map" ) continue;
				reader.SkipBlob();
				reader.Skip( 8 ); // Map id and size
				if ( reader.ReadInt32() != 0 ) continue; // Restricted variants share the base scene.
				reader.SkipBlob(); // Display name
				reader.SkipBlob(); // Description key
				reader.Skip( 8 ); // Room and floor counts
				reader.Skip( 12 ); // Portrait polaroid
				var primary = reader.Reference();
				var alternate = reader.Reference();
				var path = reader.Text();
				if ( reader.BaseStream.Position > entry.Offset + entry.Size ) continue;
				if ( (Photo( primary ) ?? Photo( alternate )) is { } photo )
					photos.TryAdd( $"Assets/{path}.unity", photo );
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				warn( $"Could not read map photo at {entry.Offset}. {error.Message}" );
			}
		}
		return photos;

		Asset? Photo( ObjectRef reference )
		{
			if ( content.Resolve( file, reference, UnityClass.Sprite ) is not { } sprite ) return null;
			using var source = sprite.Open();
			source.SkipBlob();
			var rect = source.Vector4();
			source.Skip( 68 ); // Sprite geometry settings and render data key
			var tags = source.Count( 4 );
			for ( var i = 0; i < tags; i++ ) source.SkipBlob();
			if ( source.Reference().Id != 0 ) return null; // Packed sprite atlas
			if ( content.Resolve( sprite.File, source.Reference(), UnityClass.Texture2D ) is not { } asset ||
				TextureAsset.Source( asset )?.Header is not { Format: 3 or 10 } image ) return null;
			return rect.X == 0 && rect.Y == 0 && rect.Z == image.Width && rect.W == image.Height ? asset : null;
		}
	}

	// The menu photos are full-size RGB24 or BC1 with Unity's bottom row first.
	// Average into a small upright preview so browsing doesn't pin the originals.
	public static byte[] Pixels( TextureAsset image, out int width, out int height )
	{
		width = height = 0;
		if ( image.Width is <= 0 or > 8192 || image.Height is <= 0 or > 8192 ) return null;
		var blocks = (image.Width + 3) / 4;
		var bytes = image.Format switch
		{
			3 => image.Width * image.Height * 3,
			10 => blocks * ((image.Height + 3) / 4) * 8,
			_ => 0
		};
		if ( bytes == 0 || bytes > image.Data.Length ) return null;
		var step = (Math.Max( image.Width, image.Height ) + 511) / 512;
		width = (image.Width + step - 1) / step;
		height = (image.Height + step - 1) / step;
		var pixels = new byte[width * height * 4];
		for ( var y = 0; y < height; y++ )
		for ( var x = 0; x < width; x++ )
		{
			int red = 0, green = 0, blue = 0, count = 0;
			for ( var row = y * step; row < Math.Min( (y + 1) * step, image.Height ); row++ )
			for ( var u = x * step; u < Math.Min( (x + 1) * step, image.Width ); u++ )
			{
				var v = image.Height - 1 - row;
				if ( image.Format == 3 )
				{
					var i = (v * image.Width + u) * 3;
					red += image.Data[i];
					green += image.Data[i + 1];
					blue += image.Data[i + 2];
				}
				else
				{
					var block = image.Data.AsSpan( (v / 4 * blocks + u / 4) * 8, 8 );
					var pixel = v % 4 * 4 + u % 4;
					red += BlockColor.Channel( block, pixel, 0 );
					green += BlockColor.Channel( block, pixel, 1 );
					blue += BlockColor.Channel( block, pixel, 2 );
				}
				count++;
			}
			var dst = (y * width + x) * 4;
			pixels[dst] = (byte)(red / count);
			pixels[dst + 1] = (byte)(green / count);
			pixels[dst + 2] = (byte)(blue / count);
			pixels[dst + 3] = 255;
		}
		return pixels;
	}
}
