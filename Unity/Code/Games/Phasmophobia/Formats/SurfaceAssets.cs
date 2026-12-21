using System;
using System.Collections.Generic;
using NVector2 = System.Numerics.Vector2;
using NVector4 = System.Numerics.Vector4;

namespace UnityMount.Formats;

internal readonly record struct TextureBinding( ObjectRef Texture, NVector2 Scale, NVector2 Offset );

internal sealed class SurfaceAsset
{
	public string Name { get; private set; }
	public ObjectRef Shader { get; private set; }
	public int RenderQueue { get; private set; }
	public HashSet<string> DisabledPasses { get; } = new( StringComparer.Ordinal );
	public HashSet<string> Keywords { get; } = new( StringComparer.Ordinal );
	public Dictionary<string, TextureBinding> Textures { get; } = new( StringComparer.Ordinal );
	public Dictionary<string, float> Floats { get; } = new( StringComparer.Ordinal );
	public Dictionary<string, NVector4> Colors { get; } = new( StringComparer.Ordinal );
	public Dictionary<string, string> Tags { get; } = new( StringComparer.Ordinal );

	public static SurfaceAsset Read( Asset asset )
	{
		using var reader = asset.Open();
		var result = new SurfaceAsset();
		result.Name = reader.Text();
		result.Shader = reader.Reference();
		var valid = reader.Count( 4 );
		for ( var i = 0; i < valid; i++ ) result.Keywords.Add( reader.Text() );
		SkipStrings( reader ); // Invalid keywords
		reader.Skip( 8 ); // Lightmap flags, instancing and double-sided GI
		result.RenderQueue = reader.ReadInt32();
		var tags = reader.Count( 8 );
		for ( var i = 0; i < tags; i++ ) result.Tags[reader.Text()] = reader.Text();
		var disabled = reader.Count( 4 );
		for ( var i = 0; i < disabled; i++ ) result.DisabledPasses.Add( reader.Text() );
		var textures = reader.Count( 32 );
		for ( var i = 0; i < textures; i++ )
			result.Textures[reader.Text()] = new( reader.Reference(), reader.Vector2(), reader.Vector2() );

		var ints = reader.Count( 8 );
		for ( var i = 0; i < ints; i++ ) result.Floats[reader.Text()] = reader.ReadInt32();
		var floats = reader.Count( 8 );
		for ( var i = 0; i < floats; i++ ) result.Floats[reader.Text()] = reader.ReadSingle();
		var colors = reader.Count( 20 );
		for ( var i = 0; i < colors; i++ ) result.Colors[reader.Text()] = reader.Vector4();
		return result;
	}

	static void SkipStrings( UnityReader reader )
	{
		var count = reader.Count( 4 );
		for ( var i = 0; i < count; i++ ) reader.SkipBlob();
	}
}

internal sealed record TextureAsset( string Name, int Width, int Height, int Format, int MipCount, int Usage, bool Srgb, byte[] Data )
{
	internal static (int Width, int Height, int Format, int Mips) ReadDimensions( UnityReader reader )
	{
		var width = reader.ReadInt32();
		var height = reader.ReadInt32();
		reader.Skip( 8 ); // Complete image size and stripped mip count
		var format = reader.ReadInt32();
		var mips = reader.ReadInt32();
		return (width, height, format, mips);
	}

	public static TextureAsset Read( Asset asset, int slice = 0 ) =>
		Source( asset, slice )?.Load();

	internal static TextureSource Source( Asset asset, int slice = 0 )
	{
		using var reader = asset.Open();
		var name = reader.Text();
		reader.Skip( 4 ); // Optional alpha
		if ( asset.Entry.Class == UnityClass.Texture2DArray ) return ReadSlice( asset, reader, name, slice );
		if ( slice != 0 ) return null;
		var (width, height, format, mips) = ReadDimensions( reader );
		reader.Skip( 4 ); // Readable, preprocessed and mip limit flags
		reader.SkipBlob(); // Mipmap limit group name
		reader.Skip( 8 ); // Streaming mipmaps and priority
		var imageCount = reader.ReadInt32();
		var dimension = reader.ReadInt32();
		reader.Skip( 24 ); // Sampler settings
		var usage = reader.ReadInt32();
		var srgb = reader.ReadInt32() == 1;
		reader.SkipBlob(); // Platform-specific texture data
		if ( imageCount != (asset.Entry.Class == UnityClass.Cubemap ? 6 : 1) || dimension != 2 || width <= 0 || height <= 0 ) return null;

		return Payload( asset, reader, new( name, width, height, format, mips, usage, srgb, [] ), 0, 1 );
	}

	static TextureSource ReadSlice( Asset asset, UnityReader reader, string name, int slice )
	{
		var srgb = reader.ReadInt32() == 1;
		var format = reader.ReadInt32() switch
		{
			96 or 97 => 10, // BC1
			100 or 101 => 12, // BC3
			108 or 109 => 25, // BC7
			_ => 0
		};
		var width = reader.ReadInt32();
		var height = reader.ReadInt32();
		var layers = reader.ReadInt32();
		var mips = reader.ReadInt32();
		reader.Skip( 32 ); // Stripped mips, data size and texture settings
		var usage = reader.ReadInt32();
		reader.Skip( 4 ); // Readable, mip-limit flags and alignment
		reader.SkipBlob(); // Mipmap limit group name
		if ( format == 0 || slice < 0 || slice >= layers || width <= 0 || height <= 0 ) return null;

		return Payload( asset, reader, new( name, width, height, format, mips, usage, srgb, [] ), slice, layers );
	}

	static TextureSource Payload( Asset asset, UnityReader reader, TextureAsset header, int slice, int layers )
	{
		var inline = reader.Count( 1 );
		if ( inline > asset.Entry.Offset + asset.Entry.Size - reader.BaseStream.Position ) return null;
		var data = inline == 0 ? reader.StreamingData() : new StreamingData( reader.BaseStream.Position, inline, asset.File.Name );
		if ( data.Offset < 0 || data.Size <= 0 || data.Size % layers != 0 || data.Offset > long.MaxValue - data.Size ) return null;
		var size = data.Size / layers;
		return new( asset.File, header, data with { Offset = data.Offset + (long)size * slice, Size = size } );
	}
}

internal sealed record TextureSource( SerializedFile File, TextureAsset Header, StreamingData Payload )
{
	public TextureAsset Load() => Header with { Data = File.ReadStream( Payload ) };

	// Unity stores BC levels largest first, with independent 4x4 block rounding.
	// Keep only byte ranges. Worker requests must not retain a reader or pixels.
	public (int Offset, int Size)[] Levels()
	{
		var block = Header.Format switch { 10 or 26 => 8, 12 or 25 or 27 => 16, _ => 0 };
		if ( block == 0 || Header.MipCount is < 2 or > 16 || Header.Width > 32768 || Header.Height > 32768 ) return null;
		var levels = new (int, int)[Header.MipCount];
		var offset = 0;
		for ( var i = 0; i < levels.Length; i++ )
		{
			var width = Math.Max( 1, Header.Width >> i );
			var height = Math.Max( 1, Header.Height >> i );
			var size = ((width + 3) / 4) * ((height + 3) / 4) * block;
			if ( size > Payload.Size - offset || (width == 1 && height == 1 && i != levels.Length - 1) ) return null;
			levels[i] = (offset, size);
			offset += size;
		}
		return levels;
	}
}
