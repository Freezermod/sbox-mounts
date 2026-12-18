using System;

namespace Source1;

internal sealed partial class TextureLoader( string filename ) : ResourceLoader<SourceGameMount>
{
	protected override object Load()
	{
		var source = Host.GetSourceTexture( filename );
		var texture = source.CreateTexture( Path, 0 );
		if ( texture is null || !texture.IsValid || texture.IsError )
			throw new InvalidDataException( $"Texture '{filename}' could not be loaded." );
		return texture;
	}

	internal static Texture CreateTexture( VtfFile vtf, string filename, int? frame, VtfSheet sheet = null, bool linear = false )
	{
		var width = vtf.Header.Width;
		var height = vtf.Header.Height;
		var srcFormat = vtf.Header.HiResFormat;
		if ( width > short.MaxValue || height > short.MaxValue )
			throw new InvalidDataException( $"VTF dimensions exceed the texture builder limits: {filename}" );
		if ( vtf.ZSliceCount != 1 )
		{
			Log.Trace( $"Volume VTF textures are not supported: {filename}" );
			return default;
		}
		var isCube = vtf.FaceCount > 1;
		var frameCount = frame.HasValue ? 1 : vtf.FrameCount;
		if ( !frame.HasValue && isCube )
			throw new NotSupportedException( $"Animated cubemap VTF textures are not supported: {filename}" );
		if ( frameCount > short.MaxValue )
			throw new InvalidDataException( $"VTF frame count exceeds the texture builder limits: {filename}" );
		if ( isCube && width != height )
			throw new InvalidDataException( $"VTF cubemap faces must be square: {filename}" );

		using var pixels = ReadTextureData( vtf, frame, linear );
		if ( pixels.Format == ImageFormat.None )
		{
			Log.Trace( $"Unsupported texture format {srcFormat} for {filename}" );
			return default;
		}

		if ( frameCount > 1 )
		{
			return new TextureArrayBuilder()
				.WithName( filename )
				.WithFormat( pixels.Format )
				.WithSize( width, height )
				.WithCount( frameCount )
				.WithData( pixels.Data, pixels.Length )
				.WithMips( pixels.MipCount )
				.WithStaticUsage()
				.Finish();
		}

		if ( isCube )
		{
			return new TextureCubeBuilder()
				.WithName( filename )
				.WithFormat( pixels.Format )
				.WithSize( width, height )
				.WithData( pixels.Data, pixels.Length )
				.WithMips( pixels.MipCount )
				.WithStaticUsage()
				.Finish();
		}

		var builder = new Texture2DBuilder().WithName( filename );
		foreach ( var sequence in sheet?.Sequences ?? [] )
		{
			builder = builder.AddSequence( sequence.Frames.Select( frame => new Rect( frame.Min, frame.Max - frame.Min ) ).ToArray(), sequence.FrameRate, sequence.Loop );
		}

		return builder
			.WithFormat( pixels.Format )
			.WithSize( width, height )
			.WithData( pixels.Data, pixels.Length )
			.WithMips( pixels.MipCount )
			.WithStaticUsage()
			.Finish();
	}
}

internal sealed class PngTextureLoader( string fullPath ) : ResourceLoader<SourceGameMount>
{
	protected override object Load()
	{
		using var bitmap = Bitmap.CreateFromBytes( Host.GetFileBytes( fullPath ) );
		return Texture.Create( bitmap.Width, bitmap.Height ).WithName( Path ).WithData<Color32>( bitmap.GetPixels32() ).WithMips().Finish();
	}
}
