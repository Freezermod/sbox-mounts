using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NVector3 = System.Numerics.Vector3;

namespace UnityMount.Formats;

// Unity 6000.0 APV. Retain the adaptive grid instead of expanding a whole map
// at the smallest probe spacing. RGB stores L0, alpha links to finer bricks.
internal sealed class ProbeVolume
{
	public const int Width = 128;
	public int Depth { get; private set; }
	public byte[] Pixels { get; private set; }
	public NVector3 FirstCell { get; private set; }
	public float CellSize { get; private set; }

	public uint FirstLayer { get; private set; }
	public uint SecondLayer { get; private set; }

	readonly record struct Chunk( long L0, long Green, long Blue, long Masks );
	readonly record struct Location( Chunk Chunk, int Column );

	record StreamAsset( string Path, Dictionary<int, (int Offset, int Count)> Cells );
	readonly record struct Brick( int X, int Y, int Z, int Level )
	{
		public Brick Parent => new( FloorThird( X ), FloorThird( Y ), FloorThird( Z ), Level + 1 );
		static int FloorThird( int x ) => (int)Math.Floor( x / 3d );
	}

	public static ProbeVolume Read( Workspace content, int level, Func<string, Stream> open )
	{
		var scenes = content.Scenes().ToArray();
		var scene = scenes.First( s => s.Index == level ).Path;
		var additive = Path.ChangeExtension( scene, null ) + " None.unity";
		foreach ( var candidate in scenes.Where( s => s.Path == additive || s.Index == level ).OrderByDescending( s => s.Path == additive ) )
		{
			var file = content.GetFile( $"level{candidate.Index}" );
			using var reader = file.Open();
			foreach ( var entry in file.Objects.Values )
			{
				if ( entry.Class != UnityClass.MonoBehaviour || entry.Size != 120 ) continue;
				reader.At( entry );
				reader.Skip( 16 );
				if ( content.ScriptName( file, reader.Reference() ) != "ProbeVolumePerSceneData" ) continue;
				reader.SkipBlob();
				if ( content.Resolve( file, reader.Reference(), UnityClass.MonoBehaviour ) is not { } set ) continue;
				using var data = set.Open();
				data.Skip( 16 );
				if ( content.ScriptName( set.File, data.Reference() ) != "ProbeVolumeBakingSet" ||
					set.Entry.Size is < 600 or > 8_000_000 ) continue;
				return Decode( data.Bytes( (int)set.Entry.Size - 28 ), open );
			}
		}
		return null;
	}

	static ProbeVolume Decode( byte[] data, Func<string, Stream> open )
	{
		using var reader = new UnityReader( new MemoryStream( data, false ) );
		// The desktop bake has two named rendering layers after its settings.
		reader.BaseStream.Position = data.Length - 80;
		var top = reader.ReadInt32();
		var spacing = reader.ReadSingle();
		if ( top is < 0 or > 5 || !(spacing >= 0.1f && spacing <= 10) ) return null;
		reader.BaseStream.Position = data.Length - 36;
		if ( reader.ReadInt32() != 2 ) return null;
		var firstLayer = reader.ReadUInt32();
		reader.SkipBlob();
		var secondLayer = reader.ReadUInt32();
		reader.SkipBlob();
		if ( reader.BaseStream.Position != data.Length ) return null;
		StreamAsset bricks = null, lighting = null, shared = null;
		// Locate the aligned StreamableAsset records after the variable-sized
		// cell descriptors. Only accept the two GUIDs of a local APV stream.
		for ( var i = 0; i <= data.Length - 104; i += 4 )
		{
			if ( data[i] != 90 || !data.AsSpan( i + 4 ).StartsWith( "APVStreamingAssets"u8 ) ) continue;
			reader.BaseStream.Position = i;
			if ( reader.ReadInt32() != 90 ) continue;
			var path = System.Text.Encoding.UTF8.GetString( reader.Bytes( 90 ) ).Replace( '\\', '/' );
			if ( path[18] != '/' || path[51] != '/' || !path.EndsWith( ".bytes", StringComparison.Ordinal ) ||
				!Guid.TryParseExact( path.Substring( 19, 32 ), "N", out _ ) ||
				!Guid.TryParseExact( path.Substring( 52, 32 ), "N", out _ ) ) continue;
			reader.Align();
			var stride = reader.ReadInt32();
			if ( stride != 16 && stride != 131072 && stride != 98304 ) continue;
			var keys = new int[reader.Count( 12 )];
			for ( var k = 0; k < keys.Length; k++ ) keys[k] = reader.ReadInt32();
			if ( reader.Count( 8 ) != keys.Length ) return null;
			var asset = new StreamAsset( path, [] );
			foreach ( var key in keys )
				if ( !asset.Cells.TryAdd( key, (reader.ReadInt32(), reader.ReadInt32()) ) ) return null;
			if ( stride == 16 ) bricks = asset;
			else if ( stride == 98304 ) shared = asset;
			else lighting ??= asset;
		}
		if ( bricks is null || lighting is null ) return null;
		using var stream = open( bricks.Path );
		if ( stream is null ) return null;
		using var index = new BinaryReader( stream );
		using var samples = open( lighting.Path );
		if ( samples is null ) return null;
		using var masks = shared is null ? null : open( shared.Path );
		var volume = new ProbeVolume
		{
			CellSize = spacing * 3 * MathF.Pow( 3, top ),
			FirstLayer = firstLayer,
			SecondLayer = secondLayer
		};
		var offsets = new Dictionary<Brick, Location>();
		foreach ( var (key, cell) in bricks.Cells )
		{
			if ( !lighting.Cells.TryGetValue( key, out var light ) || light.Offset % 131072 != 0 || cell.Count is < 1 or > 16384 ||
				light.Count != (cell.Count + 127) / 128 || cell.Offset < 0 || light.Offset < 0 ||
				cell.Offset + cell.Count * 16L > index.BaseStream.Length ||
				light.Offset + light.Count * 131072L > samples.Length ) return null;
			long validity = -1;
			if ( masks is not null && shared.Cells.TryGetValue( key, out var range ) &&
				range.Count == light.Count && range.Offset >= 0 && range.Offset + range.Count * 98304L <= masks.Length )
				validity = range.Offset;
			index.BaseStream.Position = cell.Offset;
			for ( var n = 0; n < cell.Count; n++ )
			{
				int x = index.ReadInt32(), y = index.ReadInt32(), z = index.ReadInt32(), h = index.ReadInt32();
				if ( h < 0 || h > top ) return null;
				var scale = (int)MathF.Pow( 3, h );
				var brick = new Brick( x / scale, y / scale, z / scale, h );
				// Each chunk lays 128 bricks side by side in a 512 x 4 x 4 slab.
				// Within a cell all L0 chunks precede all green chunks, then blue.
				var chunk = n / 128;
				var green = light.Offset + light.Count * 65536L + chunk * 32768L;
				var block = new Chunk( light.Offset + chunk * 65536L, green, green + light.Count * 32768L,
					validity < 0 ? -1 : validity + chunk * 32768L );
				offsets[brick] = new( block, n % 128 * 4 );
				while ( brick.Level < top ) offsets.TryAdd( brick = brick.Parent, default );
				if ( offsets.Count >= 16384 ) return null;
			}
		}
		if ( offsets.Count == 0 ) return null;
		volume.Pack( offsets, samples, masks, top );
		return volume;
	}

