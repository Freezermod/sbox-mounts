using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityMount.Phasmophobia;

namespace UnityMount.Resources;

internal sealed partial class UnitySurfaces
{
	// Prop models are cached across map switches. Keep their streamed bindings
	// available so only the active scene holds the extra full mip chains.
	readonly Dictionary<StreamedMap, Texture> resident = [];
	readonly Queue<StreamedMap> uploads = [];
	MountedTextureQuality owner;
	int residentBudget, plannedCount;

	internal void PreparePropMaps( MountedTextureQuality component, int budget )
	{
		if ( owner == component && residentBudget == budget && plannedCount == streamed.Count ) return;
		ReleasePropMaps( owner );
		owner = component;
		residentBudget = budget;
		plannedCount = streamed.Count;
		if ( budget == 0 ) return;

		// Prefer small complete sets. A large atlas stays under native streaming
		// control even when the user has temporarily reduced the quality limit.
		foreach ( var map in streamed.Values.OrderBy( m => m.Source.Payload.Size ) )
		{
			var header = map.Source.Header;
			if ( Math.Max( header.Width, header.Height ) > 1024 || map.Bindings.Count == 0 ) continue;
			if ( map.Source.Payload.Size > budget ) break;
			budget -= map.Source.Payload.Size;
			uploads.Enqueue( map );
		}
	}

	internal void UploadPropMap( MountedTextureQuality component )
	{
		if ( component != owner || !uploads.TryDequeue( out var map ) ) return;
		try
		{
			var previous = textures[map.Key].Texture;
			var next = Upload( map.Source.Load(), $"{map.Name}/resident_{previous.Width}", requestedLimit );
			if ( next is not { IsError: false } ) return;
			ReplaceBindings( map, previous, next );
			resident.Add( map, next );
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException )
		{
			warn( $"Cannot preload {map.Name}. {error.Message}" );
		}
	}

	internal void ReleasePropMaps( MountedTextureQuality component )
	{
		if ( component != owner ) return;
		uploads.Clear();
		foreach ( var (map, texture) in resident )
			ReplaceBindings( map, texture, textures[map.Key].Texture );
		// Material copies may still reference these wrappers after the scene closes.
		resident.Clear();
		owner = null;
	}

	static void ReplaceBindings( StreamedMap map, Texture previous, Texture next )
	{
		foreach ( var (material, slot) in map.Bindings )
			if ( material.IsValid() && material.GetTexture( slot ) == previous ) material.Set( slot, next );
	}
}
