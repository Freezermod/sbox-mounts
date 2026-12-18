using System.Buffers.Binary;
using System.Text;

namespace Unity;

/// <summary>Prefer the fields shipped in a bundle. Player builds can strip the trees, leaving just the editor version.</summary>
internal sealed class Layout
{
	readonly int major;
	readonly int minor;
	readonly Dictionary<ClassId, HashSet<string>> fields = [];

	public Layout( string version )
	{
		var parts = version.Split( '.' );
		if ( parts.Length < 2 || !int.TryParse( parts[0], out major ) || !int.TryParse( parts[1], out minor ) )
			throw new InvalidDataException( $"Invalid Unity version '{version}'." );
	}

	public void ReadTree( ClassId type, ObjectReader reader )
	{
		int count = reader.Count( 32 );
		int length = reader.Int32();
		var nodes = reader.Take( count * 32 );
		var strings = reader.Take( length );
		if ( type is not (ClassId.Texture2D or ClassId.Cubemap or ClassId.Mesh or ClassId.MeshRenderer
			or ClassId.SkinnedMeshRenderer or ClassId.Rigidbody) && !ColliderData.Is( type ) ) return;

		// Format 22 nodes are 32 bytes. Only top-level, type-specific names are needed here.
		var names = fields[type] = [];
		for ( int i = 0; i < count; i++ )
		{
			var node = nodes[(i * 32)..];
			if ( node[2] != 1 ) continue;
			int offset = BinaryPrimitives.ReadInt32LittleEndian( node[8..] );
			if ( offset < 0 ) continue; // Unity's common string table
			int end = offset < strings.Length ? strings[offset..].IndexOf( (byte)0 ) : -1;
			if ( end < 0 ) throw new InvalidDataException( "Invalid Unity type tree string." );
			names.Add( Encoding.UTF8.GetString( strings.Slice( offset, end ) ) );
		}
	}

	bool AtLeast( int year, int update = 0 ) => major > year || major == year && minor >= update;

	bool Has( ClassId type, string field, bool fallback ) =>
		fields.TryGetValue( type, out var names ) ? names.Contains( field ) : fallback;

	public int TextureFlags( ClassId type ) => Has( type, "m_DownscaleFallback", !AtLeast( 6000, 3 ) ) ? 8 : 4;
	public bool HasMipGroup( ClassId type ) => Has( type, "m_MipmapLimitGroupName", AtLeast( 2022, 2 ) );
	public bool HasCookingOptions => Has( ClassId.Mesh, "m_CookingOptions", AtLeast( 2022, 1 ) );
	public bool HasLayerOverrides( ClassId type ) => Has( type, "m_IncludeLayers", AtLeast( 2022, 2 ) );
	public bool HasMaskInteraction => Has( ClassId.SkinnedMeshRenderer, "m_MaskInteraction", AtLeast( 6000 ) );
	public int RendererFlags( ClassId type )
	{
		if ( Has( type, "m_ForceMeshLod", AtLeast( 6000, 2 ) ) ) return 24;
		return Has( type, "m_SmallMeshCulling", AtLeast( 6000 ) ) ? 16 : 12;
	}
}
