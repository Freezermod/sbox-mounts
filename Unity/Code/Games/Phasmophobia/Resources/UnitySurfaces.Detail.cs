using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
using UnityMount.Formats;
using UnityMount.Phasmophobia;

namespace UnityMount.Resources;

internal sealed partial class UnitySurfaces
{
	internal static int TextureLimit()
	{
		if ( PhasmophobiaMount.TextureResolution > 0 ) return Math.Clamp( PhasmophobiaMount.TextureResolution, 128, 8192 );
		var setting = ConsoleSystem.GetValue( "r_texture_stream_max_resolution" );
		return int.TryParse( setting, out var size ) && size > 0 ? size : int.MaxValue;
	}

	Dictionary<Asset, int> textureSizes = [];
	bool worldTextures;

	// Cached world materials otherwise request the full streamed chain while
	// their resident copy is uploading. Props can also be spawned independently.
	int PreviewLimit( int limit ) => worldTextures ? Math.Min( limit, 256 ) : limit;

	public void SelectDetail( UnityScene scene, PhasmophobiaObjects objects )
	{
		worldTextures = true;
		if ( PhasmophobiaMount.StreamTextures ) return;
		var limit = TextureLimit();
		textureSizes = SurfaceDetail.Select( content, scene, objects, limit,
			PhasmophobiaMount.SurfaceBudgetMb, PhasmophobiaMount.NormalBudgetMb );
	}

	sealed class StreamedMap( (Asset, int) key, TextureSource source, Unity.TextureMipSource mips, string name )
	{
		public readonly (Asset, int) Key = key;
		public readonly TextureSource Source = source;
		public readonly Unity.TextureMipSource Mips = mips;
		public readonly string Name = name;
		public float DetailUntil;
		public readonly List<(Material Material, string Slot)> Bindings = [];
	}

	readonly Dictionary<Texture, StreamedMap> streamed = [];
	readonly Queue<(Texture Texture, int Limit)> pending = [];
	readonly Dictionary<Material, List<StreamedMap>> materialMaps = [];

	internal bool HasStreamedMaps( Material material ) => materialMaps.ContainsKey( material );

	internal void RequestMips( Material material, int target, HashSet<Texture> seen,
		List<(Texture Texture, int Size)> result, ref int budget )
	{
		if ( !materialMaps.TryGetValue( material, out var maps ) ) return;
		foreach ( var map in maps )
		{
			var texture = textures[map.Key].Texture;
			if ( texture is null || !seen.Add( texture ) ) continue;
			var limit = Math.Min( requestedLimit, target );
			while ( limit >= 256 && map.Mips.ByteCount( limit ) > budget ) limit /= 2;
			var size = map.Mips.TopSize( limit );
			if ( limit < 256 || size < 256 || size > limit ) continue;
			if ( resident.TryGetValue( map, out var floor ) )
			{
				if ( Math.Max( floor.Width, floor.Height ) >= size ) continue;
				closeups[map] = size;
				if ( !detail.TryGetValue( map, out var current ) || size >= Math.Max( current.Width, current.Height ) )
					map.DetailUntil = Time.Now + 4;
			}
			else result.Add( (texture, size) );
			budget -= (int)map.Mips.ByteCount( limit );
		}
	}
	int requestedLimit;

	void BindTexture( Material material, string slot, Texture texture )
	{
		material.Set( slot, texture );
		if ( texture is null || !streamed.TryGetValue( texture, out var map ) ) return;
		map.Bindings.Add( (material, slot) );
		if ( !materialMaps.TryGetValue( material, out var maps ) ) materialMaps[material] = maps = [];
		maps.Add( map );
	}

	// Scene files and prop models can outlive a map switch. Rebind the existing
	// materials in small batches, keeping the previous texture on read failure.
	void PlanPreviews( Dictionary<StreamedMap, int> limits )
	{
		pending.Clear();
		foreach ( var (texture, map) in streamed )
		{
			var limit = limits.ContainsKey( map ) ? PreviewLimit( requestedLimit ) : requestedLimit;
			if ( map.Mips.TopSize( limit ) != Math.Max( texture.Width, texture.Height ) ) pending.Enqueue( (texture, limit) );
		}
	}

	internal bool UpdateResolution()
	{
		for ( var i = 0; i < 12 && pending.TryDequeue( out var item ); i++ )
		{
			var (previous, limit) = item;
			var map = streamed[previous];
			try
			{
				var next = map.Mips.CreateTexture( map.Name, limit, map.Source.Payload.Path, content.Open );
				if ( next is not { IsError: false } || next == previous ) continue;
				ReplaceBindings( map, previous, next );
				streamed.Remove( previous );
				streamed[next] = map;
				textures[map.Key] = (next, map.Source.Header.Usage, map.Source.Header.Name);
				// External material copies can still own the old wrapper. Let it
				// expire with the last reference instead of invalidating them.
			}
			catch ( Exception error ) when ( error is IOException or InvalidDataException )
			{
				warn( $"Cannot resize {map.Name}. {error.Message}" );
			}
		}
		return pending.Count > 0;
	}

	// Only the owning scene may release these wrappers. Prop loaders and
	// separately registered resources keep their own material lifetimes.
	public void ReleaseTextures()
	{
		ReleaseResidentMaps( owner );
		foreach ( var entry in textures.Values ) entry.Texture?.Dispose();
		textures.Clear();
		streamed.Clear();
		materialMaps.Clear();
		pending.Clear();
	}

	static Unity.TextureMipSource MipSource( TextureSource source ) => Unity.TextureMipSource.TryCreate(
		source.Header.Width, source.Header.Height, source.Header.MipCount, (Unity.TextureFormat)source.Header.Format,
		new( source.Payload.Offset, source.Payload.Size ) );
}
