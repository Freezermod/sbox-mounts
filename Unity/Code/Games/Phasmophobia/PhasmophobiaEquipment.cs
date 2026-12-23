using Sandbox;
using Sandbox.Mounting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityMount.Formats;
using UnityMount.Resources;
using NMatrix = System.Numerics.Matrix4x4;
using Key = UnityMount.Formats.UnityEquipment.Key;

namespace UnityMount.Phasmophobia;

public sealed partial class PhasmophobiaMount
{
	[ConVar( "phasmophobia_truck_equipment", Help = "Stock truck on map load. 0 empty, 1–3 fixed tier, 4 mixed tiers." )]
	public static int TruckEquipment { get; set; }

	readonly Dictionary<Key, string> equipment = [];

	string RegisterCookie( MountContext context, UnityScene scene, UnityScene.Light light )
	{
		if ( Content.Resolve( scene.File, light.Cookie, UnityClass.Texture2D ) is not { } cookie ) return null;
		var path = SpotCookieLoader.ResourcePath( cookie, light );
		if ( registeredCookies.Add( path ) )
			context.Add( ResourceType.Texture, path, new SpotCookieLoader( cookie, light.Inner, light.Outer ) );
		return $"mount://{Ident}/{path}.vtex";
	}

	void RegisterEquipment( MountContext context, UnityScene scene )
	{
		try
		{
			if ( equipment.Count > 0 || !scene.Behaviours.Values.Any( b => b.Type == "ItemSpawner" ) ) return;
			var items = UnityEquipment.Items( Content, scene ).ToDictionary( item => item.Root );
			if ( items.Count == 0 ) return;

			long Owner( long id )
			{
				while ( id != 0 && !items.ContainsKey( id ) ) id = scene.Parent( id );
				return id;
			}

			var renderers = scene.Renderers().ToLookup( pair => Owner( pair.Data.Object ) );
			var lights = scene.Lights.Values.ToLookup( light => Owner( light.Object ) );
			var surfaces = new UnitySurfaces( Content, "phasmophobia/equipment", message => Log.Warning( message ) );
			foreach ( var (id, item) in items )
			{
				var pose = NMatrix.CreateFromQuaternion( scene.WorldRotation( id ) ) *
					NMatrix.CreateTranslation( scene.World( id ).Matrix.Translation );
				if ( !NMatrix.Invert( pose, out var inverse ) ) continue;
				var pieces = new List<PhasmophobiaProps.Piece>();
				foreach ( var (renderer, reference) in renderers[id] )
				{
					if ( Content.Resolve( scene.File, reference, UnityClass.Mesh ) is not { } mesh ) continue;
					var materials = renderer.Materials.Select( m => Content.Resolve( scene.File, m, UnityClass.Material ) ).ToArray();
					pieces.Add( new( mesh, materials, scene.World( renderer.Object ).Matrix * inverse, renderer.RenderingLayers ) );
				}
				if ( pieces.Count == 0 ) continue;

				var name = ResourceName( item.Name ) + "_" + item.Key.Tier;
				var model = new PhasmophobiaProps.Model( $"equipment/{name}", "default", 1, pieces.ToArray(), [], [] );
				context.Add( ResourceType.Model, model.Path, new MovablePropLoader( model, surfaces, null ) );
				var path = $"mount://{Ident}/{model.Path}.vmdl";
				var title = scene.Nodes[id].Name.Split( '.' )[0].Replace( '_', ' ' );
				var copy = title.IndexOf( " (", StringComparison.Ordinal );
				if ( copy > 0 ) title = title[..copy] + " " + new string( 'I', item.Key.Tier );
				var beam = item.Script is "Torch" or "Glowstick" ?
					lights[id].FirstOrDefault( l => l.Kind is 0 or 2 && l.Range > 0 ) : default;
				var rotation = Rotation.Identity;
				if ( beam is { Kind: 0, Range: > 0 } )
				{
					var local = scene.World( beam.Object ).Matrix * inverse;
					var forward = UnityCoordinates.Direction( System.Numerics.Vector3.TransformNormal( System.Numerics.Vector3.UnitZ, local ) );
					rotation = Rotation.LookAt( forward.Normal, Math.Abs( forward.Normal.z ) > 0.99f ? Vector3.Backward : Vector3.Up ).Inverse;
				}
				var parts = $"entities/parts/{name}";
				context.Add( ResourceType.PrefabFile, $"{parts}_view.prefab", new EquipmentModel( path, rotation, true ) );
				context.Add( ResourceType.PrefabFile, $"{parts}_world.prefab", new EquipmentModel( path, rotation, false ) );
				var loader = new EquipmentPrefab( title, path, $"mount://{Ident}/{parts}", beam, RegisterCookie( context, scene, beam ), item.Key );
				loader.Tags.Add( "weapon" );
				var prefab = $"entities/weapons/{name}.prefab";
				context.Add( ResourceType.PrefabFile, prefab, loader );
				equipment[item.Key] = $"mount://{Ident}/{prefab}";
			}
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException or ArgumentOutOfRangeException )
		{
			Log.Warning( $"Could not index equipment. {error.Message}" );
		}
	}

	internal void StockTruck( UnityScene scene )
	{
		if ( TruckEquipment is < 1 or > 4 ) return;
		try
		{
			var hooks = new List<long>();
			foreach ( var slot in UnityEquipment.Sockets( Content, scene ) )
			{
				var tier = TruckEquipment == 4 ? slot.Index % 3 + 1 : TruckEquipment;
				if ( slot.Key.Tier != tier || !equipment.TryGetValue( slot.Key, out var path ) ) continue;
				var prefab = GameObject.GetPrefab( path );
				if ( !prefab.IsValid() ) continue;
				var pose = new Transform( UnityCoordinates.Position( scene.World( slot.Attach ).Matrix.Translation ),
					UnityCoordinates.Orientation( scene.WorldRotation( slot.Attach ) ) );
				var instance = prefab.Clone( pose );
				instance.GetComponent<Rigidbody>().MotionEnabled = false;
				hooks.Add( slot.Root );
			}
			if ( hooks.Count > 0 ) scene.ActivateSockets( hooks );
		}
		catch ( Exception error ) when ( error is IOException or InvalidDataException or ArgumentOutOfRangeException )
		{
			Log.Warning( $"Could not read equipment sockets. {error.Message}" );
		}
	}
}
