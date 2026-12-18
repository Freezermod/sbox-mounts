using System.IO;
using Sandbox;
using Sandbox.Mounting;
using UnrealEngine2.Formats;

namespace UnrealEngine2.Base;

public abstract partial class GameMount
{
	sealed class BitmapFile( string file ) : ResourceLoader<GameMount>
	{
		protected override object Load()
		{
			using var stream = Host.files.OpenRead( file );
			var data = new byte[checked((int)stream.Length)];
			stream.ReadExactly( data );
			using var bitmap = Bitmap.CreateFromBytes( data );
			return bitmap?.ToTexture();
		}
	}

	static ImageFormat PixelFormat( TextureFormat format ) => format switch
	{
		TextureFormat.Dxt1 => ImageFormat.DXT1,
		TextureFormat.Dxt3 => ImageFormat.DXT3,
		TextureFormat.Dxt5 => ImageFormat.DXT5,
		TextureFormat.P8 => ImageFormat.RGBA8888,
		TextureFormat.Rgba8 => ImageFormat.BGRA8888,
		TextureFormat.G16 => ImageFormat.R16,
		_ => throw new InvalidDataException( $"Unsupported texture format {format}." )
	};

	void ReadImportedPalette( UnrealPackage package, int index, System.Span<byte> colors )
	{
		string name = package.ObjectPath( index, null );
		if ( !TryResolve( palettes, package, name, out var palette ) ) throw new InvalidDataException( $"Missing imported palette {name}." );
		using var stream = files.OpenRead( palette.File );
		using var reader = new BinaryReader( stream );
		UnrealTexture.ReadPalette( reader, palette.Package, palette.Export, colors );
	}

	sealed class BitmapTexture( string file, UnrealPackage package, UnrealPackage.Export export, bool cube = false ) : ResourceLoader<GameMount>
	{
		protected override ResourceLoader ResolveChild( string name, out ResourceType type )
		{
			type = ResourceType.Material;
			return !cube && name.Equals( "vertexlit.vmat", System.StringComparison.OrdinalIgnoreCase ) ? new PlacedMaterial() : null;
		}

		public UnrealTexture Read( bool topLevelOnly = false, bool headerOnly = false )
		{
			using var stream = Host.files.OpenRead( file );
			return cube ? UnrealTexture.ReadCube( stream, package, export, ReadImportedFace, Host.ReadImportedPalette ) : UnrealTexture.Read( stream, package, export, topLevelOnly, Host.ReadImportedPalette, headerOnly );
		}

		UnrealTexture ReadImportedFace( int index )
		{
			var uri = Host.BitmapUri( package, index, System.IO.Path.GetFileNameWithoutExtension( file ) );
			return (Host.GetByPath( uri ) as BitmapTexture)?.Read();
		}

		protected override object Load() => Build( Path );

		public Texture Build( string path )
		{
			var texture = Read( headerOnly: !cube );
			var format = PixelFormat( texture.Format );
			if ( cube )
				return Texture.CreateCube( texture.Width, texture.Height, format ).WithName( path )
					.WithMips( texture.Levels ).WithData( texture.Pixels ).WithStaticUsage().Finish();
			var files = Host.files;
			var filename = file;
			return Texture.Create( texture.Width, texture.Height, format ).WithName( path )
				.WithMipSource( texture.Levels, request =>
				{
					using var stream = files.OpenRead( filename );
					texture.ReadMips( stream, request );
				} ).Finish();
		}
	}

	internal sealed class SheetTexture( string bitmap, int columns, int rows ) : ResourceLoader<GameMount>
	{
		protected override object Load()
		{
			if ( Host.GetByPath( $"mount://{Host.Ident}/{bitmap}" ) is not BitmapTexture source ) return null;
			var image = source.Read();
			var frames = new Rect[checked(columns * rows)];
			for ( int i = 0; i < frames.Length; i++ )
				frames[i] = new( (i % columns) / (float)columns, (i / columns) / (float)rows, 1f / columns, 1f / rows );
			return new Texture2DBuilder().WithName( Path ).WithSize( image.Width, image.Height ).WithFormat( PixelFormat( image.Format ) )
				.WithMips( image.Levels ).WithData( image.Pixels ).WithStaticUsage().AddSequence( frames, frames.Length, false ).Finish();
		}
	}
}
