using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using NVector3 = System.Numerics.Vector3;

namespace UnityMount.Formats;

// Translate the exposed properties of the precipitation graphs referenced by
// AzureEffectsController. The compiled Unity compute kernels do not run here.
internal sealed class UnityPrecipitation
{
	public readonly record struct Layer( string Intensity, Asset Sprite, Asset Field, NVector3 Center, NVector3 Size,
		NVector3 Truck, NVector3 TruckSize, NVector3 FieldCenter, NVector3 FieldSize, float Ground,
		NVector3 Slow, NVector3 Fast, int Rate, float Minimum, float Maximum, float Alpha, bool Snow );

	static readonly string[] Channels = ["lightRainIntensity", "heavyRainIntensity", "bloodRainIntensity", "snowIntensity"];
	public readonly List<Layer> Layers = [];

	public UnityPrecipitation( Workspace workspace, UnityScene scene )
	{
		foreach ( var controller in scene.Behaviours.Values )
		{
			if ( controller.Type != "AzureEffectsController" || !scene.World( controller.Object ).Active ) continue;
			using var refs = controller.Open();
			refs.Skip( 7 * 12 ); // Wind zone and six audio slots
			foreach ( var channel in Channels )
			{
				if ( workspace.Resolve( scene.File, refs.Reference(), UnityClass.VisualEffect ) is not { } effect ) continue;
				if ( Read( workspace, scene, effect, channel ) is { } layer ) Layers.Add( layer );
			}
			break;
		}
	}

	static Layer? Read( Workspace workspace, UnityScene scene, Asset effect, string channel )
	{
		using var file = effect.Open();
		using var r = new UnityReader( new MemoryStream( file.Bytes( effect.Entry.Size ), false ) );
		var owner = r.Reference();
		if ( owner.File != 0 || !scene.World( owner.Id ).Active || !r.ReadBoolean() ) return null;
		r.Align();
		if ( workspace.Resolve( effect.File, r.Reference(), UnityClass.VisualEffectAsset ) is not { } graph ) return null;
		r.SkipBlob();
		r.Skip( 12 );
		var values = new Dictionary<string, NVector3>();
		var rate = 0;
		Asset? field = null;
		// VFXPropertySheet stores value, property name and override flag by type.
		foreach ( var width in new[] { 4, 8, 12, 16, 4, 4, 64, 0, 0, 12 } )
		{
			for ( int i = r.Count( width + 8 ); i > 0; i-- )
			{
				if ( width == 0 ) return null; // Variable length curves or gradients
				var bytes = r.Bytes( width );
				var name = r.Text();
				if ( r.ReadInt32() != 1 ) continue;
				using var value = new UnityReader( new MemoryStream( bytes, false ) );
				if ( name == "3D Texture (collision)" )
					field = workspace.Resolve( effect.File, value.Reference(), UnityClass.Texture3D );
				else if ( name == "SpawnAmount" ) rate = value.ReadInt32();
				else if ( width == 12 ) values[name] = value.Vector3();
				else if ( width == 4 ) values[name] = new( value.ReadSingle() );
			}
		}

		var snow = channel == "snowIntensity";
		if ( ReadGraph( workspace, graph, values, snow ) is not { } sprite ) return null;
		if ( field is null || rate <= 0 || !values.TryGetValue( "Area Size", out var size ) ||
			!values.TryGetValue( "3D Texture Size", out var fieldSize ) ||
			!values.TryGetValue( snow ? "Ground Collision" : "Ground Plane", out var ground ) ) return null;
		if ( size.X <= 0 || size.Y <= 0 || size.Z <= 0 || fieldSize.X == 0 || fieldSize.Y <= 0 || fieldSize.Z == 0 ) return null;
		var yaw = values.GetValueOrDefault( "3D Texture Rotation", new( 0, 180, 0 ) ).Y;
		if ( yaw == 180 ) fieldSize *= new NVector3( -1, 1, -1 );
		else if ( yaw != 0 ) return null;

		foreach ( var value in values.Values )
			if ( !float.IsFinite( value.LengthSquared() ) ) return null;
		if ( !values.ContainsKey( "Velocity Random 1" ) || !values.ContainsKey( "Velocity Random 2" ) ||
			!values.ContainsKey( "Truck Collision Center" ) || !values.ContainsKey( "Truck Collision Size" ) ||
			!values.ContainsKey( "Area Center" ) || !values.ContainsKey( "3D Texture Center" ) ) return null;
		var min = values.GetValueOrDefault( "Min rain size" ).X;
		var max = values.GetValueOrDefault( "Max rain size" ).X;
		if ( min <= 0 || max < min || max > 2 || values["Velocity Random 1"].Y >= 0 || values["Velocity Random 2"].Y >= 0 ) return null;
		return new( channel, sprite, field.Value, values["Area Center"], size, values["Truck Collision Center"],
			values["Truck Collision Size"], values["3D Texture Center"], fieldSize, ground.Y,
			values["Velocity Random 1"], values["Velocity Random 2"], rate, min, max, values.GetValueOrDefault( "Alpha", NVector3.One ).X, snow );
	}

