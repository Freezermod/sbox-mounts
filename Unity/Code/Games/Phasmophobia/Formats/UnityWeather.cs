using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NVector3 = System.Numerics.Vector3;
using NVector4 = System.Numerics.Vector4;

namespace UnityMount.Formats;

// RandomWeather selects a map-specific WeatherProfile. Its Azure profile stores
// values by index, with the target names and scalar ranges on the scene controller.
internal sealed class UnityWeather( string name, float hour, NVector4 fog, float density )
{
	public readonly string Name = name;
	public readonly float Hour = hour;
	public readonly NVector4 Fog = fog;
	public readonly float Density = density;
	public float ProbeScale { get; private set; } = 1;
	public NVector3? ClockDirection { get; private set; }
	public NVector3? LightAngles { get; private set; }
	readonly Dictionary<string, float> numbers = [];
	readonly Dictionary<string, NVector4> colors = [];
	public float Scalar( string field ) => numbers.GetValueOrDefault( field );
	public NVector4 Color( string field ) => colors.GetValueOrDefault( field );

	public const string DarkNight = "dark_night";
	static readonly string[] Names = [DarkNight, "foggy", "rain", "heavy_rain", "snow", "wind", "sunrise", "blood_moon"];
	public static int DefaultMask => 1 << Names.Length;
	public static int Mask( string name )
	{
		var index = Array.FindIndex( Names, x => x.Equals( name, StringComparison.OrdinalIgnoreCase ) );
		return index < 0 ? DefaultMask : 1 << index;
	}
	readonly record struct Field( string Name, float Min, float Max );

	public static Dictionary<string, UnityWeather> Read( Workspace content, UnityScene scene )
	{
		var profiles = new Dictionary<string, UnityWeather>( StringComparer.OrdinalIgnoreCase );
		var selector = scene.Behaviours.Values.FirstOrDefault( x => x.Type == "RandomWeather" && scene.World( x.Object ).Active );
		var controller = scene.Behaviours.Values.FirstOrDefault( x => x.Type == "AzureWeatherController" && x.Object == selector.Object );
		if ( selector.Data is null || controller.Data is null ) return profiles;

		using var bindings = controller.Open();
		bindings.Skip( 28 ); // Time controller, initial list and profile
		var layout = bindings.Reference();
		var fields = new Field[bindings.Count( 84 )];
		for ( int i = 0; i < fields.Length; i++ )
		{
			bindings.Skip( 68 ); // Current output, update flags and target references
			var min = bindings.ReadSingle();
			var max = bindings.ReadSingle();
			bindings.SkipBlob(); // Component type
			fields[i] = new( bindings.Text(), min, max );
		}

		var clock = scene.Behaviours.Values.FirstOrDefault( x => x.Type == "AzureTimeController" && scene.World( x.Object ).Active );
		var east = ClockAxis( scene, clock );
		using var list = selector.Open();
		list.Skip( 160 ); // Effect objects and overrides
		foreach ( var reference in list.References() )
		{
			var asset = Resolve( content, scene.File, reference, "WeatherProfile" );
			using var profile = Open( asset );
			var azure = Resolve( content, asset.File, profile.Reference(), "AzureWeatherProfile" );
			var kind = profile.ReadInt32();
			var tint = profile.Vector4();
			var strength = profile.ReadSingle();
			var time = profile.ReadSingle();
			if ( (uint)kind >= Names.Length || !float.IsFinite( tint.LengthSquared() + strength + time ) ||
				time < 0 || time > 24 || strength < 0 ) continue;
			using var data = Open( azure );
			if ( content.Resolve( scene.File, layout, UnityClass.MonoBehaviour ) is not { } definition ||
				content.Resolve( azure.File, data.Reference(), UnityClass.MonoBehaviour ) != definition ||
				data.ReadInt32() != fields.Length ) continue;
			var weather = new UnityWeather( Names[kind], time, tint, strength );
			foreach ( var field in fields ) weather.ReadValue( data, field );
			if ( east is { } axis )
			{
				var rise = weather.Scalar( "sunTextureIntensity" ) > weather.Scalar( "moonTextureIntensity" ) ? 6 : 18;
				var angle = (time - rise) * MathF.PI / 12;
				weather.ClockDirection = axis * MathF.Cos( angle ) + NVector3.UnitY * MathF.Sin( angle );
			}
			if ( weather.numbers.ContainsKey( "intensity" ) && weather.colors.ContainsKey( "color" ) &&
				weather.colors.ContainsKey( "environmentAmbientColor" ) ) profiles[weather.Name] = weather;
		}
		return profiles;
	}

	// Azure's simple clock rotates the celestial axis by 15 degrees per hour.
	// The moon's saved translation is a prefab offset shared across maps.
	static NVector3? ClockAxis( UnityScene scene, UnityScene.Behaviour clock )
	{
		if ( clock.Data is not { Length: >= 64 } ) return null;
		using var reader = clock.Open();
		reader.Reference(); // Sun
		var moon = scene.TransformOwner( reader.Reference() );
		if ( moon == 0 ) return null;
		reader.Skip( 36 );
		var angle = (reader.ReadSingle() - 18) * MathF.PI / 12;
		var direction = -NVector3.Transform( NVector3.UnitZ, scene.WorldRotation( moon ) );
		var horizontal = new NVector3( direction.X, 0, direction.Z );
		if ( !float.IsFinite( angle ) || Math.Abs( direction.Y - MathF.Sin( angle ) ) > 0.001f ||
			horizontal.LengthSquared() < 0.0001f ) return null;
		return NVector3.Normalize( horizontal ) * MathF.Sign( MathF.Cos( angle ) );
	}

