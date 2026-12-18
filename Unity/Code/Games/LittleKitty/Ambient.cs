namespace Unity.LittleKitty;

/// <summary>Gives the game's materials the ambient light of a map, which differs between surfaces that face up and down.</summary>
[Hide]
public sealed class Ambient : Component, Component.ExecuteInEditor
{
	/// <summary>Linear light on a surface that faces sideways.</summary>
	[Property] public Vector3 Color { get; set; }

	/// <summary>What to add for a surface that faces up, and take away for one that faces down.</summary>
	[Property] public Vector3 Up { get; set; }

	protected override void OnPreRender()
	{
		Scene.RenderAttributes.Set( "UnityAmbient", new Vector4( Color.x, Color.y, Color.z, 1 ) );
		Scene.RenderAttributes.Set( "UnityAmbientUp", Up );
	}

	protected override void OnDisabled()
	{
		Scene.RenderAttributes.Set( "UnityAmbient", Vector4.Zero );
		Scene.RenderAttributes.Set( "UnityAmbientUp", Vector3.Zero );
	}
}
