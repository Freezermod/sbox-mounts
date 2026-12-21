using System;
using System.IO;

namespace UnityMount.Formats;

// URP desktop volume only. Equipment, death, VR and location-specific volumes
// have their own weights and activation rules and must not affect the base map.
internal sealed class CameraProfile
{
	// ProbeVolumesOptions defaults apply when the volume has no active override.
	public const float DefaultNormalBias = 0.05f;
	public const float DefaultViewBias = 0.1f;
	public float ProbeNormalBias { get; private set; } = DefaultNormalBias;
	public float ProbeViewBias { get; private set; } = DefaultViewBias;
	public bool Aces { get; private set; }
	public float PostExposure { get; private set; }
	public float Contrast { get; private set; }
	public float BloomIntensity { get; private set; }
	public float BloomThreshold { get; private set; } = 0.9f;
	public float Scatter { get; private set; } = 0.7f;

	public static CameraProfile Read( Workspace content )
	{
		var file = content.GetFile( "resources.assets" );
		if ( file is null ) return null;
		using var reader = file.Open();
		foreach ( var entry in file.Objects.Values )
		{
			if ( entry.Class != UnityClass.MonoBehaviour || entry.Size < 60 ) continue;
			reader.At( entry );
			reader.Skip( 12 );
			if ( reader.ReadInt32() != 1 || content.ScriptName( file, reader.Reference() ) != "Volume" ) continue;
			reader.SkipBlob();
			if ( entry.Offset + entry.Size - reader.BaseStream.Position != 28 || reader.ReadInt32() != 1 ) continue;
			reader.Skip( 8 ); // priority and blend distance
			if ( reader.ReadSingle() != 1 || content.Resolve( file, reader.Reference(), UnityClass.MonoBehaviour ) is not { } profile ) continue;
			using var data = profile.Open();
			data.Skip( 16 );
			if ( content.ScriptName( profile.File, data.Reference() ) != "VolumeProfile" || data.Text() != "PC" ) continue;
			var count = data.Count( 12 );
			if ( count * 12L > profile.Entry.Offset + profile.Entry.Size - data.BaseStream.Position ) return null;
			var result = new CameraProfile();
			for ( var i = 0; i < count; i++ )
				if ( content.Resolve( profile.File, data.Reference(), UnityClass.MonoBehaviour ) is { } component )
					result.ReadOverride( content, component );
			return result;
		}
		return null;
	}

	void ReadOverride( Workspace content, Asset component )
	{
		using var reader = component.Open();
		reader.Skip( 16 );
		var type = content.ScriptName( component.File, reader.Reference() );
		reader.SkipBlob();
		var length = component.Entry.Offset + component.Entry.Size - reader.BaseStream.Position;
		if ( length < 4 || reader.ReadInt32() != 1 ) return; // component.active

		// VolumeParameter serializes the override flag before the value.
		float Parameter( float fallback, float min, float max )
		{
			var enabled = reader.ReadInt32() == 1;
			var value = reader.ReadSingle();
			return enabled && value >= min && value <= max ? value : fallback;
		}

		switch ( type )
		{
			case "ProbeVolumesOptions" when length >= 20:
				ProbeNormalBias = Parameter( DefaultNormalBias, 0, 2 );
				ProbeViewBias = Parameter( DefaultViewBias, 0, 2 );
				break;
			case "Tonemapping" when length >= 12:
				Aces = reader.ReadInt32() == 1 && reader.ReadInt32() == 2;
				break;
			case "ColorAdjustments" when length >= 12:
				PostExposure = Parameter( 0, -8, 8 );
				if ( length >= 20 ) Contrast = Parameter( 0, -100, 100 ) / 100;
				break;
			case "Bloom" when length >= 36:
				reader.Skip( 8 ); // downscale parameter
				BloomThreshold = Parameter( BloomThreshold, 0, 64 );
				BloomIntensity = Parameter( 0, 0, 16 );
				Scatter = Parameter( Scatter, 0, 1 );
				break;
		}
	}
}
