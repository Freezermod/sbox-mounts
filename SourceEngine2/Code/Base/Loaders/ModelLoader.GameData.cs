using Sandbox.Mounting;
using System.Globalization;
using System.Text.Json.Nodes;

namespace SourceEngine2.Base;

sealed partial class ModelLoader
{
	void IModelDataSource.ResolveModelData( JsonObject data )
	{
		if ( data["prop_data"] is JsonObject props )
			ResolveProps( data, props );

		if ( data["break_list"] is JsonArray pieces )
		{
			// A fixed shattered pane is a replacement for the window, not a loose shard.
			var window = (string)data["prop_data"]?["base"] == "Glass.Window";
			for ( int i = pieces.Count - 1; i >= 0; i-- )
			{
				if ( pieces[i] is not JsonObject piece ||
					(window && (bool?)piece["force_motion_disabled"] == true) ||
					content.FindDependency( (string)piece["model"], ResourceType.Model ) is not { } model )
				{
					pieces.RemoveAt( i );
					continue;
				}

				piece["model"] = model;
				piece["collision_tags"] ??= (string)piece["collision_group_override"] == "interactive" ? "interactive" : "debris";
			}
		}

		if ( data["break_command_list"] is JsonArray commands )
		{
			foreach ( var command in commands )
			{
				if ( (string)command?["break_command"] != "break_create_particle" ) continue;
				if ( content.FindDependency( (string)command["name"], ResourceType.PrefabFile ) is { } effect )
					command["name"] = effect;
				if ( content.FindDependency( (string)command["cp0_model"], ResourceType.Model ) is { } model )
					command["cp0_model"] = model;
			}
		}
	}

	void ResolveProps( JsonObject data, JsonObject props )
	{
		var settings = (string)props["base"] is { Length: > 0 } name ? content.Props.Find( name ) : PropLibrary.Settings.Empty;
		// Zero explicitly disables breaking. Only -1 inherits health.
		if ( settings.Health >= 0 && float.TryParse( props["health"]?.ToString(), CultureInfo.InvariantCulture, out var health ) && health == -1 )
			props["health"] = settings.Health;

		if ( (string)data["fire_interactions"]?["flammable"] == "yes" )
			props["flammable"] = true;

		var explosion = data["explosion_behavior"];
		var damage = (float?)explosion?["explosive_damage"] ?? settings.Damage;
		var radius = (float?)explosion?["explosive_radius"] ?? settings.Radius;
		if ( damage > 0 && radius > 0 )
		{
			props["explosive"] = true;
			props["explosive_damage"] = damage;
			props["explosive_radius"] = radius;
		}
	}
}
