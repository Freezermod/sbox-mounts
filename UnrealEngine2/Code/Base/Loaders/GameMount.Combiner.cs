using Sandbox;
using Sandbox.Mounting;
using System.Collections.Generic;
using UnrealEngine2.Formats;

namespace UnrealEngine2.Base;

public abstract partial class GameMount
{
	sealed class CombinerMaterial( string file, UnrealPackage package, UnrealPackage.Export export ) : ResourceLoader<GameMount>
	{
		UnrealPackage Package { get; } = package;
		string Owner => System.IO.Path.GetFileNameWithoutExtension( file );

		readonly record struct Layer( Texture Image, Vector4 UV, Vector2 Scroll, Material Motion = null, Material Animation = null );

		Layer? ReadLayer( int reference, string owner, bool allowMotion = false, bool allowAnimation = false )
		{
			if ( reference == 0 ) return null;
			string type = Package.ClassName( reference );
			if ( type is "Texture" or "ConstantColor" or "WetTexture" )
			{
				var bitmap = allowAnimation && type == "Texture" ? Host.LoadMaterial( Package, reference, owner ) : null;
				var image = bitmap?.GetTexture( "g_tColor" ) ?? Texture.Load( Host.BitmapUri( Package, reference, owner ) );
				return image is { IsError: false } ? new Layer( image, new( 1, 1, 0, 0 ), default, Animation: AnimatedLayer( bitmap ) == 1 ? bitmap : null ) : null;
			}
			if ( allowMotion && type is ("TexOscillator" or "TexRotator") )
			{
				var motion = Material.Load( Host.MaterialUri( Package, reference, owner ) );
				if ( motion?.GetTexture( "g_tColor" ) is not { IsError: false } color ) return null;
				var scale = motion.GetVector4( "g_vTexCoordScale" );
				var offset = motion.GetVector4( "g_vTexCoordOffset" );
				var scroll = motion.GetVector4( "g_vTexCoordScrollSpeed" );
				return new Layer( color, new( scale.x, scale.y, offset.x, offset.y ), new( scroll.x, scroll.y ), motion );
			}
			if ( type is not ("TexPanner" or "TexScaler" or "TexCoordSource" or "FinalBlend") ) return null;
			var path = Host.MaterialUri( Package, reference, owner );
			TextureCoords coords;
			var source = Host.GetByPath( path ) is TextureTransformMaterial transform ? transform.Resolve( false, out coords )
				: Host.ReadBitmapInput( Package, reference, owner, out coords );
			if ( source?.GetTexture( "g_tColor" ) is not { IsError: false } texture || source.GetVector4( "g_nUVMotion" ).x != 0 ) return null;
			return new Layer( texture, new( coords.Scale.x, coords.Scale.y, coords.Offset.x, coords.Offset.y ), coords.Scroll,
				Animation: allowAnimation && AnimatedLayer( source ) == 1 ? source : null );
		}

		UnrealCombiner Read()
		{
			using var stream = Host.files.OpenRead( file );
			return UnrealCombiner.Read( stream, Package, export );
		}

