using System;

namespace Source1;

partial class MapLoader
{
	private sealed class InstanceProxyLoader : EntityLoader
	{
		public override bool SupportsSkybox => false;
		public override void Load( EntityBuilder builder, MapEntity entity )
		{
			var names = entity.KeyValues.Select( pair => pair.Key )
				.Where( key => key.StartsWith( "OnProxyRelay", StringComparison.OrdinalIgnoreCase ) )
				.Distinct( StringComparer.OrdinalIgnoreCase ).ToList();
			if ( names.Count == 0 ) return;
			var go = new GameObject( builder.World, true, entity.Get( "targetname", "func_instance_io_proxy" ) );
			var proxy = go.AddComponent<MapInstanceProxy>();
			proxy.RelayNames = names;
			builder.RegisterEntityIO( entity, proxy );
		}
	}
}
