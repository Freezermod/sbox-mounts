using System;
using Sandbox.Animation;

namespace Source1;

/// <summary>Builds one AG2 state machine from a model's imported clips and an entity's clip choices.</summary>
public sealed partial class AnimationPlayer : IDisposable
{
	Graph _graph;
	bool _sharedGraph;
	GroundFoot[] _feet = [];
	Vector3 _renderOrigin;
	Model _model;
	Model _unplayable;
	SkinnedModelRenderer _renderer;
	float _headYaw, _headPitch;
	TimeSince _elapsed;
	float ClipTime => _slots[_slot].Time;
	Sandbox.Npcs.BaseNpc _npc;
	SourceGameMount _npcMount;
	int _slot;
	int _interruptSlot = -1;
	static readonly string[] SlotNames = ["first", "second", "third"];
	static readonly string[] ClipKeys = ["clip0", "clip1", "clip2"];
	static readonly string[] RateKeys = ["rate0", "rate1", "rate2"];
	static readonly string[] IdleWeightNames = ["idleWeight0", "idleWeight1", "idleWeight2"];
	static readonly string[] ActionCycleNames = ["actionCycle0", "actionCycle1", "actionCycle2"];
	readonly SequenceSlot[] _slots = [new(), new(), new()];
	List<(SequenceSlot Slot, SourceModelSequenceData.Event Event)> _outgoingEvents;
	float _fade;
	ModelSequences _sequences;
	float _eventTime;
	readonly Dictionary<string, Parameter> _poses = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<string, Parameter> _layerWeights = new( StringComparer.OrdinalIgnoreCase );
	(string Target, string Release)[] _grips = [];
	readonly Dictionary<string, SourceModelSequenceData.BlendAxis> _axes = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<string, SoundEvent> _eventSounds = new();
	// Where the model's event sounds come from, null when it plays none; each is loaded the first time it fires.
	string _soundMount;
	bool _femaleSounds;
	Dictionary<string, SoundHandle> _stoppableSounds;
	string _gesture;
	int _gestureSlot;
	TimeUntil _gestureEnd;
	const float GestureFade = 0.1f;
	string[] _gestures = [];
	readonly Dictionary<string, Overlay> _overlays = new( StringComparer.OrdinalIgnoreCase );

	const string None = "none";

	/// <summary>A graph parameter's name, built once, and the value to set on the next tick.</summary>
	sealed class Parameter
	{
		public string Name;
		public string Key;
		public float Value;
	}

	// Outgoing clips keep advancing while the graph blends into the next slot.
	struct SequenceSlot()
	{
		public string Clip;
		public float Rate = 1;
		public TimeSince RateChanged;
		public float Offset;
		public readonly float Time => Offset + RateChanged * Rate;
		public SourceModelSequenceData Action;
		public float Duration;
		public bool SkipFadeIn;
	}

	sealed class Overlay
	{
		public string[] Clips = [];
		public string Clip;
		public int Slot;
		public string Selection = None;
		public bool Active;
		public bool Looping;
		public float Rate = 1;
		public Clip Animation;
		public SourceModelSequenceData Sequence;
		public float Strength = 1;
		public float FadeIn = 0.2f;
		public float FadeOut = 0.2f;
		public float Weight;
		public TimeSince Started;
		public float Offset;
		public float ClipTime => Offset + Started * Rate;
		public float Cycle
		{
			get
			{
				if ( Animation is not { Duration: > 0 } ) return 0;
				var cycle = ClipTime / Animation.Duration;
				return Looping ? cycle % 1 : Math.Clamp( cycle, 0, 1 );
			}
		}
		public float PoseWeight => Strength * Weight * (Sequence?.PoseBlend?.Weight( Cycle ) ?? 1);

		public bool Holds( string target )
		{
			if ( Sequence is null ) return false;
			foreach ( var grip in Sequence.IkTargets )
				if ( grip.TargetBone == target ) return true;
			return false;
		}
		public string IdKey;
		public string WeightKey;
		public string[] RateKeys;
	}

	/// <summary>
	/// Play sequences that carry a blend grid (movement direction, aim) as a blend over their grid cells,
	/// driven by the pose parameters their axes name. Off, a sequence plays its neutral cell.
	/// </summary>
	public bool UseBlendGrids { get; set; }
	internal IReadOnlyDictionary<string, string> SequenceStances { get; init; }
	internal string ActionBase { get; set; }
	internal Dictionary<string, SourceModelSequenceData[]> ActionLayers { get; set; } = new();
	internal IReadOnlyDictionary<string, string> GripHands { get; init; }

	/// <summary>
	/// Delta sequences played as the main one blend their grids too, as Titanfall's viewmodel idles and shots do between their
	/// hip and aimed cells by ads_blend. Off, they play their neutral cell.
	/// </summary>
	public bool UseDeltaGrids { get; set; }

	/// <summary>Additive one-shot delta sequences, such as flinch gestures; see <see cref="PlayGesture"/>.</summary>
	public IReadOnlyList<string> Gestures { get; set; } = [];

	/// <summary>
	/// Named overlay layers and the full (non-delta) clips each may play, such as an upper-body reload over locomotion.
	/// A clip blends in through its sequence's bone mask (Source weightlist), or over the whole body without one; see <see cref="PlayOverlay"/>.
	/// </summary>
	public IReadOnlyDictionary<string, IReadOnlyList<string>> OverlayLayers { get; set; } = new Dictionary<string, IReadOnlyList<string>>();

