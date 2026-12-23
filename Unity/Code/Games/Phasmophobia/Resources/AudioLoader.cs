using Sandbox;
using Sandbox.Mounting;
using System;
using System.IO;
using UnityMount.Formats;
using UnityMount.Phasmophobia;

namespace UnityMount.Resources;

internal sealed class AudioLoader( Asset asset, bool loop ) : ResourceLoader<PhasmophobiaMount>
{
	internal static string ResourcePath( Asset asset, bool loop ) =>
		$"sounds/{PhasmophobiaMount.ResourceName( asset.File.Name )}/{asset.Id}{(loop ? "_loop" : "")}";

	protected override object Load()
	{
		try
		{
			var clip = UnityAudio.ReadClip( asset );
			var bytes = Host.Content.ReadStream( clip.Stream );
			var file = Unity.FsbAudio.Load( Path, bytes, clip.Rate, clip.Channels, loop );
			MountedAudio.SetTrim( file, clip.Name );
			return file;
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException or ArgumentException or
			System.Collections.Generic.KeyNotFoundException )
		{
			Log.Warning( $"Could not load Phasmophobia audio {asset.File.Name}:{asset.Id}. {error.Message}" );
			return null;
		}
	}
}
