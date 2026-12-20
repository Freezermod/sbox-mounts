using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace Source1;

internal sealed partial class MdlFile
{
	internal delegate BakedClip BakeSequenceStack( string[] layers, Dictionary<string, float> parameters, int frames );

	internal readonly record struct BakedClip( Transform[][] Frames, Dictionary<string, float[]> Releases = null, Dictionary<string, float[][]> Ground = null );

	/// <summary>
	/// One clip of a model. <see cref="ReadFrames"/> bakes its frames on demand, as parent-space transforms
	/// in the model's bone order, and throws when the animation data is invalid.
	/// </summary>
	internal sealed record ImportedAnimation( string Name, float FrameRate, bool Looping, int FrameCount, Func<BakedClip> ReadFrames,
		SourceModelSequenceData Metadata, SourceModelPoseLayerData PoseLayer = null, bool Delta = false );

	/// <summary>
	/// <paramref name="IkBones"/> are bones to add to the skeleton behind the model's own, each a child of the model
	/// bone <c>Parent</c>; clip frames carry a transform for each of them after the model's bones.
	/// <paramref name="BoneMasks"/> holds the distinct sequence weight lists by bone, in that same order.
	/// </summary>
	internal sealed record ImportedAnimations( IReadOnlyList<ImportedAnimation> Clips, SourceModelPoseParameterData[] PoseParameters,
		IReadOnlyList<(string Name, float[] Weights)> BoneMasks, IReadOnlyList<(string Name, int Parent)> IkBones, string[] IkEndBones, string[] GroundBones, BakeSequenceStack BakeStack = null )
	{
		/// <summary>
		/// The sequence data to store on the model. Every read of it parses the stored form,
		/// so members with nothing in them are left out; they read back as empty.
		/// </summary>
		public SourceModelSequenceData[] StoredSequences()
		{
			var sequences = Clips.Where( clip => clip.Metadata is not null ).Select( clip => clip.Metadata ).ToArray();
			foreach ( var sequence in sequences )
			{
				if ( sequence.Activity is { Length: 0 } ) sequence.Activity = null;
				if ( sequence.Events is { Length: 0 } ) sequence.Events = null;
				if ( sequence.BlendAxes is { Length: 0 } ) sequence.BlendAxes = null;
				if ( sequence.BlendGrid is { Length: 0 } ) sequence.BlendGrid = null;
				if ( sequence.BlendGridMovement is { Length: 0 } ) sequence.BlendGridMovement = null;
				if ( sequence.BlendGridSpeeds is { Length: 0 } ) sequence.BlendGridSpeeds = null;
				if ( sequence.BlendPositions is { Length: 0 } ) sequence.BlendPositions = null;
				if ( sequence.BlendClips is { Length: 0 } ) sequence.BlendClips = null;
				if ( sequence.AdditiveLayers is { Length: 0 } ) sequence.AdditiveLayers = null;
				if ( sequence.ActivityModifiers is { Length: 0 } ) sequence.ActivityModifiers = null;
				if ( sequence.IkTargets is { Length: 0 } ) sequence.IkTargets = null;
			}
			return sequences;
		}
	}

	// Limit the include graph to 64 includes per model.
	private const int MaxAnimationSources = 65;
	// A graph addresses a bone mask by an 8-bit index. HL2 models have fewer than ten distinct weight lists.
	private const int MaxBoneMasks = 64;

	// mstudioseqdesc_t flags
	private const int SequenceLooping = 0x0001;
	private const int SequenceRealTime = 0x0100;
	private const int SequenceSnap = 0x0002;
	private const int SequenceDelta = 0x0004;
	private const int SequenceAutoplay = 0x0008;
	private const int SequencePost = 0x0010;
	private const int SequenceLocal = 0x0200;
	private const int SequenceOverride = 0x0800;
	private const int SequenceWorld = 0x4000;

	// mstudioautolayer_t flags
	private const int LayerSpline = 0x0040;
	private const int LayerCrossfade = 0x0080;
	private const int LayerNoBlend = 0x0200;
	private const int LayerLocal = 0x1000;
	private const int LayerPose = 0x4000;

	/// <summary>
	/// Lists clips from this model and its includes, applying
	/// blend grids, bone weights, ramped auto layers and autoplay layers.
	/// The clip named after a sequence has every pose parameter at zero; blend grid cells are separate clips.
	/// Only the sequence tables are read here; each clip decodes its frames when asked for them.
	/// Root motion is not applied.
	/// <paramref name="shared"/> holds included animation models already read for another model of the same mount.
	/// </summary>
	internal ImportedAnimations ReadAnimations( Stream stream, string filename, Func<string, Stream> open,
		Dictionary<string, WeakReference<AnimationFile>> shared = null )
		=> new AnimationImporter( this, ReadFile( stream ), filename, open, shared ).Import();

	internal static bool IsDataError( Exception e ) => e is IOException or InvalidDataException or NotSupportedException
		or ArgumentException or IndexOutOfRangeException or ArithmeticException;

	private static string ReadRelativeString( byte[] data, long start, int offset )
		=> offset == 0 ? string.Empty : ReadString( data, start + offset );

