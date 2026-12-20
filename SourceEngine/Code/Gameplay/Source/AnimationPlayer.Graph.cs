using System;
using Sandbox.Animation;

namespace Source1;

public sealed partial class AnimationPlayer
{
	Graph BuildGraph( (string Name, bool Loop)[] available, Skeleton targetSkeleton, Func<Clip, Clip, Clip> retarget )
	{
		var builder = Graph.Builder;
		builder.WithSkeleton( targetSkeleton ?? _model.AnimationSkeleton() );
		var clips = _model.AnimationClips();
		var actions = ActionLayers.Values.SelectMany( variants => variants ).DistinctBy( s => s.Name ).ToDictionary( s => s.Name );
		var fitted = retarget is null ? null : new Dictionary<string, Clip>( StringComparer.OrdinalIgnoreCase );
		Clip ResolveClip( string name )
		{
			var stance = SequenceStances?.GetValueOrDefault( name );
			if ( stance is null && actions.TryGetValue( name, out var action ) && !action.Delta && action.BoneMask is not null )
				stance = ActionBase;
			var source = stance is null ? clips[name] : clips.OverPose( _model, stance, name );
			if ( retarget is null ) return source;
			if ( fitted.TryGetValue( name, out var clip ) ) return clip;
			var reference = source.IsAdditive && ActionBase is not null && clips.TryGetValue( ActionBase, out var idle ) ? idle : null;
			return fitted[name] = retarget( source, reference );
		}
		var selected = builder.IdParameter( "sequence", SlotNames );
		var actionCycles = actions.Count == 0 ? null : ActionCycleNames.Select( name => builder.FloatParameter( name, 0, 1 ) ).ToArray();
		var idleWeights = !actions.Values.Any( s => !s.Snap ) ? null : IdleWeightNames.Select( name =>
			builder.AddControlParameter( name, GraphBuilder.NodeKind.Float ) ).ToArray();
		var slotChoices = actions.Count == 0 ? available : available.SelectMany( choice =>
			ActionLayers.TryGetValue( choice.Name, out var variants )
				? variants.Select( s => (Name: s.Name, Loop: s.Looping) ) : Enumerable.Repeat( choice, 1 ) )
			.DistinctBy( x => x.Name ).ToArray();
		var names = slotChoices.Select( x => x.Name ).ToArray();
		var slotIds = SlotNames.Select( ( _, i ) => builder.AddControlParameter( ClipKeys[i], GraphBuilder.NodeKind.Id,
			new() { DefaultID = names[0], Options = names } ) ).ToArray();
		var fade = builder.AddControlParameter( "sequenceFade", GraphBuilder.NodeKind.Float, new() { Max = 4 } );
		var speeds = Enumerable.Range( 0, SlotNames.Length ).Select( slot => builder.AddControlParameter( RateKeys[slot], GraphBuilder.NodeKind.Float,
			new() { DefaultFloat = 1, Min = 0, Max = 4 } ) ).ToArray();
		var poseLayers = (_model.GetData<SourceModelPoseLayerData[]>() ?? []).Where( p => p.Clips.Length >= 2 && p.Clips.Length == (long)p.Positions.Length * (p.SecondAxis?.Positions.Length ?? 1)
			&& p.Clips.All( HasClip ) ).ToArray();
		var poseParameters = poseLayers.GroupBy( p => p.Parameter ).ToDictionary( g => g.Key,
			g => builder.AddControlParameter( $"pose:{g.Key}", GraphBuilder.NodeKind.Float,
				new() { DefaultFloat = 0, Min = g.SelectMany( p => p.Positions ).Min(), Max = g.SelectMany( p => p.Positions ).Max() } ),
			StringComparer.OrdinalIgnoreCase );
		foreach ( var pose in poseLayers )
			if ( pose.SecondAxis is { } axis ) Parameter( axis );
		// Only the chosen sequences: checking a blend's clips decodes them.
		var staticBlends = available.Select( x => _sequences.Get( x.Name ) ).Where( s => s is not null && !string.IsNullOrWhiteSpace( s.BlendParameter ) && s.BlendClips.Length >= 2
			&& s.BlendClips.Length == s.BlendPositions.Length && s.BlendClips.All( HasClip ) ).ToDictionary( s => s.Name, StringComparer.OrdinalIgnoreCase );
		foreach ( var blend in staticBlends.Values )
			if ( !poseParameters.ContainsKey( blend.BlendParameter ) )
				poseParameters.Add( blend.BlendParameter, builder.AddControlParameter( $"pose:{blend.BlendParameter}", GraphBuilder.NodeKind.Float,
					new() { DefaultFloat = 0, Min = blend.BlendPositions.Min(), Max = blend.BlendPositions.Max() } ) );

		bool HasGrid( SourceModelSequenceData sequence ) => sequence.BlendAxes.Length is 1 or 2
			&& sequence.BlendGrid.Length == sequence.BlendAxes.Aggregate( 1, ( n, a ) => n * a.Positions.Length )
			&& sequence.BlendGrid.All( HasClip );

		// The builder takes every control parameter before the first node, so the grids' axes, the layer
		// weights and the gesture selection are declared here, ahead of the clips that use them.
		var gridded = available.Select( x => _sequences.Get( x.Name ) )
			.Where( s => (UseBlendGrids && s is { Delta: false } || UseDeltaGrids && s is { Delta: true }) && !staticBlends.ContainsKey( s.Name ) && HasGrid( s ) );
		var clipLayers = available.Select( x => x.Name ).Concat( actions.Keys ).Distinct( StringComparer.OrdinalIgnoreCase ).Select( _sequences.Get )
			.Where( s => UseBlendGrids && s is { Delta: false, AdditiveLayers.Length: > 0 } )
			.ToDictionary( s => s.Name, s => s.AdditiveLayers.Select( _sequences.Get ).Where( layer => layer is { Delta: true } && HasGrid( layer ) ).ToArray(), StringComparer.OrdinalIgnoreCase );
		var adjustPose = targetSkeleton is null && retarget is null && UseBlendGrids
			&& Sandbox.Mounting.Directory.Get( MountContent.Of( _model ) ) is SourceGameMount mount
			? mount.CreatePoseAdjustment( _model, names, builder, Parameter ) : null;
		foreach ( var axis in gridded.Concat( clipLayers.Values.SelectMany( layers => layers ).Distinct() ).SelectMany( s => s.BlendAxes ) )
			Parameter( axis );
		_gestures = Gestures.Where( x => _sequences.Get( x ) is { Delta: true } && HasClip( x ) ).Distinct().ToArray();
		var gestureKeys = SlotKeys( _gestures );
		var gestureId = _gestures.Length > 0 ? builder.IdParameter( "gesture", gestureKeys ) : null;
		var gestureWeight = _gestures.Length > 0 ? builder.AddControlParameter( "gesture_weight", GraphBuilder.NodeKind.Float, new() { DefaultFloat = 0, Min = 0, Max = 1 } ) : null;
		var overlayParameters = new List<(string[] Keys, GraphBuilder.Node Id, GraphBuilder.Node Weight, GraphBuilder.Node[] Rates, GraphBuilder.Node Cycle, Dictionary<string, SourceModelSequenceData[]> Companions, bool Synchronized)>();
		foreach ( var (name, list) in OverlayLayers )
		{
			var playable = list.Where( x => _sequences.Get( x ) is not null && HasClip( x ) ).Distinct().ToArray();
			// One graph layer has one blend mode. Prefer absolute poses when the list mixes pose types.
			if ( playable.Any( x => !_sequences.Get( x ).Delta ) )
				playable = playable.Where( x => !_sequences.Get( x ).Delta ).ToArray();
			if ( playable.Length == 0 )
				continue;

			var overlay = new Overlay
			{
				Clips = playable,
				IdKey = $"overlay:{name}",
				WeightKey = $"overlay_weight:{name}",
				RateKeys = [$"overlay_rate0:{name}", $"overlay_rate1:{name}"]
			};
			_overlays[name] = overlay;
			var keys = SlotKeys( playable );
			var sampled = TimeControlledOverlays.Contains( name );
			if ( UseBlendGrids && !sampled )
				foreach ( var axis in playable.Select( _sequences.Get ).Where( s => !s.Delta && HasGrid( s ) ).SelectMany( s => s.BlendAxes ) )
					Parameter( axis );
			var companions = playable.ToDictionary( x => x, x => _sequences.Get( x ).AdditiveLayers.Select( _sequences.Get )
				.Where( a => a is { Delta: true } && (HasGrid( a ) || HasClip( a.Name )) ).ToArray() );
			foreach ( var axis in companions.Values.SelectMany( x => x ).Where( HasGrid ).SelectMany( x => x.BlendAxes ) )
				Parameter( axis );
			overlayParameters.Add( (keys, builder.IdParameter( overlay.IdKey, keys ),
				builder.AddControlParameter( overlay.WeightKey, GraphBuilder.NodeKind.Float, new() { DefaultFloat = 0, Min = 0, Max = 1 } ),
				overlay.RateKeys.Select( key => builder.AddControlParameter( key, GraphBuilder.NodeKind.Float, new() { DefaultFloat = 1, Min = 0, Max = 4 } ) ).ToArray(),
				sampled ? builder.AddControlParameter( $"overlay_cycle:{name}", GraphBuilder.NodeKind.Float ) : null,
				companions, name == SynchronizedOverlay || name == SynchronizedMovementOverlay) );
		}

		var locks = BoneLocks.Where( x => _model.Bones.GetBone( x.Effector ) is not null && _model.Bones.GetBone( x.Target ) is not null ).ToArray();
		_grips = locks.Select( pair => (pair.Target, SourceAnimations.ReleaseChannel( pair.Effector )) ).ToArray();
		var groundParameters = _feet.Select( foot => foot.Parameters( builder, _model ) ).ToArray();
		var lockWeights = _grips.Select( grip => builder.FloatParameter( grip.Target, 0, 1 ) ).ToArray();
		var deltaBaseWeight = DeltaBase is { } deltaBase && HasClip( deltaBase )
			? builder.AddControlParameter( $"layer:{DeltaBaseLayer}", GraphBuilder.NodeKind.Float, new() { DefaultFloat = 0, Min = 0, Max = 1 } ) : null;
		var deltaBaseCrouchWeight = deltaBaseWeight is not null && DeltaBaseCrouch is { } crouched && HasClip( crouched )
			? builder.AddControlParameter( $"layer:{DeltaBaseCrouchLayer}", GraphBuilder.NodeKind.Float, new() { DefaultFloat = 0, Min = 0, Max = 1 } ) : null;
		GraphBuilder.Node DeltaBasePose( string sequence ) => builder.Blend( builder.Pose( ResolveClip( sequence ), new GraphBuilder.PoseSettings { FixedTime = 0 } ),
			builder.Pose( ResolveClip( sequence ), new GraphBuilder.PoseSettings { FixedTime = 1 } ), deltaBaseWeight );

		GraphBuilder.Node Parameter( SourceModelSequenceData.BlendAxis axis )
		{
			_axes.TryAdd( axis.Parameter, axis );
			if ( poseParameters.TryGetValue( axis.Parameter, out var existing ) )
				return existing;
			var node = builder.AddControlParameter( $"pose:{axis.Parameter}", GraphBuilder.NodeKind.Float, new() { DefaultFloat = 0, Min = axis.Min, Max = axis.Max } );
			poseParameters.Add( axis.Parameter, node );
			return node;
		}

		GraphBuilder.Node Cell( string clip, bool loop )
		{
			var animation = ResolveClip( clip );
			return animation.FrameCount <= 1
				? builder.Pose( animation, new GraphBuilder.PoseSettings() )
				: builder.Clip( animation, new() { Looping = loop, SampleRootMotion = false } );
		}

		GraphBuilder.Node Grid( SourceModelSequenceData sequence, bool unlayered = false ) =>
			SourceBlendGrid.Build( builder, sequence, Parameter,
				clip => Cell( unlayered ? SourceAnimations.UnlayeredClip( clip ) : clip, sequence.Looping ) );

		GraphBuilder.Node BasePose( string name, bool loop, bool unlayered, GraphBuilder.Node cycle )
		{
			if ( staticBlends.TryGetValue( name, out var sequence ) )
			{
				var blend = builder.BlendSpace( poseParameters[sequence.BlendParameter], looping: false );
				for ( var i = 0; i < sequence.BlendClips.Length; i++ )
					blend.Add( sequence.BlendPositions[i], builder.Pose( ResolveClip( unlayered ? SourceAnimations.UnlayeredClip( sequence.BlendClips[i] ) : sequence.BlendClips[i] ), new GraphBuilder.PoseSettings() ) );
				return blend;
			}
			var metadata = _sequences.Get( name );
			if ( UseBlendGrids && metadata is { Delta: false } && HasGrid( metadata ) )
				return Grid( metadata, unlayered );
			GraphBuilder.Node clip;
			if ( UseDeltaGrids && metadata is { Delta: true } && HasGrid( metadata ) ) clip = Grid( metadata, unlayered );
			else
			{
				var animation = ResolveClip( unlayered ? SourceAnimations.UnlayeredClip( name ) : name );
				clip = cycle is null ? builder.Clip( animation, new() { Looping = metadata?.Looping ?? loop, SampleRootMotion = false } )
					: builder.TimeControlledClip( animation, cycle, new() { SampleRootMotion = false } );
			}
			if ( metadata is not { Delta: true } )
				return clip;
			// Source plays a delta sequence chosen as the main one over the reference pose, as Titanfall's viewmodel idles and shots are.
			var layered = builder.Layers( deltaBaseWeight is null ? builder.ReferencePose()
				: deltaBaseCrouchWeight is null ? DeltaBasePose( DeltaBase )
				: builder.Blend( DeltaBasePose( DeltaBase ), DeltaBasePose( DeltaBaseCrouch ), deltaBaseCrouchWeight ) );
			layered.AddLayer( clip, new() { BlendMode = GraphBuilder.LayerBlendMode.Additive } );
			return layered;
		}

		// Aiming is authored per sequence. Layer its grids before the state machine blends
		// the pose, so a run, shot or reload each carries its own arm position.
		var poseGrids = new Dictionary<string, GraphBuilder.Node>( StringComparer.OrdinalIgnoreCase );
		GraphBuilder.Node aimedIdle = null;
		GraphBuilder.Node Playback( string name, bool loop, bool solve = true, GraphBuilder.Node idleWeight = null, GraphBuilder.Node cycle = null )
		{
			if ( solve && actions.TryGetValue( name, out var sequence ) )
			{
				IEnumerable<SourceModelSequenceData.IkTarget> targets = sequence.IkTargets;
				GraphBuilder.Node pose;
				if ( sequence.Delta )
				{
					var layers = builder.Layers( aimedIdle ??= Playback( ActionBase, true, solve: false ) );
					foreach ( var target in sequence.IkTargets )
						if ( GripHands is null || GripHands.ContainsKey( target.Bone ) )
							layers.AddLayer( builder.ReferencePose(), new() { BoneMask = builder.BoneMask( target.TargetBone ) } );
					layers.AddLayer( builder.TimeControlledClip( ResolveClip( name ), cycle, new() { SampleRootMotion = false } ), new() { BlendMode = GraphBuilder.LayerBlendMode.Additive, IgnoreEvents = true } );
					pose = layers;
					targets = targets.Concat( _sequences.Get( ActionBase ).IkTargets ).DistinctBy( target => target.Bone );
				}
				else pose = Playback( name, loop, solve: false, cycle: cycle );

				pose = SolveGrips( pose, targets );
				if ( sequence.Snap ) return pose;
				var fade = builder.Layers( pose );
				fade.AddLayer( Playback( ActionBase, true ), new() { Weight = idleWeight } );
				return fade;
			}
			if ( !clipLayers.TryGetValue( name, out var companions ) || companions.Length == 0 )
				return BasePose( name, loop, false, cycle );

			var layered = builder.Layers( BasePose( name, loop, _model.AnimationClips().ContainsKey( SourceAnimations.UnlayeredClip( name ) ), cycle ) );
			foreach ( var companion in companions )
			{
				if ( !poseGrids.TryGetValue( companion.Name, out var grid ) )
				{
					grid = Grid( companion );
					if ( companion.BlendGrid.All( cell => _model.AnimationClips()[cell].FrameCount <= 1 ) )
						poseGrids[companion.Name] = grid;
				}
				layered.AddLayer( grid, new() { BlendMode = GraphBuilder.LayerBlendMode.Additive, IgnoreEvents = true } );
			}
			GraphBuilder.Node result = adjustPose?.Invoke( name, layered ) ?? layered;
			if ( !solve ) return result;
			var companionTargets = companions.SelectMany( companion => companion.IkTargets ).DistinctBy( target => target.Bone );
			return SolveGrips( result, companionTargets.Concat( _sequences.Get( name ).IkTargets ) );
		}

		GraphBuilder.Node SolveGrips( GraphBuilder.Node result, IEnumerable<SourceModelSequenceData.IkTarget> targets )
		{
			foreach ( var target in targets )
			{
				if ( GripHands is not null && !GripHands.ContainsKey( target.Bone ) ) continue;
				result = builder.TwoBoneIK( result, target.Bone, builder.BoneTarget( target.TargetBone ), new() { WorldSpace = false, BlendTime = 0 } );
			}
			return result;
		}

		// One state per key, switched by an id parameter, with a transition from every state to every other.
		GraphBuilder.StateMachineBuilder Selector( GraphBuilder.Node id, IReadOnlyList<string> keys, Func<int, GraphBuilder.Node> state, Func<int, int, float> duration, GraphBuilder.Node durationOverride = null )
		{
			var machine = builder.StateMachine();
			var states = keys.Select( ( _, i ) => machine.AddState( state( i ) ) ).ToArray();
			var transitionsByDuration = new Dictionary<float, GraphBuilder.Node>();
			for ( var to = 0; to < states.Length; to++ )
			{
				var route = new GraphBuilder.StateMachineBuilder.TransitionRouteSettings
				{
					Condition = builder.IdCompare( id, keys[to] ),
					CanBeForced = true
				};
				transitionsByDuration.Clear();
				for ( var from = 0; from < states.Length; from++ )
				{
					if ( from == to ) continue;
					var fadeTime = duration?.Invoke( from, to ) ?? 0;
					if ( !transitionsByDuration.TryGetValue( fadeTime, out var transition ) )
					{
						var settings = durationOverride is null
							? new GraphBuilder.TransitionSettings { Duration = fadeTime, BlendEasing = GraphBuilder.Easing.Linear, ClampDuration = false }
							: new GraphBuilder.TransitionSettings { DurationOverride = durationOverride, BlendEasing = GraphBuilder.Easing.InOutSine };
						transition = machine.CreateTransition( states[to], settings );
						transitionsByDuration.Add( fadeTime, transition );
					}
					machine.AddTransition( states[from], states[to], transition, route );
				}
			}
			return machine;
		}

		GraphBuilder.Node SlotPose( int i )
		{
			var options = slotChoices.Select( x => (x.Name, Playback( x.Name, x.Loop, idleWeight: idleWeights?[i], cycle: actions.ContainsKey( x.Name ) ? actionCycles[i] : null )) );
			return builder.SpeedScale( builder.IdBasedSelector( slotIds[i], options ), speeds[i] );
		}
		var layers = builder.Layers( Selector( selected, SlotNames, SlotPose, null, fade ).Build() );
		foreach ( var overlay in overlayParameters )
		{
			// A two-slot machine per overlay layer, masked per clip by its sequence's weightlist; looping in the graph either way,
			// as a one-shot fades out before its end and a caller may loop a non-looping clip.
			// The inactive state must use the same pose space as the clips.
			var additive = _sequences.Get( ClipOf( overlay.Keys[1] ) ).Delta;
			GraphBuilder.Node Pose( int i )
			{
				if ( i == 0 ) return additive ? builder.ZeroPose() : builder.ReferencePose();
				var clip = ClipOf( overlay.Keys[i] );
				var unlayered = SourceAnimations.UnlayeredClip( clip );
				if ( overlay.Companions[clip].Length > 0 && _model.AnimationClips().ContainsKey( unlayered ) )
					clip = unlayered;
				if ( overlay.Cycle is not null ) return builder.TimeControlledClip( ResolveClip( clip ), overlay.Cycle, new() { SampleRootMotion = false } );
				var sequence = _sequences.Get( ClipOf( overlay.Keys[i] ) );
				var pose = UseBlendGrids && !sequence.Delta && HasGrid( sequence ) ? Grid( sequence, clip == unlayered )
					: builder.Clip( ResolveClip( clip ), new() { Looping = true, SampleRootMotion = false } );
				return builder.SpeedScale( pose, overlay.Rates[SlotOf( overlay.Keys[i] )] );
			}
			// Sampled clips already have an explicit time and weight. They don't need transitions
			// between every pair of gestures, which can exceed the state machine's 64 states.
			var machine = overlay.Cycle is not null
				? builder.IdBasedSelector( overlay.Id, overlay.Keys.Select( ( key, i ) => (key, Pose( i )) ) )
				: Selector( overlay.Id, overlay.Keys, Pose, ( from, to ) => from == 0 || to == 0 ? 0 : 0.15f ).Build();
			layers.AddLayer( machine, new() { BlendMode = additive ? GraphBuilder.LayerBlendMode.Additive : GraphBuilder.LayerBlendMode.Overlay, Synchronized = overlay.Synchronized, IgnoreEvents = true, Weight = overlay.Weight, BoneMask = OverlayMask( builder, overlay.Keys, overlay.Id ) } );

			// A masked clip's additive layers (the spine of an arm gesture, an aim matrix) play beside it, keyed by the overlay's selection
			// so they switch and restart with it, one layer per position in the clips' AdditiveLayers lists.
			var depth = overlay.Companions.Values.Max( x => x.Length );
			for ( var index = 0; index < depth; index++ )
			{
				var position = index;
				var companions = Selector( overlay.Id, overlay.Keys, i =>
				{
					var clip = i == 0 ? null : ClipOf( overlay.Keys[i] );
					if ( clip is null || overlay.Companions[clip].Length <= position )
						return builder.ZeroPose();
					var sequence = overlay.Companions[clip][position];
					var node = HasGrid( sequence ) ? Grid( sequence ) : Cell( sequence.Name, true );
					return builder.SpeedScale( node, overlay.Rates[SlotOf( overlay.Keys[i] )] );
				}, ( _, _ ) => 0.15f );
				layers.AddLayer( companions, new() { BlendMode = GraphBuilder.LayerBlendMode.Additive, Synchronized = overlay.Synchronized, IgnoreEvents = true, Weight = overlay.Weight } );
			}

			var lockedClips = overlay.Companions.SelectMany( pair => pair.Value.SelectMany( s => s.IkTargets )
				.Select( t => (Clip: pair.Key, t.Bone, t.TargetBone) ) );
			foreach ( var group in lockedClips.GroupBy( t => (t.Bone, t.TargetBone) ) )
			{
				var clipsWithLock = group.Select( t => t.Clip ).ToHashSet();
				var weight = overlay.Weight;
				if ( clipsWithLock.Count != overlay.Companions.Count )
				{
					var conditions = overlay.Keys.Skip( 1 ).Where( key => clipsWithLock.Contains( ClipOf( key ) ) );
					weight = builder.Multiply( weight, builder.FloatSelector( conditions.Select( key => (builder.IdCompare( overlay.Id, key ), 1f) ), easeTime: 0.15f ) );
				}
				var ik = builder.TwoBoneIK( layers, group.Key.Bone, builder.BoneTarget( group.Key.TargetBone ), new() { WorldSpace = false, BlendTime = 0, Weight = weight } );
				layers = builder.Layers( ik );
			}
		}
		foreach ( var pose in poseLayers )
		{
			var x = new SourceModelSequenceData.BlendAxis { Parameter = pose.Parameter, Positions = pose.Positions };
			var grid = new SourceModelSequenceData { BlendAxes = pose.SecondAxis is { } y ? [x, y] : [x], BlendGrid = pose.Clips };
			var blend = SourceBlendGrid.Build( builder, grid, axis => poseParameters[axis.Parameter],
				clip => builder.Pose( ResolveClip( clip ), new GraphBuilder.PoseSettings() ) );
			layers.AddLayer( blend, new() { BlendMode = GraphBuilder.LayerBlendMode.Additive, IgnoreEvents = true } );
		}
		if ( _gestures.Length > 0 )
		{
			// One-shot additive gestures, two slots each so a repeat restarts cleanly.
			var gestures = Selector( gestureId, gestureKeys, i => i == 0 ? builder.ZeroPose()
				: builder.Clip( ResolveClip( ClipOf( gestureKeys[i] ) ), new() { Looping = false, SampleRootMotion = false } ), ( _, _ ) => GestureFade );
			layers.AddLayer( gestures, new() { BlendMode = GraphBuilder.LayerBlendMode.Additive, IgnoreEvents = true, Weight = gestureWeight } );
		}
		GraphBuilder.Node root = layers;
		for ( var i = 0; i < locks.Length; i++ )
			root = builder.TwoBoneIK( root, locks[i].Effector, builder.BoneTarget( locks[i].Target ), new() { WorldSpace = false, Weight = lockWeights[i], BlendTime = 0 } );
		for ( var i = 0; i < _feet.Length; i++ ) root = _feet[i].Build( builder, root, groundParameters[i] );
		// Fit the human wrists after the weapon has blended its aim, actions and grip releases.
		if ( GripHands is not null )
			foreach ( var (source, hand) in GripHands )
				root = builder.TwoBoneIK( root, hand, builder.BoneTarget( source + "_grip" ), new() { WorldSpace = false, BlendTime = 0 } );
		return builder.Create( root, "Mounted animation" );
	}
}
