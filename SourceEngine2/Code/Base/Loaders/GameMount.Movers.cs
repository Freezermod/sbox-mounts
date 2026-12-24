using Sandbox;
using Sandbox.Mapping;
using System;

namespace SourceEngine2.Base;

abstract partial class GameMount
{
	static bool IsMover( string type ) => type is "func_button" or "func_rot_button" or "momentary_rot_button"
		or "func_door" or "func_door_rotating" or "prop_door_rotating" or "prop_door_rotating_physics"
		or "func_movelinear" or "func_rotating" or "func_mover" or "func_tracktrain";

	static void CreateMover( GameObject go, MapLoader.ObjectEntry entity, Model model, string type, int flags, MapObjects objects )
	{
		if ( type is "func_mover" or "func_tracktrain" )
		{
			objects.AddMover( entity, go );
			return;
		}

		if ( type == "func_rotating" )
		{
			if ( (flags & 1) == 0 ) return;
			var spin = go.AddComponent<RotatingBrush>();
			spin.Axis = Axis( flags, 4 );
			spin.Speed = entity.GetValue( "maxspeed", 100f ) * ((flags & 2) != 0 ? -1 : 1);
			return;
		}

		objects.Network( go );
		var speed = Math.Max( 1, entity.GetValue( "speed", 100f ) );
		if ( type == "func_button" )
		{
			var button = go.AddComponent<Button>();
			var wait = entity.GetValue( "wait", 1f );
			button.AutoReset = wait >= 0 && (flags & 32) == 0;
			button.ResetTime = Math.Max( 0, wait );
			button.Move = (flags & 1) == 0;
			if ( button.Move )
			{
				button.MoveDelta = Travel( entity, model );
				button.AnimationTime = button.MoveDelta.Length / speed;
			}
			objects.AddButton( button );
			return;
		}

		var prop = type is "prop_door_rotating" or "prop_door_rotating_physics";
		var linear = type == "func_movelinear";
		var door = go.AddComponent<Door>();
		var delay = entity.GetValue( prop ? "returndelay" : "wait", -1f );
		var spawn = entity.GetValue( "spawnpos", !prop && (flags & 1) != 0 ? 1 : 0 );
		door.StartOpen = linear ? entity.GetValue<float>( "startposition" ) >= 1 : spawn is 1 or 2;
		door.IsLocked = (flags & 2048) != 0;
		door.IsUsable = !linear && (!prop || (flags & 32768) == 0);
		door.AutoClose = !linear && delay >= 0 && (prop || (flags & 32) == 0);
		door.AutoCloseDelay = Math.Max( delay, 0 );
		door.Speed = speed;
		objects.AddDoor( door, entity.GetString( "slavename" ) );
		if ( type == "func_door" || linear )
		{
			door.Mode = Door.DoorMode.Sliding;
			door.SlideOffset = Travel( entity, model );
			return;
		}

		var direction = entity.GetValue<int>( "opendir" );
		var reverse = prop ? direction == 1 : (flags & 2) != 0;
		// A two-way door reverses for a user in front. The hinge side determines its base swing.
		if ( prop && direction == 0 ) reverse = spawn == 2 || (spawn == 0 && model.PhysicsBounds.Center.y > 0);
		door.Mode = Door.DoorMode.Rotating;
		door.OpenAwayFromPlayer = prop ? direction == 0 : type == "func_door_rotating" && (flags & 16) == 0;
		door.TargetAngle = entity.GetValue( "distance", 90f ) * (reverse ? -1 : 1);
		if ( !prop && (flags & (64 | 128)) != 0 )
		{
			door.Pivot = new GameObject( go, true, "Hinge" );
			door.Pivot.WorldRotation = Rotation.FromToRotation( Vector3.Up, Axis( flags, 64 ) );
		}
	}

	static Vector3 Axis( int flags, int x ) => (flags & x) != 0 ? Vector3.Forward : (flags & (x * 2)) != 0 ? Vector3.Left : Vector3.Up;

	static Vector3 Travel( MapLoader.ObjectEntry entity, Model model )
	{
		var direction = entity.GetValue<Angles>( "movedir" ).Forward;
		var distance = entity.GetValue<float>( "movedistance" );
		if ( distance == 0 )
		{
			var axis = entity.Transform.Rotation.Inverse * direction;
			distance = Math.Max( 0, Vector3.Dot( axis.Abs(), model.Bounds.Size * entity.Scales ) - entity.GetValue<float>( "lip" ) );
		}
		return direction * distance;
	}
}
