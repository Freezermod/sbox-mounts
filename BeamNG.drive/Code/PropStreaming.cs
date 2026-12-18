using Sandbox;
using System;
using System.Collections.Generic;

namespace BeamNG;

// The distant model owns collision throughout. Only the renderer changes.
[Hide]
public sealed class PropStreaming : Component
{
	const float Meter = LevelData.UnitsPerMeter;
	const float CellSize = 128 * Meter;
	const float Margin = 24 * Meter;

	// Application.RenderSettings is standalone-only. Read the engine profile's
	// effective LOD scale once per load without modifying global settings.
	internal static float DrawScale => LevelData.TryFloat( ConsoleSystem.GetValue( "r.lod.scale", "1" ), out var scale )
		? Math.Clamp( scale, 0.5f, 1f ) : 1f;

	internal sealed class Detail( Func<Model> create )
	{
		Model model;
		int users;
		bool failed;
		public bool NeedsBuild => model is null && !failed;

		public Model Acquire()
		{
			if ( failed ) return null;
			if ( model is null )
			{
				try { model = create(); }
				catch ( ArgumentException e ) { BeamNGMount.Logger.Warning( e.Message ); }
				if ( !model.IsValid() || model.IsError )
				{
					failed = true;
					return null;
				}
			}
			users++;
			return model;
		}

		public void Release()
		{
			// Allow the engine to reclaim the procedural model after its last placement leaves.
			if ( --users == 0 ) model = null;
		}
	}

	internal sealed record Variants( Detail Near, Detail Middle, float MinimumRangeMeters, float MiddleRangeMeters = 0 );

	sealed class Placement( ModelRenderer renderer, BBox bounds, Variants variants, float drawRange )
	{
		readonly Model distant = renderer.Model;
		bool hidden;
		readonly float range = variants is null ? 0 : variants.MiddleRangeMeters > 0
			? variants.MinimumRangeMeters * Meter
			: Math.Clamp( bounds.Size.Length * 3, variants.MinimumRangeMeters * Meter, 220 * Meter );
		Detail current;
		public Detail Target;
		public float Distance;

		public bool Select( Vector3 eye )
		{
			Distance = (bounds.ClosestPoint( eye ) - eye).Length;
			// Only toggle the renderer we hid. The collider stays on the object.
			if ( drawRange > 0 && renderer.IsValid() )
			{
				if ( hidden && Distance <= drawRange )
				{
					renderer.Enabled = true;
					hidden = false;
				}
				else if ( renderer.Enabled && Distance > drawRange + Margin )
				{
					renderer.Enabled = false;
					hidden = true;
				}
			}
			if ( variants is null ) return false;
			var near = range + (current == variants.Near ? Margin : 0);
			var middle = (variants.MiddleRangeMeters > 0 ? variants.MiddleRangeMeters * Meter : range * 2) + (current is not null ? Margin : 0);
			Target = Distance < near ? variants.Near : Distance < middle ? variants.Middle : null;
			return Target != current;
		}

		public void Release()
		{
			current?.Release();
			current = null;
		}

		public void Apply()
		{
			if ( !renderer.IsValid() ) Target = null;
			var model = Target?.Acquire();
			if ( renderer.IsValid() ) renderer.Model = model ?? distant;
			current?.Release();
			current = model is null ? null : Target;
		}
	}

	sealed class Cell( BBox bounds )
	{
		public BBox Bounds = bounds;
		public readonly List<Placement> Items = [];
		public float Range = 440 * Meter;
		public bool Active = true;
	}

	// SceneLoader serializes the object tree. Keep factories with the loader and
	// rebuild the spatial index from each live scene's actual renderer transforms.
	[Property] public string CatalogId { get; set; }
	static readonly Dictionary<string, Dictionary<string, Variants>> catalogs = [];

	internal static Dictionary<string, Variants> CreateCatalog( string id )
		=> catalogs[id] = new( StringComparer.OrdinalIgnoreCase );

	internal static void RemoveCatalog( string id ) => catalogs.Remove( id );

