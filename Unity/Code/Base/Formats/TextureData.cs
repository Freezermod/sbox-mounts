namespace Unity;

internal enum TextureFormat
{
	Alpha8 = 1,
	RGB24 = 3,
	RGBA32 = 4,
	ARGB32 = 5,
	RGB565 = 7,
	DXT1 = 10,
	DXT5 = 12,
	BGRA32 = 14,
	RGBAHalf = 17,
	BC6H = 24,
	BC7 = 25,
	BC4 = 26,
	BC5 = 27,
	DXT1Crunched = 28,
	DXT5Crunched = 29,
	R8 = 63
}

/// <summary>A serialized 2D texture or cubemap. Cubemaps hold all the mips of a face before the next.</summary>
internal sealed class TextureData
{
	readonly string name;
	readonly TextureFormat format;
	readonly ReadOnlyMemory<byte> inline;
	readonly FileRange payload;

	public int Width { get; }
	public int Height { get; }
	public int Mips { get; }
	public int Faces { get; }
	public string Source { get; }

	public TextureData( ObjectRef asset )
	{
		var reader = asset.Open();
		name = reader.String();
		reader.Skip( asset.File.Fields.TextureFlags( asset.Class ) );
		Width = reader.Int32();
		Height = reader.Int32();
		reader.Skip( 8 ); // image size, stripped mips
		format = (TextureFormat)reader.Int32();
		Mips = reader.Int32();
		reader.Skip( 4 ); // flags
		if ( asset.File.Fields.HasMipGroup( asset.Class ) )
		{
			reader.SkipBytes(); // mipmap limit group
			reader.Skip( 4 ); // streaming flag
		}
		reader.Skip( 4 ); // streaming priority
		Faces = reader.Int32();
		reader.Skip( 4 + 24 + 4 ); // dimension, sampler settings, lightmap format
		reader.Skip( 4 ); // color space is selected by the material sampler
		reader.SkipBytes();
		inline = reader.Bytes();
		payload = new( reader.Int64(), reader.Int32() );
		Source = Path.GetFileName( reader.String() );
	}

	public TextureMipSource MipSource() => Faces == 1 && payload.Size > 0
		? TextureMipSource.TryCreate( Width, Height, Mips, format, payload ) : null;

	public (ImageFormat Format, byte[] Pixels) Decode( UnityData game )
	{
		var pixels = payload.Size > 0 ? game.ReadFile( Source, payload.Offset, (int)payload.Size ) : inline.ToArray();
		if ( Width <= 0 || Height <= 0 || pixels.Length == 0 )
			throw new InvalidDataException( $"Texture {name} has no pixels." );

		return format switch
		{
			TextureFormat.Alpha8 => (ImageFormat.RGBA8888, Expand( pixels, 1, p => (255, 255, 255, p[0]) )),
			TextureFormat.R8 => (ImageFormat.RGBA8888, Expand( pixels, 1, p => (p[0], 0, 0, 255) )),
			TextureFormat.RGB24 => (ImageFormat.RGBA8888, Expand( pixels, 3, p => (p[0], p[1], p[2], 255) )),
			TextureFormat.ARGB32 => (ImageFormat.RGBA8888, Expand( pixels, 4, p => (p[1], p[2], p[3], p[0]) )),
			TextureFormat.RGB565 => (ImageFormat.RGBA8888, Expand( pixels, 2, p => Unpack565( p[0] | p[1] << 8 ) )),
			TextureFormat.RGBA32 => (ImageFormat.RGBA8888, pixels),
			TextureFormat.BGRA32 => (ImageFormat.BGRA8888, pixels),
			TextureFormat.RGBAHalf => (ImageFormat.RGBA16161616F, pixels),
			TextureFormat.DXT1 => (ImageFormat.DXT1, pixels),
			TextureFormat.DXT5 => (ImageFormat.DXT5, pixels),
			TextureFormat.DXT1Crunched => (ImageFormat.DXT1, Crunch.Decode( pixels )),
			TextureFormat.DXT5Crunched => (ImageFormat.DXT5, Crunch.Decode( pixels )),
			TextureFormat.BC4 => (ImageFormat.ATI1N, pixels),
			TextureFormat.BC5 => (ImageFormat.ATI2N, pixels),
			TextureFormat.BC6H => (ImageFormat.BC6H, pixels),
			TextureFormat.BC7 => (ImageFormat.BC7, pixels),
			_ => throw new NotSupportedException( $"Texture {name} has unsupported format {format}." )
		};
	}

	static (int, int, int, int) Unpack565( int color )
	{
		int r = color >> 11 & 31, g = color >> 5 & 63, b = color & 31;
		return (r << 3 | r >> 2, g << 2 | g >> 4, b << 3 | b >> 2, 255);
	}

	delegate (int R, int G, int B, int A) Unpack( ReadOnlySpan<byte> pixel );

	static byte[] Expand( byte[] source, int stride, Unpack unpack )
	{
		var pixels = new byte[source.Length / stride * 4];
		for ( int i = 0; i < pixels.Length / 4; i++ )
		{
			var (r, g, b, a) = unpack( source.AsSpan( i * stride, stride ) );
			pixels[i * 4] = (byte)r;
			pixels[i * 4 + 1] = (byte)g;
			pixels[i * 4 + 2] = (byte)b;
			pixels[i * 4 + 3] = (byte)a;
		}
		return pixels;
	}

	/// <summary>The size in bytes of one mip of one face.</summary>
	public int MipSize( int mip, ImageFormat format )
	{
		int width = Math.Max( Width >> mip, 1 ), height = Math.Max( Height >> mip, 1 );
		int blocks = (width + 3) / 4 * ((height + 3) / 4);
		return format switch
		{
			ImageFormat.DXT1 or ImageFormat.ATI1N => blocks * 8,
			ImageFormat.DXT5 or ImageFormat.ATI2N or ImageFormat.BC6H or ImageFormat.BC7 => blocks * 16,
			ImageFormat.RGBA16161616F => width * height * 8,
			_ => width * height * 4
		};
	}
}
