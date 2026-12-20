namespace Source1;

// Map scenes are cloned without renderer attributes. Restore the BSP order on each instance.
[Hide]
sealed class SourceOverlayRenderer : ModelRenderer
{
	[Property] public int Order { get; set; }

	protected override void UpdateObject()
	{
		base.UpdateObject();
		Attributes.Set( "RenderOrder", Order );
	}
}
