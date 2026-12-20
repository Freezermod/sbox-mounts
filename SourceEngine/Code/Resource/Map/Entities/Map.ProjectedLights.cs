namespace Source1;

partial class MapLoader
{
	private sealed class ProjectedLightLoader : EntityLoader
	{
		public override bool SupportsSkybox => false;
		public override void Load( EntityBuilder builder, MapEntity entity ) => builder.BuildProjectedLight( entity );
	}

	private sealed partial class EntityBuilder
	{
		public void BuildProjectedLight( MapEntity entity )
		{
			var name = entity.Get( "targetname" );
			var go = new GameObject( World, false, string.IsNullOrEmpty( name ) ? "env_projectedtexture" : name );
			go.LocalPosition = entity.Vector( "origin" );
			go.LocalRotation = Rotation.From( entity.Angles );
			var projected = go.AddComponent<MapProjectedLight>();
			projected.Mount = owner.Host.Ident;
			projected.ContentRoot = owner.ContentRoot;
			projected.TexturePath = entity.Get( "texturename", "effects/flashlight001" );
			projected.FieldOfView = entity.Number( "lightfov", 90 );
			projected.FarZ = entity.Number( "farz", 750 );
			projected.Tint = MapProjectedLight.TryParseColor( entity.Get( "lightcolor", "255 255 255 200" ), out var tint ) ? tint : Color.White;
			projected.Brightness = entity.Number( "brightnessscale", 1 );
			projected.StartOn = (entity.Integer( "spawnflags" ) & 1) != 0;
			TrackParent( entity, go );
			RegisterEntityIO( entity, projected );
			go.Enabled = true;
		}
	}
}
