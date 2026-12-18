using Sandbox;
using Sandbox.Mounting;
using Sandbox.Rendering;
using System.IO;
using System.Collections.Generic;
using UnrealEngine2.Formats;

namespace UnrealEngine2.Base;

public abstract partial class GameMount
{
	internal static void SetCombiner( Material material, int mode )
	{
		// An environment material reads its combined diffuse input through EnvironmentMode and DiffuseInput.
		if ( !IsEnvironment( material ) ) material.Set( "Layers", mode switch { 0 or 6 => 0, 3 => 2, _ => 1 } );
		material.Set( "g_nCombiner", mode );
	}

	static int Combiner( Material material ) => (int)(material?.GetVector4( "g_nCombiner" ).x ?? 0);
	static int AnimatedLayer( Material material ) => (int)(material?.GetVector4( "g_nAnimatedLayer" ).x ?? 0);
	static int EnvironmentMode( Material material ) => (int)material.GetVector4( "g_nEnvironmentMode" ).x;

	// Unreal identifies materials by class as well as package and object name.
	static string MaterialFolder( string type ) => type == "Texture" ? "materials" : $"materials/{type}";
	internal static string MaterialPath( string type, string path ) => $"{MaterialFolder( type )}/{path}";

	internal string AssetUri( UnrealPackage package, string folder, string name, string extension )
	{
		if ( packageRoots.TryGetValue( package, out var root ) )
		{
			var alternate = $"mount://{Ident}/{folder}/{root}/{name}.{extension}";
			if ( GetByPath( alternate ) is not null ) return alternate;
		}
		return $"mount://{Ident}/{folder}/{name}.{extension}";
	}

	string MaterialUri( UnrealPackage package, int reference, string owner )
	{
		var type = package.ClassName( reference );
		return AssetUri( package, MaterialFolder( type ), package.ObjectPath( reference, owner ), "vmat" );
	}

	Material LoadMaterial( UnrealPackage package, int slot, string owner ) => Material.Load( slot == 0
		? AssetUri( package, "materials", "Engine/DefaultTexture", "vmat" )
		: MaterialUri( package, slot, owner ) );

	// One surface draws every UE2 material: bitmaps, combiners and shaders, and environment maps (IsEnvironment).
	const string SurfaceShader = "shaders/ue2/finalblend.shader";

	static bool IsSurface( Material material ) => material?.ShaderName == SurfaceShader;
	static bool IsEnvironment( Material material ) => IsSurface( material ) && material.GetVector4( "IsEnvironment" ).x != 0;
	// What finalblend.shader drew before environment.shader merged into it
	static bool IsBlendSurface( Material material ) => IsSurface( material ) && !IsEnvironment( material );
	// What texenvmap.shader drew: a TexEnvMap alone, whose reflection is its colour
	static bool IsTextureEnvironment( Material material ) => IsEnvironment( material ) && EnvironmentMode( material ) == 0;

	// Every texture the surface reads, besides Color and EnvironmentCube (an unset cube reads black). A material made in code
	// reads the error texture for one it doesn't set.
	static readonly string[] SurfaceTextures =
	[
		"g_tLayer2", "g_tLayerMask", "g_tOverlay", "g_tStage3", "g_tStage4", "g_tStage5", "g_tStage6", "g_tStage7", "g_tStage8",
		"g_tUE2Detail", "g_tIlluminationColor", "g_tIlluminationMask", "g_tOpacity", "g_tBspLightmap", "g_tEnvironment",
		"g_tBaseColor", "g_tSpecularityMask"
	];

	static void FillSurfaceTextures( Material material )
	{
		foreach ( var name in SurfaceTextures ) material.Set( name, Texture.White );
	}

	internal static Material CreateSurface( string path, bool environment = false )
	{
		var material = Material.Create( path, SurfaceShader );
		material.Set( "g_tColor", Texture.White );
		FillSurfaceTextures( material );
		if ( environment ) material.Set( "IsEnvironment", true );
		return material;
	}

	// An animated bitmap's frames: the surface reads the array by its bindless slot. g_tFrames keeps it for copies.
	static void SetFrames( Material material, Texture frames )
	{
		material.Set( "g_tFrames", frames );
		material.Set( "FramesSlot", frames?.Index ?? 0 );
	}

	static Material VertexSpecular( string path )
	{
		var material = CreateSurface( path, environment: true );
		material.Set( "g_bVertexSpecular", true );
		return material;
	}

