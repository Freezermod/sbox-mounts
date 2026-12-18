using Sandbox;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NMatrix = System.Numerics.Matrix4x4;
using NVector = System.Numerics.Vector3;

namespace BeamNG;

internal sealed class ColladaShape
{
	sealed record Part( string Material, Vertex[] Vertices, int[] Indices, bool VertexColors );
	sealed record Instance( ColladaXml Mesh, ColladaXml Binding, NMatrix Transform, int? Lod, bool Collision );
	sealed record Detail( int Pixels, Part[] Parts );
	readonly Detail[] visible;
	readonly Part[] common;
	readonly Part[] collision;

	ColladaShape( Detail[] visible, Part[] common, Part[] collision )
	{
		this.visible = visible;
		this.common = common;
		this.collision = collision;
	}

	public static ColladaShape Read( Stream source, Func<string, bool> usesWeatherUv )
	{
		var root = ColladaXml.Read( source );

		var geometry = Index( root.Element( "library_geometries" ), "geometry" );
		var scenes = Index( root.Element( "library_visual_scenes" ), "visual_scene" );
		var sceneId = Reference( root.Element( "scene" )?.Element( "instance_visual_scene" )?.Attribute( "url" ) );
		if ( !scenes.TryGetValue( sceneId, out var scene ) ) scene = scenes.Values.FirstOrDefault();
		if ( scene is null ) throw new InvalidDataException( "Collada has no visual scene." );
		var asset = root.Element( "asset" );
		var unit = LevelData.TryFloat( asset?.Element( "unit" )?.Attribute( "meter" ), out var meters ) && meters > 0 ? meters : 1f;
		var axes = asset?.Element( "up_axis" )?.Value.Trim() switch
		{
			"X_UP" => NMatrix.CreateRotationY( -MathF.PI / 2 ),
			"Y_UP" => NMatrix.CreateRotationX( MathF.PI / 2 ),
			_ => NMatrix.Identity
		};
		var instances = new List<Instance>();
		foreach ( var node in scene.Elements( "node" ) )
			Collect( node, axes * NMatrix.CreateScale( unit * LevelData.UnitsPerMeter ), false, false );
		return new( instances.Where( i => !i.Collision && i.Lod.HasValue ).GroupBy( i => i.Lod.Value )
			.OrderByDescending( group => group.Key ).Take( 8 ).Select( group => new Detail( group.Key, group.SelectMany( i => ReadParts( i, usesWeatherUv ) ).ToArray() ) ).ToArray(),
			instances.Where( i => !i.Collision && !i.Lod.HasValue ).SelectMany( i => ReadParts( i, usesWeatherUv ) ).ToArray(),
			instances.Where( i => i.Collision ).SelectMany( i => ReadParts( i, usesWeatherUv ) ).ToArray() );

		void Collect( ColladaXml node, NMatrix parent, bool inCollision, bool inLineOfSight )
		{
			var name = node.Attribute( "name" ) ?? node.Attribute( "id" ) ?? "";
			inLineOfSight |= name.StartsWith( "LOSCol", StringComparison.OrdinalIgnoreCase );
			if ( inLineOfSight ) return;
			inCollision |= name.StartsWith( "Colmesh", StringComparison.OrdinalIgnoreCase ) ||
				name.StartsWith( "ColBox", StringComparison.OrdinalIgnoreCase ) || name.StartsWith( "Col-", StringComparison.OrdinalIgnoreCase ) ||
				name.StartsWith( "collision", StringComparison.OrdinalIgnoreCase );
			var world = NodeTransform( node ) * parent;
			foreach ( var binding in node.Elements( "instance_geometry" ) )
				if ( geometry.TryGetValue( Reference( binding.Attribute( "url" ) ), out var shape ) && shape.Element( "mesh" ) is { } mesh &&
					mesh.Elements().Any( p => IsPrimitive( p ) && p.AttributeInt( "count", -1 ) != 0 ) )
					instances.Add( new( mesh, binding, world, DetailSize( name ), inCollision ) );
			foreach ( var child in node.Elements( "node" ) ) Collect( child, world, inCollision, inLineOfSight );
		}
	}

	public bool HasDistantMesh => visible.Length > 1 && visible[^1].Parts.Any( p => p.Indices.Length > 0 );

	Detail[] Levels( bool building ) => building && visible.Length > 1
		? visible.Where( (detail, index) => index == 0 || detail.Parts.Any( p => !p.VertexColors ) ).ToArray()
		: visible;

