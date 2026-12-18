import sbox.surface.v1;

public struct QuakeSkin : ISurface
{
	[Srgb] Texture2D Color;

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		// Opaque skins store the fullbright palette mask in alpha.
		float4 skin = i.Sample( Color, i.Uv );
		o.Albedo = skin.rgb * (1 - skin.a);
		o.Emission = skin.rgb * skin.a * 2;
	}
}
