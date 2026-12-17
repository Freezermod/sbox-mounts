using Sandbox;
using Sandbox.Rendering;

namespace UnityMount.Phasmophobia;

public sealed class MountedMirror : Component
{
	[ConVar( "phasmophobia_mirrors", Help = "Enable live planar reflections on mounted mirrors." )]
	public static bool Live { get; set; } = true;

	[Property] public ModelRenderer Glass { get; set; }
	[Property] public Vector3 Center { get; set; }
	[Property] public Vector3 Normal { get; set; }
	[Property] public Vector3[] Panels { get; set; } = [];

	readonly TagSet exclusions = new( ["phasmophobia_mirror"] );
	CommandList[] captures;
	int frame;

	protected override void OnPreRender()
	{
		if ( !Glass.IsValid() || Application.IsHeadless ) return;
		var camera = Scene.Camera;
		if ( !Live || !camera.IsValid() || camera.Orthographic || camera.CustomProjectionMatrix != null ||
			!camera.GetFrustum().IsInside( Glass.Bounds, partially: true ) )
		{
			Glass.ExecuteBefore = null;
			return;
		}

		var center = WorldTransform.PointToWorld( Center );
		var normal = WorldRotation * Normal;
		var eye = camera.WorldPosition;
		var offset = eye - center;
		var visible = false;
		if ( Vector3.Dot( offset, normal ) > 0 && offset.Length < 420 )
		{
			foreach ( var panel in Panels )
			{
				// A frame's box collider can extend several inches in front of its glass.
				var targetPoint = WorldTransform.PointToWorld( panel );
				var hit = Scene.Trace.Ray( eye, targetPoint ).IgnoreDynamic().WithoutTags( "trigger", "player" ).Run();
				if ( hit.Hit && hit.EndPosition.Distance( targetPoint ) > 4 ) continue;
				visible = true;
				break;
			}
		}
		if ( !visible )
		{
			Glass.ExecuteBefore = null;
			return;
		}

		captures ??= [new( "Mirror view" ), new( "Mirror view" )];
		var commands = captures[frame ^= 1];
		commands.Reset();
		// Small or distant mirrors occupy only a fraction of the viewport.
		var divisor = Glass.Bounds.Size.Length < offset.Length * 0.55f ? 4 : 2;
		var target = commands.GetRenderTarget( "Mirror reflection", divisor, ImageFormat.RGBA16161616F, ImageFormat.None );
		var view = commands.DrawReflection( camera, new Plane( center, normal ), target, new ReflectionSetup
		{
			ClipOffset = 0.1f,
			ViewSetup = new ViewSetup
			{
				EnablePostprocessing = false,
				EnableUI = false,
				EnableDebugOverlays = false,
				ExcludeTags = exclusions,
				ClearColor = Color.Black,
				ViewHash = Id.GetHashCode()
			}
		} );
		commands.Attributes.Set( "UnityMirrorTexture", target.ColorIndex );
		commands.Attributes.Set( "UnityMirrorViewport", view.Viewport );
		commands.Attributes.Set( "UnityMirrorActive", view.IsValid );
		Glass.ExecuteBefore = commands;
	}

	protected override void OnDisabled()
	{
		if ( Glass.IsValid() ) Glass.ExecuteBefore = null;
		captures = null;
	}
}