	private string ReadNode( byte[] data, int node )
	{
		if ( node <= 0 || node > _header.NumLocalNodes ) return null;
		var offset = checked( _header.LocalNodeNameIndex + (node - 1) * sizeof(int) );
		return ReadRelativeString( data, 0, BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( offset ) ) );
	}

	private StudioSeqDesc[] ReadSequences( byte[] data )
	{
		if ( _header.NumLocalSeq is < 0 or > 4096 )
			throw new InvalidDataException( "Invalid sequence count." );
		if ( !IsRespawn )
			return LumpReader<StudioSeqDesc>.ReadLump( data, _header.LocalSeqIndex, _header.NumLocalSeq * Unsafe.SizeOf<StudioSeqDesc>() );
		// Respawn's records are larger; their first 0xC0 bytes are Source 2013's.
		var sequences = new StudioSeqDesc[_header.NumLocalSeq];
		for ( var i = 0; i < sequences.Length; i++ )
			sequences[i] = LumpReader<StudioSeqDesc>.ReadLump( data, checked(_header.LocalSeqIndex + i * SequenceSize), Unsafe.SizeOf<StudioSeqDesc>() )[0];
		return sequences;
	}

	private (string Name, float Start, float End, float Loop)[] ReadPoseParameters( byte[] data )
	{
		if ( _header.NumLocalPoseParams is < 0 or > 1024 )
			throw new InvalidDataException( "Invalid pose parameter count." );
		var result = new (string, float, float, float)[_header.NumLocalPoseParams];
		for ( var i = 0; i < result.Length; i++ )
		{
			// mstudioposeparamdesc_t: name offset, flags, start, end, loop
			var offset = checked((int)(_header.LocalPoseParamOffset + i * 20L));
			var entry = data.AsSpan( offset, 20 );
			result[i] = (ReadRelativeString( data, offset, BinaryPrimitives.ReadInt32LittleEndian( entry ) ),
				BinaryPrimitives.ReadSingleLittleEndian( entry[8..] ),
				BinaryPrimitives.ReadSingleLittleEndian( entry[12..] ),
				BinaryPrimitives.ReadSingleLittleEndian( entry[16..] ));
		}
		return result;
	}

	private SourceModelSequenceData ReadSequenceMetadata( byte[] data, long offset, StudioSeqDesc sequence, string name )
	{
		const int eventSize = 80; // mstudioevent_t: cycle, id, type, options[64], name offset
		var events = new List<SourceModelSequenceData.Event>();
		var count = sequence.NumEvents is < 0 or > 4096 ? 0 : sequence.NumEvents;
		for ( var i = 0; i < count; i++ )
		{
			var eventOffset = checked((int)(offset + sequence.EventIndex + (long)i * eventSize));
			var entry = data.AsSpan( eventOffset, eventSize );
			var cycle = BinaryPrimitives.ReadSingleLittleEndian( entry );
			var options = entry.Slice( 12, 64 );
			var terminator = options.IndexOf( (byte)0 );
			events.Add( new()
			{
				// An event outside the sequence fires at its nearest end.
				Cycle = float.IsFinite( cycle ) ? Math.Clamp( cycle, 0, 1 ) : 0,
				Id = BinaryPrimitives.ReadInt32LittleEndian( entry[4..] ),
				Type = BinaryPrimitives.ReadInt32LittleEndian( entry[8..] ),
				Options = System.Text.Encoding.Latin1.GetString( terminator < 0 ? options : options[..terminator] ),
				Name = ReadRelativeString( data, eventOffset, BinaryPrimitives.ReadInt32LittleEndian( entry[76..] ) )
			} );
		}
		// mstudioactivitymodifier_t: a name offset (Respawn adds a second int, eight bytes in all).
		var modifiers = new List<string>();
		var modifierSize = IsRespawn ? 8 : 4;
		for ( var i = 0; i < (sequence.NumActivityModifiers is < 0 or > 64 ? 0 : sequence.NumActivityModifiers); i++ )
		{
			var entry = checked((int)(offset + sequence.ActivityModifierIndex + (long)i * modifierSize));
			if ( ReadRelativeString( data, entry, BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( entry, 4 ) ) ) is { Length: > 0 } modifier )
				modifiers.Add( modifier );
		}
		return new()
		{
			Name = name,
			Activity = ReadRelativeString( data, offset, sequence.ActivityNameIndex ),
			EntryNode = ReadNode( data, sequence.LocalEntryNode ),
			ExitNode = ReadNode( data, sequence.LocalExitNode ),
			ActivityWeight = sequence.ActWeight,
			ActivityModifiers = modifiers.ToArray(),
			Looping = (sequence.Flags & SequenceLooping) != 0,
			RealTime = (sequence.Flags & SequenceRealTime) != 0,
			Snap = (sequence.Flags & SequenceSnap) != 0,
			Delta = (sequence.Flags & SequenceDelta) != 0,
			FadeIn = float.IsFinite( sequence.FadeInTime ) ? Math.Max( 0, sequence.FadeInTime ) : 0,
			FadeOut = float.IsFinite( sequence.FadeOutTime ) ? Math.Max( 0, sequence.FadeOutTime ) : 0,
			Events = events.OrderBy( e => e.Cycle ).ToArray()
		};
	}

	// The ground motion studiomdl extracted from one animation, up to a frame (default: all of it):
	// Accumulate movement, and the yaw turned in degrees, up to that frame.
	private (Vector3 Position, float Yaw) ReadAnimationMovement( byte[] data, int index, StudioAnimDesc animation, float? frame = null )
	{
		if ( IsRespawn )
			return ReadRespawnFrameMovement( data, index, frame ?? animation.NumFrames - 1 );
		if ( animation.NumMovements is < 1 or > 1024 )
			return default;
		const int size = 44; // endframe, motion flags, v0, v1, angle, vector, position
		var first = _header.LocalAnimIndex + (long)index * AnimationSize + animation.MovementIndex;
		var lastFrame = frame ?? animation.NumFrames - 1;
		var previousFrame = 0f;
		var position = Vector3.Zero;
		var yaw = 0f;
		for ( var i = 0; i < animation.NumMovements; i++ )
		{
			var piece = data.AsSpan( checked((int)(first + (long)i * size)), size );
			float endFrame = BinaryPrimitives.ReadInt32LittleEndian( piece );
			if ( endFrame >= lastFrame )
			{
				// The piece accelerates from v0 to v1 along its direction.
				var fraction = (lastFrame - previousFrame) / (endFrame - previousFrame);
				var v0 = BinaryPrimitives.ReadSingleLittleEndian( piece[8..] );
				var v1 = BinaryPrimitives.ReadSingleLittleEndian( piece[12..] );
				var distance = v0 * fraction + 0.5f * (v1 - v0) * fraction * fraction;
				if ( float.IsFinite( distance ) )
					position += Vector96( piece[20..] ) * distance;
				// The piece turns evenly towards its end yaw.
				yaw += (BinaryPrimitives.ReadSingleLittleEndian( piece[16..] ) - yaw) * fraction;
				break;
			}
			previousFrame = endFrame;
			position = Vector96( piece[32..] );
			yaw = BinaryPrimitives.ReadSingleLittleEndian( piece[16..] );
		}
		var valid = float.IsFinite( position.x ) && float.IsFinite( position.y ) && float.IsFinite( position.z );
		return valid ? (position, float.IsFinite( yaw ) ? yaw : 0) : default;
	}

	// mathlib's QuaternionScale: scales the rotation angle and keeps the axis.
	internal static Rotation QuaternionScale( Rotation p, float t )
	{
		var sine = MathF.Min( MathF.Sqrt( p.x * p.x + p.y * p.y + p.z * p.z ), 1 );
		var scaled = MathF.Sin( MathF.Asin( sine ) * t );
		var factor = scaled / (sine + 1.1920929e-7f);
		var w = MathF.Sqrt( MathF.Max( 0, 1 - scaled * scaled ) );
		return new Rotation( p.x * factor, p.y * factor, p.z * factor, p.w < 0 ? -w : w );
	}

	// mathlib's QuaternionBlend: normalized linear blend along the shorter arc.
	internal static Rotation QuaternionBlend( Rotation p, Rotation q, float t )
	{
		var sign = p.x * q.x + p.y * q.y + p.z * q.z + p.w * q.w < 0 ? -t : t;
		return new Rotation( p.x * (1 - t) + q.x * sign, p.y * (1 - t) + q.y * sign,
			p.z * (1 - t) + q.z * sign, p.w * (1 - t) + q.w * sign ).Normal;
	}

	/// <summary>
	/// One MDL of an include graph, in memory with its external animation blocks.
	/// It does not depend on the model that includes it, so every model sharing the include can share this.
	/// </summary>
	internal sealed class AnimationFile
	{
		public readonly MdlFile Mdl;
		public readonly byte[] Data;
		public readonly string Path;
		public readonly Dictionary<string, int> BoneIndices;
		public readonly StudioSeqDesc[] Sequences;
		public readonly (string Name, float Start, float End, float Loop)[] PoseParameters;
		public readonly IkChain[] IkChains = [];
		// The external .ani file, or null when the MDL has none or it is missing.
		private readonly byte[] blocks;

		public AnimationFile( MdlFile mdl, byte[] data, string path, Func<string, Stream> open )
		{
			Mdl = mdl;
			Data = data;
			Path = path;
			BoneIndices = new( mdl.BoneCount, StringComparer.OrdinalIgnoreCase );
			for ( var bone = 0; bone < mdl.BoneCount; ++bone )
				BoneIndices.TryAdd( mdl._boneNames[bone], bone );
			Sequences = mdl.ReadSequences( data );
			PoseParameters = mdl.ReadPoseParameters( data );
			try
			{
				IkChains = mdl.ReadIkChains( data );
			}
			catch ( Exception e ) when ( IsDataError( e ) )
			{
				Log.Trace( $"{path}: IK chains were not read: {e.Message}" );
			}
			if ( mdl._header.NumAnimBlocks <= 0 || mdl._header.AnimBlockNameOffset == 0 )
				return;
			try
			{
				// Read now: the opener is only valid while the model is being read.
				blocks = mdl.ReadAnimationBlockFile( data, file =>
					open( file.StartsWith( "models/", StringComparison.OrdinalIgnoreCase ) ? file : path[..(path.LastIndexOf( '/' ) + 1)] + file ) );
			}
			catch ( Exception e ) when ( IsDataError( e ) )
			{
				Log.Trace( $"{path}: external animation blocks were not read: {e.Message}" );
			}
		}

		public byte[] Blocks() => blocks ?? throw new FileNotFoundException( "The external animation block file is missing." );
	}

	/// <summary>An <see cref="AnimationFile"/> as seen from the model that includes it.</summary>
	private sealed class AnimationSource
	{
		public readonly AnimationFile File;
		// The master model's bone to this MDL's bone, by name; -1 when this MDL lacks it.
		public readonly int[] BoneMap;
		// This MDL's bone to the master model's bone, or -1.
		public readonly int[] MasterBone;

		public AnimationSource( AnimationFile file, MdlFile master )
		{
			File = file;
			BoneMap = new int[master.BoneCount];
			for ( var bone = 0; bone < BoneMap.Length; ++bone )
				BoneMap[bone] = file.BoneIndices.TryGetValue( master._boneNames[bone], out var index ) ? index : -1;
			MasterBone = Enumerable.Repeat( -1, file.Mdl.BoneCount ).ToArray();
			for ( var bone = BoneMap.Length - 1; bone >= 0; bone-- )
			{
				if ( BoneMap[bone] >= 0 )
					MasterBone[BoneMap[bone]] = bone;
			}
		}

		public MdlFile Mdl => File.Mdl;
		public byte[] Data => File.Data;
		public string Path => File.Path;
		public StudioSeqDesc[] Sequences => File.Sequences;
		public (string Name, float Start, float End, float Loop)[] PoseParameters => File.PoseParameters;

		public long SequenceOffset( int index ) => Mdl._header.LocalSeqIndex + (long)index * Mdl.SequenceSize;

		public ReadOnlySpan<byte> SequenceData( int index, long offset, int size ) => Data.AsSpan( checked((int)(SequenceOffset( index ) + offset)), size );

		public string SequenceName( int index ) => ReadRelativeString( Data, SequenceOffset( index ), Sequences[index].LabelIndex );

		public int Animation( int index, int x, int y )
		{
			var cell = x + y * Sequences[index].GroupSize;
			return BinaryPrimitives.ReadInt16LittleEndian( SequenceData( index, Sequences[index].AnimIndexIndex + cell * 2L, 2 ) );
		}

		public float Weight( int index, int bone )
		{
			var list = Sequences[index].WeightListIndex;
			if ( list == 0 )
				return 1;
			var weight = BinaryPrimitives.ReadSingleLittleEndian( SequenceData( index, list + bone * 4L, 4 ) );
			return float.IsFinite( weight ) ? Math.Clamp( weight, 0, 1 ) : 0;
		}
	}

	private sealed partial class AnimationImporter
	{
		private const int MaxLayerDepth = 8;
		private static readonly Dictionary<string, float> NoParameters = new( StringComparer.OrdinalIgnoreCase );

		private readonly MdlFile master;
		private readonly Transform[] bind;
		private readonly Dictionary<string, WeakReference<AnimationFile>> shared;
		private readonly List<AnimationSource> sources = [];
		private readonly HashSet<string> visited = new( StringComparer.OrdinalIgnoreCase );
		// The virtual model's sequence table: the first definition of a name wins.
		private readonly List<(AnimationSource Source, int Index, string Name)> sequences = [];
		private readonly Dictionary<string, int> sequenceSlots = new( StringComparer.OrdinalIgnoreCase );
		private readonly Dictionary<string, (float Start, float End, float Loop)> poseParameters = new( StringComparer.OrdinalIgnoreCase );
		// Animations decoded for the clip being baked, the only state a bake changes: per thread, so a model's clips bake side by side.
		[ThreadStatic] private static Dictionary<(AnimationSource, int), AnimationFrames> bakeFrames;
		private static Dictionary<(AnimationSource, int), AnimationFrames> decoded => bakeFrames ??= [];
		private readonly List<ImportedAnimation> result = [];
		private readonly HashSet<string> names = new( StringComparer.OrdinalIgnoreCase );
		// Distinct sequence weight lists by master bone, exported as the bone masks "weights/N".
		private readonly List<(float[] Weights, string[] Targets)> boneMasks = [];
		// IK target bones added behind the model's own: a chain and the master bone its rule is relative to.
		private readonly List<(int Chain, int Bone)> ikBones = [];
		private List<(AnimationSource Source, int Index, string Name)> autoplay;

		private sealed class PoseBuffers( int bones )
		{
			// Local layers accumulate into the parent sequence pose, so each depth needs its own buffer.
			private Transform[][] layers;
			private Transform[] row;
			private Transform[] cell;
			private Transform[] world;
			private bool[] visited;
			private (IkRuleData Rule, int FrameCount, float Weight)[] ikRules;

			public Transform[] Layer( int depth ) => (layers ??= new Transform[MaxLayerDepth + 1][])[depth] ??= new Transform[bones];
			public Transform[] Row => row ??= new Transform[bones];
			public Transform[] Cell => cell ??= new Transform[bones];
			public Transform[] World => world ??= new Transform[bones];
			public bool[] Visited => visited ??= new bool[bones];
			public Span<(IkRuleData Rule, int FrameCount, float Weight)> IkRules => ikRules ??= new (IkRuleData, int, float)[BlendCorners];
		}

		public AnimationImporter( MdlFile master, byte[] data, string path, Func<string, Stream> open, Dictionary<string, WeakReference<AnimationFile>> shared )
		{
			this.master = master;
			this.shared = shared;
			bind = master.Bones.Select( bone => new Transform( bone.Position, bone.Quaternion.Normal ) ).ToArray();
			visited.Add( path );
			Load( new AnimationFile( master, data, path, open ), open );
		}

		private void Load( AnimationFile file, Func<string, Stream> open )
		{
			var source = new AnimationSource( file, master );
			sources.Add( source );
			foreach ( var parameter in source.PoseParameters )
			{
				// A parameter shared between models spans the range of every definition.
				if ( poseParameters.TryGetValue( parameter.Name, out var existing ) )
				{
					var start = MathF.Min( MathF.Min( existing.Start, existing.End ), MathF.Min( parameter.Start, parameter.End ) );
					var end = MathF.Max( MathF.Max( existing.Start, existing.End ), MathF.Max( parameter.Start, parameter.End ) );
					poseParameters[parameter.Name] = (start, end, existing.Loop);
				}
				else
				{
					poseParameters.Add( parameter.Name, (parameter.Start, parameter.End, parameter.Loop) );
				}
			}
			for ( var i = 0; i < source.Sequences.Length; i++ )
			{
				var name = source.SequenceName( i );
				if ( string.IsNullOrWhiteSpace( name ) )
					continue;
				if ( !sequenceSlots.TryGetValue( name, out var slot ) )
				{
					sequenceSlots.Add( name, sequences.Count );
					sequences.Add( (source, i, name) );
				}
				else if ( (sequences[slot].Source.Sequences[sequences[slot].Index].Flags & SequenceOverride) != 0 )
				{
					// A forward declaration is replaced by the later definition.
					sequences[slot] = (source, i, name);
				}
			}

			var header = file.Mdl._header;
			for ( var i = 0; i < header.NumIncludeModels; i++ )
			{
				if ( sources.Count >= MaxAnimationSources )
				{
					Log.Trace( $"{file.Path}: further included animation models were ignored; the limit is {MaxAnimationSources - 1}." );
					break;
				}
				var include = "";
				try
				{
					// mstudiomodelgroup_t: label offset, name offset
					var entry = checked((int)(header.IncludeModelOffset + i * 8L));
					include = ReadRelativeString( file.Data, entry, BinaryPrimitives.ReadInt32LittleEndian( file.Data.AsSpan( entry + 4, 4 ) ) ).Replace( '\\', '/' );
					if ( !include.StartsWith( "models/", StringComparison.OrdinalIgnoreCase ) || include.Contains( ':' ) || include.Split( '/' ).Contains( ".." ) )
						throw new InvalidDataException( "Invalid included animation model path." );
					if ( !visited.Add( include ) )
						continue;
					Load( OpenInclude( include, open ), open );
				}
				catch ( Exception e ) when ( IsDataError( e ) )
				{
					// Keep the rest of the model when an include fails to load.
					Log.Trace( $"{file.Path}: included animation model '{include}' was not imported: {e.Message}" );
				}
			}
		}

		private AnimationFile OpenInclude( string path, Func<string, Stream> open )
		{
			if ( shared is not null )
			{
				lock ( shared )
				{
					if ( shared.TryGetValue( path, out var reference ) && reference.TryGetTarget( out var existing ) )
						return existing;
				}
			}
			using var stream = open( path );
			var mdl = new MdlFile( stream );
			var file = new AnimationFile( mdl, mdl.ReadFile( stream ), path, open );
			if ( shared is not null )
			{
				lock ( shared )
				{
					shared[path] = new WeakReference<AnimationFile>( file );
				}
			}
			return file;
		}

		public ImportedAnimations Import()
		{
			chains = sources[0].File.IkChains;
			autoplay = sequences.Where( x => (x.Source.Sequences[x.Index].Flags & SequenceAutoplay) != 0 ).ToList();
			if ( autoplay.Count > 64 )
			{
				Log.Trace( $"{sources[0].Path}: {autoplay.Count - 64} automatic animation layers were ignored." );
				autoplay.RemoveRange( 64, autoplay.Count - 64 );
			}

			// Listing costs no decoding, so every sequence is offered. Activity-tagged gameplay is listed first.
			foreach ( var gameplay in new[] { true, false } )
			{
				foreach ( var entry in sequences )
				{
					var sequence = entry.Source.Sequences[entry.Index];
					// Autoplay layers are baked into every other clip.
					if ( (sequence.Flags & SequenceAutoplay) != 0 )
						continue;
					var activity = ReadRelativeString( entry.Source.Data, entry.Source.SequenceOffset( entry.Index ), sequence.ActivityNameIndex );
					if ( (!string.IsNullOrWhiteSpace( activity ) && !activity.Equals( "ACT_INVALID", StringComparison.OrdinalIgnoreCase )) == gameplay )
						ExportSequence( entry.Source, entry.Index, entry.Name );
				}
				if ( !gameplay )
					continue;
				foreach ( var layer in autoplay )
				{
					try
					{
						ExportPoseLayer( layer.Source, layer.Index, layer.Name );
					}
					catch ( Exception e ) when ( IsDataError( e ) )
					{
						Log.Trace( $"{layer.Source.Path}: pose layer '{layer.Name}' was not imported: {e.Message}" );
					}
				}
			}

			var parameters = poseParameters.Select( x => new SourceModelPoseParameterData
			{
				Name = x.Key,
				Min = MathF.Min( x.Value.Start, x.Value.End ),
				Max = MathF.Max( x.Value.Start, x.Value.End ),
				Loop = x.Value.Loop
			} ).ToArray();
			// A masked clip supplies its own relative targets. Model-space locks retain the underlying pose.
			var groundBones = groundChains.Select( i => master._boneNames[chains[i].End] ).ToArray();
			var helpers = ikBones.Select( x => (Name: IkBoneName( x ), Parent: x.Bone) ).Concat( groundBones.SelectMany( bone => new[]{ (GroundFoot.Pad( bone ), 0), (GroundFoot.Ankle( bone ), 0) } ) ).ToArray();
			var targetNames = helpers.Select( x => x.Item1 ).ToArray();
			var masks = boneMasks.Select( ( mask, i ) => ($"weights/{i}", (float[])[.. mask.Weights, .. targetNames.Select( t => mask.Targets.Contains( t ) ? 1f : 0f )]) ).ToArray();
			if ( master.IsRespawn ) BorrowDirectionEvents( result.Select( x => x.Metadata ).Where( x => x is not null ).ToArray() );
			return new( result.Select( Guarded ).ToArray(), parameters, masks, helpers,
				chains.Where( x => x.End >= 0 ).Select( x => master._boneNames[x.End] ).Distinct( StringComparer.OrdinalIgnoreCase ).ToArray(), groundBones, BakeStack );
		}

		// A bake's decoded animations are let go once it's done, so idle workers don't hold on to them.
		private static ImportedAnimation Guarded( ImportedAnimation clip )
		{
			var bake = clip.ReadFrames;
			return clip with { ReadFrames = () => { try { return bake(); } finally { bakeFrames?.Clear(); } } };
		}

		private void ExportSequence( AnimationSource source, int index, string name )
		{
			var sequence = source.Sequences[index];
			var delta = (sequence.Flags & SequenceDelta) != 0;
			var looping = (sequence.Flags & SequenceLooping) != 0;
			SourceModelSequenceData metadata;
			bool masked;
			HashSet<(AnimationSource, int)> liveLayers;
			var grid = (Source: source, Index: index);
			try
			{
				// A delta sequence without the post flag applies before the pose it is layered onto,
				// which an additive clip cannot express. Such sequences are still baked where they are used as layers.
				if ( delta && (sequence.Flags & SequencePost) == 0 )
					throw new NotSupportedException( "Pre-multiplied delta sequence." );
				var (frameCount, rate) = Timing( source, index, NeutralCell( source, index ) );
				ValidateGrid( sequence );
				FindGroundChains( source, index );
				metadata = source.Mdl.ReadSequenceMetadata( source.Data, source.SequenceOffset( index ), sequence, name );
				// Combined animation models connect named nodes directly. Standalone models store the next node for each destination.
				if ( master._header.NumIncludeModels == 0 && metadata.EntryNode is not null && metadata.ExitNode is not null && metadata.EntryNode != metadata.ExitNode )
				{
					var count = master._header.NumLocalNodes;
					var row = checked( master._header.LocalNodeIndex + (sequence.LocalEntryNode - 1) * count );
					metadata.TransitionGoals = Enumerable.Range( 0, count ).Where( goal => source.Data[row + goal] == sequence.LocalExitNode )
						.Select( goal => master.ReadNode( source.Data, goal + 1 ) ).ToArray();
				}
				(metadata.Movement, metadata.GroundSpeed) = GroundMotion( source, index, null );
				if ( !metadata.Movement.IsNearlyZero() )
					(metadata.MovementPath, metadata.MovementYaw) = MovementPath( source, index, frameCount, metadata.Movement );
				var ramp = PoseBlend( source, index );
				if ( delta && IsBlendGrid( source, index ) )
					metadata.IkTargets = LayerLocks( source, index );
				else if ( !delta || (sequence.NumIkRules > 0 && metadata.Activity?.StartsWith( "ACT_VM_" ) == true) )
					metadata.IkTargets = IkTargets( source, index, ramp );
				var mask = BoneMask( source, index, metadata.IkTargets );
				masked = mask >= 0;
				metadata.BoneMask = masked ? $"weights/{mask}" : null;
				if ( masked )
				{
					// A delta gesture can layer absolute poses onto selected bones (e.g. TF2 reloads).
					// Play those through the mask and keep the remaining motion additive.
					metadata.Delta = false;
					metadata.PoseBlend = ramp;
				}
				var deltaLayers = DeltaLayers( source, index );
				liveLayers = delta ? [] : deltaLayers.Where( layer => IsBlendGrid( layer.Source, layer.Index )
					&& (layer.Source.Sequences[layer.Index].Flags & SequencePost) != 0 ).ToHashSet();
				// A timed aim layer can occupy the parent's grid. Each cell then carries its authored
				// envelope and IK through the whole clip, including the frames where it releases.
				if ( !masked && !IsBlendGrid( source, index ) && liveLayers.Count == 1 )
				{
					var layer = liveLayers.First();
					for ( var i = 0; i < sequence.NumAutoLayers; i++ )
					{
						var entry = source.SequenceData( index, sequence.AutoLayerIndex + i * 24L, 24 );
						var flags = BinaryPrimitives.ReadInt32LittleEndian( entry[4..] );
						if ( Defined( source, BinaryPrimitives.ReadInt16LittleEndian( entry ) ) == layer
							&& (flags & LayerPose) == 0 && ReadRamp( entry, flags ).IsTimed )
						{
							grid = layer;
							break;
						}
					}
				}
				var bakedLayers = !masked && IsBlendGrid( grid.Source, grid.Index )
					? liveLayers.Where( layer => SameGrid( grid, layer ) ).ToHashSet() : [];
				liveLayers.ExceptWith( bakedLayers );
				metadata.AdditiveLayers = deltaLayers.Where( x => !bakedLayers.Contains( x ) && (!masked || IsBlendGrid( x.Source, x.Index )) ).Select( x => x.Source.SequenceName( x.Index ) )
					.Where( x => !string.IsNullOrWhiteSpace( x ) ).Distinct().ToArray();
				if ( masked && (delta || deltaLayers.Any( x => !IsBlendGrid( x.Source, x.Index ) && ReachesPast( x.Source, x.Index, boneMasks[mask].Weights ) )) )
				{
					// The clip of a masked sequence has its delta layers baked in on the bones it weights. What they
					// do to the other bones would be lost behind the mask, so it is offered as an additive clip of its own.
					var remainder = $"__additive/{name}";
					var weights = boneMasks[mask].Weights;
					result.Add( new( remainder, rate, looping, frameCount, () => new( BakeRemainder( source, index, frameCount, weights ) ),
						new SourceModelSequenceData { Name = remainder, Looping = looping, Delta = true }, Delta: true ) );
					names.Add( remainder );
					metadata.AdditiveLayers = [.. metadata.AdditiveLayers, remainder];
				}
				if ( !delta && !masked && metadata.IkTargets is { Length: > 0 } )
				{
					var rest = SourceAnimations.HoldRestClip( name );
					names.Add( rest );
					result.Add( new( rest, rate, false, 1, () => Bake( source, index, 1, null, NoParameters, solveIk: false ), null ) );
				}
				// Viewmodel action layers are also played as standalone clips on replacement hands.
				// Fill unweighted bones from the idle before converting either skeleton's pose.
				var actionBase = masked && metadata.Activity?.StartsWith( "ACT_VM_" ) == true
					&& metadata.Activity.EndsWith( "_LAYER" ) && sequenceSlots.TryGetValue( "idle", out var idleSlot )
					? new[] { sequences[idleSlot] } : null;
				names.Add( name );
				result.Add( new( name, rate, looping, frameCount, () => Bake( source, index, frameCount, null, NoParameters, masked, underlying: actionBase ), metadata, Delta: metadata.Delta ) );
				if ( liveLayers.Count > 0 )
					AddUnlayeredClip( name, rate, looping, frameCount, () => Bake( source, index, frameCount, null, NoParameters, masked, omit: liveLayers, underlying: actionBase ) );
			}
			catch ( Exception e ) when ( IsDataError( e ) )
			{
				Log.Trace( $"{source.Path}: sequence '{name}' was not imported: {e.Message}" );
				return;
			}

			try
			{
				ExportGrid( source, index, name, metadata, masked, liveLayers, grid );
			}
			catch ( Exception e ) when ( IsDataError( e ) )
			{
				Log.Trace( $"{source.Path}: blend grid of sequence '{name}' was not imported: {e.Message}" );
			}
		}

		private bool SameGrid( (AnimationSource Source, int Index) a, (AnimationSource Source, int Index) b )
		{
			for ( var axis = 0; axis < 2; axis++ )
			{
				var first = Axis( a.Source, a.Index, axis );
				var second = Axis( b.Source, b.Index, axis );
				if ( first?.Parameter != second?.Parameter || (first is not null && !first.Positions.SequenceEqual( second.Positions )) )
					return false;
				if ( axis == 0 && first is null ) return false;
			}
			return true;
		}

		private void AddUnlayeredClip( string name, float rate, bool loop, int frames, Func<BakedClip> bake )
		{
			var clip = SourceAnimations.UnlayeredClip( name );
			names.Add( clip );
			result.Add( new( clip, rate, loop, frames, bake, null ) );
		}

		private void ExportGrid( AnimationSource source, int index, string name, SourceModelSequenceData metadata, bool masked,
			HashSet<(AnimationSource, int)> liveLayers, (AnimationSource Source, int Index) grid )
		{
			var sequence = source.Sequences[index];
			var shape = grid.Source.Sequences[grid.Index];
			var width = shape.GroupSize;
			var height = shape.GroupSize2;
			if ( shape.NumBlends < 2 || width < 2 )
				return;
			var axes = new List<SourceModelSequenceData.BlendAxis> { Axis( grid.Source, grid.Index, 0 ) };
			if ( height > 1 )
				axes.Add( Axis( grid.Source, grid.Index, 1 ) );
			if ( axes.Contains( null ) )
				return;

			var single = true;

			// Cells that share an animation are the same clip unless a layer could tell them apart.
			var sameAnimation = sequence.NumAutoLayers == 0 && autoplay.Count == 0 ? new Dictionary<int, string>() : null;
			var delta = metadata.Delta;
			var clips = new string[width * height];
			var movement = new Vector3[clips.Length];
			var speeds = new float[clips.Length];
			var added = new List<ImportedAnimation>();
			for ( var cell = 0; cell < clips.Length; cell++ )
			{
				var x = cell % width;
				var y = cell / width;
				(int X, int Y) baseCell = grid == (source, index) ? (x, y) : (0, 0);
				(movement[cell], speeds[cell]) = GroundMotion( source, index, baseCell );
				var animation = source.Animation( index, baseCell.X, baseCell.Y );
				if ( sameAnimation is not null && sameAnimation.TryGetValue( animation, out var existing ) )
				{
					clips[cell] = existing;
					continue;
				}
				var clip = $"__blend/{name}/{cell}";
				if ( names.Contains( clip ) )
					throw new InvalidDataException( "Blend clip name is already in use." );
				var parameters = new Dictionary<string, float>( StringComparer.OrdinalIgnoreCase ) { [axes[0].Parameter] = axes[0].Positions[x] };
				if ( height > 1 )
					parameters[axes[1].Parameter] = axes[1].Positions[y];
				var (frameCount, rate) = Timing( source, index, baseCell );
				single &= frameCount == 1;
				added.Add( new( clip, rate, (sequence.Flags & SequenceLooping) != 0, frameCount,
					() => Bake( source, index, frameCount, baseCell, parameters, masked ), null, Delta: delta ) );
				if ( liveLayers.Count > 0 )
					AddUnlayeredClip( clip, rate, (sequence.Flags & SequenceLooping) != 0, frameCount,
						() => Bake( source, index, frameCount, baseCell, parameters, masked, omit: liveLayers ) );
				clips[cell] = clip;
				sameAnimation?.Add( animation, clip );
			}

			foreach ( var clip in added )
			{
				names.Add( clip.Name );
				result.Add( clip );
			}
			metadata.BlendAxes = axes.ToArray();
			metadata.BlendGrid = clips;
			metadata.BlendGridMovement = movement;
			metadata.BlendGridSpeeds = speeds;
			if ( !delta && height == 1 && single )
			{
				metadata.BlendParameter = axes[0].Parameter;
				metadata.BlendPositions = axes[0].Positions;
				metadata.BlendClips = clips;
			}
		}

		// A static autoplay pose grid maps to additive layers a consumer drives by parameter.
		// Its neutral pose is already baked into every clip, so the layer clips are relative to it.
		private void ExportPoseLayer( AnimationSource source, int index, string label )
		{
			var sequence = source.Sequences[index];
			var delta = (sequence.Flags & SequenceDelta) != 0;
			// A delta grid has to be post-multiplied to be an additive clip; a grid of absolute poses always can be.
			if ( (sequence.Flags & SequenceAutoplay) == 0 || (delta && (sequence.Flags & SequencePost) == 0)
				|| sequence.GroupSize < 2 || sequence.NumAutoLayers != 0 )
				return;
			ValidateGrid( sequence );
			var axis = Axis( source, index, 0 );
			var second = Axis( source, index, 1 );
			if ( axis is null || sequence.GroupSize2 > 1 && second is null )
				return;
			for ( var i = 0; i < sequence.NumBlends; i++ )
			{
				var animation = source.Mdl.ReadAnimationDescriptor( source.Data, source.Animation( index, i % sequence.GroupSize, i / sequence.GroupSize ) );
				if ( animation.NumFrames != 1 || ((animation.Flags & AnimationDelta) != 0) != delta )
					return;
			}
			var clips = Enumerable.Range( 0, sequence.NumBlends ).Select( i => $"__pose/{label}/{i}" ).ToArray();
			if ( clips.Any( names.Contains ) )
				return;
			var layer = new SourceModelPoseLayerData { Name = label, Parameter = axis.Parameter, Positions = axis.Positions, SecondAxis = second, Clips = clips };
			for ( var i = 0; i < clips.Length; i++ )
			{
				var cell = i;
				names.Add( clips[i] );
				result.Add( new( clips[i], 30, false, 1, () => new( [WithIkBones( PoseLayerFrame( source, index, cell ), buffers: null, context: null )] ), null, layer, Delta: true ) );
			}
		}

		private Transform[] PoseLayerFrame( AnimationSource source, int index, int cell )
		{
			decoded.Clear();
			var delta = (source.Sequences[index].Flags & SequenceDelta) != 0;
			var buffers = new PoseBuffers( bind.Length );
			var neutral = buffers.Layer( 0 );
			var sample = buffers.Layer( 1 );
			CalcPose( neutral, buffers, source, index, 0, null, NoParameters );
			var width = source.Sequences[index].GroupSize;
			CalcPose( sample, buffers, source, index, 0, (cell % width, cell / width), NoParameters );
			var frame = new Transform[bind.Length];
			for ( var bone = 0; bone < frame.Length; bone++ )
			{
				var mapped = source.BoneMap[bone];
				var weight = mapped < 0 ? 0 : source.Weight( index, mapped );
				// Absolute poses replace the bones they weight fully, so the step from the baked neutral pose
				// to the selected one is exact there and scaled by the weight elsewhere.
				var rotation = delta
					? QuaternionScale( neutral[bone].Rotation, weight ).Inverse * QuaternionScale( sample[bone].Rotation, weight )
					: QuaternionScale( (neutral[bone].Rotation.Inverse * sample[bone].Rotation).Normal, weight );
				frame[bone] = new Transform( (sample[bone].Position - neutral[bone].Position) * weight, rotation.Normal );
			}
			return frame;
		}

		// The weight a sequence poses each bone with: its own weight list, and those of the non-delta
		// sequences it layers on. Gestures often weight nothing themselves and animate only through
		// their layers. Delta layers add to whatever pose is below them and need no mask.
		private float[] AbsoluteWeights( AnimationSource source, int index, int depth )
		{
			var weights = new float[bind.Length];
			if ( depth > MaxLayerDepth || (uint)index >= source.Sequences.Length )
				return weights;
			var sequence = source.Sequences[index];
			if ( (sequence.Flags & SequenceDelta) == 0 )
			{
				for ( var bone = 0; bone < weights.Length; bone++ )
				{
					var mapped = source.BoneMap[bone];
					if ( mapped >= 0 )
						weights[bone] = source.Weight( index, mapped );
				}
			}
			if ( sequence.NumAutoLayers is < 0 or > 64 )
				return weights;
			for ( var i = 0; i < sequence.NumAutoLayers; i++ )
			{
				var layer = source.SequenceData( index, sequence.AutoLayerIndex + i * 24L, 24 );
				// Local layers pose the sequence before its own weights apply, so those still bound them.
				if ( (BinaryPrimitives.ReadInt32LittleEndian( layer[4..] ) & LayerLocal) != 0 )
					continue;
				if ( Defined( source, BinaryPrimitives.ReadInt16LittleEndian( layer ) ) is not { } child )
					continue;
				var layered = AbsoluteWeights( child.Source, child.Index, depth + 1 );
				for ( var bone = 0; bone < weights.Length; bone++ )
				{
					weights[bone] = MathF.Max( weights[bone], layered[bone] );
				}
			}
			return weights;
		}

		// The delta sequences a sequence layers on itself, directly or through its non-delta layers.
		private List<(AnimationSource Source, int Index)> DeltaLayers( AnimationSource source, int index, int depth = 0, List<(AnimationSource Source, int Index)> layers = null )
		{
			layers ??= [];
			var sequence = source.Sequences[index];
			for ( var i = 0; i < sequence.NumAutoLayers && i < 64 && depth <= 8; i++ )
			{
				int layer = BinaryPrimitives.ReadInt16LittleEndian( source.SequenceData( index, sequence.AutoLayerIndex + i * 24L, 24 ) );
				if ( (uint)layer >= source.Sequences.Length || Defined( source, layer ) is not { } child )
					continue;
				if ( (child.Source.Sequences[child.Index].Flags & SequenceDelta) == 0 )
					DeltaLayers( child.Source, child.Index, depth + 1, layers );
				else if ( !layers.Contains( child ) )
					layers.Add( child );
			}
			return layers;
		}

		// A layer names a sequence of its own model, where a $declaresequence placeholder stands for the
		// sequence of that name the including model defines. A placeholder nothing defines (monk's layer_Aim_all) has no animation.
		private (AnimationSource Source, int Index)? Defined( AnimationSource source, int index )
		{
			if ( (uint)index >= source.Sequences.Length || (source.Sequences[index].Flags & SequenceOverride) == 0 )
				return (source, index);
			if ( !sequenceSlots.TryGetValue( source.SequenceName( index ), out var slot ) )
				return null;
			var defined = sequences[slot];
			return (defined.Source.Sequences[defined.Index].Flags & SequenceOverride) != 0 ? null : (defined.Source, defined.Index);
		}

		// A pose parameter grid is left for the consumer to drive rather than folded into another clip.
		private static bool IsBlendGrid( AnimationSource source, int index ) => source.Sequences[index].NumBlends > 1;

		// Whether a delta sequence moves a bone the mask does not weight fully.
		private bool ReachesPast( AnimationSource source, int index, float[] mask )
		{
			for ( var bone = 0; bone < bind.Length; bone++ )
			{
				var mapped = source.BoneMap[bone];
				if ( mapped >= 0 && mask[bone] < 1 && source.Weight( index, mapped ) > 0 )
					return true;
			}
			return false;
		}

		// What a masked sequence's delta layers add to each bone, less the share its masked clip already carries.
		private Transform[][] BakeRemainder( AnimationSource source, int index, int frameCount, float[] mask )
		{
			decoded.Clear();
			var buffers = new PoseBuffers( bind.Length );
			var frames = new Transform[frameCount][];
			for ( var frame = 0; frame < frameCount; frame++ )
			{
				var cycle = frameCount == 1 ? 0 : (float)frame / (frameCount - 1);
				var pose = Enumerable.Repeat( Transform.Zero, bind.Length ).ToArray();
				Accumulate( pose, buffers, source, index, cycle, 1, 0, null, NoParameters, deltasOnly: true );
				for ( var bone = 0; bone < pose.Length; bone++ )
				{
					var rest = 1 - mask[bone];
					pose[bone] = new Transform( pose[bone].Position * rest, QuaternionScale( pose[bone].Rotation, rest ).Normal );
				}
				frames[frame] = WithIkBones( pose, buffers, null );
			}
			decoded.Clear();
			return frames;
		}

		// The bone mask for a sequence that poses only part of the skeleton, or -1 when it needs none:
		// Pure deltas apply their weights when baked. Only absolute poses need a mask.
		private int BoneMask( AnimationSource source, int index, SourceModelSequenceData.IkTarget[] targets )
		{
			var sequence = source.Sequences[index];
			if ( (sequence.Flags & SequenceDelta) != 0 && sequence.NumAutoLayers == 0 )
				return -1;
			var weights = AbsoluteWeights( source, index, 0 );
			var partial = false;
			var posed = false;
			for ( var bone = 0; bone < weights.Length; bone++ )
			{
				partial |= source.BoneMap[bone] >= 0 && weights[bone] < 1;
				posed |= weights[bone] > 0;
			}
			if ( !partial || (!posed && (sequence.Flags & SequenceDelta) != 0) )
				return -1;
			var names = targets.Select( t => t.TargetBone ).ToArray();
			var existing = boneMasks.FindIndex( x => x.Weights.AsSpan().SequenceEqual( weights ) && x.Targets.AsSpan().SequenceEqual( names ) );
			if ( existing >= 0 || boneMasks.Count >= MaxBoneMasks )
				return existing;
			boneMasks.Add( (weights, names) );
			return boneMasks.Count - 1;
		}

		private SourceModelSequenceData.BlendAxis Axis( AnimationSource source, int index, int axis )
		{
			var sequence = source.Sequences[index];
			var count = axis == 0 ? sequence.GroupSize : sequence.GroupSize2;
			var parameter = axis == 0 ? sequence.ParamIndex : sequence.ParamIndex2;
			if ( count is < 2 or > 64 || (uint)parameter >= source.PoseParameters.Length )
				return null;
			var name = source.PoseParameters[parameter].Name;
			if ( string.IsNullOrWhiteSpace( name ) )
				return null;
			var start = axis == 0 ? sequence.ParamStart : sequence.ParamStart2;
			var end = axis == 0 ? sequence.ParamEnd : sequence.ParamEnd2;
			var positions = new float[count];
			for ( var i = 0; i < count; i++ )
			{
				positions[i] = sequence.PoseKeyIindex != 0 ? PoseKey( source, index, axis, i ) : start + (end - start) * i / (count - 1);
				if ( !float.IsFinite( positions[i] ) )
					throw new InvalidDataException( "Invalid sequence pose key." );
			}
			var range = poseParameters[name];
			return new() { Parameter = name, Min = MathF.Min( range.Start, range.End ), Max = MathF.Max( range.Start, range.End ), Loop = range.Loop, Positions = positions };
		}

		private static float PoseKey( AnimationSource source, int index, int axis, int key )
		{
			var sequence = source.Sequences[index];
			return BinaryPrimitives.ReadSingleLittleEndian( source.SequenceData( index, sequence.PoseKeyIindex + (axis * sequence.GroupSize + key) * 4L, 4 ) );
		}

		// The grid cell nearest the pose with every parameter at zero; it gives the clip its length and rate.
		private (int X, int Y) NeutralCell( AnimationSource source, int index )
		{
			var x = LocalPoseParameter( source, index, 0, NoParameters );
			var y = LocalPoseParameter( source, index, 1, NoParameters );
			return (x.Weight > 0.5f ? x.Index + 1 : x.Index, y.Weight > 0.5f ? y.Index + 1 : y.Index);
		}

		private (int FrameCount, float Rate) Timing( AnimationSource source, int index, (int X, int Y) cell )
		{
			ValidateGrid( source.Sequences[index] );
			var animation = source.Mdl.ReadAnimationDescriptor( source.Data, source.Animation( index, cell.X, cell.Y ) );
			if ( animation.NumFrames is < 1 or > MaxAnimationFrames || !float.IsFinite( animation.Fps ) || animation.Fps <= 0 )
				throw new InvalidDataException( "Invalid animation frame count or rate." );
			return (animation.NumFrames, animation.Fps);
		}

		// The ground motion of one cycle and the speed it is authored for, averaged across the grid cells
		// using their weights at the current pose parameters.
		private (Vector3 Movement, float Speed) GroundMotion( AnimationSource source, int index, (int X, int Y)? cell )
		{
			var movement = Vector3.Zero;
			var cyclesPerSecond = 0f;
			Span<(int Animation, float Weight)> animations = stackalloc (int, float)[BlendCorners];
			var count = GetBlendedAnimations( source, index, cell, NoParameters, animations );
			foreach ( var (animationIndex, weight) in animations[..count] )
			{
				var animation = source.Mdl.ReadAnimationDescriptor( source.Data, animationIndex );
				movement += source.Mdl.ReadAnimationMovement( source.Data, animationIndex, animation ).Position * weight;
				if ( animation.NumFrames > 1 && float.IsFinite( animation.Fps ) )
					cyclesPerSecond += animation.Fps / (animation.NumFrames - 1) * weight;
			}
			var duration = cyclesPerSecond > 0 ? 1 / cyclesPerSecond : 0.1f;
			return (movement, movement.Length / duration);
		}

		// Ground position and yaw turned at evenly spaced cycles, one per frame up to MaxPathPoints.
		// The path is empty when it is steady and straight, since Movement alone describes that; the yaw when it doesn't turn.
		private (Vector3[] Path, float[] Yaw) MovementPath( AnimationSource source, int index, int frameCount, Vector3 movement )
		{
			const int MaxPathPoints = 64;
			const float SteadyTolerance = 1;
			const float TurnTolerance = 0.5f;
			var count = Math.Clamp( frameCount, 2, MaxPathPoints );
			var path = new Vector3[count];
			var yaw = new float[count];
			Span<(int Animation, float Weight)> animations = stackalloc (int, float)[BlendCorners];
			var blendCount = GetBlendedAnimations( source, index, null, NoParameters, animations );
			foreach ( var (animationIndex, weight) in animations[..blendCount] )
			{
				var animation = source.Mdl.ReadAnimationDescriptor( source.Data, animationIndex );
				for ( var i = 0; i < count; i++ )
				{
					var frame = (animation.NumFrames - 1) * (float)i / (count - 1);
					var (position, turned) = source.Mdl.ReadAnimationMovement( source.Data, animationIndex, animation, frame );
					path[i] += position * weight;
					yaw[i] += turned * weight;
				}
			}

			if ( path.Any( p => !float.IsFinite( p.x + p.y + p.z ) ) )
				return ([], []);
			var steady = path.Select( ( p, i ) => p.Distance( movement * i / (count - 1) ) ).All( x => x < SteadyTolerance );
			var turns = yaw.Any( x => MathF.Abs( x ) > TurnTolerance );
			return (steady && !turns ? [] : path, turns ? yaw : []);
		}

		private static void ValidateGrid( StudioSeqDesc sequence )
		{
			if ( sequence.GroupSize < 1 || sequence.GroupSize2 < 1 || (long)sequence.GroupSize * sequence.GroupSize2 != sequence.NumBlends )
				throw new InvalidDataException( "Invalid sequence blend grid." );
		}

		// A masked sequence is meant to be layered through its bone mask, which applies the weights; baking
		// them in as well would apply them twice, and a layer ramping in would drag the bind pose along.
		// So the first non-delta sequence to weight a bone poses it fully, whatever its weight at that moment;
		// later ones blend over it by their weights.
		// Evaluate the same sequence stack as the source character before changing skeletons.
		private BakedClip BakeStack( string[] layers, Dictionary<string, float> parameters, int frames )
		{
			var stack = layers.Select( name => sequences[sequenceSlots[name]] ).ToArray();
			var last = stack[^1];
			try { return Bake( last.Source, last.Index, frames, null, parameters, underlying: stack[..^1] ); }
			finally { bakeFrames?.Clear(); }
		}

		private BakedClip Bake( AnimationSource source, int index, int frameCount, (int X, int Y)? cell, Dictionary<string, float> parameters, bool masked = false, bool solveIk = true, HashSet<(AnimationSource, int)> omit = null, (AnimationSource Source, int Index, string Name)[] underlying = null )
		{
			decoded.Clear();
			var delta = !masked && underlying is null && (source.Sequences[index].Flags & SequenceDelta) != 0;
			var buffers = new PoseBuffers( bind.Length );
			var frames = new Transform[frameCount][];
			// Appending IK targets or ground contacts copies the pose into the output frame.
			var poseBuffer = ikBones.Count > 0 || groundChains.Count > 0 ? new Transform[bind.Length] : null;
			var covered = masked ? new bool[bind.Length] : null;
			var ik = NewIkContext();
			Dictionary<string, float[]> releases = null;
			Dictionary<string, float[][]> contacts = null;
			for ( var frame = 0; frame < frameCount; frame++ )
			{
				var cycle = frameCount == 1 ? 0 : (float)frame / (frameCount - 1);
				var pose = poseBuffer ?? new Transform[bind.Length];
				if ( delta )
					Array.Fill( pose, Transform.Zero );
				else
					bind.AsSpan().CopyTo( pose );
				covered.AsSpan().Clear();
				if ( ik is not null )
					foreach ( var rules in ik )
						rules.Clear();

				if ( underlying is not null )
					foreach ( var layer in underlying )
						Accumulate( pose, buffers, layer.Source, layer.Index, 0, 1, 0, null, parameters, ik: ik );
				Accumulate( pose, buffers, source, index, cycle, 1, 0, cell, parameters, covered, ik, omit: omit );
				if ( !delta )
				{
					// Bake autoplay layers at the clip's cycle.
					foreach ( var layer in autoplay )
						Accumulate( pose, buffers, layer.Source, layer.Index, cycle, 1, 0, null, parameters );
				}
				// A masked sequence leaves the rest of the body to whatever it is layered over, so where its
				// chains end up is only known at runtime; a whole-body sequence is solved here.
				if ( !masked && solveIk )
					SolveIk( pose, buffers, ik );
				for ( var bone = 0; bone < pose.Length; bone++ )
				{
					var p = pose[bone].Position;
					var q = pose[bone].Rotation;
					var length = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
					if ( !float.IsFinite( p.x ) || !float.IsFinite( p.y ) || !float.IsFinite( p.z ) || !float.IsFinite( length ) || length < 1e-12f )
						throw new InvalidDataException( "Non-finite or degenerate animation pose." );
					pose[bone].Rotation = q.Normal;
				}
				frames[frame] = WithIkBones( pose, buffers, ik, delta );
				if ( !delta && !masked && ik is not null ) BakeGround( frames[frame], pose, buffers, ik, frame, frameCount, ref contacts );
				if ( masked && ik is not null ) RecordReleases( ik, frame, frameCount, ref releases );
			}
			decoded.Clear();
			return new( frames, releases, contacts );
		}

		// Blends one sequence, then its auto layers, onto the pose, and gathers
		// its IK rules. Without a pose it only gathers the rules.
		private void Accumulate( Transform[] pose, PoseBuffers buffers, AnimationSource source, int index, float cycle, float weight, int depth, (int X, int Y)? cell,
			Dictionary<string, float> parameters, bool[] covered = null, List<IkRule>[] ik = null, bool deltasOnly = false, HashSet<(AnimationSource, int)> omit = null )
		{
			if ( depth > MaxLayerDepth || (uint)index >= source.Sequences.Length )
				throw new InvalidDataException( "Invalid or cyclic animation layer." );
			weight = float.IsFinite( weight ) ? Math.Clamp( weight, 0, 1 ) : 0;
			var flags = source.Sequences[index].Flags;
			var local = (flags & SequenceLocal) != 0;
			// A lock holds on to the pose below a layer; the base sequence has nothing below it.
			var locks = pose is not null && depth > 0 && !deltasOnly ? RecordIkLocks( source, index, pose, buffers ) : null;
			if ( pose is null )
			{
				if ( local )
					AddLayers( null, buffers, source, index, cycle, 1, depth, true, parameters, null, ik );
			}
			else if ( !deltasOnly || (flags & SequenceDelta) != 0 )
			{
				// With deltasOnly the pose is the sum of the delta sequences alone; absolute poses are passed over.
				var sequencePose = buffers.Layer( depth );
				CalcPose( sequencePose, buffers, source, index, cycle, cell, parameters );
				if ( local )
					AddLayers( sequencePose, buffers, source, index, cycle, 1, depth, true, parameters, null, ik, deltasOnly, omit );
				SlerpBones( pose, source, index, sequencePose, weight, covered );
			}
			AddIkRules( buffers, ik, source, index, cycle, weight, cell, parameters );
			AddLayers( pose, buffers, source, index, cycle, weight, depth, false, parameters, covered, ik, deltasOnly, omit );
			if ( locks is not null )
				SolveIkLocks( pose, buffers, locks );
		}

		private static SourceModelSequenceData.LayerRamp ReadRamp( ReadOnlySpan<byte> layer, int flags ) => new(
			BinaryPrimitives.ReadSingleLittleEndian( layer[8..] ), BinaryPrimitives.ReadSingleLittleEndian( layer[12..] ),
			BinaryPrimitives.ReadSingleLittleEndian( layer[16..] ), BinaryPrimitives.ReadSingleLittleEndian( layer[20..] ), (flags & LayerSpline) != 0 );

		private SourceModelSequenceData.LayerRamp? PoseBlend( AnimationSource source, int index )
		{
			var sequence = source.Sequences[index];
			if ( sequence.NumAutoLayers is <= 0 or > 64 )
				return null;

			SourceModelSequenceData.LayerRamp? blend = null;
			for ( var i = 0; i < sequence.NumAutoLayers; i++ )
			{
				var layer = source.SequenceData( index, sequence.AutoLayerIndex + i * 24L, 24 );
				var flags = BinaryPrimitives.ReadInt32LittleEndian( layer[4..] );
				if ( Defined( source, BinaryPrimitives.ReadInt16LittleEndian( layer ) ) is not { } child
					|| (child.Source.Sequences[child.Index].Flags & SequenceDelta) != 0 )
					continue;

				var ramp = ReadRamp( layer, flags );
				if ( blend.HasValue || !ramp.IsTimed || child.Source.Sequences[child.Index].NumAutoLayers != 0
					|| (flags & (LayerLocal | LayerPose | LayerCrossfade)) != 0 )
					return null;
				blend = ramp;
			}
			return blend.HasValue && ((sequence.Flags & SequenceDelta) != 0 || !source.BoneMap.Any( bone => bone >= 0 && source.Weight( index, bone ) > 0 )) ? blend : null;
		}

		private void AddLayers( Transform[] pose, PoseBuffers buffers, AnimationSource source, int index, float cycle, float weight, int depth, bool local, Dictionary<string, float> parameters, bool[] covered = null, List<IkRule>[] ik = null, bool deltasOnly = false, HashSet<(AnimationSource, int)> omit = null )
		{
			var sequence = source.Sequences[index];
			if ( sequence.NumAutoLayers is < 0 or > 64 )
				throw new InvalidDataException( "Invalid animation layer count." );
			for ( var i = 0; i < sequence.NumAutoLayers; i++ )
			{
				// mstudioautolayer_t: sequence, pose parameter, flags, start, peak, tail, end
				var layer = source.SequenceData( index, sequence.AutoLayerIndex + i * 24L, 24 );
				var flags = BinaryPrimitives.ReadInt32LittleEndian( layer[4..] );
				if ( ((flags & LayerLocal) != 0) != local )
					continue;
				var blend = ReadRamp( layer, flags );
				var layerCycle = cycle;
				var layerWeight = weight;
				if ( blend.IsTimed )
				{
					// The layer ramps in and out over the cycle, or over a pose parameter.
					var driven = (flags & LayerPose) != 0;
					var position = driven ? ParameterValue( source, BinaryPrimitives.ReadInt16LittleEndian( layer[2..] ), parameters ) : cycle;
					if ( position < blend.Start || position >= blend.End )
					{
						// A masked pose fades at playback. Its boundary frames must still contain
						// the arm pose, otherwise interpolation pulls the arms toward bind pose.
						if ( covered is null || driven || sequence.NumAutoLayers != 1 || blend.End <= blend.Start )
							continue;
						position = Math.Clamp( position, blend.Start, blend.End );
					}
					var ramp = blend.Weight( position );
					if ( (flags & LayerCrossfade) != 0 && position > blend.Tail )
						layerWeight = ramp * weight / (1 - weight + ramp * weight);
					else if ( (flags & LayerNoBlend) != 0 )
						layerWeight = ramp;
					else
						layerWeight = weight * ramp;
					if ( !driven )
						layerCycle = (position - blend.Start) / (blend.End - blend.Start);
				}
				int child = BinaryPrimitives.ReadInt16LittleEndian( layer );
				if ( Defined( source, child ) is not { } resolved || omit?.Contains( resolved ) == true )
					continue;
				(var layerSource, child) = resolved;
				// A delta grid is not part of the remainder; the consumer drives it by its parameters.
				if ( deltasOnly && (uint)child < layerSource.Sequences.Length && (layerSource.Sequences[child].Flags & SequenceDelta) != 0 && IsBlendGrid( layerSource, child ) )
					continue;
				Accumulate( pose, buffers, layerSource, child, layerCycle, layerWeight, depth + 1, null, parameters, covered, ik, deltasOnly, omit );
			}
		}

		// Blend bones using the sequence's weights.
		// <paramref name="covered"/> is set while baking a masked sequence: the bones a non-delta sequence has posed so far.
		private void SlerpBones( Transform[] pose, AnimationSource source, int index, Transform[] local, float weight, bool[] covered )
		{
			var flags = source.Sequences[index].Flags;
			if ( covered is not null && (flags & SequenceDelta) == 0 )
			{
				for ( var bone = 0; bone < pose.Length; bone++ )
				{
					var mapped = source.BoneMap[bone];
					if ( mapped < 0 || covered[bone] || source.Weight( index, mapped ) <= 0 )
						continue;
					pose[bone] = local[bone];
					covered[bone] = true;
				}
			}
			if ( weight <= 0 )
				return;
			// A masked clip is layered over a body only known at runtime, by its mask in parent space.
			if ( covered is null && (flags & (SequenceDelta | SequenceWorld)) == SequenceWorld )
			{
				WorldSpaceSlerp( pose, source, index, local, weight );
				return;
			}
			for ( var bone = 0; bone < pose.Length; bone++ )
			{
				var mapped = source.BoneMap[bone];
				if ( mapped < 0 )
					continue;
				var amount = weight * source.Weight( index, mapped );
				if ( amount <= 0 )
					continue;
				if ( (flags & SequenceDelta) != 0 )
				{
					var rotation = QuaternionScale( local[bone].Rotation, amount );
					pose[bone].Rotation = ((flags & SequencePost) != 0 ? pose[bone].Rotation * rotation : rotation * pose[bone].Rotation).Normal;
					pose[bone].Position += local[bone].Position * amount;
				}
				else
				{
					pose[bone].Position = Vector3.Lerp( pose[bone].Position, local[bone].Position, amount );
					pose[bone].Rotation = Rotation.Slerp( pose[bone].Rotation, local[bone].Rotation, amount );
				}
			}
		}

		// A weighted bone turns towards the sequence's model-space rotation, so it keeps
		// that orientation whatever the bones above it do. Positions still blend in parent space, and the root's stays.
		private void WorldSpaceSlerp( Transform[] pose, AnimationSource source, int index, Transform[] local, float weight )
		{
			var from = new Rotation[pose.Length];
			var to = new Rotation[pose.Length];
			var result = new Rotation[pose.Length];
			for ( var bone = 0; bone < pose.Length; bone++ )
			{
				var parent = master.Bones[bone].Parent;
				if ( parent >= bone )
					throw new InvalidDataException( "A bone precedes its parent." );
				from[bone] = parent < 0 ? pose[bone].Rotation : from[parent] * pose[bone].Rotation;
				to[bone] = parent < 0 ? local[bone].Rotation : to[parent] * local[bone].Rotation;
				var mapped = source.BoneMap[bone];
				var amount = mapped < 0 ? 0 : weight * source.Weight( index, mapped );
				if ( amount <= 0 )
				{
					result[bone] = parent < 0 ? pose[bone].Rotation : result[parent] * pose[bone].Rotation;
					continue;
				}
				result[bone] = Rotation.Slerp( from[bone], to[bone], amount );
				if ( parent < 0 )
				{
					pose[bone].Rotation = result[bone];
					continue;
				}
				pose[bone].Rotation = (result[parent].Inverse * result[bone]).Normal;
				pose[bone].Position = Vector3.Lerp( pose[bone].Position, local[bone].Position, amount );
			}
		}

		// The sequence's blend grid at the current pose parameters, in master bone order.
		private void CalcPose( Transform[] pose, PoseBuffers buffers, AnimationSource source, int index, float cycle, (int X, int Y)? cell, Dictionary<string, float> parameters )
		{
			var sequence = source.Sequences[index];
			ValidateGrid( sequence );
			if ( !float.IsFinite( cycle ) )
				cycle = 0;
			if ( cycle < 0 || cycle > 1 )
				cycle = (sequence.Flags & SequenceLooping) != 0 ? cycle - MathF.Floor( cycle ) : Math.Clamp( cycle, 0, 1 );
			var x = cell is { } pinned ? (Index: pinned.X, Weight: 0f) : LocalPoseParameter( source, index, 0, parameters );
			var y = cell is { } pinnedRow ? (Index: pinnedRow.Y, Weight: 0f) : LocalPoseParameter( source, index, 1, parameters );

			void Row( Transform[] output, int row )
			{
				if ( x.Weight > 0.999f )
				{
					Sample( output, source, source.Animation( index, x.Index + 1, row ), cycle );
					return;
				}
				Sample( output, source, source.Animation( index, x.Index, row ), cycle );
				if ( x.Weight >= 0.001f )
				{
					var endpoint = buffers.Cell;
					Sample( endpoint, source, source.Animation( index, x.Index + 1, row ), cycle );
					Blend( output, endpoint, x.Weight );
				}
			}

			if ( y.Weight > 0.999f )
			{
				Row( pose, y.Index + 1 );
				return;
			}
			Row( pose, y.Index );
			if ( y.Weight >= 0.001f )
			{
				var endpoint = buffers.Row;
				Row( endpoint, y.Index + 1 );
				Blend( pose, endpoint, y.Weight );
			}
		}

		private static void Blend( Transform[] pose, Transform[] other, float weight )
		{
			for ( var bone = 0; bone < pose.Length; bone++ )
			{
				pose[bone].Position = Vector3.Lerp( pose[bone].Position, other[bone].Position, weight );
				pose[bone].Rotation = QuaternionBlend( pose[bone].Rotation, other[bone].Rotation, weight );
			}
		}

		// One animation at a cycle, mapped onto the master skeleton. A bone the animation has no track for
		// keeps the master model's bind pose, as CalcVirtualAnimation does.
		private void Sample( Transform[] pose, AnimationSource source, int animation, float cycle )
		{
			if ( !decoded.TryGetValue( (source, animation), out var frames ) )
				decoded.Add( (source, animation), frames = source.Mdl.DecodeAnimation( source.Data, source.File.Blocks, animation ) );
			var position = cycle * (frames.FrameCount - 1);
			var frame = Math.Clamp( (int)position, 0, frames.FrameCount - 1 );
			var blend = position - frame;
			// A cycle computed from a frame number can land a hair before that frame.
			if ( blend > 0.999f && frame + 1 < frames.FrameCount )
			{
				frame++;
				blend = 0;
			}
			var interpolate = blend > 0.001f && frame + 1 < frames.FrameCount;
			var stride = source.Mdl.BoneCount;
			for ( var bone = 0; bone < pose.Length; bone++ )
			{
				var mapped = source.BoneMap[bone];
				if ( mapped < 0 )
				{
					pose[bone] = frames.Delta ? Transform.Zero : bind[bone];
					continue;
				}
				var at = frame * stride + mapped;
				pose[bone] = interpolate
					? new Transform( Vector3.Lerp( frames.Positions[at], frames.Positions[at + stride], blend ),
						QuaternionBlend( frames.Rotations[at], frames.Rotations[at + stride], blend ) )
					: new Transform( frames.Positions[at], frames.Rotations[at] );
			}
		}

		// A pose parameter's value in authored units, wrapped and clamped to its range.
		// Parameters nobody set are zero, as on a freshly spawned entity.
		private float ParameterValue( string name, Dictionary<string, float> parameters )
		{
			parameters.TryGetValue( name, out var value );
			if ( !poseParameters.TryGetValue( name, out var range ) )
				return value;
			if ( range.Loop != 0 )
			{
				var wrap = (range.Start + range.End) / 2 + range.Loop / 2;
				value -= range.Loop * MathF.Floor( (value + range.Loop - wrap) / range.Loop );
			}
			var normalized = (value - range.Start) / (range.End - range.Start);
			return float.IsFinite( normalized ) ? Math.Clamp( normalized, 0, 1 ) * (range.End - range.Start) + range.Start : range.Start;
		}

		private float ParameterValue( AnimationSource source, int parameter, Dictionary<string, float> parameters )
			=> (uint)parameter < source.PoseParameters.Length ? ParameterValue( source.PoseParameters[parameter].Name, parameters ) : 0;

		// The lower cell along one grid axis and the blend towards the next.
		private (int Index, float Weight) LocalPoseParameter( AnimationSource source, int index, int axis, Dictionary<string, float> parameters )
		{
			var sequence = source.Sequences[index];
			var count = axis == 0 ? sequence.GroupSize : sequence.GroupSize2;
			var parameter = axis == 0 ? sequence.ParamIndex : sequence.ParamIndex2;
			if ( count < 2 || (uint)parameter >= source.PoseParameters.Length )
				return (0, 0);
			var value = ParameterValue( source, parameter, parameters );
			var cell = 0;
			float weight;
			if ( sequence.PoseKeyIindex == 0 )
			{
				var start = axis == 0 ? sequence.ParamStart : sequence.ParamStart2;
				var end = axis == 0 ? sequence.ParamEnd : sequence.ParamEnd2;
				weight = (value - start) / (end - start);
				weight = float.IsFinite( weight ) ? Math.Clamp( weight, 0, 1 ) : 0;
				if ( count > 2 )
				{
					cell = Math.Min( (int)(weight * (count - 1)), count - 2 );
					weight = weight * (count - 1) - cell;
				}
			}
			else
			{
				while ( true )
				{
					var low = PoseKey( source, index, axis, cell );
					weight = (value - low) / (PoseKey( source, index, axis, cell + 1 ) - low);
					if ( cell >= count - 2 || !(weight > 1) )
						break;
					cell++;
				}
				weight = float.IsFinite( weight ) ? Math.Clamp( weight, 0, 1 ) : 0;
			}
			return (cell, weight);
		}
	}
}