	// The compiled material supplies the neutral lighting maps used by color-only textures.
	static Material WhiteSurface => Material.Load( "materials/dev/primary_white.vmat" );
	static Material CreateLitBitmap( string path ) => WhiteSurface.CreateCopy( path );

	static Material WithVertexLighting( Material source, string path = null )
	{
		if ( !IsBlendSurface( source ) && source.ShaderName != WhiteSurface.ShaderName ) return source;
		var material = CopySurfaceMaterial( source, path );
		material.Set( "g_bVertexLighting", true );
		return material;
	}

	static Material CopySurfaceMaterial( Material source, string path = null )
	{
		var material = source.CreateCopy( path );
		if ( source.ShaderName == WhiteSurface.ShaderName )
		{
			// Color comes with the copy
			material.Shader = Shader.Load( SurfaceShader );
			FillSurfaceTextures( material );
			var blend = source.GetFeature( "F_TRANSLUCENT" ) == 0 ? FrameBufferBlending.Overwrite : FrameBufferBlending.AlphaBlend;
			SetSurfaceFlags( material, blend, false, source.GetFeature( "F_RENDER_BACKFACES" ) != 0 );
		}
		return material;
	}

	static void CopyFrameSequence( Material source, Material material )
	{
		SetFrames( material, source.GetTexture( "g_tFrames" ) );
		material.Set( "g_flFrameClock", source.GetVector4( "g_flFrameClock" ).x );
		material.Set( "g_vFrameTiming", source.GetVector4( "g_vFrameTiming" ) );
	}

	static void SetDetail( Material material, Texture texture, float scale )
	{
		if ( IsEnvironment( material ) ) material.Set( "g_bUseDetail", true );
		else SetCombiner( material, 6 );
		material.Set( "g_tUE2Detail", texture );
		material.Set( "g_flDetailScale", scale );
	}

	static void SetSurfaceFlags( Material material, FrameBufferBlending blend, bool masked, bool twoSided )
	{
		bool translucent = blend != FrameBufferBlending.Overwrite;
		if ( IsSurface( material ) )
		{
			material.SetFeature( "F_WRITE_DEPTH", translucent ? 0 : 1 );
			material.SetFeature( "F_BLENDING", (int)blend );
			if ( masked ) material.Set( "g_flAlphaTestReference", 0.5f );
		}
		material.SetFeature( "F_ALPHA_TEST", masked ? 1 : 0 );
		material.SetFeature( "F_TRANSLUCENT", translucent ? 1 : 0 );
		material.SetFeature( "F_RENDER_BACKFACES", twoSided ? 1 : 0 );
	}

	sealed class BitmapMaterial( string file, UnrealPackage package, UnrealPackage.Export export, string bitmap ) : ResourceLoader<GameMount>
	{
		protected override object Load()
		{
			using var stream = Host.files.OpenRead( file );
			using var reader = new ExportReader( stream, package, export );
			bool masked = false, alpha = false, twoSided = false;
			int address = 0, nextFrame = 0, detail = 0, primeCount = 0;
			float minRate = 0, maxRate = 0, detailScale = 8;
			while ( reader.ReadTag( out var tag ) )
			{
				switch ( tag.Name )
				{
					case "AnimNext": nextFrame = reader.ReadIndex(); break;
					case "Detail": detail = reader.ReadIndex(); break;
					case "DetailScale": detailScale = reader.ReadSingle(); break;
					case "PrimeCount": primeCount = reader.ReadByte(); break;
					case "MinFrameRate": minRate = reader.ReadSingle(); break;
					case "MaxFrameRate": maxRate = reader.ReadSingle(); break;
					case "UClampMode": if ( reader.ReadByte() == 1 ) address |= 1; break;
					case "VClampMode": if ( reader.ReadByte() == 1 ) address |= 2; break;
					case "bMasked": masked = tag.BoolValue; break;
					case "bAlphaTexture": alpha = tag.BoolValue; break;
					case "bTwoSided": twoSided = tag.BoolValue; break;
				}
				stream.Position = tag.End;
			}
			bool animated = nextFrame != 0;
			var color = Texture.Load( $"mount://{Host.Ident}/textures/{bitmap}.vtex" );
			if ( color is not { IsError: false } ) return null;
			var detailTexture = detail != 0 && package.ClassName( detail ) == "Texture"
				? Texture.Load( Host.BitmapUri( package, detail, System.IO.Path.GetFileNameWithoutExtension( file ) ) ) : null;
			var material = !masked && !animated && address == 0 && detailTexture is not { IsError: false } ? CreateLitBitmap( Path ) : CreateSurface( Path );
			if ( detailTexture is { IsError: false } ) SetDetail( material, detailTexture, detailScale );
			if ( address != 0 )
			{
				// Bit 0 clamps u, bit 1 clamps v
				material.Attributes.Set( "UE2Clamped", true );
				material.Set( "BitmapAddress", address );
			}
			if ( animated )
			{
				var sequence = UnrealTexture.ReadAnimation( stream, package, export, out int count, out int loop, Host.ReadImportedPalette );
				var frames = Texture.CreateArray( sequence.Width, sequence.Height, count, PixelFormat( sequence.Format ) )
					.WithMips( sequence.Levels ).WithData( sequence.Pixels ).WithStaticUsage().Finish();
				material.Set( "g_nAnimatedLayer", 1 );
				SetFrames( material, frames );
				material.Set( "g_flFrameClock", (float)TextureAnimationFrame.Register( minRate, maxRate ) );
				material.Set( "g_vFrameTiming", new Vector4( maxRate, count, loop, primeCount ) );
			}
			SetSurfaceFlags( material, alpha && !masked ? FrameBufferBlending.AlphaBlend : FrameBufferBlending.Overwrite, masked, twoSided );
			material.Set( "g_tColor", color );
			return material;
		}
	}