	/// <summary>The overlay that follows the base sequence's animation cycle.</summary>
	public string SynchronizedOverlay { get; set; }
	internal IReadOnlyCollection<string> TimeControlledOverlays { get; set; } = [];
	internal string SynchronizedMovementOverlay { get; set; }

	/// <summary>
	/// Bones pulled onto other bones of the final pose by two-bone IK, such as hands onto a weapon's grip bones,
	/// weighted by the active hold and the release track for each bone.
	/// </summary>
	public IReadOnlyList<(string Effector, string Target)> BoneLocks { get; set; } = [];

	/// <summary>
	/// A sequence whose first and last frames stand in for the reference pose under delta main sequences, blended by
	/// <see cref="SetLayerWeight"/> with <see cref="DeltaBaseLayer"/>: Titanfall's ACT_VM_ADS_IN, which goes from the hip
	/// pose its viewmodel idles and shots play onto to the aimed one. Its reference pose is neither. Read when the graph is built.
	/// </summary>
	public string DeltaBase { get; set; }

	/// <summary>The crouched <see cref="DeltaBase"/> (Titanfall's ACT_VM_ADS_IN with "crouch"), blended in by <see cref="DeltaBaseCrouchLayer"/>.</summary>
	public string DeltaBaseCrouch { get; set; }

	public const string DeltaBaseLayer = "delta_base";
	public const string DeltaBaseCrouchLayer = "delta_base_crouch";
	public void SetPoseParameter( string name, float value ) => Set( _poses, "pose:", name, value );

	/// <summary>The weight of a layer the graph was built with, such as <see cref="DeltaBaseLayer"/>.</summary>
	public void SetLayerWeight( string layer, float weight ) => Set( _layerWeights, "layer:", layer, weight );

	/// <summary>Drive the authored head pose from the replicated look target.</summary>
	internal void LookWithHead( Sandbox.Npcs.BaseNpc npc )
	{
		var looking = npc.Animation.IsValid() && npc.Animation.IsLooking;
		var aim = looking ? Rotation.LookAt( npc.Animation.CalculateLookPosition() - npc.EyePosition ).Angles() : default;
		var blend = Math.Clamp( Time.Delta * 6, 0, 1 );
		_headYaw = MathX.Lerp( _headYaw, looking ? Angles.NormalizeAngle( aim.yaw - npc.WorldRotation.Yaw() ) : 0, blend );
		_headPitch = MathX.Lerp( _headPitch, looking ? aim.pitch : 0, blend );
		SetPoseParameter( "head_yaw", _headYaw );
		SetPoseParameter( "head_pitch", _headPitch );
	}

	public void SetMoveYaw( Vector3 velocity, Rotation facing, float yawOffset = 0 )
	{
		var travel = velocity.WithZ( 0 );
		// The outgoing walk still samples this direction while it fades to idle.
		if ( travel.LengthSquared > 100 )
			SetPoseParameter( "move_yaw", Angles.NormalizeAngle( Rotation.LookAt( travel ).Yaw() - facing.Yaw() + yawOffset ) );
	}

	/// <summary>Ground distance per second at the same directional blend the graph is playing.</summary>
	public float GroundSpeed( SourceModelSequenceData sequence )
	{
		if ( sequence is null ) return 0;
		if ( sequence.BlendAxes is not [{ Parameter: "move_yaw" } axis] || !_poses.TryGetValue( "move_yaw", out var pose ) )
			return sequence.GroundSpeed;

		var stops = axis.Positions;
		var motion = sequence.BlendGridMovement;
		var speeds = sequence.BlendGridSpeeds;
		if ( motion.Length != stops.Length || speeds.Length != stops.Length ) return sequence.GroundSpeed;

		var yaw = Wrap( axis, pose.Value );
		for ( var i = 1; i < stops.Length; i++ )
		{
			if ( yaw > stops[i] || stops[i] <= stops[i - 1] ) continue;
			var t = Math.Clamp( (yaw - stops[i - 1]) / (stops[i] - stops[i - 1]), 0, 1 );
			var a = motion[i - 1];
			var b = motion[i];
			if ( a.IsNearlyZero() || b.IsNearlyZero() ) return MathX.Lerp( speeds[i - 1], speeds[i], t );
			// The model blends travel per cycle and cycles per second independently.
			return Vector3.Lerp( a, b, t ).Length * MathX.Lerp( speeds[i - 1] / a.Length, speeds[i] / b.Length, t );
		}
		return sequence.GroundSpeed;
	}

	public void ApplyBoneLocks( string holdLayer, string releaseLayer )
	{
		if ( _grips.Length == 0 || !_overlays.TryGetValue( holdLayer, out var hold ) ) return;
		_overlays.TryGetValue( releaseLayer, out var release );
		var clip = release is { Weight: > 0 } ? release.Animation : null;
		var cycle = release?.Cycle ?? 0;
		foreach ( var (target, channel) in _grips )
		{
			var fraction = clip is not null && clip.TryGetFloatChannel( cycle, SourceAnimations.IkRelease, channel, out var value )
				? value * release.Weight : 0f;
			var weight = hold.Holds( target ) ? hold.PoseWeight * (1 - fraction) : 0f;
			if ( clip is not null && release.Holds( target ) )
				weight += (1 - weight) * release.PoseWeight;
			_renderer.Animation.Parameters.TrySet( target, weight );
		}
	}

