using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace BeamNG;

internal sealed class LevelDecals( LevelArchives archives, LevelMaterials materials, string resourcePath )
{
	const float Units = LevelData.UnitsPerMeter;
	sealed class RoadMesh
	{
		public readonly List<Vertex> Vertices = [];
		public readonly List<int> Indices = [];
		public float Range;

		public int Copy( RoadMesh source, int index, Dictionary<int, int> remap )
		{
			if ( remap.TryGetValue( index, out var mapped ) ) return mapped;
			remap.Add( index, mapped = Vertices.Count );
			Vertices.Add( source.Vertices[index] );
			return mapped;
		}
	}

	sealed class Tile
	{
		public readonly Dictionary<(float Priority, Material Material), RoadMesh> Layers = [];
		public float Range;
	}

	public void BuildRoads( GameObject root, string levelRoot, IEnumerable<JsonElement> roads, IReadOnlyList<TerrainSurface> terrain, RoadSurfaces decks, float spacing )
	{
		var group = new GameObject( root, true, "Road decals" ) { IsStatic = true };
		var tiles = new Dictionary<(int, int), Tile>();
		var order = new Dictionary<(float, Material), int>();
		// Lower priorities paint over higher ones. BeamNG omits the default 10
		// from the level JSON (between the common 11 pavement and 9 line layers).
		foreach ( var road in roads.OrderByDescending( road => road.Number( "renderPriority", 10 ) ) )
		{
			var symbol = road.Text( "material" );
			if ( symbol is null || symbol.Equals( "road_invisible", StringComparison.OrdinalIgnoreCase ) ) continue;
			var material = materials.Shape( symbol, $"{levelRoot}/art/road/road.dae", overlay: true, road: true );
			if ( material is null ) continue;
			var nodes = road.Array( "nodes" ).Where( value => value.ValueKind == JsonValueKind.Array && value.GetArrayLength() >= 4 )
				.Select( value => new Vector4( value[0].Scalar(), value[1].Scalar(), value[2].Scalar(), value[3].Scalar() ) * Units ).ToArray();
			if ( nodes.Length < 2 || road.Flag( "hidden" ) ) continue;
			if ( road.Flag( "looped" ) && nodes.Length > 2 && nodes[0] != nodes[^1] ) nodes = [.. nodes, nodes[0]];
			var strip = new RoadMesh();
			var range = AppendRoad( strip, road, nodes, terrain, decks, spacing );
			var priority = road.Number( "renderPriority", 10 );
			order.TryAdd( (priority, material), order.Count );
			var remap = new Dictionary<int, int>();
			RoadMesh previous = null;
			for ( int i = 0; i < strip.Indices.Count; i += 6 )
			{
				var center = (strip.Vertices[strip.Indices[i]].Position + strip.Vertices[strip.Indices[i + 5]].Position) * 0.5f;
				var key = ((int)MathF.Floor( center.x / (128 * Units) ), (int)MathF.Floor( center.y / (128 * Units) ));
				if ( !tiles.TryGetValue( key, out var tile ) ) tiles.Add( key, tile = new() );
				tile.Range = MathF.Max( tile.Range, range );
				if ( !tile.Layers.TryGetValue( (priority, material), out var layer ) )
					tile.Layers.Add( (priority, material), layer = new() );
				layer.Range = MathF.Max( layer.Range, range );
				if ( previous != layer ) remap.Clear();
				previous = layer;
				for ( int j = i; j < i + 6; j++ )
					layer.Indices.Add( layer.Copy( strip, strip.Indices[j], remap ) );
			}
		}

		var catalog = RoadStreaming.CreateCatalog( resourcePath );
		group.AddComponent<RoadStreaming>().CatalogId = resourcePath;
		int index = 0;
		foreach ( var tile in tiles.Values )
		{
			var bounds = BBox.FromPoints( tile.Layers.Values.SelectMany( layer => layer.Vertices ).Select( v => v.Position ) );
			var origin = bounds.Center;
			foreach ( var layer in tile.Layers.Values )
			for ( int i = 0; i < layer.Vertices.Count; i++ )
			{
				var vertex = layer.Vertices[i];
				vertex.Position -= origin;
				layer.Vertices[i] = vertex;
			}
			var path = $"{resourcePath}/roads/{index++}";
			catalog.Add( new( index, bounds, tile.Range, () => BuildLayers( tile, path, order ) ) );
		}
	}