	readonly record struct TextureCoords( Vector2 Scale, Vector2 Offset, Vector2 Scroll )
	{
		public void Apply( Material material )
		{
			material.Set( "g_vTexCoordScale", Scale );
			material.Set( "g_vTexCoordOffset", Offset );
			material.Set( "g_vTexCoordScrollSpeed", Scroll );
		}
	}

	Material ReadBitmapInput( UnrealPackage package, int reference, string owner, out TextureCoords coords )
	{
		coords = new( Vector2.One, Vector2.Zero, Vector2.Zero );
		string path = MaterialUri( package, reference, owner );
		return GetByPath( path ) switch
		{
			BitmapMaterial or WetMaterial => Material.Load( path ),
			TextureTransformMaterial transform => transform.Resolve( true, out coords ),
			FinalBlendMaterial blend when blend.BitmapInput() is { } leaf => Material.Load( leaf ),
			_ => null
		};
	}

	sealed class TextureTransformMaterial( string file, UnrealPackage package, UnrealPackage.Export export, bool panning ) : ResourceLoader<GameMount>
	{
		UnrealTextureTransform Read( out string input )
		{
			using var stream = Host.files.OpenRead( file );
			var uv = UnrealTextureTransform.Read( stream, package, export, panning );
			string owner = System.IO.Path.GetFileNameWithoutExtension( file );
			input = uv.Material == 0 ? null : Host.MaterialUri( package, uv.Material, owner );
			return uv;
		}

		protected override object Load()
		{
			var source = Resolve( false, out var coords );
			if ( source is null ) return null;
			var material = source.CreateCopy( Path );
			if ( source.GetVector4( "g_nUVMotion" ).x != 0 )
			{
				material.Set( "g_vMotionInput", new Vector4( coords.Scale.x, coords.Scale.y, coords.Offset.x, coords.Offset.y ) );
				material.Set( "g_vMotionInputScroll", coords.Scroll );
			}
			else coords.Apply( material );
			return material;
		}

		public Material Resolve( bool bitmapOnly, out TextureCoords coords )
		{
			coords = default;
			var current = this;
			Vector2 scale = Vector2.One, offset = Vector2.Zero, velocity = Vector2.Zero;
			HashSet<TextureTransformMaterial> visited = null;
			while ( true )
			{
				var uv = current.Read( out var input );
				if ( input is null )
				{
					coords = new( Vector2.One, Vector2.Zero, Vector2.Zero );
					return WhiteSurface;
				}
				scale *= uv.Scale;
				offset = offset * uv.Scale + uv.OffsetTexels;
				velocity = velocity * uv.Scale + uv.Velocity;
				var target = Host.GetByPath( input );
				if ( target is TextureTransformMaterial next )
				{
					visited ??= new();
					if ( !visited.Add( current ) ) throw new InvalidDataException( "Circular texture modifier." );
					current = next;
					continue;
				}
				bool supported = target switch
				{
					BitmapMaterial or WetMaterial => true,
					ShaderMaterial or MovingTextureMaterial => !bitmapOnly,
					FinalBlendMaterial blend => !bitmapOnly && blend.BitmapInput() is not null,
					_ => false
				};
				if ( !supported ) return null;
				var source = Material.Load( input );
				if ( source?.GetTexture( "g_tColor" ) is not { IsError: false } bitmap ) return null;
				coords = new( scale, offset / new Vector2( bitmap.Width, bitmap.Height ), velocity );
				return source;
			}
		}
	}

