namespace Unity;

/// <summary>The player's loose files and the files inside its bundles share one reference table.</summary>
internal sealed class UnityData( BaseFileSystem root ) : IDisposable
{
	readonly Dictionary<string, SerializedFile> files = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<string, Stream> streams = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<string, (AssetBundle Bundle, AssetBundle.Entry Entry)> packed = new( StringComparer.OrdinalIgnoreCase );
	volatile bool disposed;

	/// <summary>Layers that collide with any of the named layers in the player's physics settings.</summary>
	public uint CollisionMask( params string[] layers )
	{
		var managers = File( "globalgamemanagers" );
		var tags = managers.All( ClassId.TagManager ).First().Open();
		tags.SkipStrings();
		var names = tags.Array( tags.String );
		var physics = managers.All( ClassId.PhysicsManager ).First().Open();
		physics.Skip( 60 ); // gravity, default material, solver and simulation settings
		var masks = physics.Array( physics.UInt32 );
		if ( names.Length != 32 || masks.Length != names.Length ) throw new InvalidDataException( "Invalid Unity collision matrix." );

		uint result = 0;
		for ( int i = 0; i < names.Length; i++ )
			if ( layers.Contains( names[i] ) ) result |= masks[i];
		return result;
	}

	public IEnumerable<string> AddBundle( BaseFileSystem storage, string path )
	{
		var source = storage.OpenRead( path );
		streams.Add( path, source );
		var bundle = new AssetBundle( source );
		foreach ( var entry in bundle.Files )
			packed.Add( entry.Name, (bundle, entry) );
		return bundle.Files.Where( entry => entry.Serialized ).Select( entry => entry.Name );
	}

	public SerializedFile File( string path )
	{
		if ( path.StartsWith( "archive:/", StringComparison.OrdinalIgnoreCase ) ) path = Path.GetFileName( path );
		if ( path.StartsWith( "Library/", StringComparison.OrdinalIgnoreCase ) ) path = $"Resources/{path[8..]}";
		lock ( files )
		{
			if ( files.TryGetValue( path, out var file ) ) return file;
			return files[path] = packed.ContainsKey( path ) || root.FileExists( path ) ? new( this, path ) : null;
		}
	}

	Stream Open( string path )
	{
		lock ( streams )
		{
			ObjectDisposedException.ThrowIf( disposed, this );
			if ( !streams.TryGetValue( path, out var stream ) )
				streams.Add( path, stream = root.OpenRead( path ) );
			return stream;
		}
	}

	public long Length( string path )
	{
		ObjectDisposedException.ThrowIf( disposed, this );
		return packed.TryGetValue( path, out var file ) ? file.Entry.Size : Open( path ).Length;
	}

	public byte[] Read( string resource, long offset, int size ) => ReadFile( Path.GetFileName( resource ), offset, size );

	public byte[] ReadFile( string path, long offset, int size )
	{
		new FileRange( offset, size ).Validate( Length( path ), path );
		var data = new byte[size];
		ReadValidatedFile( path, offset, data );
		return data;
	}

	public void ReadFile( string path, long offset, Span<byte> destination )
	{
		new FileRange( offset, destination.Length ).Validate( Length( path ), path );
		ReadValidatedFile( path, offset, destination );
	}

	void ReadValidatedFile( string path, long offset, Span<byte> destination )
	{
		if ( packed.TryGetValue( path, out var file ) )
			file.Bundle.Read( file.Entry.Offset + offset, destination );
		else
		{
			var stream = Open( path );
			lock ( stream )
			{
				stream.Position = offset;
				stream.ReadExactly( destination );
			}
		}
	}

	public void Dispose()
	{
		lock ( streams )
		{
			if ( disposed ) return;
			disposed = true;
			foreach ( var stream in streams.Values )
				lock ( stream ) stream.Dispose();
			streams.Clear();
		}
	}
}
