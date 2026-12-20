namespace Source1.Portal;

/// <summary>Controls players can operate with Use. Only the host changes their state.</summary>
public abstract class Device : Component, Component.IPressable
{
	protected string Mount => GetComponent<MountedModel>().MountName;
	protected abstract IPressable.Tooltip Prompt { get; }
	protected abstract void Use();

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e ) => Prompt;

	bool IPressable.Press( IPressable.Event e )
	{
		RequestUse( e.Source.GameObject );
		return true;
	}

	[Rpc.Host]
	void RequestUse( GameObject source )
	{
		var player = source?.GetComponentInParent<PlayerController>();
		if ( !player.IsValid() || (Rpc.Caller is not null && player.Network.Owner != Rpc.Caller) ) return;
		var eye = player.EyeTransform.Position;
		var point = GetComponent<Collider>()?.FindClosestPoint( eye ) ?? WorldPosition;
		if ( eye.Distance( point ) > player.ReachLength * player.WorldScale.x ) return;
		var trace = Scene.Trace.Ray( eye, point ).IgnoreGameObjectHierarchy( player.GameObject ).WithoutTags( "trigger" ).Run();
		if ( trace.Hit && trace.GameObject?.Root != GameObject.Root ) return;
		Use();
	}
}