	static void Set( Dictionary<string, Parameter> parameters, string prefix, string name, float value )
	{
		if ( !parameters.TryGetValue( name, out var parameter ) )
			parameters[name] = parameter = new Parameter { Name = name, Key = prefix + name };
		parameter.Value = value;
	}

	public event Action<SourceModelSequenceData.Event> EventFired;

	/// <summary>Whether a clip's sound event plays; null plays them all.</summary>
	public Func<SourceModelSequenceData.Event, bool> PlaysEventSound { get; set; }
	public string Current { get; private set; }
	public bool IsReady => _graph.IsValid() && _renderer.IsValid() && _renderer.Animation.Graph == _graph && _renderer.Animation.IsValid;
	public float Duration => _slots[_slot].Duration;
	public float ClipDuration( string name )
	{
		var clips = _model?.AnimationClips();
		if ( clips is null || !clips.TryGetValue( name ?? "", out var clip ) ) return 0;
		if ( clip.Duration > 0 || !UseBlendGrids ) return clip.Duration;
		// A locomotion grid can have a single standing frame at its center and timed strides around it.
		return _sequences.Get( name )?.BlendGrid.Select( cell => clips.TryGetValue( cell, out var stride ) ? stride.Duration : 0 ).DefaultIfEmpty().Max() ?? 0;
	}
	public bool HasPendingEvent( string name ) => IsReady && Current is not null &&
		( _outgoingEvents?.Any( x => x.Event.Name == name ) == true ||
		  _sequences.Get( Current )?.Events.Any( e => e.Name == name && e.Cycle * Duration > _eventTime ) == true );

	public float Elapsed => _elapsed;
	/// <summary>Source can advance a transition once its authored fade-out begins.</summary>
	public bool InFadeOut => ClipTime >= Duration - (_sequences.Get( Current )?.FadeOut ?? 0);
	public bool Finished => ClipTime >= Duration;

	/// <summary>
	/// Builds the graph once per model, starting directly in <paramref name="initial"/> so the first clip does not blend in from another.
	/// A model with none of the choices playable is not tried again.
	/// </summary>
	public bool Ensure( SkinnedModelRenderer renderer, IEnumerable<(string Name, bool Loop)> choices, string initial = null,
		Model animationModel = null, Skeleton targetSkeleton = null, Func<Clip, Clip, Clip> retarget = null )
	{
		if ( !renderer.IsValid() || !renderer.Model.IsValid() ) return false;
		animationModel ??= renderer.Model;
		if ( !animationModel.AnimationSkeleton().IsValid() ) return false;
		if ( _renderer == renderer && _model == animationModel && _graph.IsValid() )
		{
			// A network refresh can clear the renderer's locally built graph.
			if ( renderer.Animation.Graph != _graph ) renderer.Animation.Graph = _graph;
			return true;
		}
		if ( _unplayable == animationModel ) return false;
		if ( !Prefetched( animationModel, choices ) ) return false;
		Dispose();
		_model = animationModel;
		_renderer = renderer;
		_npc = Application.IsDedicatedServer ? null : renderer.GetComponentInParent<Sandbox.Npcs.BaseNpc>();
		_npcMount = _npc?.Renderer == renderer ? Sandbox.Mounting.Directory.Get( MountContent.Of( _model ) ) as SourceGameMount : null;
		_sequences = ModelSequences.Of( _model );
		_eventSounds.Clear();
		_axes.Clear();
		_gestures = [];
		_gesture = null;
		_overlays.Clear();
		var available = choices.Where( x => !string.IsNullOrWhiteSpace( x.Name ) && HasClip( x.Name ) )
			.DistinctBy( x => x.Name, StringComparer.OrdinalIgnoreCase )
			.OrderBy( x => string.Equals( x.Name, initial, StringComparison.OrdinalIgnoreCase ) ? 0 : 1 ).ToArray();
		if ( available.Length == 0 )
		{
			_unplayable = _model;
			_model = null;
			return false;
		}

		if ( retarget is null && !Application.IsDedicatedServer )
		{
			// Not loaded here: a Titanfall soldier's sequences name thousands of sounds, decoding them all took half a minute.
			_soundMount = MountContent.Of( _model );
			_femaleSounds = _npcMount?.IsFemaleActor( _model.ResourcePath ) == true;
			foreach ( var evt in available.Select( x => _sequences.Get( x.Name ) ).OfType<SourceModelSequenceData>().SelectMany( s => s.Events ) )
				if ( evt.Name == "AE_CL_STOPSOUND" && !string.IsNullOrWhiteSpace( evt.Options ) )
					(_stoppableSounds ??= new( StringComparer.OrdinalIgnoreCase )).TryAdd( evt.Options, null );
		}
		else
			_soundMount = null;

		// Plain sequence players only differ by their ordered clips and looping flags.
		_sharedGraph = targetSkeleton is null && retarget is null && !UseBlendGrids
			&& SequenceStances is null && Gestures.Count == 0 && OverlayLayers.Count == 0 && BoneLocks.Count == 0 && ActionLayers.Count == 0;
		if ( _npc?.Renderer == renderer && renderer.GameObject != _npc.GameObject && retarget is null
			&& _model.AnimationClips().GroundBones is { Length: > 0 } feet )
		{
			_feet = feet.Where( bone => _model.Bones.GetBone( bone )?.Parent?.Parent is not null && _model.Bones.GetBone( GroundFoot.Pad( bone ) ) is not null && _model.Bones.GetBone( GroundFoot.Ankle( bone ) ) is not null )
				.Select( bone => new GroundFoot( bone ) ).ToArray();
			_renderOrigin = renderer.LocalPosition;
			_sharedGraph = false;
		}
		Graph Build() => BuildGraph( available, targetSkeleton, retarget );
		_graph = _sharedGraph ? _model.AnimationClips().GetPlaybackGraph( available, Build ) : Build();
		renderer.Animation.Graph = _graph;
		renderer.UseAnimGraph = true;
		// The first state is the graph's default, so the first Play lands on slot 0 without a transition.
		_slot = _slots.Length - 1;
		_interruptSlot = -1;
		Play( available[0].Name, restart: true );
		ApplySequence( renderer, snap: true );
		return true;
	}