	sealed class EnvironmentMaterial( string file, UnrealPackage package, UnrealPackage.Export export ) : ResourceLoader<GameMount>
	{
		protected override object Load() => Build( Path );

		// EnvironmentMode 0: the reflection alone, as the material's colour
		public Material Build( string path, bool specular = false )
		{
			using var stream = Host.files.OpenRead( file );
			using var reader = new ExportReader( stream, package, export );
			int input = 0, space = 1;
			while ( reader.ReadTag( out var tag ) )
			{
				if ( tag.Name == "Material" ) input = reader.ReadIndex();
				if ( tag.Name == "EnvMapType" ) space = reader.ReadByte();
				stream.Position = tag.End;
			}
			// An unbound environment input in a specular stage uses interpolated vertex color.
			if ( input == 0 ) return specular ? VertexSpecular( path ) : CreateLitBitmap( path );
			if ( space > 1 ) return null;
			string type = package.ClassName( input );
			if ( type is not ("Cubemap" or "Texture") ) return null;
			string owner = System.IO.Path.GetFileNameWithoutExtension( file );
			var texture = Texture.Load( Host.BitmapUri( package, input, owner ) );
			if ( texture is not { IsError: false } ) return null;
			var material = CreateSurface( path, environment: true );
			material.Set( "Cube", type == "Cubemap" );
			material.Set( "g_bCameraSpace", space == 1 );
			material.Set( type == "Cubemap" ? "g_tEnvironmentCube" : "g_tEnvironment", texture );
			return material;
		}
	}

	sealed class FinalBlendMaterial( string file, UnrealPackage package, UnrealPackage.Export export ) : ResourceLoader<GameMount>
	{
		public string BitmapInput()
		{
			using var stream = Host.files.OpenRead( file );
			int input = UnrealFinalBlend.Read( stream, package, export ).Material;
			return input != 0 && package.ClassName( input ) is ("Texture" or "ConstantColor" or "WetTexture")
				? Host.MaterialUri( package, input, System.IO.Path.GetFileNameWithoutExtension( file ) ) : null;
		}

		protected override object Load()
		{
			using var stream = Host.files.OpenRead( file );
			var blend = UnrealFinalBlend.Read( stream, package, export );
			bool opaque = blend.Blending == FrameBufferBlending.Overwrite && blend.ZWrite;
			bool blended = blend.Blending is > FrameBufferBlending.Overwrite and <= FrameBufferBlending.Invisible;
			if ( !blend.ZTest || !(opaque || blended) || blend.Material == 0 ) return null;
			if ( package.ClassName( blend.Material ) is not ("Texture" or "ConstantColor" or "Shader" or "WetTexture" or "TexRotator" or "TexOscillator" or "TexPanner" or "TexScaler" or "Combiner") ) return null;
			string owner = System.IO.Path.GetFileNameWithoutExtension( file );
			var source = Material.Load( Host.MaterialUri( package, blend.Material, owner ) );
			if ( source?.GetTexture( "g_tColor" ) is not { IsError: false } texture ) return null;
			var material = blended && !IsSurface( source ) ? CreateSurface( Path ) : source.CreateCopy( Path );
			// The surface tests alpha blended or not (blended, in its colour pass); the lit bitmap only when opaque
			bool alphaTest = blend.AlphaTest && (!blended || IsSurface( material ));
			if ( IsSurface( material ) )
			{
				material.SetFeature( "F_BLENDING", (int)blend.Blending );
				material.SetFeature( "F_WRITE_DEPTH", blend.ZWrite ? 1 : 0 );
				material.Set( "g_tColor", texture );
				if ( package.ClassName( blend.Material ) is "TexPanner" or "TexScaler" )
				{
					material.Set( "g_vTexCoordScale", source.GetVector4( "g_vTexCoordScale" ) );
					material.Set( "g_vTexCoordOffset", source.GetVector4( "g_vTexCoordOffset" ) );
					material.Set( "g_vTexCoordScrollSpeed", source.GetVector4( "g_vTexCoordScrollSpeed" ) );
				}
			}
			material.SetFeature( "F_TRANSLUCENT", blended ? 1 : 0 );
			material.SetFeature( "F_ALPHA_TEST", alphaTest ? 1 : 0 );
			material.SetFeature( "F_RENDER_BACKFACES", blend.TwoSided ? 1 : 0 );
			if ( alphaTest ) material.Set( "g_flAlphaTestReference", blend.AlphaRef / 255f );
			return material;
		}
	}

