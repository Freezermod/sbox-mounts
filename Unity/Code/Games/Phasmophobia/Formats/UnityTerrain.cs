using System;
using System.IO;
using NVector3 = System.Numerics.Vector3;

namespace UnityMount.Formats;

internal sealed class UnityTerrain
{
	public readonly record struct Tree( NVector3 Position, float Width, float Height, float Rotation, int Prototype );
	public Tree[] Trees { get; private init; }
	public Asset?[] Prototypes { get; private init; }
	readonly short[] heights;
	readonly byte[] holes;
	public NVector3 Scale { get; }
	public Asset?[] Layers { get; }
	public TextureAsset[] Weights { get; }
	public int Resolution { get; }
	public bool HasHoles => holes.AsSpan().Contains( (byte)0 );

	UnityTerrain( short[] heights, byte[] holes, int resolution, NVector3 scale, Asset?[] layers, TextureAsset[] weights )
	{
		this.heights = heights;
		this.holes = holes;
		Resolution = resolution;
		Scale = scale;
		Layers = layers;
		Weights = weights;
	}

	public static UnityTerrain Read( Workspace content, Asset asset )
	{
		using var reader = asset.Open();
		reader.SkipBlob(); // Name
		var layers = new Asset?[reader.Count( 12 )];
		for ( var i = 0; i < layers.Length; i++ ) layers[i] = content.Resolve( asset.File, reader.Reference(), UnityClass.TerrainLayer );

		var weights = new TextureAsset[reader.Count( 12 )];
		for ( var i = 0; i < weights.Length; i++ )
		{
			if ( content.Resolve( asset.File, reader.Reference(), UnityClass.Texture2D ) is not { } texture ) continue;
			var map = TextureAsset.Read( texture );
			if ( map is { Format: 4 or 5 } && (long)map.Width * map.Height * 4 <= map.Data.Length ) weights[i] = map;
		}
		reader.Skip( 8 ); // Alphamap and basemap resolutions

		var patches = reader.Count( 8 );
		for ( var i = 0; i < patches; i++ )
		{
			reader.SkipBlob(); // Detail layer indices
			reader.SkipBlob(); // Detail coverage
		}
		reader.SkipArray( 116 ); // Detail prototypes
		reader.Skip( 40 ); // Patch layout and wind
		var trees = new Tree[reader.Count( 36 )];
		for ( var i = 0; i < trees.Length; i++ )
		{
			var position = reader.Vector3();
			var width = reader.ReadSingle();
			var height = reader.ReadSingle();
			var rotation = reader.ReadSingle();
			reader.Skip( 8 ); // Tree and lightmap colours for tree-specific shaders
			trees[i] = new( position, width, height, rotation, reader.ReadInt32() );
		}
		var prototypes = new Asset?[reader.Count( 20 )];
		for ( var i = 0; i < prototypes.Length; i++ )
		{
			prototypes[i] = content.Resolve( asset.File, reader.Reference(), UnityClass.GameObject );
			reader.Skip( 8 ); // Bend factor and navigation layer
		}
		reader.SkipArray( 12 ); // Preloaded textures
		reader.Skip( 36 ); // Default shaders
		var heights = new short[reader.Count( 2 )];
		for ( var i = 0; i < heights.Length; i++ ) heights[i] = reader.ReadInt16();
		reader.Align();
		var holes = reader.Blob();
		reader.SkipBlob(); // Low-resolution holes
		reader.Skip( 4 ); // Hole compression flag
		reader.SkipArray( 4 ); // LOD errors
		reader.SkipArray( 4 ); // Height bounds per patch
		var resolution = reader.ReadInt32();
		reader.Skip( 4 ); // LOD levels
		var scale = reader.Vector3();
		if ( resolution < 2 || (long)resolution * resolution != heights.Length ||
			scale.X <= 0 || scale.Y <= 0 || scale.Z <= 0 ||
			(!holes.AsSpan().IsEmpty && (long)(resolution - 1) * (resolution - 1) != holes.Length) )
			throw new InvalidDataException( $"Invalid terrain heightmap in {asset.File.Name}." );

		return new( heights, holes, resolution, scale, layers, weights ) { Trees = trees, Prototypes = prototypes };
	}

	// Sample the splat maps at the collision quad center. Each channel weights one layer.
	public int DominantLayer( float x, float z )
	{
		var best = 0;
		var layer = 0;
		for ( var i = 0; i < Weights.Length; i++ )
		{
			if ( Weights[i] is not { Width: > 0, Height: > 0 } map ) continue;
			var column = (int)(x * map.Width / (Resolution - 1));
			var row = (int)(z * map.Height / (Resolution - 1));
			var offset = (row * map.Width + column) * 4;
			for ( var c = 0; c < 4 && i * 4 + c < Layers.Length; c++ )
			{
				var value = map.Data[offset + (map.Format == 5 ? (c + 1) % 4 : c)];
				if ( value <= best ) continue;
				best = value;
				layer = i * 4 + c;
			}
		}
		return layer;
	}

	public float Height( int x, int z ) => heights[z * Resolution + x] * Scale.Y / 32766f;

	public bool IsSolid( int x, int z ) => holes.Length == 0 || holes[z * (Resolution - 1) + x] != 0;

}