	Model _prefetchFor;
	Task _prefetch;
	string[] _prefetchNames;
	int _prefetchBuilt;
	/// <summary>Baked clips built per frame, so the frame the graph is built in isn't also building hundreds of clips.</summary>
	const double ClipBuildBudgetMs = 4;

	/// <summary>
	/// Many clips not loaded yet are baked on a worker first, the graph built once they are: decoding a Titanfall soldier's few
	/// hundred here froze the game for seconds. A handful load as they're needed.
	/// </summary>
	bool Prefetched( Model model, IEnumerable<(string Name, bool Loop)> choices )
	{
		if ( _prefetchFor != model )
		{
			_prefetchFor = model;
			var clips = model.AnimationClips();
			var pending = GraphClips( model, choices.Select( x => x.Name ) ).Where( name => clips.ContainsKey( name ) && !clips.IsLoaded( name ) ).ToArray();
			_prefetch = pending.Length < 16 ? null
				: (Sandbox.Mounting.Directory.Get( MountContent.Of( model ) ) as SourceGameMount)?.BuiltAnimations( model.ResourcePath )?.Prefetch( pending );
			_prefetchNames = _prefetch is null ? null : pending;
			_prefetchBuilt = 0;
		}
		if ( _prefetch is { IsCompleted: false } )
			return false;
		if ( _prefetchNames is not { } names || _prefetchBuilt >= names.Length )
			return true;
		var built = model.AnimationClips();
		var timer = System.Diagnostics.Stopwatch.StartNew();
		while ( _prefetchBuilt < names.Length && timer.Elapsed.TotalMilliseconds < ClipBuildBudgetMs )
			built.TryGetValue( names[_prefetchBuilt++], out _ );
		return _prefetchBuilt >= names.Length;
	}

	/// <summary>
	/// Every clip the graph may take: the choices, the layers it plays over them (gestures, overlays, the delta bases, pose
	/// layers, each sequence's additive layers) and each one's blend cells and unlayered copy.
	/// </summary>
	IEnumerable<string> GraphClips( Model model, IEnumerable<string> choices )
	{
		var sequences = ModelSequences.Of( model );
		var queue = new Queue<string>( choices.Concat( ActionLayers.Values.SelectMany( variants => variants.Select( s => s.Name ) ) ).Concat( Gestures ).Concat( OverlayLayers.Values.SelectMany( x => x ) )
			.Concat( (model.GetData<SourceModelPoseLayerData[]>() ?? []).SelectMany( x => x.Clips ) ).Append( DeltaBase ).Append( DeltaBaseCrouch )
			.Where( x => !string.IsNullOrWhiteSpace( x ) ) );
		var seen = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		while ( queue.TryDequeue( out var name ) )
		{
			if ( !seen.Add( name ) ) continue;
			yield return name;
			yield return SourceAnimations.UnlayeredClip( name );
			yield return SourceAnimations.HoldRestClip( name );
			if ( sequences.Get( name ) is not { } sequence ) continue;
			foreach ( var next in (sequence.BlendClips ?? []).Concat( sequence.BlendGrid ?? [] ).Concat( sequence.AdditiveLayers ?? [] ) )
				if ( !string.IsNullOrWhiteSpace( next ) ) queue.Enqueue( next );
		}
	}

	bool Preparing => _prefetch is { IsCompleted: false } || _prefetchNames is { } names && _prefetchBuilt < names.Length;

	readonly List<ModelRenderer> _hidden = [];

	/// <summary>
	/// While its clips bake, the model and what rides on it (a held gun, a gun's screens) stay out of view rather than stand in
	/// the bind pose; shown again once they're in. Call every update with the model's root: what attaches meanwhile is hidden too.
	/// </summary>
	internal void HideWhilePreparing( GameObject root )
	{
		if ( !Preparing )
		{
			Reveal();
			return;
		}
		foreach ( var renderer in root.GetComponentsInChildren<ModelRenderer>() )
			if ( renderer.SceneObject.IsValid() && renderer.SceneObject.RenderingEnabled )
			{
				renderer.SceneObject.RenderingEnabled = false;
				_hidden.Add( renderer );
			}
	}

