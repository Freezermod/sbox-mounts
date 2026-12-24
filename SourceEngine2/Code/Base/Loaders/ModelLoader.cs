using Sandbox;
using Sandbox.Animation;
using Sandbox.Mounting;
using System;

namespace SourceEngine2.Base;

sealed partial class ModelLoader( Content content, string file ) : ResourceLoader, IModelDataSource
{
	byte[] IResourceSource.ReadDependency( string path ) => content.ReadDependency( path );

	// A scene child has the scene in its mount URI, but its dependencies use the path inside the archive.
	string ModelPath => field ??= file[..^2];

	Surface IModelSource.ResolveSurface( uint hash ) => content.ResolveSurface( hash );

	Material IModelSource.ResolveMaterial( string path ) => content.FindMaterial( ModelPath, path ) is { } uri ? Material.Load( uri ) : null;

	protected override object Load() => content.Read( file ) is { } bytes
		? CompiledModel.Load( Path, bytes, this ) : null;

	// Child loaders share the decoded animation data until the model loader shuts down.
	LegacyAnimations animations;
	public LegacyAnimations Animations
	{
		get
		{
			lock ( this )
			{
				if ( IsShutdown || content.IsDisposed ) return null;
				return animations ??= new LegacyAnimations( ModelPath, content );
			}
		}
	}

	protected override void Shutdown()
	{
		lock ( this ) animations = null;
	}

	protected override ResourceLoader ResolveChild( string name, out ResourceType type )
	{
		type = default;
		if ( name.Equals( "skeleton.skel", StringComparison.OrdinalIgnoreCase ) )
		{
			if ( Animations?.HasSkeleton != true ) return null;
			type = ResourceType.AnimationSkeleton;
			return new SkeletonLoader();
		}

		var graph = name.EndsWith( ".ag", StringComparison.OrdinalIgnoreCase );
		if ( !graph && !name.EndsWith( ".anim", StringComparison.OrdinalIgnoreCase ) ) return null;
		var clip = graph ? name[..^3] : name[..^5];
		var once = graph && clip.EndsWith( ".once", StringComparison.OrdinalIgnoreCase );
		if ( once ) clip = clip[..^5];
		if ( Animations?.HasClip( clip ) != true ) return null;
		type = graph ? ResourceType.AnimationGraph : ResourceType.AnimationClip;
		return graph ? new GraphLoader( clip, !once ) : new ClipLoader( clip );
	}
}

// A named graph lets scenes serialize and share playback of an embedded sequence.
file sealed class GraphLoader( string name, bool looping ) : ResourceLoader
{
	protected override object Load()
	{
		if ( Clip.Load( $"{Parent.Path}/{name}.anim" ) is not { IsError: false, Skeleton: { } skeleton } clip ) return null;
		var builder = Graph.Builder.WithSkeleton( skeleton );
		return builder.Create( builder.Clip( clip, new() { Looping = looping } ), Path );
	}
}

file sealed class SkeletonLoader : ResourceLoader
{
	protected override object Load() => ((ModelLoader)Parent).Animations?.CreateSkeleton( Path );
}

file sealed class ClipLoader( string name ) : ResourceLoader
{
	protected override object Load()
	{
		if ( Skeleton.Load( Parent.Path + "/skeleton.skel" ) is not { IsError: false } rig ) return null;
		return ((ModelLoader)Parent).Animations?.CreateClip( name, rig, Path );
	}
}
