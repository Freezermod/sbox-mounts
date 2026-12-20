using System;

namespace Source1;

internal sealed class SourceSoundLoader( string fullPath ) : ResourceLoader<SourceGameMount>
{
	protected override object Load() => LoadSound( Path, Host, fullPath );

	internal static SoundFile LoadSound( string name, SourceGameMount host, string path, int? channel = null )
	{
		var data = host.GetFileBytes( path );
		var options = new SoundFile.LoadOptions { Channel = channel };
		float? duration = null;
		var file = System.IO.Path.GetExtension( path ).ToLowerInvariant() switch
		{
			// Some Source voice banks store MPEG Layer III frames under the original .wav names.
			".wav" when IsMp3( data ) => SoundFile.FromMp3( name, data, options ),
			".wav" => FromWav( name, data, options, out duration ),
			".mp3" => SoundFile.FromMp3( name, data, options ),
			".ogg" => SoundFile.FromOgg( name, data, options ),
			_ => throw new NotSupportedException( $"Unsupported Source sound format: '{path}'." )
		};
		return host.AddSpeechCaption( file, path, duration );
	}

	static bool IsMp3( ReadOnlySpan<byte> data ) => data.StartsWith( "ID3"u8 )
		|| (data.Length >= 4 && data[0] == 0xff && (data[1] & 0xe6) == 0xe2);

	private static SoundFile FromWav( string name, byte[] data, SoundFile.LoadOptions options, out float? duration )
	{
		using var stream = new MemoryStream( data, writable: false );
		var wave = SourceWave.Read( stream, loadSentence: true );
		duration = wave.Duration;
		if ( wave.LoopEnd > wave.LoopStart )
		{
			options.LoopStart = wave.LoopStart;
			options.LoopEnd = wave.LoopEnd;
		}
		if ( wave.CorrectedFrames is { } frames )
		{
			data = data.AsSpan().ToArray();
			BitConverter.TryWriteBytes( data.AsSpan( wave.FactOffset, 4 ), frames );
		}
		if ( wave.MissingPadding is { Count: > 0 } padding )
		{
			var padded = new byte[data.Length + padding.Count];
			var start = 0;
			for ( var i = 0; i < padding.Count; i++ )
			{
				var end = padding[i];
				data.AsSpan( start, end - start ).CopyTo( padded.AsSpan( start + i ) );
				start = end;
			}
			data.AsSpan( start ).CopyTo( padded.AsSpan( start + padding.Count ) );
			BitConverter.TryWriteBytes( padded.AsSpan( 4, 4 ), padded.Length - 8 );
			data = padded;
		}
		var file = SoundFile.FromWav( name, data, options );
		if ( file.IsValid() && wave.Sentence is { } sentence )
		{
			sentence.Duration = wave.Duration;
			file.Subtitles = sentence.CreateSubtitles();
			if ( sentence.Phonemes.Length > 0 ) WaveSentence.BySound.AddOrUpdate( file, sentence );
		}
		return file;
	}
}

internal static class SourceSoundEvents
{
	internal static SoundEvent Create( SourceGameMount host, SourceSoundDefinition definition, string contentRoot = "", bool ambient = false, int? channel = null )
	{
		var sounds = new List<SoundFile>();
		foreach ( var wave in Application.IsHeadless ? [] : definition.Waves )
		{
			// ^ stores close/far recordings and < stores front/rear recordings,
			// not ordinary left/right stereo. Use close/front until SoundEvent can
			// blend those authored layers by listener distance and source orientation.
			var sound = host.LoadContentSound( wave, contentRoot, channel ?? (definition.Encoding is WaveEncoding.DistanceVariant or WaveEncoding.Directional ? 0 : null) );
			if ( sound is null || !sound.IsValid )
				throw new InvalidOperationException( $"{definition.SourcePath}: wave '{wave}' could not be loaded." );
			sounds.Add( sound );
		}
		var distance = definition.AudibleDistance();
		var gain = host.SoundMix?.Gain( definition.Waves, definition.SoundLevel, definition.Channel ) ?? 1;
		var frames = definition.SampleFalloff( distance )
			.Select( frame => new Curve.Frame( frame.Time, frame.Value ) { Mode = Curve.HandleMode.Linear } ).ToArray();
		return new SoundEvent
		{
			UI = ambient,
			Sounds = sounds,
			Volume = new RangedFloat( definition.Volume.Min * gain, definition.Volume.Max * gain ),
			Pitch = new RangedFloat( definition.Pitch.Min, definition.Pitch.Max ),
			SelectionMode = SoundEvent.SoundSelectionMode.Random,
			ReverbEnabled = !definition.Dry,
			AirAbsorption = false,
			DistanceAttenuation = !ambient && definition.SoundLevel != 0,
			Distance = distance,
			FalloffMode = SoundFalloffMode.Curve,
			Falloff = new Curve( frames )
		};
	}
}
