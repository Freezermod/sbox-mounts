using Sandbox;
using Sandbox.Animation;
using System;

namespace SourceEngine2.Base;

abstract partial class GameMount
{
	void CreateProp( GameObject world, MapLoader.ObjectEntry entity, string type, bool disabled, MapObjects objects )
	{
		var tint = entity.GetValue( "rendercolor", Color.White );
		var mode = entity.GetString( "rendermode" );
		tint = tint.WithAlpha( Math.Clamp( entity.GetValue( "renderamt", tint.a * 255f ) / 255f, 0f, 1f ) );
		var visible = !disabled && tint.a > 0 && mode is not ("10" or "kRenderNone");
		var shape = entity.GetString( "solid" );
		var useBounds = shape is "2" or "SOLID_BBOX";
		var flags = entity.GetValue<int>( "spawnflags" );
		var physics = type is "prop_physics" or "prop_physics_override" or "func_physbox";
		var breakable = type is "func_breakable" or "func_breakable_surf" or "func_shatterglass" or "prop_animating_breakable";
		var mover = IsMover( type );
		var solid = useBounds || shape is "6" or "SOLID_VPHYSICS" || breakable || physics || mover;
		if ( type == "func_rotating" && (flags & 64) != 0 ||
			(type is "func_movelinear" or "func_door" or "func_door_rotating" or "func_tracktrain") && (flags & 8) != 0 )
			solid = false;
		if ( type == "func_brush" )
		{
			// Brush solidity is independent of rendering. Toggle follows the enabled state.
			solid = entity.GetValue( "solidity", -1 ) switch
			{
				0 => !disabled,
				1 => false,
				2 => true,
				_ => solid
			};
		}

		if ( !visible && !solid ) return;
		if ( entity.GetResource<Model>( "model" ) is not { IsError: false } model ) return;
		visible &= model.MeshCount > 0;
		if ( !visible && !mover && !(solid && (useBounds || model.Physics is not null)) ) return;

		var go = Create( world, entity );
		objects.Register( entity, go );
		var skin = entity.GetString( "skin", "default" );
		if ( model.MaterialGroupCount > 0 && model.GetMaterialGroupIndex( skin ) < 0 )
		{
			var group = int.TryParse( skin, out var index ) && (uint)index < model.MaterialGroupCount ? index : 0;
			skin = model.GetMaterialGroupName( group );
		}

		var health = entity.GetValue<float>( "health" );
		if ( health <= 0 ) health = model.Data.Health;
		if ( (type is "prop_dynamic" or "prop_dynamic_override") && health > 0 && solid ) breakable = true;
		var parented = !string.IsNullOrEmpty( entity.ParentName );
		var frozen = entity.GetValue<bool>( "static" ) || (flags & (type == "func_physbox" ? 32768 : 2)) != 0;
		if ( physics && frozen && !parented && health > 0 ) breakable = true;
		if ( (breakable || (physics && !parented && !frozen)) && model.Physics is not null )
		{
			objects.Network( go );
			var prop = go.AddComponent<Prop>( false );
			prop.IsStatic = breakable;
			prop.Model = model;
			prop.Tint = tint;
			prop.MaterialGroup = skin;
			prop.StartAsleep = (flags & (type == "func_physbox" ? 1048576 : 1)) != 0;
			if ( health > 0 ) prop.Health = health;
			else if ( breakable && prop.Health <= 0 ) prop.Health = 1;
			if ( !breakable )
			{
				go.Network.SetOrphanedMode( NetworkOrphaned.ClearOwner );
				go.Network.SetOwnerTransfer( OwnerTransfer.Takeover );
			}
			prop.Enabled = true;
			if ( model.BoneCount > 0 && FindAnimation( model, entity ) is { } graph )
				go.AddComponent<PropAnimation>().Initial = graph;
			return;
		}

		go.IsStatic = !mover && !parented;
		if ( mover ) CreateMover( go, entity, model, type, flags, objects );
		else if ( go.IsStatic ) go.Tags.Add( "world" );
		if ( visible )
		{
			var renderer = CreateRenderer( go, model, entity );
			renderer.Model = model;
			renderer.Tint = tint;
			renderer.MaterialGroup = skin;

			if ( model.Parts.Count > 0 ) ApplyBodyGroups( renderer, entity );
			if ( entity.GetValue<bool>( "disableshadows" ) ) renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		}
		if ( !solid ) return;
		var trigger = type == "func_button" && (flags & 16384) != 0;
		if ( useBounds )
		{
			var box = go.AddComponent<BoxCollider>();
			box.IsTrigger = trigger;
			box.Center = model.Bounds.Center;
			box.Scale = model.Bounds.Size;
			box.Static = go.IsStatic;
		}
		else if ( model.Physics is not null )
		{
			var collider = go.AddComponent<ModelCollider>();
			collider.IsTrigger = trigger;
			collider.Static = go.IsStatic;
			collider.Model = model;
		}
	}

	ModelRenderer CreateRenderer( GameObject go, Model model, MapLoader.ObjectEntry entity )
	{
		if ( model.BoneCount > 0 && entity.TypeName == "prop_ragdoll" && entity.GetString( "bonetransforms" ) is { Length: > 0 } pose )
		{
			go.IsStatic = false;
			var renderer = go.AddComponent<SkinnedModelRenderer>();
			go.AddComponent<ModelPose>().Bones = ModelPose.Read( pose );
			return renderer;
		}

		if ( model.BoneCount > 0 && FindAnimation( model, entity ) is { } graph )
		{
			go.IsStatic = false;
			var renderer = go.AddComponent<SkinnedModelRenderer>();
			renderer.Animation.Graph = graph;
			return renderer;
		}

		return go.AddComponent<ModelRenderer>();
	}

	Graph FindAnimation( Model model, MapLoader.ObjectEntry entity )
	{
		var sequence = entity.GetString( "startinganim" );
		if ( string.IsNullOrWhiteSpace( sequence ) ) sequence = entity.GetString( "defaultanim" );
		if ( string.IsNullOrWhiteSpace( sequence ) ) sequence = entity.GetString( "idleanim" );
		// Some door meshes are authored open. Their reference pose lines the leaf up with its collision.
		if ( string.IsNullOrWhiteSpace( sequence ) && entity.TypeName == "prop_door_rotating" ) sequence = "ref";
		if ( string.IsNullOrWhiteSpace( sequence ) ) return null;
		var path = $"{model.ResourcePath}/{sequence}.ag";
		return GetByPath( path ) is not null && Graph.Load( path ) is { IsError: false } graph ? graph : null;
	}

	protected virtual void ApplyBodyGroups( ModelRenderer renderer, MapLoader.ObjectEntry entity )
	{
		// Hammer serializes the selected groups as a flat block of name = index pairs.
		var groups = entity.GetString( "bodygroups" );
		if ( string.IsNullOrWhiteSpace( groups ) ) return;

		foreach ( var line in groups.Split( ['{', '}', '\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries ) )
		{
			int equals = line.IndexOf( '=' );
			if ( equals <= 0 || !int.TryParse( line.AsSpan( equals + 1 ).Trim().Trim( '"' ), out var choice ) ) continue;
			var part = renderer.Model.Parts.Get( line[..equals].Trim().Trim( '"' ) );
			if ( part is not null && (uint)choice < part.Choices.Count ) renderer.SetBodyGroup( part.Index, choice );
		}
	}
}
