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

	public void SelectDetail( UnityScene scene, PhasmophobiaObjects objects )
	{
		if ( PhasmophobiaMount.StreamTextures ) return;
		var limit = TextureLimit();
		textureSizes = SurfaceDetail.Select( content, scene, objects, limit,
			PhasmophobiaMount.SurfaceBudgetMb, PhasmophobiaMount.NormalBudgetMb );
	}

	sealed class StreamedMap( (Asset, int) key, TextureSource source, string name )
	{
		public readonly (Asset, int) Key = key;
		public readonly TextureSource Source = source;
		public readonly string Name = name;
		public readonly List<(Material Material, string Slot)> Bindings = [];
	}

	readonly Dictionary<Texture, StreamedMap> streamed = [];
	readonly Queue<Texture> pending = [];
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
			var width = texture.Width;
			var height = texture.Height;
			// A complete BC mip chain costs about 4/3 of its top level.
			var divisor = map.Source.Header.Format is 10 or 26 ? 6 : 3;
			while ( Math.Max( width, height ) > target || (long)width * height * 4 / divisor > budget )
			{
				width >>= 1;
				height >>= 1;
				if ( Math.Max( width, height ) < 256 ) break;
			}
			var size = Math.Max( width, height );
			if ( size < 256 ) continue;
			budget -= Math.Max( width, 1 ) * Math.Max( height, 1 ) * 4 / divisor;
			result.Add( (texture, size) );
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
	internal bool UpdateResolution( int limit )
	{
		if ( limit != requestedLimit )
		{
			requestedLimit = limit;
			pending.Clear();
			foreach ( var (texture, map) in streamed )
			{
				var header = map.Source.Header;
				var size = Math.Max( header.Width, header.Height );
				for ( var i = 1; i < header.MipCount && size > limit; i++ ) size >>= 1;
				if ( size != Math.Max( texture.Width, texture.Height ) ) pending.Enqueue( texture );
			}
		}
		for ( var i = 0; i < 12 && pending.TryDequeue( out var previous ); i++ )
		{
			var map = streamed[previous];
			try
			{
				var next = StreamTexture( content, map.Source, map.Name, limit );
				if ( next is not { IsError: false } || next == previous ) continue;
				foreach ( var (material, slot) in map.Bindings )
					if ( material.IsValid() && material.GetTexture( slot ) == previous ) material.Set( slot, next );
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
		foreach ( var entry in textures.Values ) entry.Texture?.Dispose();
		textures.Clear();
		streamed.Clear();
		materialMaps.Clear();
		pending.Clear();
	}

	static Texture StreamTexture( Workspace workspace, TextureSource source, string name, int limit )
	{
		if ( source.Levels() is not { } levels ) return null;
		var header = source.Header;
		var first = 0;
		while ( first + 1 < levels.Length && (Math.Max( header.Width, header.Height ) >> first) > limit ) first++;
		var width = Math.Max( 1, header.Width >> first );
		var height = Math.Max( 1, header.Height >> first );
		var payload = source.Payload;
		return Sandbox.Texture.Create( width, height, PixelFormat( header ) ).WithName( $"{name}/mip_{first}" )
			.WithMipSource( levels.Length - first, request =>
			{
				using var stream = workspace.Open( payload.Path );
				foreach ( var mip in request )
				{
					var (offset, size) = levels[first + mip.Level];
					if ( mip.Data.Length != size || payload.Offset + offset > stream.Length - size )
						throw new IOException( $"Invalid Unity texture mip in {payload.Path}" );
					if ( stream.Position != payload.Offset + offset ) stream.Position = payload.Offset + offset;
					stream.ReadExactly( mip.Data );
				}
			} ).Finish();
	}
}
