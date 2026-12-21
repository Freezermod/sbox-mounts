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

	public static TextureAsset Read( Asset asset, int slice = 0 )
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

		var data = reader.Blob();
		if ( data.Length == 0 )
		{
			var stream = reader.StreamingData();
			if ( stream.Size == 0 ) return null;
			data = asset.File.ReadStream( stream );
		}
		return new( name, width, height, format, mips, usage, srgb, data );
	}

	static TextureAsset ReadSlice( Asset asset, UnityReader reader, string name, int slice )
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

		var inline = reader.Count( 1 );
		byte[] data;
		if ( inline > 0 )
		{
			if ( inline % layers != 0 ) return null;
			var size = inline / layers;
			reader.Skip( size * slice );
			data = reader.Bytes( size );
		}
		else
		{
			var stream = reader.StreamingData();
			if ( stream.Size == 0 || stream.Size % layers != 0 ) return null;
			var size = stream.Size / layers;
			data = asset.File.ReadStream( stream with { Offset = stream.Offset + (long)size * slice, Size = size } );
		}
		return new( name, width, height, format, mips, usage, srgb, data );
	}
}
