using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace BeamNG;

internal sealed partial class LevelVegetation
{
	internal sealed record CoverType( string Layer, bool InvertLayer, Model Model, float Probability, float MinimumSize,
		float MaximumSize, int ClumpCount, float ClumpRadius, float MinimumElevation, float MaximumElevation, float MinimumSlope, float MaximumSlope );

	public void BuildGroundCover( GameObject root, LevelMaterials materials, string levelRoot, IEnumerable<JsonElement> covers, IReadOnlyList<TerrainSurface> terrains )
	{
		var catalog = GroundCoverStreaming.CreateCatalog( resourcePath );
		root.AddComponent<GroundCoverStreaming>().CatalogId = resourcePath;
		var grass = new List<GrassLayer>();
		var billboardModels = new Dictionary<(string Symbol, Vector4 Rect), Model>();
		foreach ( var cover in covers )
		{
			var budget = (int)cover.Number( "maxElements", 8500 );
			var radius = cover.Number( "radius", 80 );
			if ( budget <= 0 || radius <= 0 ) continue;
			var symbol = cover.Text( "material" );
			var types = new List<CoverType>();
			bool billboards = true;
			foreach ( var type in cover.Array( "Types" ) )
			{
				var probability = type.Number( "probability", 0 );
				var maxSize = type.Number( "sizeMax", 1 );
				if ( probability <= 0 || maxSize <= 0 ) continue;
				Model model;
				if ( type.Text( "shapeFilename" ) is { Length: > 0 } path && props.FindShape( path, out var entry, out var shape ) )
				{
					billboards = false;
					model = props.ModelFor( entry, shape, LevelProps.CollisionMode.None );
				}
				else if ( symbol is not null && Rect( type.Array( "billboardUVs" ) ) is { } rect )
				{
					if ( !billboardModels.TryGetValue( (symbol, rect), out model ) )
					{
						var material = materials.Shape( symbol, $"{levelRoot}/art/shapes/groundcover/billboard.dae" );
						model = MakeBillboard( $"{resourcePath}/groundcover/{billboardModels.Count}.vmdl", material, rect );
						keepAlive.Add( model );
						billboardModels.Add( (symbol, rect), model );
					}
				}
				else continue;
				if ( !model.IsValid() || model.IsError ) continue;
				var minClump = Math.Clamp( (int)type.Number( "minClumpCount", 1 ), 1, 6 );
				var maxClump = Math.Clamp( (int)type.Number( "maxClumpCount", minClump ), minClump, 6 );
				types.Add( new CoverType( type.Text( "layer" ) ?? "", type.Flag( "invertLayer" ), model, probability,
					Math.Clamp( type.Number( "sizeMin", maxSize ), 0.01f, MathF.Max( 0.01f, maxSize ) ), maxSize,
					Math.Min( 3, (minClump + maxClump) / 2 ), type.Number( "clumpRadius", 0.5f ),
					type.Number( "minElevation", float.MinValue ), type.Number( "maxElevation", float.MaxValue ),
					type.Number( "minSlope", 0 ), type.Number( "maxSlope", 90 ) ) );
			}
			if ( types.Count == 0 ) continue;
			if ( billboards && types.All( t => t.MaximumSize <= 1 ) && radius <= 150 )
			{
				grass.Add( new( types, budget / (MathF.PI * radius * radius), radius, (int)cover.Number( "seed", 8 ) ) );
				continue;
			}
			var random = new Random( (int)cover.Number( "seed", 8 ) );
			var batches = new Dictionary<(Model Model, int X, int Y), List<Transform>>();
			foreach ( var terrain in terrains ) Scatter( terrain, types, Math.Min( budget, 8500 ), random, batches );
			foreach ( var (key, transforms) in batches )
				catalog.Patches.Add( new( key.Model, transforms.ToArray(), radius * LevelData.UnitsPerMeter, cover.Flag( "shapesCastShadows" ) ) );
		}
		if ( grass.Count > 0 )
			foreach ( var terrain in terrains ) catalog.Fields.Add( new GrassField( terrain, grass ) );
	}

