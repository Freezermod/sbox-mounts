namespace Unity;

internal readonly record struct FileRange( long Offset, long Size )
{
	public bool Fits( long length ) => Offset >= 0 && Size >= 0 && Size <= length && Offset <= length - Size;

	public void Validate( long length, string path )
	{
		if ( !Fits( length ) ) throw new InvalidDataException( $"Invalid range in {path}." );
	}

	public void Read( Stream stream, Span<byte> destination, string path )
	{
		if ( destination.Length != Size ) throw new InvalidDataException( $"Invalid read size in {path}." );
		Validate( stream.Length, path );
		if ( stream.Position != Offset ) stream.Position = Offset;
		stream.ReadExactly( destination );
	}
}