	sealed class VertexColorMaterial : ResourceLoader<GameMount>
	{
		protected override object Load() => WithVertexLighting( WhiteSurface, Path );
	}

	sealed class MaterialReference( string file, UnrealPackage package, UnrealPackage.Export export, bool opacityModifier ) : ResourceLoader<GameMount>
	{
		string SelectedMaterial()
		{
			using var stream = Host.files.OpenRead( file );
			using var reader = new ExportReader( stream, package, export );
			int selected = 0;
			while ( reader.ReadTag( out var tag ) )
			{
				// Switches store their selected entry in Material. An opacity modifier can also wrap it unchanged.
				if ( tag.Name == "Material" )
				{
					selected = reader.ReadIndex();
					if ( !opacityModifier ) break;
				}
				if ( opacityModifier && tag.Name == "Opacity" && reader.ReadIndex() != 0 ) return null;
				stream.Position = tag.End;
			}
			return selected == 0 ? null : Host.MaterialUri( package, selected, System.IO.Path.GetFileNameWithoutExtension( file ) );
		}

		protected override object Load()
		{
			var current = this;
			HashSet<MaterialReference> visited = null;
			while ( current.SelectedMaterial() is { } path )
			{
				var target = Host.GetByPath( path );
				if ( target is null ) return null;
				if ( target is not MaterialReference next )
				{
					var material = Material.Load( path );
					return material is null || material.IsError ? null : material.CreateCopy( Path );
				}
				visited ??= new();
				if ( !visited.Add( current ) ) throw new InvalidDataException( "Circular material reference." );
				current = next;
			}
			return null;
		}
	}

	sealed class ShaderMaterial( string file, UnrealPackage package, UnrealPackage.Export export ) : ResourceLoader<GameMount>
	{
		protected override object Load()
		{
			using var stream = Host.files.OpenRead( file );
			var shader = UnrealShader.Read( stream, package, export );
			string owner = System.IO.Path.GetFileNameWithoutExtension( file );
			if ( Build( shader, owner ) is { } material ) return material;

			if ( shader.Fallback != 0 && package.ClassName( shader.Fallback ) is "Texture" or "ConstantColor" )
			{
				string path = Host.MaterialUri( package, shader.Fallback, owner );
				var fallback = Material.Load( path );
				if ( fallback?.GetTexture( "g_tColor" ) is { IsError: false } ) return fallback.CreateCopy( Path );
			}
			return null;
		}

