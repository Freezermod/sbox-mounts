using System;

namespace Source1;

partial class MapLoader
{
	private sealed class RopeEntityLoader : EntityLoader
	{
		public override void Load( EntityBuilder builder, MapEntity entity ) => builder.BuildRope( entity );
	}

	private sealed partial class EntityBuilder
	{
		private ILookup<string, MapEntity> ropeTargets;
		private SourceMapWind ropeWind;
		private readonly record struct CableSurface( Texture Texture, Material Cutout, bool Translucent, bool Additive, float Alpha );
		private readonly Dictionary<string, CableSurface> ropeSurfaces = new( StringComparer.OrdinalIgnoreCase );
		private readonly List<(SourceMapCable Cable, MapEntity Start, MapEntity End)> cableAnchors = [];
		private readonly Dictionary<MapEntity, SourceCableKnot> ropeKnots = [];

		public void BuildRope( MapEntity entity )
		{
			var next = entity.Get( "NextKey" );
			bool dangling = entity.Integer( "Dangling" ) == 1;
			if ( string.IsNullOrWhiteSpace( next ) && !dangling ) return;
			if ( ropeTargets is null )
			{
				ropeTargets = bsp.Entities.ToLookup( e => e.Get( "targetname", "" ), StringComparer.OrdinalIgnoreCase );
				var wind = bsp.Entities.FirstOrDefault( e => e.Get( "classname" ) == "env_wind" && e.Integer( "windradius", -1 ) == -1 );
				if ( wind is not null ) ropeWind = BuildWind( wind );
			}
			var target = string.IsNullOrWhiteSpace( next ) ? null : ropeTargets[next].FirstOrDefault();
			if ( target is null && !dangling ) return;

			var start = entity.Vector( "origin" );
			var delta = target is null ? Vector3.Zero : target.Vector( "origin" ) - start;
			int slack = entity.Integer( "Slack" );
			float restLength = Math.Max( 0, (int)delta.Length + slack - 100 );
			var width = entity.Number( "Width", 2 );
			if ( (delta.Length < 0.001f && (!dangling || restLength == 0)) || width <= 0 ) return;
			var materialName = entity.Get( "RopeMaterial" ) ?? (entity.Integer( "RopeShader" ) switch
			{
				0 => "cable/cable",
				1 => "cable/rope",
				_ => "cable/chain"
			});
			var path = VmtFile.NormalizePath( materialName, ".vmt" );
			if ( !ropeSurfaces.TryGetValue( path, out var surface ) )
			{
				if ( owner.Host.GetContentPath( path, owner.ContentRoot ) is null ) return;
				var vmt = VmtFile.Load( path, file => owner.Host.OpenContentFile( file, owner.ContentRoot ) );
				var parameters = new VmtParameters( VmtFile.SelectParameters( vmt ), path );
				var name = parameters.String( "$basetexture" );
				if ( string.IsNullOrWhiteSpace( name ) ) return;
				var resource = owner.Host.GetContentPath( VmtFile.NormalizePath( name, ".vtf" ), owner.ContentRoot );
				if ( resource is null ) return;
				var texture = Texture.Load( $"{resource}.vtex", false );
				if ( !texture.IsValid() ) return;
				Material cutout = null;
				bool translucent = parameters.Boolean( "$translucent" );
				bool additive = parameters.Boolean( "$additive" );
				if ( parameters.Boolean( "$alphatest" ) && !translucent && !additive )
				{
					cutout = Material.Create( $"{owner.ResourcePrefix}/{path}_cutout.vmat", "shaders/source1/cable_cutout.shader", anonymous: false );
					cutout.Set( "g_tColor", texture );
					cutout.Set( "AlphaReference", parameters.Float( "$alphatestreference", 0.7f ) );
				}
				surface = new( texture, cutout, translucent, additive, Math.Clamp( parameters.Float( "$alpha", 1 ), 0, 1 ) );
				ropeSurfaces.Add( path, surface );
			}

			var knot = !skybox && (entity.Get( "targetname" ) is { Length: > 0 } || entity.Integer( "Breakable" ) == 1) ? GetKnot( entity ) : null;
			var go = knot?.GameObject ?? new GameObject( World, false, entity.Get( "targetname", "cable" ) );
			go.Enabled = false;
			go.LocalPosition = start;
			var line = go.AddComponent<LineRenderer>();
			line.UseVectorPoints = true;
			var cable = go.AddComponent<SourceMapCable>();
			if ( knot is not null ) knot.Outgoing = cable;
			if ( !skybox && target?.Get( "classname" ) is "keyframe_rope" or "move_rope" )
			{
				var nextKnot = GetKnot( target );
				nextKnot.Incoming.Add( cable );
				if ( knot is not null ) knot.Next = nextKnot;
			}
			cable.Dangling = dangling;
			cable.Barbed = entity.Integer( "Barbed" ) == 1;
			cable.Collide = entity.Integer( "Collide" ) == 1;
			cable.NoWind = entity.Integer( "NoWind" ) == 1;
			cable.MapWind = ropeWind;
			cable.RestLength = restLength;
			if ( target is not null && (entity.Integer( "spawnflags" ) & 1) != 0 ) cable.ResizeSlack = slack;
			cable.NodeCount = entity.Integer( "Type", -1 ) switch { -1 => 5, 0 => 10, 1 => 4, _ => 2 };
			cable.LocalPoints = dangling ? [Vector3.Zero, delta] : HangingCable( delta, slack );
			cable.Subdivision = Math.Clamp( entity.Integer( "Subdiv", 2 ), 0, 7 );
			if ( entity.Get( "parentname" ) is { Length: > 0 } || target?.Get( "parentname" ) is { Length: > 0 }
				|| (target is not null && target.Get( "classname" ) is not ("keyframe_rope" or "move_rope")) )
				cableAnchors.Add( (cable, entity, target) );
			// Source specifies the full strip width. LineRenderer offsets each side by Width.
			line.Width = width * 0.5f;
			line.Opaque = !surface.Translucent && !surface.Additive && surface.Alpha == 1;
			line.Additive = surface.Additive;
			line.Color = Color.White.WithAlpha( surface.Alpha );
			line.CastShadows = line.Opaque && (entity.Integer( "effects" ) & 16) == 0;
#pragma warning disable CS0618
			line.Texturing = line.Texturing with
			{
				Texture = surface.Texture,
				Material = surface.Cutout,
				WorldSpace = true,
				UnitsPerTexture = Math.Max( 0.1f, entity.Number( "TextureScale", 4 ) ) * surface.Texture.Height / 4,
				Scroll = entity.Number( "ScrollSpeed" )
			};
#pragma warning restore CS0618
			go.Enabled = true;
		}