	static RoadStreaming.Layer[] BuildLayers( Tile tile, string path, Dictionary<(float, Material), int> order )
	{
		int index = 0;
		return tile.Layers.Select( pair =>
		{
			var bounds = BBox.FromPoints( pair.Value.Vertices.Select( v => v.Position ) );
			var model = Model.Builder.WithName( $"{path}.{index++}.vmdl" ).WithViewBounds( bounds )
				.AddMesh( CreateMesh( pair.Key.Material, pair.Value, bounds ) ).Create();
			return new RoadStreaming.Layer( pair.Key.Priority, order[pair.Key], pair.Value.Range, model );
		} ).ToArray();
	}

	static Mesh CreateMesh( Material material, RoadMesh layer, BBox bounds )
	{
		var mesh = new Mesh( material ) { Bounds = bounds };
		mesh.CreateVertexBuffer( layer.Vertices.Count, layer.Vertices );
		mesh.CreateIndexBuffer( layer.Indices.Count, layer.Indices );
		return mesh;
	}

	static bool ProjectTerrain( IReadOnlyList<TerrainSurface> terrain, Vector3 position, out Vector3 point, out Vector3 normal )
	{
		point = position;
		normal = Vector3.Up;
		float closest = float.MaxValue;
		for ( int i = 0; i < terrain.Count; i++ )
		{
			if ( !terrain[i].Project( position, out var hit, out var slope ) ) continue;
			var gap = MathF.Abs( hit.z - position.z );
			if ( gap >= closest ) continue;
			closest = gap;
			point = hit;
			normal = slope;
		}
		return closest < float.MaxValue;
	}