		Material Build( UnrealShader shader, string owner )
		{
			if ( shader.Wireframe || shader.ModulateStaticLighting2X
				|| shader.Blending > OutputBlending.Darken ) return null;
			int color = shader.Diffuse != 0 ? shader.Diffuse : shader.SelfIllumination;
			if ( color == 0 && shader.Blending == OutputBlending.Invisible )
			{
				var invisible = CreateSurface( Path );
				SetSurfaceFlags( invisible, FrameBufferBlending.Invisible, false, shader.TwoSided );
				return invisible;
			}
			if ( color == 0 && shader.Specular == 0 && shader.Opacity == 0 && shader.Detail == 0 && shader.Blending == OutputBlending.Normal )
			{
				var surface = CreateLitBitmap( Path );
				SetSurfaceFlags( surface, FrameBufferBlending.Overwrite, false, shader.TwoSided );
				return surface;
			}
			if ( color == 0 ) return null;
			TextureCoords coords = default;
			var source = package.ClassName( color ) is "TexRotator" or "TexOscillator" or "Combiner" ? Material.Load( Host.MaterialUri( package, color, owner ) )
				: Host.ReadBitmapInput( package, color, owner, out coords );
			if ( source?.GetTexture( "g_tColor" ) is not { IsError: false } image ) return null;
			bool separateOpacity = shader.Opacity != 0 && shader.Opacity != color;
			bool vertexOpacity = separateOpacity && package.ClassName( shader.Opacity ) == "VertexColor";
			Texture opacity = null;
			Material movingOpacity = null;
			TextureCoords opacityCoords = default;
			if ( separateOpacity && !vertexOpacity )
			{
				var input = package.ClassName( shader.Opacity ) is "TexRotator" or "TexOscillator"
					? movingOpacity = Material.Load( Host.MaterialUri( package, shader.Opacity, owner ) )
					: Host.ReadBitmapInput( package, shader.Opacity, owner, out opacityCoords );
				if ( input?.GetTexture( "g_tColor" ) is not { IsError: false } alpha ) return null;
				if ( AnimatedLayer( input ) != 0 || input.Attributes.GetBool( "UE2Clamped" ) ) return null;
				opacity = alpha;
			}

			Material material;
			if ( shader.Specular == 0 )
				material = BuildColor( shader, owner, source, image, separateOpacity );
			else if ( package.ClassName( shader.Specular ) != "TexEnvMap" && shader.SelfIllumination == color && shader.SelfIlluminationMask == 0 && shader.SpecularityMask == 0
				&& !shader.PerformLightingOnSpecularPass && Combiner( source ) is 1 or 2 or 5
				&& Host.GetByPath( Host.MaterialUri( package, color, owner ) ) is CombinerMaterial combiner )
			{
				// The unmasked specular stage adds its bitmap to the unlit base color.
				int layer = combiner.FindLayer( package.ObjectPath( shader.Specular, owner ) );
				if ( layer == 0 ) return null;
				material = BuildColor( shader, owner, source, image, separateOpacity );
				material?.Set( "g_flSpecularLayer", layer );
			}
			else material = BuildReflection( shader, owner, source, image );
			if ( material is null || !ApplyIllumination( material, shader, owner, color ) ) return null;
			if ( vertexOpacity )
			{
				if ( !IsBlendSurface( material ) ) return null;
				material.Set( "g_bVertexOpacity", true );
			}
			else if ( separateOpacity )
			{
				material.Set( "g_bUseOpacity", true );
				material.Set( "g_tOpacity", opacity );
				if ( movingOpacity is not null )
				{
					if ( material.GetVector4( "g_nUVMotion" ).x != 0 || !CopyBitmapMotion( movingOpacity, material, MotionInput.Opacity ) ) return null;
				}
				else
				{
					material.Set( "g_vOpacityUV", new Vector4( opacityCoords.Scale.x, opacityCoords.Scale.y, opacityCoords.Offset.x, opacityCoords.Offset.y ) );
					material.Set( "g_vOpacityScroll", opacityCoords.Scroll );
				}
			}
			if ( shader.Detail != 0 )
			{
				if ( package.ClassName( color ) != "Texture" || package.ClassName( shader.Detail ) != "Texture" ) return null;
				var detail = Texture.Load( Host.BitmapUri( package, shader.Detail, owner ) );
				if ( detail is not { IsError: false } ) return null;
				SetDetail( material, detail, shader.DetailScale );
			}
			else if ( IsEnvironment( material ) && Combiner( source ) == 6 )
			{
				SetDetail( material, source.GetTexture( "g_tUE2Detail" ), source.GetVector4( "g_flDetailScale" ).x );
			}
			if ( package.ClassName( color ) is "TexPanner" or "TexScaler" ) coords.Apply( material );
			SetSurfaceFlags( material, shader.FrameBufferBlend, shader.Blending == OutputBlending.Masked, shader.TwoSided );
			return material;
		}

		bool ApplyIllumination( Material material, UnrealShader shader, string owner, int color )
		{
			if ( shader.SelfIllumination == 0 ) return true;
			int mode = shader.SelfIlluminationMask == 0 ? 1 : shader.SelfIlluminationMask == color ? 2 : 3;
			if ( IsEnvironment( material ) && shader.Specular == 0 ) return false;
			if ( mode == 3 )
			{
				int reference = shader.SelfIlluminationMask;
				var bitmap = package.ClassName( reference ) == "Texture" ? Host.LoadMaterial( package, reference, owner ) : null;
				if ( AnimatedLayer( bitmap ) == 1 )
				{
					mode = 4;
					material.Set( "IlluminationFramesSlot", bitmap.GetTexture( "g_tFrames" )?.Index ?? 0 );
					material.Set( "g_vIlluminationTiming", bitmap.GetVector4( "g_vFrameTiming" ) );
					material.Set( "g_flIlluminationClock", bitmap.GetVector4( "g_flFrameClock" ).x );
				}
				else
				{
					var mask = bitmap?.GetTexture( "g_tColor" ) ?? ReadMask( reference, owner );
					if ( mask is not { IsError: false } ) return false;
					material.Set( "g_tIlluminationMask", mask );
				}
			}
			material.Set( "g_flIlluminationMode", (float)mode );
			if ( shader.SelfIllumination == color ) return true;
			if ( package.ClassName( color ) != "Texture" ) return false;
			var coords = new TextureCoords( Vector2.One, Vector2.Zero, Vector2.Zero );
			bool moving = package.ClassName( shader.SelfIllumination ) is "TexRotator" or "TexOscillator";
			var light = moving ? Material.Load( Host.MaterialUri( package, shader.SelfIllumination, owner ) )
				: Host.ReadBitmapInput( package, shader.SelfIllumination, owner, out coords );
			if ( light?.GetTexture( "g_tColor" ) is not { IsError: false } image
				|| AnimatedLayer( light ) != 0 || light.Attributes.GetBool( "UE2Clamped" ) ) return false;
			material.Set( "g_bIlluminationTexture", true );
			material.Set( "g_tIlluminationColor", image );
			if ( moving ) return material.GetVector4( "g_nUVMotion" ).x == 0 && CopyBitmapMotion( light, material, MotionInput.Illumination );
			material.Set( "g_vIlluminationUV", new Vector4( coords.Scale.x, coords.Scale.y, coords.Offset.x, coords.Offset.y ) );
			material.Set( "g_vIlluminationScroll", coords.Scroll );
			return true;
		}