	/// <summary>Shows what <see cref="HideWhilePreparing"/> hid, wherever it's gone since (a ragdoll), as when the player is dropped first.</summary>
	internal void Reveal()
	{
		foreach ( var renderer in _hidden )
			if ( renderer.IsValid() && renderer.SceneObject.IsValid() ) renderer.SceneObject.RenderingEnabled = true;
		_hidden.Clear();
	}

	// Mounted clips decode on first lookup; a sequence that fails to decode is listed but has no clip.
	bool HasClip( string name ) => _model.AnimationClips().TryGetValue( name, out var clip ) && clip is not null;

	/// <summary>"none", then two slot keys per clip, such as reload:0 and reload:1.</summary>
	static string[] SlotKeys( IEnumerable<string> clips ) => clips.SelectMany( x => new[] { $"{x}:0", $"{x}:1" } ).Prepend( None ).ToArray();
	static string ClipOf( string key ) => key[..key.LastIndexOf( ':' )];
	static int SlotOf( string key ) => key[^1] - '0';

	/// <summary>The overlay's bone mask, switched with its selection when its clips' weightlists differ.</summary>
	GraphBuilder.Node OverlayMask( GraphBuilder builder, string[] keys, GraphBuilder.Node id )
	{
		var masks = new Dictionary<string, GraphBuilder.Node>();
		GraphBuilder.Node Mask( string clip )
		{
			var name = _sequences.Get( clip ).BoneMask ?? "";
			if ( !masks.TryGetValue( name, out var mask ) )
				masks[name] = mask = name == "" ? builder.BoneMask( 1f ) : builder.BoneMask( name );
			return mask;
		}
		var options = keys.Skip( 1 ).Select( key => (key, Mask( ClipOf( key ) )) ).ToArray();
		return masks.Count == 1 ? masks.Values.First()
			: builder.BoneMaskSelector( id, builder.BoneMask( 0f ), options, new() { SwitchDynamically = true, BlendTime = 0.15f } );
	}

	/// <summary>
	/// Plays a clip from <see cref="OverlayLayers"/> on the named layer, fading in by the sequence's fadein; a one-shot fades out
	/// on its own at the end. <paramref name="loop"/> overrides the sequence's looping. Returns false when the layer cannot play it.
	/// </summary>
	public bool PlayOverlay( string layer, string clip, float rate = 1, bool restart = false, bool? loop = null, bool fade = true, float weight = 1 )
	{
		if ( !_overlays.TryGetValue( layer ?? "", out var overlay ) || !overlay.Clips.Contains( clip ) )
			return false;

		if ( overlay.Clip != clip || restart || !overlay.Active && overlay.Weight <= 0 )
		{
			var sequence = _sequences.Get( clip );
			overlay.Clip = clip;
			overlay.Slot = 1 - overlay.Slot;
			overlay.Selection = $"{clip}:{overlay.Slot}";
			overlay.Started = 0;
			overlay.Offset = 0;
			overlay.Looping = loop ?? sequence.Looping;
			overlay.Animation = _model.AnimationClips()[clip];
			overlay.Sequence = sequence;
			overlay.FadeIn = fade ? MathF.Max( sequence.FadeIn, 0.05f ) : 0;
			overlay.FadeOut = fade ? MathF.Max( sequence.FadeOut, 0.05f ) : 0;
		}

		overlay.Active = true;
		overlay.Strength = Math.Clamp( weight, 0, 1 );
		rate = Math.Clamp( rate, 0.01f, 4 );
		if ( overlay.Rate != rate )
		{
			overlay.Offset = overlay.ClipTime;
			overlay.Started = 0;
			overlay.Rate = rate;
		}
		return true;
	}

	internal void SampleOverlay( string layer, string clip, float cycle, float weight = 1 )
	{
		if ( PlayOverlay( layer, clip, loop: true, fade: false, weight: weight ) )
			_renderer.Animation.Parameters.TrySet( $"overlay_cycle:{layer}", Math.Clamp( cycle, 0, 1 ) );
	}

	/// <summary>Fades the named overlay layer out.</summary>
	public void StopOverlay( string layer )
	{
		if ( _overlays.TryGetValue( layer ?? "", out var overlay ) )
			overlay.Active = false;
	}

	/// <summary>How far the named overlay layer has faded in.</summary>
	public float OverlayWeight( string layer ) => _overlays.TryGetValue( layer ?? "", out var overlay ) ? overlay.Weight : 0;

	/// <summary>The clip the named overlay layer is showing, until it has faded out.</summary>
	public string OverlayClip( string layer ) => _overlays.TryGetValue( layer ?? "", out var overlay ) && (overlay.Active || overlay.Weight > 0) ? overlay.Clip : null;

	/// <summary>Layers a one-shot additive gesture from <see cref="Gestures"/> over whatever is playing.</summary>
	public bool PlayGesture( string name )
	{
		if ( !_gestures.Contains( name ) || !_model.AnimationClips().TryGetValue( name, out var clip ) )
			return false;
		_gestureSlot = 1 - _gestureSlot;
		_gesture = $"{name}:{_gestureSlot}";
		_gestureEnd = clip.Duration;
		return true;
	}

