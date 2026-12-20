using System;

namespace Source1;

partial class MapLoader
{
	readonly record struct OverlayPoint( Vector2 Plane, Vector2 UV );

	// The engine selects the static overlay pass for the entire model. Keep ordinary
	// surfaces separate and batch overlays by their authored BSP render order.
	void BuildOverlayModels( WorldModel model, Dictionary<(int Texture, int Page, int Order), MeshGroup> overlays, int modelIndex, bool skybox )
	{
		var layers = overlays.Where( pair => pair.Value.Indices.Count > 0 ).GroupBy( pair => pair.Key.Order, pair => pair.Value );
		foreach ( var layer in layers )
		{
			var builder = Model.Builder;
			BBox? bounds = null;
			foreach ( var mesh in layer )
			{
				// The same material can also be used by an ordinary face.
				var material = mesh.Material.CreateCopy();
				material.Attributes.Set( "overlay", 1 );
				var (box, _) = BuildWorldMesh( builder, material, [mesh], addTraceMesh: false );
				bounds = bounds?.AddBBox( box ) ?? box;
			}
			var name = $"{(skybox ? "skybox_" : "")}overlays_{modelIndex}_{layer.Key}.vmdl";
			model.Overlays.Add( (CreateWorldModel( builder.WithViewBounds( bounds.Value ), name ), layer.Key) );
		}
	}

	static void ClipOverlay( BspFile.Overlay overlay, in BlendLightmapVertex a, in BlendLightmapVertex b, in BlendLightmapVertex c, MeshGroup mesh )
	{
		Vector2 Project( Vector3 world ) => new( Vector3.Dot( world - overlay.Origin, overlay.U ), Vector3.Dot( world - overlay.Origin, overlay.V ) );
		static float Cross( Vector2 u, Vector2 v ) => u.x * v.y - u.y * v.x;
		var pa = Project( a.Position ); var pb = Project( b.Position ); var pc = Project( c.Position );
		float area = Cross( pb - pa, pc - pa );
		if ( MathF.Abs( area ) < 0.00001f ) return;

		Span<OverlayPoint> polygon = stackalloc OverlayPoint[8];
		Span<OverlayPoint> result = stackalloc OverlayPoint[8];
		int count = 4;
		for ( int i = 0; i < count; i++ )
			polygon[i] = new( overlay.Corners[i], new Vector2( i < 2 ? overlay.MinUV.x : overlay.MaxUV.x, i is 0 or 3 ? overlay.MinUV.y : overlay.MaxUV.y ) );

		for ( int side = 0; side < 3 && count >= 3; ++side )
		{
			var start = side == 0 ? pa : side == 1 ? pb : pc;
			var edge = (side == 0 ? pb : side == 1 ? pc : pa) - start;
			int written = 0;
			var last = polygon[count - 1];
			float lastDist = Cross( edge, last.Plane - start ) * MathF.Sign( area );
			for ( int i = 0; i < count; ++i )
			{
				var next = polygon[i];
				float dist = Cross( edge, next.Plane - start ) * MathF.Sign( area );
				if ( (lastDist < 0 && dist > 0) || (lastDist > 0 && dist < 0) )
				{
					float t = lastDist / (lastDist - dist);
					result[written++] = new( last.Plane + (next.Plane - last.Plane) * t, last.UV + (next.UV - last.UV) * t );
				}
				if ( dist >= 0 ) result[written++] = next;
				last = next;
				lastDist = dist;
			}
			count = written;
			result[..count].CopyTo( polygon );
		}

		if ( count < 3 ) return;
		int first = mesh.Vertices.Count;
		for ( int i = 0; i < count; ++i )
		{
			var point = polygon[i];
			float wb = Cross( point.Plane - pa, pc - pa ) / area;
			float wc = Cross( pb - pa, point.Plane - pa ) / area;
			float wa = 1 - wb - wc;
			var normal = (a.Normal * wa + b.Normal * wb + c.Normal * wc).Normal;
			var pos = a.Position * wa + b.Position * wb + c.Position * wc;
			var lm = a.TexCoord1 * wa + b.TexCoord1 * wb + c.TexCoord1 * wc;
			mesh.Vertices.Add( new BlendLightmapVertex( pos + normal * (0.015625f * (1 + overlay.Order)), normal, overlay.U,
				new Vector4( point.UV.x, point.UV.y, 0, 0 ), new Vector2( lm.x, lm.y ) ) );
		}
		for ( int i = 1; i + 1 < count; ++i )
		{
			float winding = Cross( polygon[i].Plane - polygon[0].Plane, polygon[i + 1].Plane - polygon[0].Plane );
			if ( MathF.Abs( winding ) < 0.00001f ) continue;
			mesh.Indices.Add( first );
			mesh.Indices.Add( first + (winding * area > 0 ? i : i + 1) );
			mesh.Indices.Add( first + (winding * area > 0 ? i + 1 : i) );
		}
	}
}