	// APV overrides live with the probe bake. Only use the base scene or
	// its non-seasonal lighting scene, never a similarly named event variant.
	public static void ReadLighting( Workspace content, int level, Dictionary<string, UnityWeather> profiles )
	{
		if ( profiles.Count == 0 ) return;
		var scenes = content.Scenes().ToArray();
		var path = scenes.FirstOrDefault( s => s.Index == level ).Path;
		var additive = Path.ChangeExtension( path, null ) + " None.unity";
		foreach ( var candidate in scenes.Where( s => s.Path == additive || s.Index == level ).OrderByDescending( s => s.Path == additive ) )
		{
			var file = content.GetFile( $"level{candidate.Index}" );
			using var reader = file.Open();
			foreach ( var entry in file.Objects.Values )
			{
				if ( entry.Class != UnityClass.MonoBehaviour || entry.Size != 48 ) continue;
				reader.At( entry );
				reader.Skip( 12 );
				if ( !reader.ReadBoolean() ) continue;
				reader.Align();
				if ( content.ScriptName( file, reader.Reference() ) != "APVWeatherIntensityController" ) continue;
				reader.SkipBlob();
				var asset = Resolve( content, file, reader.Reference(), "APVWeatherIntensitySettings" );
				using var settings = Open( asset );
				var count = settings.Count( 32 );
				var values = new Dictionary<string, (float Gain, NVector3? Angles)>();
				for ( int i = 0; i < count; i++ )
				{
					var kind = settings.ReadInt32();
					var gain = settings.ReadSingle();
					var rotate = settings.ReadInt32() == 1;
					var angles = settings.Vector3();
					settings.Skip( 8 );
					if ( (uint)kind < Names.Length && float.IsFinite( angles.LengthSquared() + gain ) && gain >= 0 )
						values[Names[kind]] = (gain, rotate ? angles : null);
				}

				// The mount is tuned against dark night. Keep the user's probe
				// slider independent of relative weather changes.
				if ( !values.TryGetValue( DarkNight, out var baseline ) || baseline.Gain <= 0 ) return;
				foreach ( var (name, value) in values )
				{
					if ( !profiles.TryGetValue( name, out var profile ) ) continue;
					profile.ProbeScale = value.Gain / baseline.Gain;
					profile.LightAngles = value.Angles;
				}
				return;
			}
		}
	}

	static Asset Resolve( Workspace content, SerializedFile file, ObjectRef reference, string script )
	{
		if ( content.Resolve( file, reference, UnityClass.MonoBehaviour ) is { } asset )
		{
			using var reader = asset.Open();
			reader.Skip( 16 );
			if ( content.ScriptName( asset.File, reader.Reference() ) == script ) return asset;
		}
		throw new InvalidDataException( $"Expected {script} in {file.Name}" );
	}

	static UnityReader Open( Asset asset )
	{
		using var reader = asset.Open();
		reader.Skip( 28 );
		reader.SkipBlob();
		var size = asset.Entry.Offset + asset.Entry.Size - reader.BaseStream.Position;
		if ( size < 0 || size > 256 * 1024 ) throw new InvalidDataException( "Invalid weather payload" );
		return new UnityReader( new MemoryStream( reader.Bytes( (int)size ), false ) );
	}

	void ReadValue( UnityReader reader, Field field )
	{
		var type = reader.ReadInt32();
		var scalarMode = reader.ReadInt32();
		var colorMode = reader.ReadInt32();
		var value = reader.ReadSingle();
		if ( type == 0 && scalarMode == 1 ) value = Sample( UnityParticles.ReadKeys( reader, 1 ), Hour );
		else UnityParticles.SkipKeys( reader );
		UnityParticles.SkipKeys( reader ); // Solar and lunar elevation curves
		UnityParticles.SkipKeys( reader );
		var color = reader.Vector4();
		if ( type == 1 && colorMode == 1 )
		{
			var keys = UnityParticles.ReadGradient( reader );
			if ( keys.Length == 0 ) throw new InvalidDataException( "Empty weather gradient" );
			var t = Hour / 24;
			color = keys[0].Value;
			for ( int i = 1; i < keys.Length; i++ )
			{
				var a = keys[i - 1];
				var b = keys[i];
				color = NVector4.Lerp( a.Value, b.Value, Math.Clamp( (t - a.Time) / (b.Time - a.Time), 0, 1 ) );
				if ( t <= b.Time ) break;
			}
		}
		else reader.Skip( 164 );
		reader.Skip( 2 * 164 ); // Solar and lunar gradients
		if ( type == 0 && scalarMode is 0 or 1 )
		{
			var output = field.Min + value * (field.Max - field.Min);
			if ( float.IsFinite( output ) ) numbers[field.Name] = output;
		}
		if ( type == 1 && colorMode is 0 or 1 && float.IsFinite( color.LengthSquared() ) ) colors[field.Name] = color;
	}

	static float Sample( UnityParticles.Key[] keys, float time )
	{
		if ( keys.Length == 0 ) throw new InvalidDataException( "Empty weather curve" );
		if ( time <= keys[0].Time ) return keys[0].Value;
		for ( int i = 1; i < keys.Length; i++ )
		{
			var a = keys[i - 1];
			var b = keys[i];
			if ( time > b.Time ) continue;
			var span = b.Time - a.Time;
			if ( span <= 0 || !float.IsFinite( a.OutSlope + b.InSlope ) ) return a.Value;
			var t = (time - a.Time) / span;
			var u = 1 - t;
			return a.Value * (1 + 2 * t) * u * u + b.Value * (1 + 2 * u) * t * t
				+ span * t * u * (a.OutSlope * u - b.InSlope * t);
		}
		return keys[^1].Value;
	}
}