	/// <summary>Temporarily shows a silent action while the underlying action and its events keep advancing.</summary>
	internal bool TryInterruptAction( string name )
	{
		if ( _slots[_slot].Action is null || !ActionLayers.TryGetValue( name, out var variants ) || variants.Length != 1 ) return false;
		var action = variants[0];
		if ( action.Looping || action.Events.Length != 0 ) return false;
		var slot = ((_interruptSlot < 0 ? _slot : _interruptSlot) + 1) % _slots.Length;
		if ( slot == _slot ) slot = (slot + 1) % _slots.Length;
		_slots[slot] = new() { Clip = action.Name, Action = action, Duration = ClipDuration( action.Name ), RateChanged = 0 };
		_interruptSlot = slot;
		return true;
	}

	public void Play( string name, float rate = 1, bool restart = false, bool blend = false, string finishEvent = null, bool continueAction = false )
	{
		if ( _model?.AnimationClips().ContainsKey( name ?? "" ) != true ) return;
		if ( Current != name || restart )
		{
			// Flush the last interval before changing clips, including cycle-one
			// events when the caller switches to idle on the finishing frame.
			if ( Current is not null ) DispatchEvents();
			// A new shot can restart the clip just before the previous round ejects.
			// Keep sampling that event on the outgoing clip's original playback clock.
			if ( finishEvent is not null && Current == name && _sequences.Get( name ) is { } repeated )
			{
				var slotAtRestart = _slots[_slot];
				foreach ( var evt in repeated.Events )
					if ( evt.Name == finishEvent && evt.Cycle * slotAtRestart.Duration > _eventTime )
						(_outgoingEvents ??= []).Add( (slotAtRestart, evt) );
			}
			var previous = _slots[_slot].Action;
			var outgoing = previous ?? _sequences.Get( Current ?? "" );
			var action = ActionLayers.TryGetValue( name, out var variants )
				? variants.Length == 1 ? variants[0] : _sequences.Get( ModelSequences.Pick( variants, Random.Shared, previous?.Name ) )
				: null;
			var incoming = action ?? _sequences.Get( name );
			// The action already blends from its base pose using the authored fade.
			var fromActionBase = action is not null && Current == ActionBase;
			_fade = incoming is null || outgoing is null ? 0.08f
				: !blend && (incoming.Snap || fromActionBase) ? 0 : MathF.Min( outgoing.FadeOut, incoming.FadeIn );
			Current = name;
			var played = action?.Name ?? name;
			_elapsed = 0;
			_eventTime = -0.0001f;
			_slot = ((_interruptSlot < 0 ? _slot : _interruptSlot) + 1) % SlotNames.Length;
			_interruptSlot = -1;
			_slots[_slot] = new() { Clip = played, Action = action, SkipFadeIn = outgoing is null || (continueAction && previous is not null), Duration = ClipDuration( played ), RateChanged = 0 };
		}
		rate = Math.Clamp( rate, 0.01f, 4 );
		ref var slot = ref _slots[_slot];
		if ( rate != slot.Rate )
		{
			slot.Offset = slot.Time;
			slot.RateChanged = 0;
			slot.Rate = rate;
		}
	}

	internal void ApplySequence( SkinnedModelRenderer renderer, bool snap = false )
	{
		var parameters = renderer.Animation.Parameters;
		var visibleSlot = _slot;
		var fade = _fade;
		if ( _interruptSlot >= 0 )
		{
			ref readonly var interrupt = ref _slots[_interruptSlot];
			var remaining = interrupt.Duration - interrupt.Time;
			if ( remaining > interrupt.Action.FadeOut )
			{
				visibleSlot = _interruptSlot;
				fade = interrupt.Action.FadeIn;
			}
			else fade = interrupt.Action.FadeOut;
			if ( remaining <= 0 ) _interruptSlot = -1;
		}
		parameters.TrySet( "sequenceFade", snap ? 0f : fade );
		// Sample the action and its authored fade on the same clock, including on the frame a replicated reload arrives.
		for ( var i = 0; i < _slots.Length; i++ )
		{
			ref readonly var slot = ref _slots[i];
			parameters.TrySet( ClipKeys[i], slot.Clip ?? Current );
			parameters.TrySet( RateKeys[i], slot.Rate );
			if ( slot.Action is not { } layer ) continue;
			var time = slot.Time;
			var cycle = slot.Duration > 0 ? time / slot.Duration : 0;
			parameters.TrySet( ActionCycleNames[i], layer.Looping ? cycle % 1 : cycle.Clamp( 0, 1 ) );
			if ( layer.Snap ) continue;
			var weight = 1f;
			if ( !slot.SkipFadeIn && layer.FadeIn > 0 ) weight = MathF.Min( weight, time / layer.FadeIn );
			if ( !layer.Looping && layer.FadeOut > 0 ) weight = MathF.Min( weight, (slot.Duration - time) / layer.FadeOut );
			parameters.TrySet( IdleWeightNames[i], i == _interruptSlot ? 0f : 1 - weight.Clamp( 0, 1 ) );
		}
		parameters.TrySet( "sequence", SlotNames[visibleSlot] );
		foreach ( var pose in _poses.Values )
			parameters.TrySet( pose.Key, _axes.TryGetValue( pose.Name, out var axis ) ? Wrap( axis, pose.Value ) : pose.Value );
	}

