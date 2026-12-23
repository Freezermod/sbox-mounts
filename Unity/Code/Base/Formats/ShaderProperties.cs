using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NVector4 = System.Numerics.Vector4;

namespace Unity;

internal interface IShaderBindings<TColor, TTexture>
{
	Dictionary<string, float> Floats { get; }
	Dictionary<string, TColor> Colors { get; }
	Dictionary<string, TTexture> Textures { get; }
}

/// <summary>The m_PropInfo prefix of a serialized Unity shader. Platform programs can be many MB and are never needed here.</summary>
internal sealed class ShaderProperties
{
	enum Kind { Color, Vector, Float, Range, Texture, Integer }
	readonly Dictionary<string, (Kind Type, NVector4 Default)> properties = new( StringComparer.Ordinal );

	public static ShaderProperties Read( BinaryReader reader, int size )
	{
		var stream = reader.BaseStream;
		var start = stream.Position;
		if ( size < 8 || size > stream.Length - start ) throw new InvalidDataException( "Invalid shader size." );
		var end = start + size;

		int Count( int stride )
		{
			if ( end - stream.Position < 4 ) throw new EndOfStreamException();
			var count = reader.ReadInt32();
			if ( count < 0 || (long)count * stride > end - stream.Position )
				throw new InvalidDataException( "Invalid shader property length." );
			return count;
		}

		void SkipString()
		{
			var length = Count( 1 );
			var aligned = (length + 3L) & ~3L;
			if ( aligned > end - stream.Position ) throw new EndOfStreamException();
			stream.Position += aligned;
		}

		SkipString(); // Name
		var result = new ShaderProperties();
		var count = Count( 44 );
		if ( count is <= 0 or > 4096 ) throw new InvalidDataException( "Unsupported Unity shader declaration table." );
		for ( var i = 0; i < count; i++ )
		{
			var length = Count( 1 );
			if ( length is <= 0 or > 4096 ) throw new InvalidDataException( "Invalid Unity property name." );
			var name = Encoding.UTF8.GetString( reader.ReadBytes( length ) );
			stream.Position += -length & 3;
			SkipString(); // Display name
			for ( var j = Count( 4 ); j > 0; j-- ) SkipString();
			if ( end - stream.Position < 32 ) throw new EndOfStreamException();
			var type = (Kind)reader.ReadInt32();
			reader.ReadInt32(); // Flags
			var value = new NVector4( reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle() );
			SkipString(); // Built-in texture name
			if ( end - stream.Position < 4 || (uint)type > (uint)Kind.Integer )
				throw new InvalidDataException( "Unexpected Unity shader property layout." );
			reader.ReadInt32(); // Texture dimension
			result.properties[name] = (type, value);
		}
		return result;
	}

	// Resolve into fresh bindings. Material scripts may still need the original,
	// including stale properties from another shader and explicit zero overrides.
	public void Resolve<TColor, TTexture>( IShaderBindings<TColor, TTexture> source,
		IShaderBindings<TColor, TTexture> target, Func<NVector4, TColor> color )
	{
		foreach ( var (name, property) in properties )
		{
			switch ( property.Type )
			{
				case Kind.Color or Kind.Vector:
					target.Colors[name] = source.Colors.TryGetValue( name, out var saved ) ? saved : color( property.Default );
					break;
				case Kind.Texture:
					if ( source.Textures.TryGetValue( name, out var binding ) ) target.Textures[name] = binding;
					break;
				default:
					target.Floats[name] = source.Floats.GetValueOrDefault( name, property.Default.X );
					break;
			}
		}
	}
}
