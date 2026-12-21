using System;
using System.Collections.Generic;
using System.IO;
using NVector4 = System.Numerics.Vector4;

namespace UnityMount.Formats;

// Unity 6000.0 SerializedShader.m_PropInfo. Read only the declaration table,
// without loading the platform programs following the subshaders.
internal sealed class ShaderProperties
{
	readonly Dictionary<string, (int Type, NVector4 Default)> properties = new( StringComparer.Ordinal );

	public static ShaderProperties Read( Asset shader )
	{
		using var reader = shader.Open();
		reader.SkipBlob();
		var result = new ShaderProperties();
		var count = reader.Count( 44 );
		for ( var i = 0; i < count; i++ )
		{
			var name = reader.Text();
			reader.SkipBlob(); // Display name
			var attributes = reader.Count( 4 );
			for ( var j = 0; j < attributes; j++ ) reader.SkipBlob();
			var type = reader.ReadInt32();
			reader.Skip( 4 ); // Flags
			var value = reader.Vector4();
			reader.SkipBlob(); // Built-in texture name
			reader.Skip( 4 ); // Texture dimension
			if ( reader.BaseStream.Position > shader.Entry.Offset + shader.Entry.Size || type is < 0 or > 5 )
				throw new InvalidDataException( "Unexpected Unity shader property layout." );
			result.properties[name] = (type, value);
		}
		return result;
	}

	// Saved properties can outlive a shader change. Keep the source asset intact
	// for gameplay scripts and bind only inputs used by this shader.
	public SurfaceAsset Resolve( SurfaceAsset source )
	{
		var result = new SurfaceAsset();
		result.Keywords.UnionWith( source.Keywords );
		foreach ( var (name, property) in properties )
		{
			switch ( property.Type )
			{
				case 0 or 1: // Color, vector
					result.Colors[name] = source.Colors.GetValueOrDefault( name, property.Default );
					break;
				case 4: // Texture
					if ( source.Textures.TryGetValue( name, out var binding ) )
						result.Textures[name] = binding;
					break;
				default: // Float, range, integer
					result.Floats[name] = source.Floats.GetValueOrDefault( name, property.Default.X );
					break;
			}
		}
		return result;
	}
}
