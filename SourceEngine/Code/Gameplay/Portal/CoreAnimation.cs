namespace Source1.Portal;

[Hide]
public sealed class CoreAnimation : Component
{
	[Property] public string Idle { get; set; }

	readonly AnimationPlayer _animation = new();
	(string, bool)[] _clips;
	PersonalityCore _speaker;
	SoundHandle _speech;
	readonly Dictionary<string, List<Gesture>> _dialogue = [];
	record struct Gesture( string Layer, string Clip, float Start, float Duration, FaceScene.Key[] Ramp );

	protected override void OnUpdate()
	{
		if ( Application.IsDedicatedServer ) return;
		var model = GetComponent<MountedModel>();
		if ( !model.Renderer.Model.IsValid() ) return;
		if ( _clips is null )
		{
			_speaker = GetComponent<PersonalityCore>();
			_clips = [(Idle, true), ("turn", false)];
			if ( _speaker.IsValid() && model.MountName == "portal2" )
				PrepareDialogue( model.SourceMount, ModelSequences.Of( model.Renderer.Model ) );
		}
		if ( !_animation.Ensure( model.Renderer, _clips ) ) return;

		if ( _speaker.IsValid() )
		{
			if ( _speaker.Speech != _speech )
			{
				_speech = _speaker.Speech;
				if ( model.MountName == "portal" ) _animation.Play( "turn", restart: true );
			}
			if ( _animation.Current == "turn" && _animation.Finished ) _animation.Play( Idle );
			if ( _animation.OverlayLayers.Count > 0 ) UpdateDialogue();
		}
		_animation.Tick();
	}

	// The same voice can have several simultaneous gestures, e.g. a nod and an eyelid motion.
	// Reuse a layer for non-overlapping events, keeping additive and absolute poses separate.
	void PrepareDialogue( SourceGameMount mount, ModelSequences sequences )
	{
		var layers = new Dictionary<string, List<string>>();
		foreach ( var line in _speaker.Lines )
		{
			var scene = mount.FacialScene( $"scenes/npc/{line.Replace( '.', '/' )}.vcd" );
			if ( scene is null ) continue;
			var ends = new Dictionary<string, float>();
			// Faceposer gesture and sequence events.
			foreach ( var e in scene.Events.Where( e => e.Type is 6 or 7 ).OrderBy( e => e.Start ) )
			{
				if ( e.End <= e.Start || sequences.Get( e.Parameter ) is not { } sequence ) continue;
				var slot = 0;
				string layer;
				do layer = $"{(sequence.Delta ? "gesture" : "pose")}{slot++}";
				while ( ends.TryGetValue( layer, out var end ) && end > e.Start );
				ends[layer] = e.End;
				if ( !layers.TryGetValue( layer, out var clips ) ) layers[layer] = clips = [];
				clips.Add( sequence.Name );
				if ( !_dialogue.TryGetValue( line, out var events ) ) _dialogue[line] = events = [];
				events.Add( new( layer, sequence.Name, e.Start - scene.SpeechStart, e.End - e.Start, e.Ramp ) );
			}
		}
		_animation.OverlayLayers = layers.ToDictionary( x => x.Key, x => (IReadOnlyList<string>)x.Value.Distinct().ToArray() );
		_animation.TimeControlledOverlays = layers.Keys;
	}

	void UpdateDialogue()
	{
		foreach ( var layer in _animation.OverlayLayers.Keys )
			_animation.StopOverlay( layer );
		if ( _speech is not { IsPlaying: true } || !_dialogue.TryGetValue( _speaker.Line, out var events ) ) return;

		var time = _speech.Time;
		foreach ( var e in events )
		{
			var elapsed = time - e.Start;
			if ( elapsed < 0 || elapsed >= e.Duration ) continue;
			var weight = e.Ramp.Length == 0 ? 1 : FaceScene.Sample( e.Ramp, elapsed, e.Duration, 0 );
			_animation.SampleOverlay( e.Layer, e.Clip, elapsed / e.Duration, weight );
		}
	}

	protected override void OnDestroy() => _animation.Dispose();
}