	readonly Dictionary<(int, int), Cell> cells = [];
	readonly List<Placement> pending = [];
	Vector3? lastEye;
	int cursor;

	void Register( ModelRenderer renderer, Variants variants, float scale )
	{
		var prop = renderer.Model.Name.StartsWith( $"{CatalogId}/props/", StringComparison.OrdinalIgnoreCase );
		if ( variants is null && !prop ) return;
		var bounds = renderer.Model.Bounds.Transform( renderer.WorldTransform );
		// Tiny props still occupy the renderer's culling tables at map-wide
		// distances. Keep large structures, terrain and the skyline visible.
		float drawRange = 0;
		if ( prop && bounds.Size.Length < 18 * Meter )
			drawRange = MathF.Max( 420 * Meter, bounds.Size.Length * 130 * scale );
		if ( variants is null && drawRange == 0 ) return;
		var center = bounds.Center;
		var key = ((int)MathF.Floor( center.x / CellSize ), (int)MathF.Floor( center.y / CellSize ));
		if ( !cells.TryGetValue( key, out var cell ) ) cells.Add( key, cell = new( bounds ) );
		else cell.Bounds = cell.Bounds.AddBBox( bounds );
		cell.Range = MathF.Max( cell.Range, MathF.Max( drawRange, (variants?.MiddleRangeMeters ?? 0) * Meter ) );
		cell.Items.Add( new( renderer, bounds, variants, drawRange ) );
	}

	protected override void OnDestroy()
	{
		foreach ( var cell in cells.Values )
		foreach ( var item in cell.Items )
			item.Release();
	}

	[Property] public float ViewDistance { get; set; }
	CameraComponent extendedCamera;
	float originalDistance;

	protected override void OnDisabled() => RestoreCamera();

	void RestoreCamera()
	{
		if ( extendedCamera.IsValid() && extendedCamera.ZFar == ViewDistance )
			extendedCamera.ZFar = originalDistance;
		extendedCamera = null;
	}

	protected override void OnPreRender()
	{
		var camera = Scene.Camera;
		if ( extendedCamera != null && extendedCamera != camera ) RestoreCamera();
		if ( !camera.IsValid() ) return;
		// Keep the terrain skyline beyond the default camera clip plane.
		// Leave the ranges for detailed meshes and vegetation alone.
		if ( camera.ZFar > 0 && camera.ZFar < ViewDistance )
		{
			extendedCamera = camera;
			originalDistance = camera.ZFar;
			camera.ZFar = ViewDistance;
		}
		UpdateView( camera.WorldPosition );
	}

	void UpdateView( Vector3 eye )
	{
		if ( lastEye is null )
		{
			if ( CatalogId is null || !catalogs.TryGetValue( CatalogId, out var catalog ) ) return;
			var scale = DrawScale;
			foreach ( var renderer in GetComponentsInChildren<ModelRenderer>( true ) )
				if ( renderer.Model is { Name: { } name } )
					Register( renderer, catalog.GetValueOrDefault( name ), scale );
		}
		if ( lastEye is null || (lastEye.Value - eye).LengthSquared >= 16 * Meter * Meter )
		{
			lastEye = eye;
			cursor = 0;
			pending.Clear();
			foreach ( var cell in cells.Values )
			{
				var active = (cell.Bounds.ClosestPoint( eye ) - eye).Length < cell.Range + Margin;
				if ( !active && !cell.Active ) continue;
				cell.Active = active;
				foreach ( var item in cell.Items )
				{
					if ( !item.Select( eye ) ) continue;
					if ( item.Target is null ) item.Apply();
					else pending.Add( item );
				}
			}
			pending.Sort( (a, b) => a.Distance.CompareTo( b.Distance ) );
		}

		// Prioritize nearby surfaces and spread new mesh uploads across frames.
		int builds = 0;
		for ( int swaps = 0; cursor < pending.Count && swaps < 128; swaps++ )
		{
			var next = pending[cursor];
			if ( next.Target.NeedsBuild && ++builds > 6 ) break;
			next.Apply();
			cursor++;
		}
	}
}
