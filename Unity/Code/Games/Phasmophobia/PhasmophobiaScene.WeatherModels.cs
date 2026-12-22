using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityMount.Formats;
using UnityMount.Resources;
using NMatrix = System.Numerics.Matrix4x4;

namespace UnityMount.Phasmophobia;

internal sealed partial class PhasmophobiaScene
{
	sealed partial class SceneBuilder
	{
		readonly Dictionary<long, GameObject> weatherGroups = [];
		readonly Dictionary<long, (UnityScene.Renderer Renderer, ObjectRef Mesh)> weatherModels = [];

		long WeatherOwner( long id )
		{
			var remaining = scene.Placements.Count;
			while ( id != 0 && remaining-- > 0 )
			{
				if ( scene.WeatherEvents.Controls( id ) ) return id;
				id = scene.Parent( id );
			}
			return 0;
		}

		GameObject WeatherModelGroup( long id ) => weatherGroups.Count == 0 ? null : weatherGroups.GetValueOrDefault( WeatherOwner( id ) );

		void PrepareWeatherModels()
		{
			if ( !weather.IsValid() ) return;
			var models = scene.WeatherRenderers( id => !objects.IsWindowRain( id ) && !objects.IsOcclusionProxy( id ) )
				.Where( x => objects.Role( x.Data.Object ) == ObjectRole.World &&
					objects.MovableOwner( x.Data.Object ) == 0 && DoorOwner( x.Data.Object ) == 0 )
				.ToLookup( x => WeatherOwner( x.Data.Object ) );

			// Replace only complete sibling pairs. Some scenery has its resting
			// model baked into a combined mesh, which would otherwise draw twice.
			foreach ( var branch in models )
			{
				var id = branch.Key;
				var mask = scene.WeatherEvents.Hierarchy( id );
				if ( id == 0 || !models.Any( other => other.Key != id && scene.Parent( other.Key ) == scene.Parent( id ) &&
					scene.WeatherEvents.Hierarchy( other.Key ) == (UnityWeatherEvents.All ^ mask) ) ) continue;
				var group = new GameObject( root, false, scene.Nodes[id].Name );
				weatherGroups.Add( id, group );
				BindWeather( group, mask );
				foreach ( var (renderer, reference, _) in branch ) weatherModels[renderer.Object] = (renderer, reference);
			}
		}

		void BuildWeatherModels()
		{
			if ( weatherModels.Count == 0 ) return;
			var tweens = scene.Behaviours.Values.Where( x => x.Type == "DOTweenAnimation" ).ToLookup( x => x.Object );
			var pivots = new Dictionary<long, (GameObject Object, NMatrix Inverse)>();
			var geometry = new Dictionary<GameObject, UnityGeometry>();

			(GameObject Object, NMatrix Inverse) Pivot( long id )
			{
				if ( weatherGroups.TryGetValue( id, out var group ) && !tweens.Contains( id ) ) return (group, NMatrix.Identity);
				if ( pivots.TryGetValue( id, out var existing ) ) return existing;
				var parent = group.IsValid() ? (Object: group, Inverse: NMatrix.Identity) : Pivot( scene.Parent( id ) );
				if ( !tweens.Contains( id ) ) return parent;
				var matrix = NMatrix.CreateFromQuaternion( scene.WorldRotation( id ) ) *
					NMatrix.CreateTranslation( scene.World( id ).Matrix.Translation );
				NMatrix.Invert( matrix, out var inverse );
				var local = matrix * parent.Inverse;
				var obj = new GameObject( parent.Object, false, scene.Nodes[id].Name )
				{
					LocalPosition = UnityCoordinates.Position( local.Translation ),
					LocalRotation = UnityCoordinates.Orientation( System.Numerics.Quaternion.CreateFromRotationMatrix( local ) )
				};
				foreach ( var input in tweens[id] ) MountedWeatherRotation.Bind( obj, scene, input );
				obj.Enabled = true;
				return pivots[id] = (obj, inverse);
			}

			foreach ( var (renderer, reference) in weatherModels.Values )
			{
				var world = scene.World( renderer.Object ).Matrix;
				if ( TryPlaceAnimatedFixture( renderer, reference, world ) ) continue;
				var (obj, inverse) = Pivot( renderer.Object );
				if ( !geometry.TryGetValue( obj, out var mesh ) ) geometry.Add( obj, mesh = new() );
				PlaceRenderer( renderer, reference, (renderer.PartCount > 0 ? NMatrix.Identity : world) * inverse, mesh, true );
			}
			int index = 0;
			foreach ( var (obj, mesh) in geometry )
				if ( mesh.HasGeometry ) Attach( obj, mesh, $"weather_model_{index++}", false );
		}
	}
}

// Decode only the self-targeted, infinite rotation tweens used by weather
// models. UnityEvent callbacks and gameplay tweens are never executed.
public sealed class MountedWeatherRotation : Component
{
	[Property] public Rotation Rest { get; set; }
	[Property] public Vector3 Axis { get; set; }
	[Property] public float Degrees { get; set; }
	[Property] public float Duration { get; set; }
	[Property] public int Vibrato { get; set; }
	float elapsed;

	internal static void Bind( GameObject obj, UnityScene scene, UnityScene.Behaviour input )
	{
		if ( input.Data.Length != 344 ) return;
		using var r = input.Open();
		r.Skip( 88 );
		var duration = r.ReadSingle();
		r.Skip( 80 );
		if ( r.ReadInt32() != -1 || !float.IsFinite( duration ) || duration <= 0 ) return;
		r.Skip( 4 );
		var relative = r.ReadBoolean();
		r.Skip( 27 );
		if ( scene.TransformOwner( r.Reference() ) != input.Object ) return;
		var kind = r.ReadInt32();
		if ( kind is not (4 or 13) || r.ReadInt32() != 11 ) return;
		r.Skip( 16 );
		var angles = UnityCoordinates.Direction( r.Vector3() );
		if ( !float.IsFinite( angles.Length ) || angles.Length <= 0 || (kind == 4 && !relative) ) return;
		r.Skip( 68 );
		var vibrato = r.ReadInt32();
		if ( kind == 13 && vibrato is < 1 or > 100 ) return;
		var motion = obj.AddComponent<MountedWeatherRotation>();
		motion.Rest = obj.LocalRotation;
		motion.Axis = -angles.Normal;
		motion.Degrees = angles.Length;
		motion.Duration = duration;
		motion.Vibrato = kind == 13 ? vibrato : 0;
	}

	protected override void OnEnabled() => elapsed = 0;

	protected override void OnUpdate()
	{
		if ( Duration <= 0 ) return;
		elapsed = (elapsed + Time.Delta) % Duration;
		var phase = elapsed / Duration;
		// Approximate DOTween's small randomized shake with a periodic sway.
		var amount = Vibrato == 0 ? phase : MathF.Sin( phase * MathF.Tau * Vibrato );
		LocalRotation = Rest * Rotation.FromAxis( Axis, amount * Degrees );
	}
}
