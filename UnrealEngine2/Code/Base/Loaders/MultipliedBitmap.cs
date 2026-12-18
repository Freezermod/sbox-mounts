using Sandbox;
using Sandbox.Mounting;
using UnrealEngine2.Formats;

namespace UnrealEngine2.Base;

internal sealed class MultipliedBitmap( string first, string second ) : ResourceLoader<GameMount>
{
	protected override object Load()
	{
		Texture Color( string path ) => Material.Load( $"mount://{Host.Ident}/{path}" )?.GetTexture( "g_tColor" );
		if ( Color( first ) is not { IsError: false } a || Color( second ) is not { IsError: false } b ) return null;
		var material = GameMount.CreateSurface( Path );
		GameMount.SetCombiner( material, 1 );
		material.Set( "g_flColorOperation", (int)CombineColor.Multiply );
		material.Set( "g_tColor", a );
		material.Set( "g_tLayer2", b );
		return material;
	}
}