	static Asset? ReadGraph( Workspace workspace, Asset graph, Dictionary<string, NVector3> values, bool snow )
	{
		using var file = graph.Open();
		using var r = new UnityReader( new MemoryStream( file.Bytes( graph.Entry.Size ), false ) );
		if ( r.Text() != (snow ? "Snow" : "Rain") ) return null;
		r.Skip( 40 );
		r.SkipBlob();
		r.Skip( 8 );
		var expressions = r.Count( 24 );
		r.Skip( expressions * 24L );
		if ( r.ReadInt32() != expressions ) return null;
		r.Skip( 24 );
		var constants = new Dictionary<int, NVector3>();
		for ( int dimension = 1; dimension <= 4; dimension++ )
		for ( int i = r.Count( 4 + dimension * 4 ); i > 0; i-- )
		{
			var key = r.ReadInt32();
			var value = new NVector3( r.ReadSingle(), dimension >= 2 ? r.ReadSingle() : 0, dimension >= 3 ? r.ReadSingle() : 0 );
			if ( dimension == 4 ) r.Skip( 4 );
			constants[key] = value;
		}
		r.SkipArray( 8 ); // Int
		r.SkipArray( 8 ); // Uint
		r.SkipArray( 68 ); // Matrices
		r.SkipArray( 4 ); // Curves
		r.SkipArray( 168 ); // Fixed gradients
		Asset? sprite = null;
		for ( int i = r.Count( 16 ); i > 0; i-- )
		{
			r.Skip( 4 );
			var texture = r.Reference();
			sprite ??= workspace.Resolve( graph.File, texture, UnityClass.Texture2D );
		}
		r.SkipArray( 8 ); // Booleans
		for ( int i = r.Count( 12 ); i > 0; i-- )
		{
			var name = r.Text();
			var key = r.ReadInt32();
			r.Skip( 4 );
			if ( constants.TryGetValue( key, out var value ) ) values.TryAdd( name, value );
		}
		// Snow's size and velocity ranges are graph constants, not exposed
		// properties. Only use the known expression layout for this graph.
		if ( snow )
		{
			if ( expressions != 140 || !constants.ContainsKey( 111 ) || !constants.ContainsKey( 112 ) ) return null;
			values["Min rain size"] = constants.GetValueOrDefault( 109 );
			values["Max rain size"] = constants.GetValueOrDefault( 110 );
			values["Velocity Random 1"] = constants.GetValueOrDefault( 111 );
			values["Velocity Random 2"] = constants.GetValueOrDefault( 112 );
			values["Alpha"] = NVector3.One;
		}
		return sprite;
	}

	// Project the first solid surface along each vertical column. This keeps
	// precipitation above enclosed rooms without per-particle physics traces.
	public sealed class Roof( int width, int depth, float[] heights )
	{
		public float Height( float u, float v )
		{
			if ( !(u >= 0 && u < 1 && v >= 0 && v < 1) ) return -1;
			return heights[(int)(v * depth) * width + (int)(u * width)];
		}
	}

	public static Roof ReadRoof( Asset texture )
	{
		using var r = texture.Open();
		r.SkipBlob();
		r.Skip( 8 );
		if ( r.ReadInt32() != 45 ) throw new InvalidDataException( "Expected R16 float distance field." );
		var w = r.ReadInt32();
		var h = r.ReadInt32();
		var d = r.ReadInt32();
		r.Skip( 40 );
		if ( w is <= 0 or > 512 || h is <= 0 or > 512 || d is <= 0 or > 512 ||
			r.Count( 1 ) != w * h * d * 2 ) throw new InvalidDataException( "Unexpected distance field size." );
		var bytes = r.Bytes( w * h * d * 2 );
		var heights = new float[w * d];
		Array.Fill( heights, -1 );
		for ( int z = 0; z < d; z++ )
		for ( int x = 0; x < w; x++ )
		for ( int y = h - 1; y >= 0; y-- )
		{
			var offset = ((z * h + y) * w + x) * 2;
			if ( BinaryPrimitives.ReadHalfLittleEndian( bytes.AsSpan( offset ) ) > (Half)0 ) continue;
			heights[z * w + x] = (y + 1f) / h;
			break;
		}
		return new( w, d, heights );
	}
}