		// A constant times an environment map only tints the reflection's RGB.
		public Material ReadTintedEnvironment( string path, out Vector3 tint )
		{
			tint = default;
			var op = Read();
			if ( op.ColorOperation != CombineColor.Multiply || op.First == 0 || op.Second == 0 ) return null;
			int color = op.First, reflection = op.Second;
			if ( Package.ClassName( color ) == "TexEnvMap" ) (color, reflection) = (reflection, color);
			if ( Package.ClassName( color ) != "ConstantColor" || Package.ClassName( reflection ) != "TexEnvMap"
				|| Host.GetByPath( Host.BitmapUri( Package, color, Owner ) ) is not ConstantColorTexture constant ) return null;
			uint rgb = constant.ReadColor();
			tint = new Vector3( (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255 ) * ((op.Modulate4X ? 4 : op.Modulate2X ? 2 : 1) / 255f);
			var environment = BuildEnvironment( reflection, path );
			return IsEnvironment( environment ) ? environment : null;
		}

		Material BuildEnvironment( int reference, string path ) =>
			(Host.GetByPath( Host.MaterialUri( Package, reference, Owner ) ) as EnvironmentMaterial)?.Build( path );

		public int FindLayer( string objectPath )
		{
			var combine = Read();
			bool Matches( int input ) => input != 0 && string.Equals( Package.ObjectPath( input, Owner ), objectPath, System.StringComparison.OrdinalIgnoreCase );
			return Matches( combine.First ) ? 1 : Matches( combine.Second ) ? 2 : 0;
		}

		protected override object Load()
		{
			var combine = Read();
			if ( Build( combine ) is { } material ) return material;

			if ( combine.Fallback != 0 && Package.ClassName( combine.Fallback ) is "Texture" or "ConstantColor" )
			{
				var fallback = Material.Load( Host.MaterialUri( Package, combine.Fallback, Owner ) );
				if ( fallback?.GetTexture( "g_tColor" ) is { IsError: false } ) return fallback.CreateCopy( Path );
			}
			return null;
		}

		static bool Supported( UnrealCombiner combine ) =>
			(combine.ColorOperation <= CombineColor.Add || combine.ColorOperation == CombineColor.BlendMask)
			&& combine.AlphaOperation <= CombineAlpha.Second;

		Material Build( UnrealCombiner combine )
		{
			int selected = (combine.ColorOperation, combine.AlphaOperation) switch
			{
				(CombineColor.First, CombineAlpha.First) => combine.First,
				(CombineColor.Second, CombineAlpha.Second) => combine.Second,
				_ => 0
			};
			if ( selected != 0 && Host.ReadBitmapInput( Package, selected, Owner, out var coords ) is { } bitmap )
			{
				var result = bitmap.CreateCopy( Path );
				coords.Apply( result );
				SetSurfaceFlags( result, FrameBufferBlending.Overwrite, false, false );
				return result;
			}
			if ( HasMaskedLayer( combine ) ) return BuildMaskedLayer( combine, null );
			var current = this;
			List<(Layer Input, UnrealCombiner Op)> stages = null;
			// An eight-stage chain has two base inputs and at most six additional layers.
			while ( combine.First != 0 && current.Package.ClassName( combine.First ) == "Combiner" )
			{
				stages ??= new( 6 );
				if ( combine.Second == 0 || stages.Count == 6 || !Supported( combine ) ) return null;
				if ( combine.ColorOperation == CombineColor.Multiply && (combine.Modulate2X || combine.Modulate4X) ) return null;
				if ( combine.AlphaOperation == CombineAlpha.Mask || combine.ColorOperation == CombineColor.BlendMask )
				{
					if ( combine.Mask != 0 && (combine.Mask != combine.First || combine.InvertMask) ) return null;
					if ( combine.Mask == 0 && current.Package.ClassName( combine.Second ) == "ConstantColor" ) return null;
				}

				string owner = current.Owner;
				if ( current.ReadLayer( combine.Second, owner ) is not { } next ) return null;
				stages.Add( (next, combine) );
				var path = Host.MaterialUri( current.Package, combine.First, owner );
				if ( Host.GetByPath( path ) is not CombinerMaterial parent ) return null;
				current = parent;
				combine = current.Read();
			}

			var material = current.BuildPair( combine, current.Owner, Path );
			if ( material is null || stages is null ) return material;
			if ( Combiner( material ) != 1 ) return null;
			SetCombiner( material, 3 );
			material.Set( "g_flLastStage", stages.Count + 2 );
			for ( int i = 0; i < stages.Count; i++ )
			{
				var (layer, op) = stages[stages.Count - 1 - i];
				int stage = i + 3;
				material.Set( $"g_tStage{stage}", layer.Image );
				material.Set( $"g_vStageUV{stage}", layer.UV );
				material.Set( $"g_vStageParams{stage}", new Vector4( layer.Scroll.x, layer.Scroll.y, (int)op.ColorOperation, (int)op.AlphaOperation ) );
			}
			return material;
		}

		bool HasMaskedLayer( UnrealCombiner op ) => op.First != 0 && Package.ClassName( op.First ) == "Combiner"
			&& op.ColorOperation == CombineColor.BlendMask && op.Mask != 0 && op.Mask != op.First && op.Mask != op.Second;

		Material BuildMaskedLayer( UnrealCombiner op, Material target )
		{
			if ( op.Second == 0 || op.AlphaOperation > CombineAlpha.Second || ReadLayer( op.Mask, Owner ) is not { } mask ) return null;
			var overlay = Material.Load( Host.MaterialUri( Package, op.Second, Owner ) );
			if ( overlay?.GetTexture( "g_tColor" ) is not { IsError: false } layer || Combiner( overlay ) != 0
				|| overlay.Attributes.GetBool( "UE2Clamped" ) || AnimatedLayer( overlay ) != 0 ) return null;
			if ( Package.ClassName( op.Second ) is not ("Texture" or "ConstantColor" or "WetTexture" or "TexScaler" or "TexPanner" or "TexRotator" or "TexOscillator") ) return null;
			var innerPath = Host.MaterialUri( Package, op.First, Owner );
			var inner = Material.Load( innerPath );
			if ( Combiner( inner ) != 1 ) return null;
			var material = target ?? inner.CreateCopy( Path );
			if ( target is null ) SetCombiner( material, 7 );
			else if ( Host.GetByPath( innerPath ) is not CombinerMaterial pair || !pair.ApplyDiffuse( target ) ) return null;
			if ( overlay.GetVector4( "g_nUVMotion" ).x != 0 && !CopyBitmapMotion( overlay, material, MotionInput.SecondLayer ) ) return null;
			var scale = overlay.GetVector4( "g_vTexCoordScale" );
			var offset = overlay.GetVector4( "g_vTexCoordOffset" );
			material.Set( "g_tOverlay", layer );
			material.Set( "g_vOverlayUV", new Vector4( scale.x, scale.y, offset.x, offset.y ) );
			material.Set( "g_vOverlayScroll", overlay.GetVector4( "g_vTexCoordScrollSpeed" ) );
			material.Set( "g_tLayerMask", mask.Image );
			material.Set( "g_vMaskUV", mask.UV );
			material.Set( "g_vMaskScroll", mask.Scroll );
			material.Set( "g_bInvertOverlayMask", op.InvertMask );
			material.Set( "g_flOverlayAlpha", (int)op.AlphaOperation );
			return material;
		}

		public bool ApplyDiffuse( Material target )
		{
			var op = Read();
			return (HasMaskedLayer( op ) ? BuildMaskedLayer( op, target ) : BuildPair( op, Owner, Path, target )) == target;
		}

		Material BuildPair( UnrealCombiner combine, string owner, string path, Material target = null )
		{
			if ( combine.First == 0 || !Supported( combine ) ) return null;
			bool single = combine.Second == 0;
			bool usesMask = combine.ColorOperation == CombineColor.BlendMask || combine.AlphaOperation == CombineAlpha.Mask;
			int mask = combine.Mask;
			// An omitted mask preserves the previous texture stage's alpha. The renderer
			// evaluates the constant first when the second input is a constant color.
			if ( mask == 0 && !single ) mask = Package.ClassName( combine.Second ) == "ConstantColor" ? combine.Second : combine.First;
			bool separate = usesMask && mask != combine.First && mask != combine.Second;
			bool vertexMask = separate && Package.ClassName( mask ) == "VertexColor";
			var maskLayer = separate && !vertexMask ? ReadLayer( mask, owner ) : null;
			if ( separate && !vertexMask && (single || !maskLayer.HasValue) ) return null;

			Material material;
			bool reflectSecond = !single && Package.ClassName( combine.Second ) == "TexEnvMap";
			if ( reflectSecond || Package.ClassName( combine.First ) == "TexEnvMap" )
			{
				if ( vertexMask || single ) return null;
				int bitmap = reflectSecond ? combine.First : combine.Second;
				material = BuildEnvironment( reflectSecond ? combine.Second : combine.First, path );
				if ( !IsEnvironment( material ) ) return null;
				material.Set( "g_nEnvironmentMode", maskLayer.HasValue ? 5 : 4 );
				material.Set( "g_bReflectSecond", reflectSecond );
				if ( Package.ClassName( bitmap ) is "TexOscillator" or "TexRotator" )
				{
					var source = Material.Load( Host.MaterialUri( Package, bitmap, owner ) );
					if ( source?.GetTexture( "g_tColor" ) is not { IsError: false } color || !CopyBitmapMotion( source, material ) ) return null;
					material.Set( "g_tColor", color );
				}
				else
				{
					if ( ReadLayer( bitmap, owner ) is not { } layer ) return null;
					material.Set( "g_tColor", layer.Image );
					material.Set( "g_vTexCoordScale", new Vector2( layer.UV.x, layer.UV.y ) );
					material.Set( "g_vTexCoordOffset", new Vector2( layer.UV.z, layer.UV.w ) );
					material.Set( "g_vTexCoordScrollSpeed", layer.Scroll );
				}
			}
			else
			{
				var second = ReadLayer( combine.Second, owner, allowMotion: !separate, allowAnimation: target is null );
				if ( ReadLayer( combine.First, owner, allowMotion: !single && !separate, allowAnimation: target is null ) is not { } a || (!single && second is null) ) return null;
				material = target ?? CreateSurface( path );
				if ( target is null ) SetCombiner( material, single ? 4 : maskLayer.HasValue ? 2 : 1 );
				if ( (a.Motion ?? second?.Motion) is { } motion )
				{
					if ( !CopyBitmapMotion( motion, material, a.Motion is null ? MotionInput.SecondLayer : MotionInput.FirstLayer ) ) return null;
					if ( a.Motion is not null && second?.Motion is { } other && !CopyBitmapMotion( other, material, MotionInput.SecondRotation ) ) return null;
					SetCombiner( material, 5 );
				}
				if ( (a.Animation ?? second?.Animation) is { } frames )
				{
					if ( a.Animation is not null && second?.Animation is not null ) return null;
					material.Set( "g_nAnimatedLayer", a.Animation is null ? 2 : 1 );
					CopyFrameSequence( frames, material );
				}
				material.SetFeature( "F_WRITE_DEPTH", 1 );
				material.Set( "g_tColor", a.Image );
				if ( second is { } b )
				{
					material.Set( "g_tLayer2", b.Image );
					material.Set( "g_vLayer2UV", b.UV );
				}
				material.Set( "g_vLayer1UV", a.UV );
				material.Set( "g_vLayerScroll", new Vector4( a.Scroll.x, a.Scroll.y, second?.Scroll.x ?? 0, second?.Scroll.y ?? 0 ) );
			}
			material.Set( "g_flColorOperation", (int)combine.ColorOperation );
			material.Set( "g_flAlphaOperation", (int)combine.AlphaOperation );
			material.Set( "g_flModulate", combine.Modulate4X ? 4 : combine.Modulate2X ? 2 : 1 );
			material.Set( "g_flMaskSource", maskLayer.HasValue ? 3f : vertexMask ? 2f : mask == combine.Second ? 1f : 0f );
			material.Set( "g_bInvertMask", combine.InvertMask && combine.Mask != 0 );
			if ( maskLayer is { } maskTexture )
			{
				material.Set( "g_tLayerMask", maskTexture.Image );
				material.Set( "g_vMaskUV", maskTexture.UV );
				material.Set( "g_vMaskScroll", maskTexture.Scroll );
			}
			return material;
		}
	}
}
