using Sandbox.Rendering;

namespace Source1;

internal sealed partial class SourceMaterialBuilder
{
	private readonly Dictionary<(string Path, int Frame, bool Animated), SurfaceTexture> dependencies = [];
	internal bool TryGetMappingSize( out Vector2 size )
	{
		foreach ( var parameter in new[] { "$basetexture", "$envmapmask", "$bumpmap", "$dudvmap", "$normalmap" } )
		{
			var path = parameters.String( parameter );
			if ( string.IsNullOrWhiteSpace( path ) )
				continue;
			if ( path.Trim().StartsWith( "_rt_", System.StringComparison.OrdinalIgnoreCase ) )
			{
				size = default;
				return false;
			}

			var texturePath = VmtFile.NormalizePath( path, ".vtf" );
			if ( UsesBlackTextureFallback( texturePath ) )
			{
				size = Vector2.One;
				return true;
			}

			// BSP faces retain their authored mapping dimensions when an optional texture is absent.
			if ( Host.GetContentPath( texturePath, contentRoot ) is null )
			{
				size = default;
				return false;
			}
			var header = Host.GetSourceTexture( path, contentRoot ).Header;
			size = new Vector2( header.Width, header.Height );
			return true;
		}

		size = new Vector2( 32, 32 );
		return true;
	}

	/// <param name="FirstFrame">An animated texture's first frame, where <paramref name="Texture"/> holds its frames.</param>
	private sealed record SurfaceTexture( Texture Texture, VtfHeader Header, Texture FirstFrame = null )
	{
		public bool HasAlpha => (Header.Flags & (VtfFlags.ONEBITALPHA | VtfFlags.EIGHTBITALPHA)) != 0
			|| Header.HiResFormat == VtfFormat.DXT1_ONEBITALPHA;
		public bool IsCube => (Header.Flags & VtfFlags.ENVMAP) != 0;

		internal SamplerState Sampler( bool clamp = false )
		{
			var flags = Header.Flags;
			if ( clamp || IsCube )
				flags |= VtfFlags.CLAMPS | VtfFlags.CLAMPT | VtfFlags.CLAMPU;

			return new SamplerState
			{
				Filter = (flags & VtfFlags.POINTSAMPLE) != 0 ? FilterMode.Point
					: (flags & VtfFlags.ANISOTROPIC) != 0 ? FilterMode.Anisotropic
					: (flags & VtfFlags.TRILINEAR) != 0 || IsCube ? FilterMode.Trilinear
					: FilterMode.Anisotropic,
				AddressModeU = Address( VtfFlags.CLAMPS ),
				AddressModeV = Address( VtfFlags.CLAMPT ),
				AddressModeW = Address( VtfFlags.CLAMPU )
			};
			TextureAddressMode Address( VtfFlags axis ) => (flags & VtfFlags.BORDER) != 0
				? TextureAddressMode.Border
				: (flags & axis) != 0 ? TextureAddressMode.Clamp : TextureAddressMode.Wrap;
		}

		// The sampler as the surfaces pick it (SourceSample in generic_surface.slangh): bit 0 clamps u, bit 1 clamps v, bit 2
		// samples the nearest texel. A border reads as a clamp.
		internal int Sampling( bool clamp = false )
		{
			var sampler = Sampler( clamp );
			return (sampler.AddressModeU != TextureAddressMode.Wrap ? 1 : 0)
				| (sampler.AddressModeV != TextureAddressMode.Wrap ? 2 : 0)
				| (sampler.Filter == FilterMode.Point ? 4 : 0);
		}

		public void Bind( Material material, string input, bool clamp = false )
		{
			material.Set( input, Texture );
			material.Attributes.Set( $"{input}Sampler", Sampler( clamp ) );
			if ( input.StartsWith( "g_t", System.StringComparison.Ordinal ) )
				material.Set( $"g_n{input[3..]}Sampling", Sampling( clamp ) );
		}

		/// <summary>
		/// For a surface, which can't declare a texture array: an animated texture's first frame as the input, and its frames by
		/// their bindless slot (<c>g_tColor</c>'s in <c>g_nSourceColorFrames</c>). A still texture is left as <see cref="Bind"/> set it.
		/// </summary>
		public void BindFrames( Material material, string input )
		{
			if ( FirstFrame is null ) return;
			material.Set( input, FirstFrame );
			material.Set( $"g_nSource{input[3..]}Frames", Texture.Index );
		}
	}