	static float AppendRoad( RoadMesh mesh, JsonElement road, Vector4[] nodes, IReadOnlyList<TerrainSurface> terrain, RoadSurfaces decks, float spacing )
	{
		var textureLength = Math.Max( 0.1f, road.Number( "textureLength", 5 ) ) * Units;
		var width = nodes.Max( node => node.w );
		if ( width < Units ) spacing = Math.Min( spacing, 0.8f );
		var crosses = Math.Clamp( (int)MathF.Ceiling( width / (spacing * Units) ), 1, 24 );
		var overObjects = road.Flag( "overObjects" );
		var curved = road.Flag( "improvedSpline", true );
		// All painted layers blend over the same solid depth surface.
		var bias = Math.Clamp( road.Number( "decalBias", 0.025f ), 0.006f, 0.03f );
		var offset = bias * Units;
		var row = crosses + 1;
		var previous = -1;
		var distance = 0f;
		var lastCenter = XYZ( nodes[0] );
		var accepted = new bool[row];
		var previousAccepted = new bool[row];
		for ( int i = 0; i + 1 < nodes.Length; i++ )
		{
			var a = i == 0 && road.Flag( "looped" ) ? nodes[^2] : nodes[Math.Max( 0, i - 1 )];
			var b = nodes[i];
			var c = nodes[i + 1];
			var d = i + 2 == nodes.Length && road.Flag( "looped" ) ? nodes[1] : nodes[Math.Min( nodes.Length - 1, i + 2 )];
			var length = (XYZ( c ) - XYZ( b )).WithZ( 0 ).Length;
			if ( length < 0.01f ) continue;
			var steps = Math.Clamp( (int)MathF.Ceiling( length / (spacing * Units) ), 1, 1024 );
			for ( int step = previous < 0 ? 0 : 1; step <= steps; step++ )
			{
				var t = step / (float)steps;
				var point = curved ? Spline( a, b, c, d, t ) : b + (c - b) * t;
				var forward = curved ? XYZ( Spline( a, b, c, d, t + 0.001f ) - Spline( a, b, c, d, t - 0.001f ) ) : XYZ( c - b );
				if ( forward.WithZ( 0 ).LengthSquared < 0.001f ) forward = XYZ( c - b );
				var right = Vector3.Up.Cross( forward ).Normal;
				var center = XYZ( point );
				distance += (center - lastCenter).Length;
				lastCenter = center;
				var first = mesh.Vertices.Count;
				// Lock the cross-section to the nearest supporting level. At mesh
				// seams extrapolate its plane rather than dropping to the floor below.
				var onDeck = decks.Project( center, out var anchor, out var slope );
				var ground = ProjectTerrain( terrain, center, out var floor, out _ );
				if ( onDeck && ground && !overObjects && MathF.Abs( floor.z - center.z ) <= MathF.Abs( anchor.z - center.z ) + 0.04f * Units )
					onDeck = false;
				for ( int x = 0; x <= crosses; x++ )
				{
					var u = x / (float)crosses;
					var position = center + right * (Math.Max( 0.1f, point.w ) * (u - 0.5f));
					var normal = Vector3.Up;
					var probe = position;
					if ( onDeck ) probe.z -= slope.Dot( probe - anchor ) / slope.z;
					var hasFloor = ProjectTerrain( terrain, probe, out var projected, out var terrainNormal );
					var floorGap = hasFloor ? MathF.Abs( projected.z - probe.z ) : float.MaxValue;
					Vector3 deck = default, deckNormal = default;
					var meshHit = (onDeck || overObjects || floorGap > 0.35f * Units) &&
						decks.Project( probe, out deck, out deckNormal ) &&
						MathF.Abs( deck.z - probe.z ) < (onDeck ? 0.3f : 1.5f) * Units;
					accepted[x] = true;
					if ( meshHit )
					{
						position = deck;
						normal = deckNormal;
					}
					else if ( hasFloor && (floorGap < 0.3f * Units || (!onDeck && !overObjects && floorGap < 1.5f * Units)) )
					{
						position = projected;
						normal = terrainNormal;
					}
					else if ( onDeck )
					{
						position = probe;
						normal = slope;
					}
					else accepted[x] = overObjects || hasFloor;
					// Mesh floors are planar. They need only a few millimetres
					// of clearance. Terrain needs more for interpolated slopes.
					position.z += meshHit || onDeck ? Math.Min( offset, 0.004f * Units ) : offset;
					var tangent = (right - normal * normal.Dot( right )).Normal;
					mesh.Vertices.Add( new Vertex( position, normal, new Vector4( tangent, -1 ), new Vector4( u, distance / textureLength, 0, 0 ) ) );
				}
				if ( previous >= 0 )
				{
					for ( int x = 0; x < crosses; x++ )
					{
						if ( !accepted[x] || !accepted[x + 1] || !previousAccepted[x] || !previousAccepted[x + 1] ) continue;
						mesh.Indices.AddRange( [previous + x, first + x, previous + x + 1, previous + x + 1, first + x, first + x + 1] );
					}
				}
				(previousAccepted, accepted) = (accepted, previousAccepted);
				previous = first;
			}
		}

		var ends = road.Array( "startEndFade" ).Select( n => n.Scalar() * Units ).ToArray();
		var fade = road.Array( "distanceFade" ).Select( n => n.Scalar() ).ToArray();
		// BeamNG stores the start distance and the length of the fade.
		var startDistance = fade.Length == 2 ? Math.Clamp( fade[0], 0, 510 ) : 450;
		var falloff = fade.Length == 2 ? Math.Clamp( fade[1], 0, 510 ) : 50;
		var packed = new Color32( (byte)MathF.Ceiling( startDistance / 2 ), (byte)MathF.Ceiling( falloff / 2 ), 0, 255 );
		for ( int i = 0; i < mesh.Vertices.Count; i++ )
		{
			var vertex = mesh.Vertices[i];
			var along = vertex.TexCoord0.y * textureLength;
			var start = ends.Length == 2 && ends[0] > 0 ? along / ends[0] : 1;
			var end = ends.Length == 2 && ends[1] > 0 ? (distance - along) / ends[1] : 1;
			vertex.TexCoord1 = new( Math.Min( start, 1024 ), Math.Min( end, 1024 ), 0, 0 );
			vertex.Color = packed;
			mesh.Vertices[i] = vertex;
		}
		return (packed.r + packed.g) * 2 * Units;
	}

