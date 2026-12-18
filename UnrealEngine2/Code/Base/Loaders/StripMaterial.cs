using Sandbox;
using Sandbox.Mounting;
using UnrealEngine2.Formats;

namespace UnrealEngine2.Base;

internal sealed class StripMaterial( string bitmap, byte drawStyle ) : ResourceLoader<GameMount>
{
	protected override object Load()
	{
		var texture = Texture.Load( $"mount://{Host.Ident}/textures/{bitmap}.vtex" );
		if ( texture is not { IsError: false } ) return null;
		var material = Material.Create( Path, "shaders/ue2/strip.shader" );
		// ParticleEmitter.DrawStyle and FinalBlend.FrameBufferBlending have different enum orders.
		var blend = drawStyle switch
		{
			1 => FrameBufferBlending.AlphaBlend,
			2 => FrameBufferBlending.Modulate,
			3 => FrameBufferBlending.Translucent,
			4 => FrameBufferBlending.AlphaModulate,
			_ => (FrameBufferBlending)drawStyle
		};
		material.SetFeature( "F_BLENDING", (int)blend );
		material.Set( "g_tColor", texture );
		return material;
	}
}
