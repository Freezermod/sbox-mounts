namespace Source1.Portal2;

[Title( "Laser Redirection Cube" )]
public sealed class ReflectionCube : Component
{
	internal Vector3 Focus => GetComponent<SkinnedModelRenderer>()?.GetAttachment( "focus", false ) is { } local
		? WorldTransform.PointToWorld( local.Position ) : WorldPosition;
}
