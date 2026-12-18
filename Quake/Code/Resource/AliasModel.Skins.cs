namespace Quake;

partial class AliasModel
{
	private static int SkinFrames( BinaryReader reader, long end )
	{
		if ( end - reader.BaseStream.Position < 4 ) throw new InvalidDataException( "Truncated Quake skin header" );
		if ( reader.ReadInt32() == 0 ) return 1;
		if ( end - reader.BaseStream.Position < 4 ) throw new InvalidDataException( "Truncated Quake skin group" );
		int count = reader.ReadInt32();
		if ( count <= 0 || 4L * count > end - reader.BaseStream.Position ) throw new InvalidDataException( "Invalid Quake skin group" );
		reader.BaseStream.Position += 4L * count;
		return count;
	}

	private static void SkipSkin( BinaryReader reader, int pixels, long end )
	{
		int frames = SkinFrames( reader, end );
		reader.BaseStream.Position += (long)frames * pixels;
	}

	private sealed class SkinMaterial( int skin, bool translucent = false ) : ResourceLoader<GameMount>
	{
		protected override object Load()
		{
			var texture = Texture.Load( translucent ? $"{Parent.Path}/translucent.vtex" : $"{Parent.Path}/{skin}.vtex" );
			var material = Material.Create( Path, translucent ? "shaders/standard.shader" : "simple_color" );
			if ( translucent ) material.SetFeature( "F_TRANSLUCENT", 1 );
			material.Attributes.Set( "NeedsLightProbe", true );
			material.Attributes.Set( "UsesBakedLightingFromProbe", true );
			if ( texture is not { IsError: false } || !material.Set( "g_tColor", texture ) )
				throw new InvalidDataException( $"Could not bind the Quake skin texture for {Path}" );
			return material;
		}
	}

	private sealed class SkinTexture( string game, string file, int skin, bool translucent = false ) : ResourceLoader<GameMount>
	{
		protected override object Load()
		{
			var (width, height, pixels) = Host.ReadFile( game, file, ReadPixels );
			var palette = Host.PaletteColors( game );
			if ( pixels is null || palette is null ) throw new InvalidDataException( $"Incomplete skin or palette for {Path}" );
			PadSkin( pixels, width );
			return Texture.Create( width, height ).WithName( Path )
				.WithPixelSource( dest => TextureLoader.WriteRgba( pixels, palette, dest, fullbrightMask: !translucent ) ).WithMips().Finish();
		}

		private (int Width, int Height, byte[] Pixels) ReadPixels( Stream stream, long length )
		{
			long start = stream.Position, end = start + length;
			if ( length < 84 ) throw new InvalidDataException( $"Truncated Quake model {Path}" );
			using var reader = new BinaryReader( stream, System.Text.Encoding.UTF8, leaveOpen: true );
			stream.Position = start + 48;
			int skins = reader.ReadInt32(), width = reader.ReadInt32(), height = reader.ReadInt32();
			if ( skin >= skins || width <= 0 || height <= 0 ) throw new InvalidDataException( $"Invalid Quake skin {Path}" );
			int size = checked(width * height);
			stream.Position = start + 84;
			for ( int i = 0; i < skin; i++ ) SkipSkin( reader, size, end );
			SkinFrames( reader, end );
			if ( size > end - stream.Position ) throw new InvalidDataException( $"Truncated Quake skin {Path}" );
			var pixels = new byte[size];
			stream.ReadExactly( pixels );
			return (width, height, pixels);
		}
	}

	// Alias skins use the top-left texel as padding. Extend painted edges into that
	// connected region before filtering or the padding color bleeds through at UV seams.
	private static void PadSkin( byte[] skin, int width )
	{
		byte background = skin[0];
		var padding = new bool[skin.Length];
		var queue = new Queue<int>();
		var edges = new Queue<int>();
		padding[0] = true;
		queue.Enqueue( 0 );
		while ( queue.TryDequeue( out int i ) )
			Visit( i, true );
		while ( edges.TryDequeue( out int i ) )
			Visit( i, false );

		void Visit( int i, bool findBorder )
		{
			if ( i % width != 0 ) Neighbor( i - 1 );
			if ( i % width != width - 1 ) Neighbor( i + 1 );
			if ( i >= width ) Neighbor( i - width );
			if ( i < skin.Length - width ) Neighbor( i + width );

			void Neighbor( int n )
			{
				if ( findBorder )
				{
					if ( padding[n] ) return;
					if ( skin[n] == background )
					{
						padding[n] = true;
						queue.Enqueue( n );
					}
					else if ( skin[i] == background )
					{
						skin[i] = skin[n];
						edges.Enqueue( i );
					}
				}
				else if ( padding[n] && skin[n] == background )
				{
					skin[n] = skin[i];
					edges.Enqueue( n );
				}
			}
		}
	}
}
