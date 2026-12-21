using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NVector3 = System.Numerics.Vector3;
using UnityMount.Phasmophobia;

namespace UnityMount.Formats;

// Static uploads can't evict individual mips. Estimate how much of the world
// each texture covers before assigning extra levels, independent of draw order.
internal static class SurfaceDetail
{
	public static Dictionary<Asset, int> Select( Workspace content, UnityScene scene, PhasmophobiaObjects objects,
		int limit, int surfaceMb, int normalMb )
	{
		var selected = new Dictionary<Asset, int>();
		if ( limit <= 1024 || (surfaceMb <= 0 && normalMb <= 0) ) return selected;
		var usage = new Dictionary<Asset, float>();
		var sizes = new Dictionary<Asset, NVector3[]>();
		foreach ( var (renderer, reference) in scene.Renderers() )
		{
			if ( objects.Role( renderer.Object ) != ObjectRole.World ||
				content.Resolve( scene.File, reference, UnityClass.Mesh ) is not { } mesh ) continue;
			if ( !sizes.TryGetValue( mesh, out var parts ) ) sizes[mesh] = parts = PartSizes( mesh );
			var scale = NVector3.One;
			if ( renderer.PartCount == 0 )
			{
				var matrix = scene.World( renderer.Object ).Matrix;
				scale = new( NVector3.TransformNormal( NVector3.UnitX, matrix ).Length(),
					NVector3.TransformNormal( NVector3.UnitY, matrix ).Length(),
					NVector3.TransformNormal( NVector3.UnitZ, matrix ).Length() );
			}
			for ( var i = 0; i < renderer.Materials.Length; i++ )
			{
				if ( content.Resolve( scene.File, renderer.Materials[i], UnityClass.Material ) is not { } material ) continue;
				var part = (renderer.PartCount > 0 ? renderer.FirstPart : 0) + i;
				var size = (uint)part < parts.Length ? parts[part] * scale : NVector3.One;
				var area = size.X * size.Y + size.X * size.Z + size.Y * size.Z;
				// Bound the influence of tiny props and oversized backdrop meshes.
				usage[material] = usage.GetValueOrDefault( material ) + (float.IsFinite( area ) ? Math.Clamp( area, 0.1f, 100 ) : 1);
			}
		}

		var surfaces = new Dictionary<Asset, float>();
		var normals = new Dictionary<Asset, float>();
		foreach ( var (asset, area) in usage )
		{
			try
			{
				var material = SurfaceAsset.Read( asset );
				void Rank( Dictionary<Asset, float> group, float weight, params string[] keys )
				{
					foreach ( var key in keys )
					{
						var map = material.Textures.GetValueOrDefault( key );
						if ( content.Resolve( asset.File, map.Texture, UnityClass.Texture2D ) is not { } texture ) continue;
						group[texture] = group.GetValueOrDefault( texture ) + area * weight;
						break;
					}
				}
				Rank( surfaces, 1, "_BaseMap", "_Base_Map", "_Base_Color", "_Albedo", "_Basecolor", "_Albedo_OpacityA", "_MainTex" );
				Rank( surfaces, 0.25f, "_MetallicGlossMap", "_Metallic_Map", "_MetallicGloss", "_MetallicSmoothness", "_SpecularGlossMap" );
				Rank( normals, 1, "_BumpMap", "_Normal_Map", "_Normal", "_Normal_TS1" );
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				// Invalid materials are reported by the regular loader.
			}
		}
		Allocate( normals, normalMb );
		Allocate( surfaces, surfaceMb );
		return selected;

		void Allocate( Dictionary<Asset, float> group, int budgetMb )
		{
			long remaining = Math.Clamp( budgetMb, 0, 512 ) * 1024L * 1024;
			var ranked = group.OrderByDescending( pair => pair.Value ).ToArray();
			// Spread 2K detail across the scene before considering 4K.
			foreach ( var level in new[] { 2048, 4096 } )
			foreach ( var (texture, _) in ranked )
			{
				if ( level > limit || remaining == 0 ) return;
				if ( selected.GetValueOrDefault( texture, 1024 ) != level / 2 ) continue;
				try
				{
					using var reader = texture.Open();
					reader.SkipBlob();
					reader.Skip( 4 );
					var (width, height, format, levels) = TextureAsset.ReadDimensions( reader );
					if ( format is not (10 or 12 or 25 or 26 or 27) ) continue;
					while ( Math.Max( width, height ) > level && levels > 1 )
					{
						width = Math.Max( width / 2, 1 );
						height = Math.Max( height / 2, 1 );
						levels--;
					}
					if ( levels < 2 || Math.Max( width, height ) <= level / 2 || Math.Max( width, height ) > level ) continue;
					var bytes = ((width + 3) / 4) * ((height + 3) / 4) * (format is 10 or 26 ? 8 : 16);
					if ( bytes > remaining ) continue;
					selected[texture] = level;
					remaining -= bytes;
				}
				catch ( Exception error ) when ( error is IOException or InvalidDataException ) { }
			}
		}
	}

	static NVector3[] PartSizes( Asset mesh )
	{
		try
		{
			using var reader = mesh.Open();
			reader.SkipBlob();
			var parts = new NVector3[reader.Count( 48 )];
			for ( var i = 0; i < parts.Length; i++ )
			{
				reader.Skip( 36 ); // Index data, vertex range and local bounds centre
				parts[i] = reader.Vector3() * 2;
			}
			return parts;
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException ) { return []; }
	}
}
