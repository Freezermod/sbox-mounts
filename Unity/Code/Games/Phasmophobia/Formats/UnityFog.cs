using System;
using System.IO;
using NVector4 = System.Numerics.Vector4;

namespace UnityMount.Formats;

internal static class UnityFog
{
	internal readonly record struct RenderSettings( bool Enabled, NVector4 Color, int Mode, float Density, float Start, float End );
	internal readonly record struct Profile( float Density, NVector4 Color, bool HasDistantFog,
		float DistantStart, float DistantDensity, NVector4 DistantColor );

	internal static Profile? ReadProfile( Workspace content, UnityScene scene, UnityScene.Behaviour volume )
	{
		using var fields = new UnityReader( new MemoryStream( volume.Data, writable: false ) );
		fields.Skip( 108 ); // Coverage mask settings and texture
		if ( content.Resolve( scene.File, fields.Reference(), UnityClass.MonoBehaviour ) is not { } asset ) return null;

		using var reader = asset.Open();
		reader.Skip( 16 ); // GameObject, enabled
		if ( content.ScriptName( asset.File, reader.Reference() ) != "VolumetricFogProfile" ) return null;
		reader.SkipBlob(); // Profile name
		if ( asset.Entry.Offset + asset.Entry.Size - reader.BaseStream.Position < 704 ) return null;
		reader.Skip( 92 ); // Raymarch and noise settings
		var density = reader.ReadSingle();
		reader.Skip( 64 ); // Volume shape, distance and terrain settings
		var color = reader.Vector4();
		reader.Skip( 488 ); // Depth and height gradients, lighting and shadow settings
		var distant = reader.ReadBoolean();
		reader.Align();
		reader.Skip( 4 ); // Show distant fog while editing
		var start = reader.ReadSingle();
		var distanceDensity = reader.ReadSingle();
		reader.Skip( 8 ); // Distant vertical falloff
		var distantColor = reader.Vector4();
		if ( !float.IsFinite( density ) || !float.IsFinite( start ) || !float.IsFinite( distanceDensity ) ||
			!float.IsFinite( color.LengthSquared() ) || !float.IsFinite( distantColor.LengthSquared() ) ) return null;
		return new( density, color, distant, start, distanceDensity, distantColor );
	}
}
