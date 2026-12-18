using Sandbox;
using Sandbox.Mounting;
using UnrealEngine2.Formats;

namespace UnrealEngine2.Base;

public abstract partial class GameMount
{
	enum MotionInput { Diffuse, Opacity, Illumination, FirstLayer, SecondLayer, SecondRotation }

	static bool CopyBitmapMotion( Material source, Material material, MotionInput input = MotionInput.Diffuse )
	{
		int motion = (int)source.GetVector4( "g_nUVMotion" ).x;
		if ( motion == 0 || Combiner( source ) != 0 || AnimatedLayer( source ) != 0 || source.Attributes.GetBool( "UE2Clamped" ) ) return false;
		if ( input == MotionInput.SecondRotation )
		{
			if ( motion != 1 || material.GetVector4( "g_nUVMotion" ).x != 1 ) return false;
			material.Set( "UseSecondRotation", true );
			material.Set( "g_vSecondRotation", source.GetVector4( "g_vUVRotation" ) );
			material.Set( "g_vSecondPivot", source.GetVector4( "g_vUVPivot" ) );
			material.Set( "g_vSecondInput", source.GetVector4( "g_vMotionInput" ) );
			material.Set( "g_vSecondScroll", source.GetVector4( "g_vMotionInputScroll" ) );
			return true;
		}
		material.Set( "g_nUVMotion", motion );
		material.Set( "g_vMotionInput", source.GetVector4( "g_vMotionInput" ) );
		material.Set( "g_vMotionInputScroll", source.GetVector4( "g_vMotionInputScroll" ) );
		if ( motion == 1 )
		{
			material.Set( "g_vUVRotation", source.GetVector4( "g_vUVRotation" ) );
			material.Set( "g_vUVPivot", source.GetVector4( "g_vUVPivot" ) );
		}
		else
		{
			material.Set( "g_vWaveRatePhase", source.GetVector4( "g_vWaveRatePhase" ) );
			material.Set( "g_vWaveAmplitudeMode", source.GetVector4( "g_vWaveAmplitudeMode" ) );
			material.Set( "g_vWavePivot", source.GetVector4( "g_vWavePivot" ) );
		}
		var scale = source.GetVector4( "g_vTexCoordScale" );
		var offset = source.GetVector4( "g_vTexCoordOffset" );
		var scroll = source.GetVector4( "g_vTexCoordScrollSpeed" );
		if ( input == MotionInput.Opacity )
		{
			material.Set( "g_bMoveOpacity", true );
			material.Set( "g_vOpacityUV", new Vector4( scale.x, scale.y, offset.x, offset.y ) );
			material.Set( "g_vOpacityScroll", scroll );
		}
		else if ( input == MotionInput.Illumination )
		{
			material.Set( "g_bMoveIllumination", true );
			material.Set( "g_vIlluminationUV", new Vector4( scale.x, scale.y, offset.x, offset.y ) );
			material.Set( "g_vIlluminationScroll", scroll );
		}
		else if ( input == MotionInput.Diffuse )
		{
			material.Set( "g_vTexCoordScale", scale );
			material.Set( "g_vTexCoordOffset", offset );
			material.Set( "g_vTexCoordScrollSpeed", scroll );
		}
		else material.Set( "g_bMoveSecondLayer", input == MotionInput.SecondLayer );
		return true;
	}

	sealed class MovingTextureMaterial( string file, UnrealPackage package, UnrealPackage.Export export, bool oscillator ) : ResourceLoader<GameMount>
	{
		protected override object Load()
		{
			using var stream = Host.files.OpenRead( file );
			if ( oscillator )
			{
				var uv = UnrealTextureOscillator.Read( stream, package, export );
				if ( uv.Mode.x > 2 || uv.Mode.y > 2 ) return null;
				var material = Create( uv.Material, out var size );
				if ( material is null ) return null;
				material.Set( "g_nUVMotion", 2 );
				material.Set( "g_vWaveRatePhase", new Vector4( uv.Rate.x, uv.Rate.y, uv.Phase.x, uv.Phase.y ) );
				material.Set( "g_vWaveAmplitudeMode", new Vector4( uv.Amplitude.x, uv.Amplitude.y, uv.Mode.x, uv.Mode.y ) );
				material.Set( "g_vWavePivot", uv.PivotTexels / size );
				return material;
			}

			var rotation = UnrealTextureRotator.Read( stream, package, export );
			if ( rotation.Mode > 1 ) return null;
			var angles = new Vector4( rotation.Pitch, rotation.Yaw, rotation.Roll, rotation.Mode );
			if ( rotation.Material != 0 && package.ClassName( rotation.Material ) is "Shader" or "Combiner" )
			{
				string owner = System.IO.Path.GetFileNameWithoutExtension( file );
				var child = Material.Load( Host.MaterialUri( package, rotation.Material, owner ) );
				if ( !IsBlendSurface( child ) || child.GetTexture( "g_tColor" ) is not { IsError: false } color ) return null;
				var material = child.CreateCopy( Path );
				material.Set( "g_vOuterRotation", angles );
				material.Set( "g_vOuterPivot", rotation.PivotTexels / new Vector2( color.Width, color.Height ) );
				return material;
			}
			var rotated = Create( rotation.Material, out var dimensions );
			if ( rotated is null ) return null;
			rotated.Set( "g_nUVMotion", 1 );
			rotated.Set( "g_vUVPivot", rotation.PivotTexels / dimensions );
			rotated.Set( "g_vUVRotation", angles );
			return rotated;
		}

		Material Create( int input, out Vector2 size )
		{
			size = default;
			if ( input == 0 ) return null;
			string owner = System.IO.Path.GetFileNameWithoutExtension( file );
			var coords = new TextureCoords( Vector2.One, Vector2.Zero, Vector2.Zero );
			var source = package.ClassName( input ) == "Combiner" ? Material.Load( Host.MaterialUri( package, input, owner ) )
				: Host.ReadBitmapInput( package, input, owner, out coords );
			if ( source?.GetTexture( "g_tColor" ) is not { IsError: false } bitmap ) return null;
			bool blendSurface = IsBlendSurface( source );
			var material = blendSurface ? source.CreateCopy( Path ) : CreateSurface( Path );
			if ( !blendSurface )
			{
				material.Set( "g_tColor", bitmap );
				SetSurfaceFlags( material, source.GetFeature( "F_TRANSLUCENT" ) != 0 ? FrameBufferBlending.AlphaBlend : FrameBufferBlending.Overwrite,
					source.GetFeature( "F_ALPHA_TEST" ) != 0, source.GetFeature( "F_RENDER_BACKFACES" ) != 0 );
			}
			coords.Apply( material );
			size = new Vector2( bitmap.Width, bitmap.Height );
			return material;
		}
	}
}