	void Pack( Dictionary<Brick, Location> offsets, Stream samples, Stream masks, int top )
	{
		var roots = offsets.Keys.Where( b => b.Level == top ).ToArray();
		FirstCell = new( roots.Min( b => b.X ), roots.Min( b => b.Y ), roots.Min( b => b.Z ) );
		Depth = (offsets.Count / 1024 + 1) * 4 * 4;
		Pixels = new byte[Width * Width * Depth * 8];
		var ids = offsets.Keys.Select( (b, i) => (b, i) ).ToDictionary( p => p.b, p => p.i + 1 );
		static int Address( int id, int x, int y, int z ) =>
			8 * (4 * (id % 32) + x + Width * (4 * (id / 32 % 32) + y + Width * (4 * (id / 1024) + z)));
		var slabSize = Pixels.Length / 4;
		var l0 = new byte[65536];
		var green = new byte[32768];
		var blue = new byte[32768];
		var validity = new byte[32768];
		var loaded = default( Chunk );
		static void Read( Stream stream, long position, byte[] buffer )
		{
			stream.Position = position;
			stream.ReadExactly( buffer );
		}
		void Write( int address, float value ) =>
			BinaryPrimitives.WriteHalfLittleEndian( Pixels.AsSpan( address ), (Half)value );

		foreach ( var (b, offset) in offsets )
		{
			var id = ids[b];
			var root = b.Level == top;
			var parent = b.Parent;
			var x = b.X - (root ? (int)FirstCell.X : 3 * parent.X);
			var y = b.Y - (root ? (int)FirstCell.Y : 3 * parent.Y);
			var z = b.Z - (root ? (int)FirstCell.Z : 3 * parent.Z);
			if ( (uint)x > 3 || (uint)y > 3 || (uint)z > 3 ) throw new InvalidDataException( "APV root grid exceeds 4 cells." );
			// Encode the tile index in finite, normalized FP16 bit patterns.
			var link = Address( root ? 0 : ids[parent], x, y, z ) + 6;
			BinaryPrimitives.WriteUInt16LittleEndian( Pixels.AsSpan( link ), (ushort)(0x0400 + id) );
			var block = offset.Chunk;
			if ( block == default ) continue; // Parent created only to reach a finer brick.
			if ( block != loaded )
			{
				Read( samples, block.L0, l0 );
				Read( samples, block.Green, green );
				Read( samples, block.Blue, blue );
				if ( block.Masks >= 0 ) Read( masks, block.Masks, validity );
				else Array.Fill( validity, byte.MaxValue );
				loaded = block;
			}
			for ( var i = 0; i < 64; i++ )
			{
				var src = 4 * (offset.Column + i % 4 + 512 * (i / 4));
				var dst = Address( id, i % 4, i / 4 % 4, i / 16 );
				l0.AsSpan( 2 * src, 6 ).CopyTo( Pixels.AsSpan( dst ) );
				// Preserve encoded SH through interpolation. Rx shares its slab with
				// two exact byte masks fetched without filtering in the shader.
				for ( var c = 0; c < 4; c++ )
				{
					Write( dst + slabSize + 2 * c, green[src + c] / 255f );
					Write( dst + 2 * slabSize + 2 * c, blue[src + c] / 255f );
				}
				var metadata = dst + 3 * slabSize;
				l0.AsSpan( 2 * src + 6, 2 ).CopyTo( Pixels.AsSpan( metadata ) );
				Write( metadata + 2, validity[src] );
				Write( metadata + 4, validity[src + 1] );
			}
		}
	}
}
