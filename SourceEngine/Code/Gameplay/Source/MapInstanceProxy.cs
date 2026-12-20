using System;

namespace Source1;

/// <summary>
/// func_instance_io_proxy: Hammer instances talk to the map through it. An input named
/// OnProxyRelayN fires the proxy's own OnProxyRelayN output (Portal 2 reaches its
/// global_ents environment relays, and so its exposure settings, this way).
/// </summary>
public sealed class MapInstanceProxy : Component, IMapInput, IMapOutputs
{
	[Property] public List<string> RelayNames { get; set; } = [];
	[Property] public List<MapOutputConnection> Relays { get; set; } = [];

	void IMapOutputs.Wire( Func<string, bool, Doo> output )
	{
		Relays = RelayNames.Select( name => new MapOutputConnection { Action = output( name, true ) } ).ToList();
	}

	public void Relay( int index, GameObject user )
	{
		if ( index < 0 || index >= Relays.Count || Relays[index]?.Action is null ) return;
		Relays[index].Fire( this, user );
	}

	Doo.Block IMapInput.BuildInput( string input, string parameter, bool hasUser )
	{
		var index = RelayNames.FindIndex( name => name.Equals( input, StringComparison.OrdinalIgnoreCase ) );
		return index < 0 ? null : this.Call( nameof( Relay ), new Doo.LiteralExpression { LiteralValue = index }, MapInputs.User( hasUser ) );
	}
}
