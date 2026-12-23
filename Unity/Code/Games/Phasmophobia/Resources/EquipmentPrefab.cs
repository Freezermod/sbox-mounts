using Sandbox;
using Sandbox.Mounting;
using System;
using UnityMount.Formats;
using UnityMount.Phasmophobia;

namespace UnityMount.Resources;

internal abstract class EquipmentLoader : ResourceLoader<PhasmophobiaMount>
{
	protected PrefabFile prefab;

	protected override void Shutdown()
	{
		PrefabBuilder.Destroy( prefab );
		base.Shutdown();
	}
}

internal sealed class EquipmentModel( string path, Rotation rotation, Vector3? grip, bool view ) : EquipmentLoader
{
	protected override object Load()
	{
		var model = Model.Load( path );
		if ( model is not { IsError: false } ) return null;
		var builder = new PrefabBuilder().WithName( Path );
		using ( builder.Scope() )
		{
			Game.ActiveScene.Enabled = false;
			var root = new GameObject( true, "Equipment" ) { NetworkMode = NetworkMode.Never };
			var renderer = new GameObject( root, true, "Model" ).AddComponent<SkinnedModelRenderer>();
			renderer.Model = model;
			renderer.LocalRotation = rotation;
			if ( grip.HasValue ) renderer.LocalPosition = -grip.Value;
			if ( view )
			{
				// Static pickup meshes have no first-person rig. Frame the grip on
				// the lower right and leave the centre of the view unobstructed.
				var distance = Math.Max( 14, model.Bounds.Size.Length );
				renderer.LocalPosition = grip.HasValue
					? new Vector3( 11, -6, -6.5f ) - grip.Value.WithZ( grip.Value.z * 0.25f )
					: new Vector3( distance, -distance * 0.51f, -distance * 0.50f ) - rotation * model.Bounds.Center;
				renderer.RenderOptions.Game = false;
				renderer.RenderOptions.Overlay = true;
				renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
			}
			root.AddComponent<EquipmentPresentation>().Renderer = renderer;
		}
		return prefab = builder.Create();
	}
}

public sealed class EquipmentPresentation : BaseWeaponModel { }

internal sealed class EquipmentPrefab( string title, string path, string parts, UnityScene.Light beam, string cookie, UnityEquipment.Key key,
	string on, string off, float duration, Vector3 emitter, Rotation direction ) : EquipmentLoader
{
	protected override object Load()
	{
		var model = Model.Load( path );
		if ( model is not { IsError: false } ) return null;
		var builder = new PrefabBuilder().WithName( Path ).WithMetadata( "Title", title )
			.WithMetadata( "Group", Host.Title ).WithMetadata( "PreviewModel", path );
		using ( builder.Scope() )
		{
			Game.ActiveScene.Enabled = false;
			var root = new GameObject( true, title ) { NetworkMode = NetworkMode.Object };
			root.AddComponent<ModelRenderer>().Model = model;
			var box = root.AddComponent<BoxCollider>();
			box.Center = model.Bounds.Center;
			box.Scale = model.Bounds.Size;
			root.AddComponent<Rigidbody>();
			var item = root.AddComponent<MountedEquipment>();
			item.DisplayName = title;
			item.PreferredSlot = 5;
			item.SlotOrder = key.Family * 3 + key.Tier;
			item.HoldType = WeaponHolds.Pistol;
			item.ViewModelPrefab = GameObject.GetPrefab( $"{parts}_view.prefab" );
			item.WorldModelPrefab = GameObject.GetPrefab( $"{parts}_world.prefab" );
			item.UsesAmmo = item.UsesClips = item.PrimaryAutomatic = item.UsableByNpcs = false;
			item.PrimaryDelay = 0.2f;
			if ( beam.Range > 0 )
			{
				item.Beam = CreateBeam( root );
				item.Emitter = emitter;
				item.Direction = direction;
				item.StartSample = on;
				item.StopSample = off;
				item.GlowDuration = duration;
				item.DeployTime = 0.25f;
			}
		}
		return prefab = builder.Create();
	}

	Light CreateBeam( GameObject root )
	{
		var obj = new GameObject( root, true, "Beam" );
		const float scale = PhasmophobiaScene.LocalLightScale;
		var radius = beam.Range * UnityCoordinates.UnitsPerMeter;
		Light light;
		if ( beam.Kind == 0 )
		{
			var spot = obj.AddComponent<SpotLight>();
			spot.Radius = radius;
			spot.Attenuation = scale;
			spot.ConeOuter = Math.Clamp( beam.Outer * 0.5f, 1, 89 );
			spot.ConeInner = Math.Clamp( beam.Inner * 0.5f, 0, spot.ConeOuter );
			if ( cookie != null && Texture.Load( cookie ) is { IsError: false } texture ) spot.Cookie = texture;
			light = spot;
		}
		else
		{
			var point = obj.AddComponent<PointLight>();
			point.Radius = radius;
			point.Attenuation = scale;
			light = point;
		}
		light.Enabled = false;
		light.LightColor = PhasmophobiaScene.LightTint( beam.Color );
		// Glowsticks serialize in their uncracked state with zero intensity.
		light.Intensity = (beam.Intensity > 0 ? beam.Intensity : 1) * scale;
		light.Shadows = beam.Shadows;
		light.ShadowHardness = beam.ShadowMode == 1 ? 1f : 0.45f;
		return light;
	}
}