		private SourceMapWind BuildWind( MapEntity entity )
		{
			var go = new GameObject( World, false, "env_wind" );
			var wind = go.AddComponent<SourceMapWind>();
			wind.InitialYaw = entity.Angles.yaw;
			wind.BreezeSpeed = SpeedRange( "minwind", "maxwind" );
			wind.GustSpeed = SpeedRange( "mingust", "maxgust" );
			wind.GustDelay = entity.Number( "mingustdelay" );
			if ( wind.GustDelay <= 0.1f ) wind.GustDelay = 10;
			wind.ExtraGustDelay = Math.Max( 0, entity.Number( "maxgustdelay" ) );
			wind.GustDuration = Math.Max( 0, entity.Number( "gustduration" ) );
			wind.DirectionChange = (int)Math.Clamp( entity.Number( "gustdirchange" ), 0, 360 );
			go.Enabled = true;
			return wind;

			RangedFloat SpeedRange( string min, string max )
			{
				int low = Math.Clamp( entity.Integer( min ), 0, ushort.MaxValue );
				return new( low, Math.Clamp( entity.Integer( max ), low, ushort.MaxValue ) );
			}
		}

		private SourceCableKnot GetKnot( MapEntity entity )
		{
			if ( ropeKnots.TryGetValue( entity, out var knot ) ) return knot;
			var point = new GameObject( World, true, entity.Get( "targetname", "cable" ) );
			point.LocalPosition = entity.Vector( "origin" );
			knot = point.AddComponent<SourceCableKnot>();
			knot.Breakable = entity.Integer( "Breakable" ) == 1;
			if ( knot.Breakable )
			{
				// Let radius damage find the keyframe without blocking actors on the decorative cable.
				MakeNetworkRoot( point );
				var receiver = point.AddComponent<SphereCollider>();
				receiver.IsTrigger = true;
				receiver.Radius = Math.Max( 0.5f, entity.Number( "Width", 2 ) * 0.5f );
			}
			ropeKnots.Add( entity, knot );
			RegisterEntityIO( entity, knot );
			return knot;
		}

		private void LinkCableAnchors()
		{
			foreach ( var (cable, start, end) in cableAnchors )
			{
				var a = FindAnchor( start.Get( "parentname" ) );
				var b = end is null ? null : FindAnchor( end.Get( "parentname" ) );
				if ( end is not null && end.Get( "classname" ) is not ("keyframe_rope" or "move_rope") )
					b = FindAnchor( end.Get( "targetname" ) ) ?? b;
				cable.StartAnchor = a;
				cable.EndAnchor = b;
				if ( a.IsValid() ) cable.StartOffset = a.WorldTransform.PointToLocal( cable.WorldPosition );
				if ( b.IsValid() ) cable.EndOffset = b.WorldTransform.PointToLocal( cable.WorldTransform.PointToWorld( cable.LocalPoints[^1] ) );
			}

			GameObject FindAnchor( string name ) => string.IsNullOrWhiteSpace( name ) ? null
				: World.Scene.Directory.FindByName( name ).FirstOrDefault( o => o.Tags.Has( "source1_entity" ) );
		}

		private static List<Vector3> HangingCable( Vector3 delta, float slack )
		{
			// Source stores integer chord length and subtracts 100 units from authored slack.
			double length = (int)delta.Length + slack - 100;
			double horizontal = Math.Sqrt( (double)delta.x * delta.x + (double)delta.y * delta.y );
			if ( length <= delta.Length || horizontal < 0.001 ) return [Vector3.Zero, delta];

			// Solve the catenary from the endpoint separation, elevation and free length.
			double ratio = Math.Sqrt( length * length - (double)delta.z * delta.z ) / horizontal;
			double low = 0, high = 1;
			while ( Math.Sinh( high ) / high < ratio ) high *= 2;
			for ( int i = 0; i < 32; i++ )
			{
				var mid = (low + high) * 0.5;
				if ( Math.Sinh( mid ) / mid < ratio ) low = mid;
				else high = mid;
			}
			double a = horizontal / (low + high);
			double center = horizontal * 0.5 - a * Math.Atanh( delta.z / length );
			double offset = Math.Cosh( center / a );
			List<Vector3> points = [Vector3.Zero];
			for ( int i = 1; i < 32; i++ )
			{
				var t = i / 32f;
				points.Add( new Vector3( delta.x * t, delta.y * t, (float)(a * (Math.Cosh( (horizontal * t - center) / a ) - offset)) ) );
			}
			points.Add( delta );
			return points;
		}
	}
}
