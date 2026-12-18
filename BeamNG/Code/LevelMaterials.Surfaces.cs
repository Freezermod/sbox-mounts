using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace BeamNG;

internal sealed partial class LevelMaterials
{
	enum Kind : byte { Default, Grass, Dirt, Wood, Metal, Glass, Plastic, Rubber, Fabric, Cardboard, Ceramic }
	readonly Dictionary<string, string> groundModels = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<string, float> foliageRates = new( StringComparer.OrdinalIgnoreCase );
	readonly Surface[] surfaces = Enum.GetNames<Kind>().Select( name =>
		GameResource.Load<Surface>( $"surfaces/{name.ToLowerInvariant()}.surface" ) ).ToArray();

	void ReadGroundModels()
	{
		if ( archives.Find( "art/groundmodels.json" ) is not { } entry ) return;
		try
		{
			using var data = LevelArchives.ReadJson( entry );
			foreach ( var model in data.RootElement.EnumerateObject() )
			{
				groundModels[model.Name] = model.Name;
				// Scale BeamNG's relative flow resistance to mild linear drag in 1/s.
				if ( model.Value.Text( "collisiontype" ) is "FOLIAGE" or "FOLIAGE_THIN" )
					foliageRates[model.Name] = Math.Clamp( model.Value.Number( "flowConsistencyIndex", 200 ) / 1000f, 0.1f, 0.8f );
				foreach ( var alias in model.Value.Array( "aliases" ) )
					foreach ( var key in alias.GetString().Split( ',' ) ) groundModels[key.Trim()] = model.Name;
			}
		}
		catch ( JsonException e )
		{
			BeamNGMount.Logger.Warning( $"Could not parse ground model aliases. {e.Message}" );
		}
	}

	public float FoliageRate( string symbol, string path )
	{
		var folder = Path.GetDirectoryName( path )?.Replace( '\\', '/' ) ?? "";
		var ground = Definition( symbol, folder ).Definition.Text( "groundType" ) ?? symbol;
		if ( foliageRates.TryGetValue( groundModels.GetValueOrDefault( ground ) ?? ground, out var rate ) ) return rate;
		return ground.ToUpperInvariant() switch
		{
			"LEAVES_THIN" or "FOLIAGE_THIN" => 0.2f,
			"LEAVES_STRONG" or "FOLIAGE" => 0.5f,
			"BRANCHES_STRONG" => 0.8f,
			_ => 0
		};
	}

	Kind? Resolve( string ground )
	{
		if ( string.IsNullOrWhiteSpace( ground ) ) return null;
		var canonical = groundModels.GetValueOrDefault( ground );
		return Infer( canonical ?? ground ) ?? (canonical != null ? Kind.Default : null);
	}

	static Kind? Infer( string label )
	{
		if ( label == null ) return null;
		foreach ( var word in label.ToLowerInvariant().Split( '_', '-', '.', ' ' ) )
		{
			switch ( word )
			{
				case "concrete" or "asphalt" or "rock" or "stone" or "brick" or "cobblestone" or "road": return Kind.Default;
				case "grass" or "forest" or "foliage" or "leaves": return Kind.Grass;
				case "dirt" or "sand" or "gravel" or "mud" or "snow" or "snowbank" or "slush": return Kind.Dirt;
				case "wood" or "wooden" or "branches" or "bark" or "tree" or "trunk" or "timber": return Kind.Wood;
				case "metal" or "steel" or "iron" or "guardrail" or "container": return Kind.Metal;
				case "glass" or "window" or "windows": return Kind.Glass;
				case "plastic": return Kind.Plastic;
				case "rubber" or "tire" or "tyre": return Kind.Rubber;
				case "fabric" or "cloth": return Kind.Fabric;
				case "cardboard": return Kind.Cardboard;
				case "ceramic": return Kind.Ceramic;
			}
		}
		return null;
	}

	public Surface[] TerrainSurfaces( TerrainData terrain ) => terrain.MaterialNames.Select( name =>
		surfaces[(int)(Resolve( terrainLayers.GetValueOrDefault( name ).Text( "groundmodelName" ) ) ?? Infer( name ) ?? Kind.Default)] ).ToArray();

	public byte SurfaceId( string symbol, string path, byte fallback = 0 )
	{
		var folder = Path.GetDirectoryName( path )?.Replace( '\\', '/' ) ?? "";
		var definition = Definition( symbol, folder ).Definition;
		return (byte)(Resolve( definition.Text( "groundType" ) ) ?? Infer( symbol ) ??
			Infer( definition.Text( "annotation" ) ) ?? Infer( Path.GetFileNameWithoutExtension( path ) ) ?? (Kind)fallback);
	}

	public void RegisterSurfaces( ModelBuilder builder )
	{
		foreach ( var surface in surfaces ) builder.AddSurface( surface );
	}

	public Surface SurfaceAt( byte id ) => surfaces[id];
}
