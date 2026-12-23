using Unity;

namespace UnityMount.Formats;

internal static class SurfaceProperties
{
	public static ShaderProperties Read( Asset shader )
	{
		using var reader = shader.Open();
		return ShaderProperties.Read( reader, shader.Entry.Size );
	}

	public static SurfaceAsset Resolve( this ShaderProperties properties, SurfaceAsset source )
	{
		var result = new SurfaceAsset();
		result.Keywords.UnionWith( source.Keywords );
		properties.Resolve( source, result, value => value );
		return result;
	}
}