		Material BuildColor( UnrealShader shader, string owner, Material source, Texture image, bool separateOpacity )
		{
			bool custom = IsSurface( source );
			bool needsSurface = shader.Detail != 0 || separateOpacity || shader.SelfIllumination != 0 || shader.Blending > OutputBlending.Masked;
			var material = needsSurface && !custom ? CreateSurface( Path ) : source.CreateCopy( Path );
			if ( needsSurface && !custom ) material.Set( "g_tColor", image );
			return material;
		}

		Material BuildReflection( UnrealShader shader, string owner, Material source, Texture diffuse )
		{
			if ( shader.Diffuse == 0 || shader.PerformLightingOnSpecularPass ) return null;
			string input = package.ClassName( shader.Diffuse );
			bool combined = input == "Combiner" && Combiner( source ) is 1 or 7;
			bool animated = AnimatedLayer( source ) != 0;
			if ( combined && animated ) return null;
			if ( !combined && input is not ("Texture" or "ConstantColor" or "WetTexture" or "TexOscillator" or "TexRotator" or "TexPanner" or "TexScaler")
				|| source.Attributes.GetBool( "UE2Clamped" )
				|| IsBlendSurface( source ) && input != "Texture" && !combined && !animated && source.GetVector4( "g_nUVMotion" ).x == 0
					&& Combiner( source ) != 6 ) return null;
			string specularType = package.ClassName( shader.Specular );
			int mode = shader.SpecularityMask == 0 ? 1 : shader.SpecularityMask == shader.Diffuse ? 2 : 3;
			if ( input is "TexPanner" or "TexScaler" &&
				shader.SelfIlluminationMask != 0 && shader.SelfIlluminationMask != shader.Diffuse ) return null;
			var mask = mode == 3 ? ReadMask( shader.SpecularityMask, owner ) : null;
			if ( mode == 3 && mask is not { IsError: false } ) return null;
			Material material;
			string specularPath = Host.MaterialUri( package, shader.Specular, owner );
			if ( specularType == "Combiner" && Host.GetByPath( specularPath ) is CombinerMaterial reflection && reflection.ReadTintedEnvironment( Path, out var tint ) is { } environment )
			{
				material = environment;
				material.Set( "g_vEnvironmentTint", tint );
			}
			else if ( specularType == "VertexColor" ) material = VertexSpecular( Path );
			else if ( specularType == "TexEnvMap" && Host.GetByPath( specularPath ) is EnvironmentMaterial env )
			{
				material = env.Build( Path, specular: true );
				if ( material is null ) return null;
			}
			else if ( specularType == "Combiner" )
			{
				material = Material.Load( specularPath )?.CreateCopy( Path );
				if ( !IsEnvironment( material ) ) return null;
				if ( EnvironmentMode( material ) is not (4 or 5) || input != "Texture" || animated || shader.SelfIllumination != 0 ) return null;
				material.Set( "g_nEnvironmentMode", 6 );
				material.Set( "g_tBaseColor", diffuse );
				material.Set( "g_tSpecularityMask", mask ?? (mode == 2 ? diffuse : Texture.White) );
				return material;
			}
			else
			{
				var specular = Host.ReadBitmapInput( package, shader.Specular, owner, out var coords );
				if ( specular?.GetTexture( "g_tColor" ) is not { IsError: false } bitmap
					|| AnimatedLayer( specular ) != 0 || specular.Attributes.GetBool( "UE2Clamped" ) ) return null;
				material = CreateSurface( Path, environment: true );
				material.Set( "g_tEnvironment", bitmap );
				material.Set( "g_bBitmapCoordinates", true );
				material.Set( "g_vSpecularUV", new Vector4( coords.Scale.x, coords.Scale.y, coords.Offset.x, coords.Offset.y ) );
				material.Set( "g_vSpecularScroll", coords.Scroll );
			}
			if ( combined )
			{
				if ( Host.GetByPath( Host.MaterialUri( package, shader.Diffuse, owner ) ) is not CombinerMaterial pair
					|| !pair.ApplyDiffuse( material ) ) return null;
				material.Set( "g_nDiffuseInput", Combiner( source ) == 7 ? 3 : 2 );
			}
			if ( !combined && source.GetVector4( "g_nUVMotion" ).x != 0 && !CopyBitmapMotion( source, material ) ) return null;
			if ( animated )
			{
				material.Set( "g_nDiffuseInput", 1 );
				CopyFrameSequence( source, material );
			}
			material.Set( "g_nEnvironmentMode", mode );
			material.Set( "g_tColor", diffuse );
			if ( mask is not null )
			{
				material.Set( "g_tSpecularityMask", mask );
				material.Set( "g_bUseDiffuseMaskUV", input is not ("TexRotator" or "TexOscillator" or "TexPanner" or "TexScaler") );
			}
			return material;
		}