	private SurfaceTexture LoadSurfaceTexture( string path, int frame = 0, TextureAnimation? animation = null )
	{
		var key = (path.Trim().ToLowerInvariant(), animation?.StaticFrame ?? (animation.HasValue ? 0 : frame), animation is { FrameRate: > 0 });
		if ( dependencies.TryGetValue( key, out var cached ) && cached.Texture is { IsValid: true, IsError: false } )
			return cached;
		return dependencies[key] = ReadSurfaceTexture( path, frame, animation );
	}

	internal void ClearDependencies()
	{
		dependencies.Clear();
		proxyTexture = null;
		proxyTextureData = null;
	}

	private SurfaceTexture LoadEnvironmentTexture( string path, int frame )
	{
		path = VmtFile.NormalizePath( path, ".vtf" );
		path = PreferHdr( path );
		if ( Host.FallbackCubemap is { } fallback && Host.GetContentPath( path, contentRoot ) is null )
			path = PreferHdr( fallback );
		return LoadSurfaceTexture( path, frame );

		string PreferHdr( string path )
		{
			if ( path.EndsWith( ".hdr.vtf", System.StringComparison.OrdinalIgnoreCase ) ) return path;
			var hdr = path[..^4] + ".hdr.vtf";
			return Host.GetContentPath( hdr, contentRoot ) is null ? path : hdr;
		}
	}

	// Reflection-only materials can reference the engine's black base without shipping a VTF.
	private bool UsesBlackTextureFallback( string path ) => path == "materials/black.vtf" && Host.GetContentPath( path, contentRoot ) is null;

	private static bool IsFramebufferTexture( string path ) => path?.Trim().Equals( "_rt_fullframefb", System.StringComparison.OrdinalIgnoreCase ) == true;

	private SurfaceTexture ReadSurfaceTexture( string path, int frame, TextureAnimation? animation )
	{
		if ( path.Trim().Equals( "_rt_camera", System.StringComparison.OrdinalIgnoreCase )
			|| path.Trim().Equals( "_rt_fullscreen", System.StringComparison.OrdinalIgnoreCase ) )
		{
			if ( frame != 0 || animation is { FrameRate: > 0 } )
				throw new System.NotSupportedException( $"{FullPath}: camera render targets do not support frames or animation." );
			Log.Trace( $"{FullPath}: binding an inactive '{path}' render target; model-only mounting does not import camera feeds or captured UI views." );
			return new SurfaceTexture( Host.GetCameraRenderTarget(),
				new VtfHeader { Width = 256, Height = 256, Frames = 1, HiResFormat = VtfFormat.RGBA8888, Flags = VtfFlags.RENDERTARGET } );
		}
		if ( path.Trim().StartsWith( "_rt_", System.StringComparison.OrdinalIgnoreCase ) )
			throw new System.NotSupportedException( $"{FullPath}: unsupported render-target texture '{path}'." );
		path = VmtFile.NormalizePath( path, ".vtf" );
		if ( UsesBlackTextureFallback( path ) )
			return new SurfaceTexture( Texture.Black, new VtfHeader { Width = 1, Height = 1, Frames = 1, HiResFormat = VtfFormat.RGBA8888 } );

		var source = Host.GetSourceTexture( path, contentRoot );
		var selectedFrame = animation?.StaticFrame ?? (animation.HasValue ? 0 : frame);
		if ( animation?.StaticFrame is not null && (selectedFrame < 0 || selectedFrame >= source.Header.Frames) )
			selectedFrame = 0;
		var animated = animation is { FrameRate: > 0 };
		var texture = animated ? source.GetAnimationFrames() : source.GetFrame( selectedFrame );
		if ( texture == null || !texture.IsValid || texture.IsError )
			throw new InvalidDataException( $"{FullPath}: texture '{path}' frame {frame} could not be loaded." );
		return new SurfaceTexture( texture, source.Header, animated && source.Header.Frames > 1 ? source.GetFrame( 0 ) : null );
	}
}