	public PropStreaming.Variants PrepareStreaming( string path, Func<string, bool, Material> resolve, bool mirrored, bool building, bool streetFixture )
	{
		var levels = Levels( building );
		if ( levels.Length < 2 ) return null;
		return new( Prepare( levels[0], "near" ), levels.Length > 2 ? Prepare( levels[levels.Length / 2], "mid" ) : null,
			building ? 150 : streetFixture ? 90 : 45 );

		PropStreaming.Detail Prepare( Detail detail, string suffix )
		{
			// Resolve materials before the ZIPs close. Keep only the selected CPU geometry
			// and its bindings in the factory, never the archive or the importer caches.
			var bindings = common.Concat( detail.Parts ).Select( p => (p.Material, p.VertexColors) ).Distinct()
				.ToDictionary( key => key, key => resolve( key.Material, key.VertexColors ) );
			var shape = new ColladaShape( [detail], common, [] );
			return MakeFactory( shape, bindings, $"{path}_{suffix}.vmdl", mirrored );
		}
	}

	static PropStreaming.Detail MakeFactory( ColladaShape shape, Dictionary<(string, bool), Material> bindings, string path, bool mirrored )
		=> new( () => shape.Build( path, (symbol, paint) => bindings[(symbol, paint)], LevelProps.CollisionMode.None, mirrored, false ) );

	public Model Build( string path, Func<string, bool, Material> materials, LevelProps.CollisionMode collisionMode, bool mirrored, bool building, bool distant = false, LevelMaterials physical = null, string source = null )
	{
		if ( visible.Length == 0 && common.Length == 0 ) throw new InvalidDataException( "Collada has no supported visible geometry." );
		var levels = Levels( building );
		// The renderer uploads every supplied LOD. Retain the two endpoints on
		// instanced shapes, including the original near geometry for visible collision.
		if ( levels.Length > 2 )
			levels = [levels[0], levels[^1]];
		var builder = Model.Builder.WithName( path );
		var view = BBox.FromPoints( common.Concat( levels.FirstOrDefault()?.Parts ?? [] ).SelectMany( part => part.Vertices )
			.Select( vertex => mirrored ? vertex.Position.WithX( -vertex.Position.x ) : vertex.Position ) );
		// Coarser silhouettes can extend beyond the detailed mesh.
		var bounds = BBox.FromPoints( common.Concat( levels.SelectMany( detail => detail.Parts ) )
			.SelectMany( part => part.Vertices ).Select( v => mirrored ? v.Position.WithX( -v.Position.x ) : v.Position ) );
		builder.WithViewBounds( bounds );
		// Retain the full bounds above for distance queries and collision.
		if ( distant ) levels = [levels[^1]];
		foreach ( var part in common ) AddMesh( part, -1 );
		var extent = MathF.Max( view.Size.x, MathF.Max( view.Size.y, view.Size.z ) );
		float distance = 0;
		for ( int lod = 0; lod < levels.Length; lod++ )
		{
			// BeamNG stores projected pixel sizes. Approximate those thresholds in s&box world units.
			if ( lod > 0 )
			{
				var threshold = extent * (building ? 1600f : 650f) / Math.Max( 1, levels[lod].Pixels );
				if ( building )
				{
					// Keep textured facades near the player even on models with very large pixel thresholds.
					const float minimum = 140f;
					threshold = MathF.Max( threshold, minimum * LevelData.UnitsPerMeter );
					threshold = MathF.Max( threshold, distance + 40f * LevelData.UnitsPerMeter );
				}
				distance = threshold;
				builder.WithLodDistance( lod, distance );
			}
			foreach ( var part in levels[lod].Parts ) AddMesh( part, lod );
		}
		if ( collisionMode == LevelProps.CollisionMode.Bounds )
		{
			builder.AddSurface( physical.SurfaceAt( PrimarySurface( physical, source ) ) );
			builder.AddCollisionBox( view.Size * 0.5f, view.Center );
		}
		else if ( collisionMode != LevelProps.CollisionMode.None && Collision( physical, source, collisionMode == LevelProps.CollisionMode.Visible, mirrored ) is { } physics )
		{
			physical.RegisterSurfaces( builder );
			builder.AddCollisionMesh( physics.Positions, physics.Indices, physics.Surfaces );
		}
		return builder.Create();

		void AddMesh( Part part, int lod )
		{
			if ( mirrored ) part = Mirror( part );
			var box = BBox.FromPoints( part.Vertices.Select( v => v.Position ) );
			var mesh = new Mesh( materials( part.Material, part.VertexColors ) ) { Bounds = box };
			mesh.CreateVertexBuffer( part.Vertices.Length, part.Vertices );
			mesh.CreateIndexBuffer( part.Indices.Length, part.Indices );
			if ( lod < 0 ) builder.AddMesh( mesh );
			else builder.AddMesh( mesh, lod );
		}
	}

