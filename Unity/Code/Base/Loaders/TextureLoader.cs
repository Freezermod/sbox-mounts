namespace Unity;

internal sealed class TextureLoader( ObjectRef asset ) : ResourceLoader<GameMount>
{
	protected override object Load()
	{
		var data = new TextureData( Host.Data, asset );
		var pixels = SmallestFirst( data );
		return data.Faces == 6
			? Texture.CreateCube( data.Width, data.Height, data.Format ).WithName( Path ).WithMips( data.Mips ).WithStaticUsage().WithData( pixels ).Finish()
			: Texture.Create( data.Width, data.Height, data.Format ).WithName( Path ).WithMips( data.Mips ).WithStaticUsage().WithData( pixels ).Finish();
	}

	/// <summary>Unity stores the mips of each face in turn, from large to small. s&amp;box wants every face of a mip together, from small to large.</summary>
	static byte[] SmallestFirst( TextureData data )
	{
		if ( data.Mips == 1 ) return data.Pixels;
		int face = data.Pixels.Length / data.Faces;
		var result = new byte[face * data.Faces];
		int position = 0, offset = face;
		for ( int mip = data.Mips - 1; mip >= 0; mip-- )
		{
			int size = data.MipSize( mip );
			offset -= size;
			for ( int i = 0; i < data.Faces; i++, position += size )
				data.Pixels.AsSpan( i * face + offset, size ).CopyTo( result.AsSpan( position ) );
		}
		return result;
	}
}
