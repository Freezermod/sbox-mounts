using Sandbox;
using Sandbox.Mounting;
using UnityMount.Formats;
using UnityMount.Phasmophobia;

namespace UnityMount.Resources;

// A gameplay effect may be requested after the mounted scene has been serialized.
// Store a mount path on the tap and build the shared material only on first use.
internal sealed class SinkWaterLoader( Asset asset ) : ResourceLoader<PhasmophobiaMount>
{
	internal static string ResourcePath( Asset source ) =>
		$"materials/sinks/{PhasmophobiaMount.ResourceName( source.File.Name )}/{source.Id}";

	protected override object Load()
	{
		var surfaces = new UnitySurfaces( Host.Content, Path, message => Log.Warning( message ) );
		return surfaces.SinkEventMaterial( asset, Path );
	}
}
