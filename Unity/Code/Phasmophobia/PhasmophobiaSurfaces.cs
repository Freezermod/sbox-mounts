using System;
using System.Collections.Generic;
using UnityMount.Formats;

namespace UnityMount.Phasmophobia;

// Collision surfaces are independent of the shader and its metallic/smoothness maps.
internal sealed class PhasmophobiaSurfaces( Workspace content, UnityScene scene )
{
	readonly Dictionary<Asset, string> names = [];
	readonly Dictionary<long, ObjectRef> materials = [];

	public void IndexRenderers()
	{
		foreach ( var (renderer, _) in scene.Renderers() )
			if ( renderer.Materials.Length == 1 ) materials[renderer.Object] = renderer.Materials[0];
	}

	string Name( Asset? source )
	{
		if ( source is not { } asset ) return "";
		if ( names.TryGetValue( asset, out var name ) ) return name;
		using var reader = asset.Open();
		return names[asset] = reader.Text();
	}

	static string Tagged( string tag ) => tag switch
	{
		"Wood" or "OldWood" or "Stairs" => "wood",
		"Metal" or "Truck" => "metal",
		"Glass" => "glass",
		"Carpet" => "fabric",
		"Vinyl" => "plastic",
		"Concrete" or "Heavyconcrete" => "default",
		"Grass" => "grass",
		"Gravel" or "Snow" => "dirt",
		"Ball" => "rubber",
		_ => null
	};

	public string ForObject( long id, Asset? propMaterial = null )
	{
		// A collider manager often sits one or two levels below the actual prefab.
		for ( var depth = 0; depth < 4 && scene.Nodes.TryGetValue( id, out var node ); depth++, id = scene.Parent( id ) )
		{
			if ( node.Name.StartsWith( "ROOM_", StringComparison.Ordinal ) || node.Name.StartsWith( "AREA_", StringComparison.Ordinal ) ) break;
			if ( Tagged( node.Tag ) is { } tagged ) return tagged;
			if ( scene.PropDrops.TryGetValue( id, out var clip ) &&
				Identify( Name( content.Resolve( scene.File, clip, UnityClass.AudioClip ) ) ) is { } drop ) return drop;
			if ( propMaterial != null && Identify( Name( propMaterial ), true ) is { } prop ) return prop;
			if ( materials.TryGetValue( id, out var material ) &&
				Identify( Name( content.Resolve( scene.File, material, UnityClass.Material ) ), true ) is { } surface ) return surface;
			if ( Identify( node.Name ) is { } inferred ) return inferred;
			if ( scene.IsMovableProp( id ) ) break;
			if ( node.Tag == "Door" ) return "wood";
		}
		return "default";
	}

	static string Identify( string name, bool materialOnly = false )
	{
		if ( string.IsNullOrEmpty( name ) ) return null;
		var text = name.ToLowerInvariant();
		bool Has( params ReadOnlySpan<string> terms )
		{
			foreach ( var term in terms )
				if ( text.Contains( term, StringComparison.Ordinal ) ) return true;
			return false;
		}

		if ( Has( "plastic", "vinyl" ) ) return "plastic";
		if ( Has( "glass", "mirror" ) ) return "glass";
		if ( Has( "metal", "steel", "iron_", "aluminium", "brass", "chrome" ) ) return "metal";
		if ( Has( "wood", "parquet", "timber", "plywood" ) ) return "wood";
		if ( Has( "concrete", "brick", "plaster", "stone", "asphalt", "tarmac", "drywall" ) ) return "default";
		if ( Has( "carpet", "fabric", "cloth", "leather" ) ) return "fabric";
		if ( Has( "ceramic", "porcelain", "tiles" ) ) return "ceramic";
		if ( Has( "rubber", "basketball", "tyre", "shoes", " shoe", "dogtoy", "football" ) ) return "rubber";
		if ( Has( "cardboard", "paper" ) && !Has( "wallpaper" ) ) return "cardboard";
		if ( Has( "grass", "lawn" ) ) return "grass";
		if ( Has( "gravel", "dirt_", "soil", "mud_" ) ) return "dirt";
		if ( materialOnly ) return null;

		if ( Has( "cushion", "plush", "pillow", "blanket", "curtain", "towel", "sofa", "mattress", "doormat", "bath mat", "sponge", "loofah", "bandage", "diaper" ) ||
			text.StartsWith( "rug", StringComparison.Ordinal ) ) return "fabric";
		if ( Has( "remote", "shower_gel", "bleach", "shampoo", "fridgemagnet", "teaset", "toothbrush", "keyboard",
			"water_bottle", "ketchup", "hair_cream", "medicine_pills", "sippycup", "cassette", "lunchbox", "controller", "mobilephone", "single_pen_" ) ) return "plastic";
		if ( Has( "wine_bottle", "wine-bottle", "beer_bottle", "oil_bottle", "preserves_jar", "windowpane", "whiskey_bottle", "pepper_small_shaker", "spice jar" ) ) return "glass";
		if ( text.StartsWith( "locker", StringComparison.Ordinal ) || Has( "celldoor", "cell_door", "corridor_divider", "gate_", "radiator", "pipe", "faucet", "hinge", "ventilation",
			"cutlery", "knife", "spoon", "fork", "screwdriver", "wrench", "hammer", "aerosol", "empty_can", "pan_lid", "handcuff", "dumbell",
			"tin_can", "mess_tin", "paint_can", "jerry_can", "fry_pan", "napkin_dispenser", "energydrink", "scissors", "mainkey", "carkey" ) ) return "metal";
		if ( Has( "bookcase", "cabinet", "drawer", "wardrobe", "plank", "picture_frame", "pencil", "clipboard", "furniture", "drumstick", "toy-blocks" ) ) return "wood";
		if ( Has( "book", "magazine", "toilet_roll", "carton" ) ) return "cardboard";
		if ( Has( "mug", "vase", "toiletbowl", "pottery" ) ) return "ceramic";
		return null;
	}

	public string[] TerrainLayers( UnityTerrain terrain )
	{
		return Array.ConvertAll( terrain.Layers, layer => Identify( Name( layer ), true ) ?? "dirt" );
	}
}