	internal sealed record GrassLayer( List<CoverType> Types, float Density, float Radius, int Seed );

	// Generate small billboard clumps in stable world cells near the viewer.
	// Each ground material has its own mix of eligible cover definitions.
	internal sealed class GrassField
	{
		readonly TerrainSurface terrain;
		readonly record struct Choice( CoverType Type, float Weight, float Radius );
		readonly Choice[][] choices;
		readonly float[] totals;
		readonly int seed;
		public const int Cell = 12;
		public const int Reach = 4;
		const int Samples = 20;

		internal GrassField( TerrainSurface surface, List<GrassLayer> layers )
		{
			terrain = surface;
			choices = new Choice[surface.Data.MaterialNames.Length][];
			totals = new float[choices.Length];
			foreach ( var layer in layers ) seed = unchecked( seed * 31 + layer.Seed );
			for ( int i = 0; i < choices.Length; i++ )
			{
				var name = surface.Data.MaterialNames[i];
				var list = new List<Choice>();
				foreach ( var layer in layers )
				{
					var eligible = layer.Types.Where( t => t.Layer.Length == 0 ||
						t.Layer.Equals( name, StringComparison.OrdinalIgnoreCase ) != t.InvertLayer ).ToArray();
					var sum = eligible.Sum( t => t.Probability );
					foreach ( var type in eligible )
					{
						totals[i] += layer.Density * type.Probability / sum;
						list.Add( new( type, totals[i], layer.Radius ) );
					}
				}
				choices[i] = list.ToArray();
			}
		}

		public void Generate( int x, int y, List<GroundCoverStreaming.Blade> batches )
		{
			var random = new Random( unchecked( seed ^ x * 73856093 ^ y * 19349663 ) );
			var spacing = Cell / (float)Samples;
			for ( int j = 0; j < Samples; j++ )
			for ( int i = 0; i < Samples; i++ )
			{
				var p = new Vector3( x * Cell + (i + random.NextSingle()) * spacing, y * Cell + (j + random.NextSingle()) * spacing, 0 );
				var grid = terrain.Pose.PointToLocal( p * LevelData.UnitsPerMeter ) / (terrain.Spacing * LevelData.UnitsPerMeter);
				if ( !terrain.At( grid.x, grid.y, out _, out _, out var id ) || id >= totals.Length || totals[id] <= 0 ) continue;
				var roll = random.NextSingle() * Math.Max( totals[id], 3 / (spacing * spacing) );
				if ( roll >= totals[id] ) continue;
				foreach ( var choice in choices[id] )
				{
					if ( roll >= choice.Weight ) continue;
					var type = choice.Type;
					for ( int member = 0; member < type.ClumpCount; member++ )
					{
						if ( !PlaceMember( terrain, type, grid.x, grid.y, id, member, random, out var pose ) ) continue;
						var range = Math.Min( choice.Radius, Cell * Reach ) * (0.45f + 0.55f * random.NextSingle());
						batches.Add( new( type.Model, pose, range * LevelData.UnitsPerMeter ) );
					}
					break;
				}
			}
		}
	}

	static bool PlaceMember( TerrainSurface terrain, CoverType type, float gx, float gy, byte layer, int member, Random random, out Transform pose )
	{
		pose = default;
		var radius = member == 0 ? 0 : type.ClumpRadius / terrain.Spacing * MathF.Sqrt( random.NextSingle() );
		var angle = random.NextSingle() * MathF.Tau;
		if ( !terrain.At( gx + MathF.Cos( angle ) * radius, gy + MathF.Sin( angle ) * radius,
			out var position, out var normal, out var memberLayer ) || memberLayer != layer ) return false;
		var height = position.z / LevelData.UnitsPerMeter;
		var slope = MathF.Acos( Math.Clamp( normal.z, -1f, 1f ) ) * (180f / MathF.PI);
		if ( height < type.MinimumElevation || height > type.MaximumElevation || slope < type.MinimumSlope || slope > type.MaximumSlope ) return false;
		var size = type.MinimumSize + random.NextSingle() * (type.MaximumSize - type.MinimumSize);
		pose = new Transform( position, Rotation.FromYaw( random.NextSingle() * 360f ), Vector3.One * size );
		return true;
	}

