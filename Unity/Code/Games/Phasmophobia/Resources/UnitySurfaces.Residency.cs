using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityMount.Phasmophobia;

namespace UnityMount.Resources;

internal sealed partial class UnitySurfaces
{
	// Cached scenes keep their streamable bindings. Only the active map
	// needs a static copy of the selected compressed mip chains.
	readonly Dictionary<StreamedMap, Texture> resident = [];
	readonly Queue<(StreamedMap Map, int Limit)> uploads = [];
	readonly Dictionary<StreamedMap, int> closeups = [];
	readonly Dictionary<StreamedMap, Texture> detail = [];
	readonly Queue<(StreamedMap Map, int Limit)> promotions = [];
	MountedTextureQuality owner;
	long residentBudget;
	int plannedCount;

	internal void PrepareResidentMaps( MountedTextureQuality component, int resolution, long budget )
	{
		if ( owner == component && requestedLimit == resolution && residentBudget == budget && plannedCount == streamed.Count ) return;
		if ( owner != component ) ReleaseResidentMaps( owner );
		owner = component;
		residentBudget = budget;
		plannedCount = streamed.Count;
		requestedLimit = resolution;
		var limits = budget > 0 ? SelectResidentMaps( budget ) : [];
		// A model loaded later can add new textures. Preserve existing uploads
		// whose selected resolution and fallback binding are unchanged.
		uploads.Clear();
		closeups.Clear();
		ApplyCloseups( component );
		foreach ( var (map, texture) in resident )
		{
			var fallback = textures[map.Key].Texture;
			if ( limits.TryGetValue( map, out var limit ) && map.Mips.TopSize( limit ) == Math.Max( texture.Width, texture.Height ) &&
				map.Mips.TopSize( PreviewLimit( resolution ) ) == Math.Max( fallback.Width, fallback.Height ) ) continue;
			ReplaceBindings( map, texture, fallback );
			texture.Dispose();
			resident.Remove( map );
		}
		PlanPreviews( limits );
		foreach ( var (map, limit) in limits )
			if ( !resident.ContainsKey( map ) ) uploads.Enqueue( (map, limit) );
	}

	Dictionary<StreamedMap, int> SelectResidentMaps( long budget )
	{
		var maps = streamed.Values.Where( m => m.Bindings.Count > 0 )
			.OrderByDescending( m => m.Bindings.Any( b => b.Slot.StartsWith( "g_tGround", StringComparison.Ordinal ) ) )
			.ThenByDescending( m => m.Bindings.Count )
			.ThenBy( m => m.Source.Payload.Size ).ToArray();
		// Give the whole map a stable floor before spending spare space on
		// larger terrain and shared atlases. Count actual compressed blocks.
		var limits = new Dictionary<StreamedMap, int>();
		foreach ( var size in new[] { 512, 1024, 2048, 4096, 8192 } )
		{
			var limit = Math.Min( size, requestedLimit );
			foreach ( var map in maps )
			{
				var cost = map.Mips.ByteCount( limit );
				if ( limits.TryGetValue( map, out var previous ) ) cost -= map.Mips.ByteCount( previous );
				if ( cost > budget ) continue;
				budget -= cost;
				limits[map] = limit;
			}
			if ( limit == requestedLimit ) break;
		}

		return limits;
	}

	internal void UploadResidentMaps( MountedTextureQuality component, int bytes )
	{
		if ( component != owner ) return;
		while ( bytes > 0 && uploads.TryDequeue( out var upload ) )
		{
			var (map, limit) = upload;
			bytes -= (int)map.Mips.ByteCount( limit );
			if ( LoadResident( map, limit, textures[map.Key].Texture ) is { } next ) resident.Add( map, next );
		}
		// Limit close-up replacements while walking. The baseline texture
		// remains bound until its higher-resolution replacement is ready.
		if ( bytes > 0 && promotions.TryDequeue( out var promotion ) )
		{
			var (map, limit) = promotion;
			if ( LoadResident( map, limit, resident[map] ) is { } next ) detail.Add( map, next );
		}
	}

	Texture LoadResident( StreamedMap map, int limit, Texture previous )
	{
		try
		{
			var next = map.Mips.CreateResident( map.Name, limit, map.Source.Payload.Path, content.Open );
			if ( next is not { IsError: false } ) return null;
			ReplaceBindings( map, previous, next );
			return next;
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			warn( $"Cannot preload {map.Name}. {error.Message}" );
			return null;
		}
	}

	// A camera turn can put the same surface either side of a mip threshold.
	// Reuse an existing upload briefly, only after all current requests have
	// been budgeted. Never queue a new upload for a retained texture.
	internal void RetainCloseups( ref int budget )
	{
		foreach ( var (map, texture) in detail )
		{
			if ( budget <= 0 ) break;
			if ( Time.Now >= map.DetailUntil ) continue;
			var size = Math.Max( texture.Width, texture.Height );
			var requested = closeups.GetValueOrDefault( map );
			if ( requested >= size ) continue;
			var cost = map.Mips.ByteCount( size );
			if ( requested > 0 ) cost -= map.Mips.ByteCount( requested );
			if ( cost > budget ) continue;
			budget -= (int)cost;
			closeups[map] = size;
		}
	}

	internal void ApplyCloseups( MountedTextureQuality component )
	{
		if ( owner != component ) return;
		promotions.Clear();
		foreach ( var (map, texture) in detail )
		{
			if ( closeups.GetValueOrDefault( map ) == Math.Max( texture.Width, texture.Height ) ) continue;
			ReplaceBindings( map, texture, resident[map] );
			texture.Dispose();
			detail.Remove( map );
		}
		foreach ( var (map, size) in closeups )
			if ( !detail.ContainsKey( map ) ) promotions.Enqueue( (map, size) );
		closeups.Clear();
	}

	internal void ReleaseResidentMaps( MountedTextureQuality component )
	{
		if ( component != owner ) return;
		uploads.Clear();
		closeups.Clear();
		ApplyCloseups( component );
		foreach ( var (map, texture) in resident )
		{
			ReplaceBindings( map, texture, textures[map.Key].Texture );
			texture.Dispose();
		}
		resident.Clear();
		owner = null;
	}

	static void ReplaceBindings( StreamedMap map, Texture previous, Texture next )
	{
		foreach ( var (material, slot) in map.Bindings )
			if ( material.IsValid() && material.GetTexture( slot ) == previous ) material.Set( slot, next );
	}
}
