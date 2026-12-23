namespace Unity;

internal sealed class TextureLoader( ObjectRef asset, int streamLimit = 0 ) : ResourceLoader<GameMount>
{
	protected override object Load()
	{
		var data = new TextureData( asset );
		if ( streamLimit > 0 && asset.Class == ClassId.Texture2D && data.MipSource() is { } mips )
		{
			try
			{
				if ( mips.CreateTexture( Path, streamLimit, data.Source, Host.Data ) is { IsError: false } streamed )
					return streamed;
			}
			catch ( IOException )
			{
				// Try the static upload if the runtime source cannot supply its initial mips.
			}
		}

		var (format, decoded) = data.Decode( Host.Data );
		var pixels = SmallestFirst( data, format, decoded );
		return data.Faces == 6
			? Texture.CreateCube( data.Width, data.Height, format ).WithName( Path ).WithMips( data.Mips ).WithStaticUsage().WithData( pixels ).Finish()
			: Texture.Create( data.Width, data.Height, format ).WithName( Path ).WithMips( data.Mips ).WithStaticUsage().WithData( pixels ).Finish();
	}

	/// <summary>Unity stores the mips of each face in turn, from large to small. s&amp;box wants every face of a mip together, from small to large.</summary>
	static byte[] SmallestFirst( TextureData data, ImageFormat format, byte[] pixels )
	{
		if ( data.Mips == 1 ) return pixels;
		int face = pixels.Length / data.Faces;
		var result = new byte[face * data.Faces];
		int position = 0, offset = face;
		for ( int mip = data.Mips - 1; mip >= 0; mip-- )
		{
			int size = data.MipSize( mip, format );
			offset -= size;
			for ( int i = 0; i < data.Faces; i++, position += size )
				pixels.AsSpan( i * face + offset, size ).CopyTo( result.AsSpan( position ) );
		}
		return result;
	}
}