	static void Scatter( TerrainSurface terrain, List<CoverType> types, int budget, Random random,
		Dictionary<(Model Model, int X, int Y), List<Transform>> batches )
	{
		var layers = terrain.Data.MaterialNames.Select( name => types.Where( t => t.Layer.Length == 0 ||
			t.Layer.Equals( name, StringComparison.OrdinalIgnoreCase ) != t.InvertLayer ).ToArray() ).ToArray();
		int eligible = 0;
		foreach ( var layer in terrain.Data.Layers )
			if ( layer < layers.Length && layers[layer].Length > 0 ) eligible++;
		if ( eligible == 0 ) return;
		var step = Math.Max( 1.25f / terrain.Spacing, MathF.Sqrt( eligible * 2.25f / budget ) );
		var sums = layers.Select( types => types.Sum( type => type.Probability ) ).ToArray();
		for ( float y = 0; y < terrain.Data.Size; y += step )
		for ( float x = 0; x < terrain.Data.Size; x += step )
		{
			var gx = x + step * random.NextSingle();
			var gy = y + step * random.NextSingle();
			if ( !terrain.At( gx, gy, out _, out _, out var layer ) || layer >= layers.Length || layers[layer].Length == 0 ) continue;
			var roll = random.NextSingle() * sums[layer];
			var type = layers[layer].Last();
			foreach ( var option in layers[layer] )
			{
				roll -= option.Probability;
				if ( roll <= 0 ) { type = option; break; }
			}
			for ( int member = 0; member < type.ClumpCount; member++ )
			{
				if ( !PlaceMember( terrain, type, gx, gy, layer, member, random, out var pose ) ) continue;
				var position = pose.Position;
				var key = (type.Model, (int)MathF.Floor( position.x / CollisionCell ), (int)MathF.Floor( position.y / CollisionCell ));
				if ( !batches.TryGetValue( key, out var transforms ) ) batches.Add( key, transforms = [] );
				transforms.Add( pose );
			}
		}
	}

	static Vector4? Rect( IEnumerable<JsonElement> values )
	{
		var v = values.Select( x => x.Scalar() ).Take( 4 ).ToArray();
		return v.Length == 4 && v[2] > 0 && v[3] > 0 ? new Vector4( v[0], v[1], v[2], v[3] ) : null;
	}

	static Model MakeBillboard( string path, Material material, Vector4 rect )
	{
		var texture = material.GetTexture( "g_tColor" );
		var aspect = rect.z * (texture?.Width ?? 1) / (rect.w * (texture?.Height ?? 1));
		var halfWidth = Math.Clamp( aspect, 0.1f, 6f ) * LevelData.UnitsPerMeter * 0.5f;
		var up = Vector3.Up * LevelData.UnitsPerMeter;
		var vertices = new List<Vertex>( 8 );
		var indices = new List<int>( 12 );
		foreach ( var axis in new[] { Vector3.Forward, Vector3.Left } )
		{
			var half = axis * halfWidth;
			var normal = axis.Cross( Vector3.Up );
			int first = vertices.Count;
			vertices.Add( new Vertex( -half, normal, axis, new Vector4( rect.x, rect.y + rect.w, 0, 0 ) ) );
			vertices.Add( new Vertex( half, normal, axis, new Vector4( rect.x + rect.z, rect.y + rect.w, 0, 0 ) ) );
			vertices.Add( new Vertex( -half + up, normal, axis, new Vector4( rect.x, rect.y, 0, 0 ) ) );
			vertices.Add( new Vertex( half + up, normal, axis, new Vector4( rect.x + rect.z, rect.y, 0, 0 ) ) );
			indices.AddRange( [first, first + 1, first + 2, first + 1, first + 3, first + 2] );
		}
		var bounds = BBox.FromPoints( vertices.Select( v => v.Position ) );
		var mesh = new Mesh( material ) { Bounds = bounds };
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		return Model.Builder.WithName( path ).WithViewBounds( bounds ).AddMesh( mesh ).Create();
	}
}