	public void AddRoadSurfaces( RoadSurfaces surfaces, Transform transform, bool mirrored )
	{
		foreach ( var part in common.Concat( visible.FirstOrDefault()?.Parts ?? [] ) )
		{
			var points = new Vector3[part.Vertices.Length];
			for ( int i = 0; i < points.Length; i++ )
			{
				var position = part.Vertices[i].Position;
				if ( mirrored ) position.x *= -1;
				points[i] = transform.PointToWorld( position );
			}
			var indices = part.Indices;
			for ( int i = 0; i < indices.Length; i += 3 )
				surfaces.Add( points[indices[i]], points[indices[i + (mirrored ? 2 : 1)]], points[indices[i + (mirrored ? 1 : 2)]] );
		}
	}

	public sealed record CollisionMesh( Vector3[] Positions, int[] Indices, byte[] Surfaces );

	byte PrimarySurface( LevelMaterials materials, string source )
	{
		var primary = common.Concat( visible.FirstOrDefault()?.Parts ?? [] ).MaxBy( part => part.Indices.Length );
		return materials.SurfaceId( primary?.Material ?? "", source );
	}

	// Authored foliage may share a model with solid bark or other geometry.
	(BBox Bounds, float Rate)[] softParts;
	public void AddFoliage( LevelMaterials materials, string source, FoliageDrag.Grid grid, Transform pose, bool plant, BBox bounds )
	{
		softParts ??= collision.Select( part => (Part: part, Rate: materials.FoliageRate( part.Material, source )) )
			.Where( p => p.Rate > 0 ).Select( p => (BBox.FromPoints( p.Part.Vertices.Select( v => v.Position ) ), p.Rate) ).ToArray();
		foreach ( var part in softParts ) grid.Add( part.Bounds.Transform( pose ), part.Rate );
		if ( plant && softParts.Length == 0 ) grid.Add( bounds.Transform( pose ), 0.2f );
	}

	public CollisionMesh Collision( LevelMaterials materials, string source, bool useVisible = false, bool mirrored = false )
	{
		var positions = new List<Vector3>();
		var indices = new List<int>();
		var remap = new Dictionary<Vector3, int>();
		var parts = useVisible ? common.Concat( visible.FirstOrDefault()?.Parts ?? [] ) : collision;
		var surfaces = new List<byte>();
		var fallback = PrimarySurface( materials, source );
		foreach ( var part in parts )
		{
			if ( materials.FoliageRate( part.Material, source ) > 0 ) continue;
			var id = materials.SurfaceId( part.Material, source, fallback );
			surfaces.AddRange( Enumerable.Repeat( id, part.Indices.Length / 3 ) );
			for ( int i = 0; i < part.Indices.Length; i++ )
			{
				var corner = mirrored ? (i % 3) switch { 1 => i + 1, 2 => i - 1, _ => i } : i;
				var position = part.Vertices[part.Indices[corner]].Position;
				if ( mirrored ) position.x *= -1;
				if ( !remap.TryGetValue( position, out var mapped ) )
				{
					remap.Add( position, mapped = positions.Count );
					positions.Add( position );
				}
				indices.Add( mapped );
			}
		}
		return positions.Count >= 3 ? new( positions.ToArray(), indices.ToArray(), surfaces.ToArray() ) : null;
	}