		Texture ReadMask( int reference, string owner )
		{
			if ( package.ClassName( reference ) is not ("Texture" or "ConstantColor") ) return null;
			return Texture.Load( Host.BitmapUri( package, reference, owner ) );
		}
	}

	sealed class ColorModifier( string file, UnrealPackage package, UnrealPackage.Export export ) : ResourceLoader<GameMount>
	{
		protected override object Load()
		{
			using var stream = Host.files.OpenRead( file );
			using var reader = new ExportReader( stream, package, export );
			int input = 0;
			uint color = uint.MaxValue;
			bool twoSided = true, alphaBlend = true;
			while ( reader.ReadTag( out var tag ) )
			{
				switch ( tag.Name )
				{
					case "Material": input = reader.ReadIndex(); break;
					case "Color":
						if ( tag.End - stream.Position != 4 ) throw new InvalidDataException( "Invalid modifier color." );
						color = reader.ReadUInt32();
						break;
					case "RenderTwoSided": twoSided = tag.BoolValue; break;
					case "AlphaBlend": alphaBlend = tag.BoolValue; break;
				}
				stream.Position = tag.End;
			}
			if ( input == 0 || package.ClassName( input ) is not ("Texture" or "Shader" or "TexPanner" or "TexScaler" or "TexRotator" or "TexOscillator" or "TexEnvMap") ) return null;
			var source = Host.LoadMaterial( package, input, System.IO.Path.GetFileNameWithoutExtension( file ) );
			if ( source is null || source.IsError ) return null;
			var material = source.CreateCopy( Path );
			material.Set( "g_vColorTint", new Vector3( (color >> 16) & 255, (color >> 8) & 255, color & 255 ) / 255f );
			if ( twoSided ) material.SetFeature( "F_RENDER_BACKFACES", 1 );
			if ( alphaBlend && material.GetFeature( "F_TRANSLUCENT" ) == 0 )
			{
				material.SetFeature( "F_TRANSLUCENT", 1 );
				if ( IsSurface( material ) )
				{
					material.SetFeature( "F_BLENDING", (int)FrameBufferBlending.AlphaBlend );
					material.SetFeature( "F_WRITE_DEPTH", 0 );
				}
			}
			material.Set( "g_flOpacityScale", (color >> 24) / 255f );
			return material;
		}
	}

	sealed class ConstantColorTexture( string file, UnrealPackage package, UnrealPackage.Export export ) : ResourceLoader<GameMount>
	{
		public uint ReadColor()
		{
			using var stream = Host.files.OpenRead( file );
			using var reader = new ExportReader( stream, package, export );
			uint color = 0;
			while ( reader.ReadTag( out var tag ) )
			{
				if ( tag.Name == "Color" )
				{
					if ( tag.End - stream.Position != sizeof(uint) ) throw new InvalidDataException( "Invalid constant color." );
					color = reader.ReadUInt32();
					break;
				}
				stream.Position = tag.End;
			}
			return color;
		}

		protected override object Load() =>
			Texture.Create( 1, 1, ImageFormat.BGRA8888 ).WithName( Path )
				.WithData<uint>( [ReadColor()] ).WithStaticUsage().Finish();
	}
}