	public void Tick()
	{
		if ( !IsReady ) return;

		// A client clock correction can move an in-progress clip behind events it already played.
		ref var currentSlot = ref _slots[_slot];
		if ( _eventTime >= 0 && currentSlot.Time < _eventTime && currentSlot.Rate > 0 )
		{
			var lost = _eventTime - currentSlot.Time;
			currentSlot.Offset += lost;
			_elapsed += lost / currentSlot.Rate;
		}

		ApplySequence( _renderer );
		if ( _feet.Length > 0 )
		{
			var origin = _renderer.WorldTransform.WithPosition( _renderer.GameObject.Parent.WorldTransform.PointToWorld( _renderOrigin ) );
			float low = 0, high = 0;
			foreach ( var foot in _feet )
			{
				float unlatch = 0;
				foreach ( var overlay in _overlays.Values )
					if ( overlay.Weight > 0 && overlay.Animation.TryGetFloatChannel( overlay.Cycle, SourceAnimations.IkRelease, foot.UnlatchChannel, out var value ) )
						unlatch = MathF.Max( unlatch, value * overlay.Weight );
				if ( foot.Update( _renderer, _npc, origin, unlatch ) is not { } contact ) continue;
				low = MathF.Min( low, contact );
				high = MathF.Max( high, contact );
			}
			const float step = 18;
			var offset = Math.Clamp( low, -step + Math.Clamp( high - low - step, 0, step ), 0 );
			_renderer.LocalPosition = _renderOrigin + Vector3.Up * MathX.Lerp( _renderer.LocalPosition.z - _renderOrigin.z, offset / origin.Scale.z, 1 - MathF.Exp( -Time.Delta * 24 ) );
		}
		var parameters = _renderer.Animation.Parameters;
		foreach ( var layer in _layerWeights.Values )
			parameters.TrySet( layer.Key, layer.Value );
		if ( _gestures.Length > 0 )
		{
			var active = _gesture is not null && _gestureEnd > 0;
			parameters.TrySet( "gesture", active ? _gesture : None );
			// Keep evaluating the transition back to the additive zero pose.
			parameters.TrySet( "gesture_weight", _gesture is not null && _gestureEnd > -GestureFade ? 1f : 0f );
		}
		foreach ( var overlay in _overlays.Values )
		{
			// A one-shot starts fading out so that it is gone as its last frame plays.
			var remaining = overlay.Looping ? float.MaxValue : ((overlay.Animation?.Duration ?? 0) - overlay.ClipTime) / overlay.Rate;
			if ( remaining <= 0 )
				overlay.Active = false;
			if ( overlay.FadeIn == 0 )
				overlay.Weight = overlay.Active ? 1 : 0;
			else if ( overlay.Sequence?.PoseBlend.HasValue == true && overlay.Active )
				overlay.Weight = 1;
			else
			{
				var target = overlay.Active ? MathF.Min( 1, remaining / overlay.FadeOut ) : 0;
				var fade = target > overlay.Weight ? overlay.FadeIn : overlay.FadeOut;
				overlay.Weight = target > overlay.Weight ? MathF.Min( target, overlay.Weight + Time.Delta / fade ) : MathF.Max( target, overlay.Weight - Time.Delta / fade );
			}
			parameters.TrySet( overlay.IdKey, overlay.Weight > 0 && overlay.Clip is not null ? overlay.Selection : None );
			parameters.TrySet( overlay.WeightKey, overlay.PoseWeight );
			parameters.TrySet( overlay.RateKeys[overlay.Slot], overlay.Rate );
		}
		DispatchEvents();
	}

	/// <summary>A pose parameter in its axis range: wrapped for periodic axes such as move_yaw, clamped otherwise.</summary>
	static float Wrap( SourceModelSequenceData.BlendAxis axis, float value )
	{
		if ( axis.Loop > 0 )
		{
			// A periodic axis can have a much narrower authored range. Wrap around its midpoint before clamping.
			var start = (axis.Min + axis.Max - axis.Loop) * 0.5f;
			value -= axis.Loop * MathF.Floor( (value - start) / axis.Loop );
		}
		return Math.Clamp( value, axis.Min, axis.Max );
	}

	SoundEvent EventSound( SourceModelSequenceData.Event evt )
	{
		if ( _soundMount is null || !Sounds.IsSoundEvent( evt ) || string.IsNullOrWhiteSpace( evt.Options ) ) return null;
		var name = evt.Options;
		if ( !_eventSounds.TryGetValue( name, out var sound ) )
			return _eventSounds[name] = Sounds.Sound( name, _soundMount, _femaleSounds );
		return sound is null || sound.IsValid() ? sound : _eventSounds[name] = Sounds.Refresh( sound );
	}

	internal void OverrideSound( string name, SoundEvent sound ) => _eventSounds[name] = sound;

	internal bool PlaysSound( string clip, SoundEvent sound ) =>
		_sequences?.Get( clip )?.Events.Any( evt => EventSound( evt ) == sound ) == true;