	static Part Mirror( Part part )
	{
		var vertices = part.Vertices.ToArray();
		var indices = part.Indices.ToArray();
		for ( int i = 0; i < indices.Length; i += 3 ) (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
		for ( int i = 0; i < vertices.Length; i++ )
		{
			vertices[i].Position.x *= -1;
			vertices[i].Normal.x *= -1;
			vertices[i].Tangent.x *= -1;
			vertices[i].Tangent.w *= -1;
		}
		return new( part.Material, vertices, indices, part.VertexColors );
	}

	static IEnumerable<Part> ReadParts( Instance instance, Func<string, bool> usesWeatherUv )
	{
		var mesh = instance.Mesh;

		var sourceElements = Index( mesh, "source" );
		var sources = new Dictionary<string, FloatSource>( StringComparer.Ordinal );
		var vertices = Index( mesh, "vertices" );
		var bindings = instance.Binding.Descendants( "instance_material" ).ToLookup( b => b.Attribute( "symbol" ), StringComparer.Ordinal );
		if ( !NMatrix.Invert( instance.Transform, out var inverse ) ) yield break;
		var normalMatrix = NMatrix.Transpose( inverse );
		var flip = instance.Transform.GetDeterminant() < 0;
		foreach ( var primitive in mesh.Elements().Where( IsPrimitive ) )
		{
			var inputs = primitive.Elements( "input" ).ToArray();
			var vertex = inputs.FirstOrDefault( i => i.Attribute( "semantic" ) == "VERTEX" );
			if ( vertex is null || !vertices.TryGetValue( Reference( vertex.Attribute( "source" ) ), out var vertexInputs ) ) continue;
			var position = vertexInputs.Elements( "input" ).FirstOrDefault( i => i.Attribute( "semantic" ) == "POSITION" );
			if ( position is null ) continue;
			var normal = inputs.FirstOrDefault( i => i.Attribute( "semantic" ) == "NORMAL" );
			var texCoord = inputs.FirstOrDefault( i => i.Attribute( "semantic" ) == "TEXCOORD" && i.AttributeInt( "set", 0 ) == 0 );
			var posData = GetSource( position );
			var normalData = normal is null ? null : GetSource( normal );
			var uvData = texCoord is null ? null : GetSource( texCoord );
			var positionOffset = Offset( vertex );
			var normalOffset = Offset( normal );
			var uvOffset = Offset( texCoord );
			var stride = 1 + inputs.Max( Offset );
			var raw = Integers( primitive.Element( "p" ) );
			if ( raw.Length == 0 && primitive.AttributeInt( "count", -1 ) == 0 ) continue;
			if ( raw.Length == 0 || raw.Length % stride != 0 ) throw new InvalidDataException( "Invalid Collada face buffer." );
			var count = raw.Length / stride;
			var faces = primitive.Name == "polylist" ? Integers( primitive.Element( "vcount" ) ) : null;
			if ( faces is null && count % 3 != 0 ) throw new InvalidDataException( "Invalid Collada triangle buffer." );
			var symbol = primitive.Attribute( "material" ) ?? "";
			var material = bindings[symbol].FirstOrDefault();
			var target = Reference( material?.Attribute( "target" ) );
			if ( target.EndsWith( "-material", StringComparison.OrdinalIgnoreCase ) ) target = target[..^9];
			if ( symbol.EndsWith( "-material", StringComparison.OrdinalIgnoreCase ) ) symbol = symbol[..^9];
			if ( symbol.Length == 0 ) symbol = target;
			var paintOnly = symbol.Equals( "lod_vertcol", StringComparison.OrdinalIgnoreCase ) ||
				symbol.StartsWith( "lod_vertcol_", StringComparison.OrdinalIgnoreCase );
			// Preserve secondary UV seams only for materials that sample them.
			var weather = !instance.Collision && usesWeatherUv( symbol )
				? inputs.FirstOrDefault( i => i.Attribute( "semantic" ) == "TEXCOORD" && i.AttributeInt( "set", 0 ) == 1 ) : null;
			var weatherData = weather is null ? null : GetSource( weather );
			var weatherOffset = Offset( weather );
			var colorInput = inputs.FirstOrDefault( input => input.Attribute( "semantic" ) == "COLOR" );
			var colors = colorInput is null ? null : GetSource( colorInput );
			var colorOffset = Offset( colorInput );
			var output = new List<(Vector3 Position, Vector3 Normal, Vector2 UV, Vector2 Weather, Color32 Color)>();
			var indices = new List<int>();
			// Collada exporters often repeat UVs at each triangle corner under new indices.
			// Weld equal attributes within a material, keeping hard edges and color seams.
			var remap = new Dictionary<(int Position, NVector Normal, Vector2 UV, Vector2 Weather, Color32 Color), int>();
			var corner = 0;
			for ( int face = 0; corner < count; face++ )
			{
				var sides = faces is null ? 3 : face < faces.Length ? faces[face] : 0;
				if ( sides < 3 || sides > count - corner ) throw new InvalidDataException( "Invalid Collada polygon." );
				var first = Emit( corner );
				for ( int j = 1; j + 1 < sides; j++ )
				{
					var next = Emit( corner + j );
					var last = Emit( corner + j + 1 );
					indices.Add( first );
					indices.Add( flip ? last : next );
					indices.Add( flip ? next : last );
				}
				corner += sides;
			}
			yield return new( symbol, MakeVertices( output, indices ), indices.ToArray(), paintOnly && colors is not null );

			int Emit( int index )
			{
				var start = index * stride;
				var color = Color32.White;
				if ( colors is not null && colors.Contains( raw[start + colorOffset], 3 ) )
				{
					var rgb = NVector.Clamp( colors.Vector( raw[start + colorOffset] ), NVector.Zero, NVector.One ) * 255 + new NVector( 0.5f );
					color = new Color32( (byte)rgb.X, (byte)rgb.Y, (byte)rgb.Z, 255 );
				}
				var positionIndex = raw[start + positionOffset];
				var normalIndex = normalData is null ? -1 : raw[start + normalOffset];
				var uvIndex = uvData is null || paintOnly ? -1 : raw[start + uvOffset];
				var normalValue = normalData?.Contains( normalIndex, 3 ) == true ? normalData.Vector( normalIndex ) : NVector.Zero;
				var uv = uvIndex >= 0 && uvData.Contains( uvIndex, 2 )
					? new Vector2( uvData.Component( uvIndex, 0 ), 1 - uvData.Component( uvIndex, 1 ) ) : Vector2.Zero;
				var second = weatherData is null ? -1 : raw[start + weatherOffset];
				var weatherUv = second >= 0 && weatherData.Contains( second, 2 )
					? new Vector2( weatherData.Component( second, 0 ), 1 - weatherData.Component( second, 1 ) )
					: new Vector2( -1024, 0 );
				var key = (positionIndex, normalValue, uv, weatherUv, color);
				if ( remap.TryGetValue( key, out var id ) ) return id;
				remap.Add( key, id = output.Count );
				var p = ToVector( NVector.Transform( posData.Vector( positionIndex ), instance.Transform ) );
				var n = ToVector( NVector.TransformNormal( normalValue, normalMatrix ) ).Normal;
				output.Add( (p, n, uv, weatherUv, color) );
				return id;
			}
		}

		FloatSource GetSource( ColladaXml input )
		{
			var id = Reference( input.Attribute( "source" ) );
			if ( sources.TryGetValue( id, out var cached ) ) return cached;
			if ( !sourceElements.TryGetValue( id, out var element ) || element.Element( "float_array" ) is not { } array )
				throw new InvalidDataException( $"Missing Collada data source {id}." );
			var accessor = element.Element( "technique_common" )?.Element( "accessor" );
			return sources[id] = new( Floats( array ), accessor?.AttributeInt( "offset", 0 ) ?? 0, accessor?.AttributeInt( "stride", 1 ) ?? 1 );
		}
	}

	static Vertex[] MakeVertices( List<(Vector3 Position, Vector3 Normal, Vector2 UV, Vector2 Weather, Color32 Color)> source, List<int> indices )
	{
		var normalSums = new Vector3[source.Count];
		var tangentSums = new Vector3[source.Count];
		var bitangentSums = new Vector3[source.Count];
		for ( int i = 0; i < indices.Count; i += 3 )
		{
			var a = source[indices[i]];
			var b = source[indices[i + 1]];
			var c = source[indices[i + 2]];
			var ab = b.Position - a.Position;
			var ac = c.Position - a.Position;
			var normal = ab.Cross( ac );
			var u = b.UV - a.UV;
			var v = c.UV - a.UV;
			var determinant = u.x * v.y - u.y * v.x;
			var tangent = MathF.Abs( determinant ) < 0.000001f ? Vector3.Zero : (ab * v.y - ac * u.y) / determinant;
			var bitangent = MathF.Abs( determinant ) < 0.000001f ? Vector3.Zero : (ac * u.x - ab * v.x) / determinant;
			for ( int j = i; j < i + 3; j++ )
			{
				var index = indices[j];
				normalSums[index] += normal;
				tangentSums[index] += tangent;
				bitangentSums[index] += bitangent;
			}
		}
		var vertices = new Vertex[source.Count];
		for ( int i = 0; i < vertices.Length; i++ )
		{
			var (position, normal, uv, weatherUv, color) = source[i];
			if ( normal.LengthSquared < 0.000001f ) normal = normalSums[i].Normal;
			if ( normal.LengthSquared < 0.000001f ) normal = Vector3.Up;
			var tangent = tangentSums[i] - normal * normal.Dot( tangentSums[i] );
			if ( tangent.LengthSquared < 0.000001f ) tangent = (MathF.Abs( normal.z ) < 0.9f ? Vector3.Up : Vector3.Right).Cross( normal );
			tangent = tangent.Normal;
			var handedness = normal.Cross( tangent ).Dot( bitangentSums[i] ) < 0 ? -1f : 1f;
			vertices[i] = new Vertex( position, normal, new Vector4( tangent, handedness ), new Vector4( uv.x, uv.y, 0, 0 ) )
			{
				Color = color,
				TexCoord1 = new( weatherUv.x, weatherUv.y, 0, 0 )
			};
		}
		return vertices;
	}

	static NMatrix NodeTransform( ColladaXml node )
	{
		var transform = NMatrix.Identity;
		foreach ( var element in node.Elements() )
		{
			if ( element.Name is not ("matrix" or "translate" or "rotate" or "scale") ) continue;
			var v = Floats( element );
			var op = element.Name switch
			{
				"matrix" when v.Length == 16 => new NMatrix( v[0], v[4], v[8], v[12], v[1], v[5], v[9], v[13], v[2], v[6], v[10], v[14], v[3], v[7], v[11], v[15] ),
				"translate" when v.Length == 3 => NMatrix.CreateTranslation( v[0], v[1], v[2] ),
				"scale" when v.Length == 3 => NMatrix.CreateScale( v[0], v[1], v[2] ),
				"rotate" when v.Length == 4 => NMatrix.CreateFromAxisAngle( NVector.Normalize( new( v[0], v[1], v[2] ) ), v[3] * MathF.PI / 180f ),
				_ => throw new InvalidDataException( "Invalid Collada node transform." )
			};
			transform = op * transform;
		}
		return transform;
	}

	sealed record FloatSource( float[] Data, int Offset, int Stride )
	{
		public bool Contains( int index, int components ) => index >= 0 && components <= Stride && Offset >= 0 &&
			(long)index * Stride + Offset + components <= Data.Length;

		public float Component( int index, int component )
		{
			var i = (long)index * Stride + Offset + component;
			if ( index < 0 || component >= Stride || i < 0 || i >= Data.Length ) throw new InvalidDataException( "Invalid Collada vertex index." );
			return Data[(int)i];
		}
		public NVector Vector( int index ) => new( Component( index, 0 ), Component( index, 1 ), Component( index, 2 ) );
	}

	static Dictionary<string, ColladaXml> Index( ColladaXml parent, string name ) => parent?.Elements( name )
		.Where( e => e.Attribute( "id" ) is not null ).ToDictionary( e => e.Attribute( "id" ), StringComparer.Ordinal ) ?? [];
	static string Reference( string value ) => (value ?? "").TrimStart( '#' );
	static bool IsPrimitive( ColladaXml element ) => element.Name is "triangles" or "polylist";
	static int Offset( ColladaXml input ) => input?.AttributeInt( "offset", 0 ) ?? 0;
	static int? DetailSize( string name )
	{
		var start = name.Length;
		while ( start > 0 && char.IsAsciiDigit( name[start - 1] ) ) start--;
		return int.TryParse( name.AsSpan( start ), NumberStyles.None, CultureInfo.InvariantCulture, out var size ) ? size : null;
	}
	static float[] Floats( ColladaXml element ) => element.Value.Split( (char[])null, StringSplitOptions.RemoveEmptyEntries )
		.Select( s => LevelData.TryFloat( s, out var v ) ? v : throw new InvalidDataException( "Invalid Collada float." ) ).ToArray();
	static int[] Integers( ColladaXml element ) => element?.Value.Split( (char[])null, StringSplitOptions.RemoveEmptyEntries )
		.Select( s => int.TryParse( s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i ) ? i : throw new InvalidDataException( "Invalid Collada integer." ) ).ToArray() ?? [];
	static Vector3 ToVector( NVector v ) => new( v.X, v.Y, v.Z );
}