	public void BuildStamps( GameObject root, string levelRoot, IReadOnlyList<TerrainSurface> terrain, RoadSurfaces decks )
	{
		if ( archives.Find( $"{levelRoot}/main.decals.json" ) is not { } placements ||
			archives.Find( $"{levelRoot}/art/decals/managedDecalData.json" ) is not { } definitions ) return;
		using var library = LevelArchives.ReadJson( definitions );
		using var scene = LevelArchives.ReadJson( placements );
		if ( !scene.RootElement.TryGetProperty( "instances", out var groups ) || groups.ValueKind != JsonValueKind.Object ) return;
		var rootObject = new GameObject( root, true, "Surface decals" ) { IsStatic = true };
		foreach ( var group in groups.EnumerateObject() )
		{
			if ( !library.RootElement.TryGetProperty( group.Name, out var definition ) || group.Value.ValueKind != JsonValueKind.Array ) continue;
			var symbol = definition.Text( "material" );
			if ( symbol is null || materials.Shape( symbol, $"{levelRoot}/art/decals/stamp.dae", true ) is not { } material ||
				material.GetTexture( "g_tColor" ) is not { } atlas ) continue;
			using var image = atlas.GetBitmap();
			if ( image is null ) continue;
			var frames = definition.Array( "textureCoords" ).ToArray();
			var cache = new Dictionary<int, DecalDefinition>();
			foreach ( var placed in group.Value.EnumerateArray() )
			{
				if ( placed.ValueKind != JsonValueKind.Array || placed.GetArrayLength() < 12 ) continue;
				var frame = (int)placed[0].Scalar();
				if ( !cache.TryGetValue( frame, out var stamp ) )
				{
					var color = atlas;
					if ( frame >= 0 && frame < frames.Length && frames[frame].ValueKind == JsonValueKind.Array && frames[frame].GetArrayLength() >= 4 )
					{
						var rect = frames[frame];
						var x = Math.Clamp( MathF.Round( rect[0].Scalar() * image.Width ), 0, image.Width - 1 );
						var y = Math.Clamp( MathF.Round( rect[1].Scalar() * image.Height ), 0, image.Height - 1 );
						var w = Math.Clamp( MathF.Round( rect[2].Scalar() * image.Width ), 1, image.Width - x );
						var h = Math.Clamp( MathF.Round( rect[3].Scalar() * image.Height ), 1, image.Height - y );
						using var crop = image.Crop( new Rect( x, y, w, h ) );
						color = crop.ToTexture();
					}
					cache.Add( frame, stamp = new DecalDefinition { ColorTexture = color, Width = 1, Height = 1 } );
				}
				var normal = new Vector3( placed[6].Scalar(), placed[7].Scalar(), placed[8].Scalar() ).Normal;
				var tangent = new Vector3( placed[9].Scalar(), placed[10].Scalar(), placed[11].Scalar() ).Normal;
				var size = placed[1].Scalar() * Units;
				if ( size <= 0 || normal.LengthSquared < 0.1f || tangent.LengthSquared < 0.1f ) continue;
				var origin = new Vector3( placed[3].Scalar(), placed[4].Scalar(), placed[5].Scalar() ) * Units;
				// Floor stamps use the closest aligned receiver. Leave wall and
				// ceiling decals at their authored position and orientation.
				var aligned = false;
				if ( normal.z >= 0.65f )
				{
					var limit = 0.4f * Units;
					var target = origin;
					if ( ProjectTerrain( terrain, origin, out var ground, out var up ) && up.Dot( normal ) > 0.9f && MathF.Abs( ground.z - origin.z ) < limit )
					{
						target = ground;
						limit = MathF.Abs( ground.z - origin.z );
						aligned = true;
					}
					if ( decks.Project( origin, out var deck, out var axis ) && axis.Dot( normal ) > 0.9f && MathF.Abs( deck.z - origin.z ) <= limit )
					{
						target = deck;
						aligned = true;
					}
					origin = target;
				}
				var obj = new GameObject( rootObject, false, group.Name )
				{
					LocalPosition = origin + normal * 0.5f,
					LocalRotation = Rotation.LookAt( -normal, tangent.Cross( normal ) ),
					IsStatic = true
				};
				var decal = obj.AddComponent<Decal>();
				decal.Decals = [stamp];
				decal.Size = new( size, size );
				decal.Depth = Math.Clamp( size * 0.25f, 6f, aligned ? 12f : 40f );
				decal.SortLayer = (uint)Math.Max( 0, definition.Number( "renderPriority", 0 ) + placed[2].Scalar() );
				obj.Enabled = true;
			}
		}
	}

	static Vector4 Spline( Vector4 a, Vector4 b, Vector4 c, Vector4 d, float t ) =>
		(b * 2f + (c - a) * t + (a * 2f - b * 5f + c * 4f - d) * (t * t) + (-a + b * 3f - c * 3f + d) * (t * t * t)) * 0.5f;
	static Vector3 XYZ( Vector4 v ) => new( v.x, v.y, v.z );
}