	void StopClipTracks( bool all )
	{
		if ( _clipTracks is not { Count: > 0 } ) return;
		for ( var i = _clipTracks.Count - 1; i >= 0; i-- )
		{
			var (clip, _, handle) = _clipTracks[i];
			if ( !all && clip == Current && handle.IsValid() && handle.IsPlaying ) continue;
			if ( handle.IsValid() ) handle.Stop( 0.5f );
			_clipTracks.RemoveAt( i );
		}
	}

	void DispatchEvents()
	{
		if ( _outgoingEvents is { Count: > 0 } )
		{
			for ( var i = _outgoingEvents.Count - 1; i >= 0; i-- )
			{
				var (slot, evt) = _outgoingEvents[i];
				if ( slot.Time < evt.Cycle * slot.Duration ) continue;
				_outgoingEvents.RemoveAt( i );
				EventFired?.Invoke( evt );
			}
		}
		PlayLateSounds();
		StopClipTracks( false );
		var current = Current;
		if ( _sequences?.Get( current ) is not { } sequence ) return;
		var duration = Duration;
		if ( duration <= 0 ) return;
		var time = ClipTime;
		var end = sequence.Looping ? time : MathF.Min( time, duration );
		var previousTime = _eventTime;
		if ( end <= previousTime ) return;
		// Play can flush events again from a callback before it switches clips.
		_eventTime = end;
		var firstLoop = sequence.Looping ? Math.Max( 0, (int)(previousTime / duration) ) : 0;
		var lastLoop = sequence.Looping ? (int)(end / duration) : 0;
		// A stalled tab must not release minutes of accumulated footsteps at once.
		firstLoop = Math.Max( firstLoop, lastLoop - 1 );
		for ( var loop = firstLoop; loop <= lastLoop; loop++ )
			foreach ( var evt in sequence.Events )
			{
				var eventTime = (loop + evt.Cycle) * duration;
				if ( eventTime > previousTime && eventTime <= end )
				{
					if ( EventSound( evt ) is { } sound )
					{
						if ( PlaysEventSound?.Invoke( evt ) != false )
							PlayEventSound( sound, evt.Options );
					}
					else if ( evt.Name == "AE_CL_STOPSOUND" && evt.Options is { } name )
						_stoppableSounds?.GetValueOrDefault( name )?.Stop();
					else
						_npcMount?.PlayNpcEvent( _npc, sequence, evt, this );
					EventFired?.Invoke( evt );
					if ( Current != current || _eventTime != end ) return;
				}
			}
	}

	// A sound still being decoded when its event comes (a Titanfall one's first time) plays once it's in, if that's soon.
	const float LateSoundWindow = 0.3f;
	List<(SoundEvent Sound, string Key, float Until)> _lateSounds;

	// Titanfall's animation sounds go with their animation (its client's cl_anim_sounds_seek): a clip's long track, such as a
	// titan's 35-second idle servos, stops when the clip gives way or starts it again, so it doesn't stack over itself.
	List<(string Clip, string Key, SoundHandle Handle)> _clipTracks;

	void PlayEventSound( SoundEvent sound, string key )
	{
		if ( sound.Sounds.Count == 0 )
		{
			(_lateSounds ??= []).Add( (sound, key, RealTime.Now + LateSoundWindow) );
			return;
		}
		var handle = _renderer.GameObject.PlaySound( sound );
		// Only a looping clip's: an action's sound (an embark's) plays out after the action.
		if ( handle.IsValid() && Sounds.ClipTracks.Contains( sound ) && _sequences?.Get( Current )?.Looping == true )
		{
			_clipTracks ??= [];
			foreach ( var track in _clipTracks.Where( x => x.Key == key && x.Handle.IsValid() ) )
				track.Handle.Stop( 0.5f );
			_clipTracks.RemoveAll( x => x.Key == key );
			_clipTracks.Add( (Current, key, handle) );
		}
		if ( _stoppableSounds?.TryGetValue( key, out var previous ) == true )
		{
			previous?.Stop();
			_stoppableSounds[key] = handle;
		}
	}

	void PlayLateSounds()
	{
		if ( _lateSounds is not { Count: > 0 } ) return;
		for ( var i = _lateSounds.Count - 1; i >= 0; i-- )
		{
			var (sound, key, until) = _lateSounds[i];
			if ( sound.Sounds.Count == 0 && RealTime.Now < until ) continue;
			_lateSounds.RemoveAt( i );
			if ( sound.Sounds.Count > 0 && _renderer.IsValid() ) PlayEventSound( sound, key );
		}
	}

	public void Dispose()
	{
		Reveal();
		// A sound still decoding belongs to this model, not the next one.
		_lateSounds = null;
		if ( _feet.Length > 0 && _renderer.IsValid() ) _renderer.LocalPosition = _renderOrigin;
		_feet = [];
		if ( _renderer.IsValid() && _renderer.Animation.Graph == _graph ) _renderer.Animation.Graph = null;
		if ( _stoppableSounds is not null )
		{
			foreach ( var handle in _stoppableSounds.Values ) handle?.Stop();
			_stoppableSounds = null;
		}
		StopClipTracks( true );
		if ( !_sharedGraph ) _graph?.Dispose();
		_graph = null;
		_model = null;
		Current = null;
		Array.Fill( _slots, new SequenceSlot() );
		_outgoingEvents?.Clear();
	}
}
