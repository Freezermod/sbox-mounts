using System;

namespace Source1.Portal;

[Title( "Personality Core" )]
public sealed class PersonalityCore : Device
{
	[Property] public string Voice { get; set; }
	[Property] public string DisplayName { get; set; }

	string[] _lines;
	int _next;
	internal SoundHandle Speech { get; private set; }
	internal string Line { get; private set; }
	internal string[] Lines => _lines ??= Sounds.EventNames( Mount )
		.Where( name => name.StartsWith( Voice, StringComparison.Ordinal ) && int.TryParse( name.AsSpan( Voice.Length ), out _ ) )
		.OrderBy( name => int.Parse( name.AsSpan( Voice.Length ) ) ).ToArray();
	protected override IPressable.Tooltip Prompt => new( "Talk", "chat", DisplayName );

	protected override void Use()
	{
		if ( Lines.Length == 0 ) return;
		Speak( Lines[_next] );
		_next = (_next + 1) % Lines.Length;
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void Speak( string line )
	{
		if ( Application.IsDedicatedServer ) return;
		Speech?.Stop();
		Line = line;
		Speech = GameObject.PlaySound( Sounds.Sound( line, Mount ) );
	}

	protected override void OnDisabled() => Speech?.Stop();
}
