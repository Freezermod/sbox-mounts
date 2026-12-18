namespace Unity;

internal sealed class RendererData
{
	public ObjectRef Self { get; }
	public bool IsEnabled { get; }
	public bool CastsShadows { get; }
	public bool ShadowsOnly { get; }
	public ObjectRef[] Materials { get; }

	/// <summary>Statically batched renderers draw these submeshes of a mesh that has many objects baked into it.</summary>
	public int FirstSubMesh { get; }
	public int SubMeshCount { get; }
	public ObjectRef BatchRoot { get; }
	public bool IsBatched => SubMeshCount > 0;

	public ObjectRef SkinnedMesh { get; }
	public ObjectRef[] Bones => field ??= bones?.References() ?? [];
	readonly ObjectReader bones;

	public RendererData( ObjectRef self )
	{
		Self = self;
		var reader = self.Open();
		reader.Skip( 12 );
		IsEnabled = reader.Bool();
		byte shadows = reader.Byte();
		CastsShadows = shadows != 0;
		ShadowsOnly = shadows == 3;
		reader.Skip( self.File.Fields.RendererFlags( self.Class ) - 2 + 8 + 4 + 32 ); // flags, layer, lightmap index and placement
		Materials = reader.References();
		FirstSubMesh = reader.UInt16();
		SubMeshCount = reader.UInt16();
		BatchRoot = reader.Reference();
		if ( self.Class != ClassId.SkinnedMeshRenderer ) return;

		reader.Skip( 24 + 8 + 8 ); // probe overrides, sorting, quality, flags
		if ( self.File.Fields.HasMaskInteraction ) reader.Skip( 4 );
		SkinnedMesh = reader.Reference();
		bones = reader;
	}
}

/// <summary>A collision shape in Unity's space. Only the fields of its own type are set.</summary>
internal sealed class ColliderData
{
	public ClassId Type { get; }
	public string Surface { get; }
	public bool IsSolid { get; }
	public Vector3 Center { get; set; }
	public Vector3 Size { get; }
	public float Radius { get; }
	public float Height { get; }
	public int Axis { get; }
	public bool IsConvex { get; }
	public ObjectRef Mesh { get; }

	public static bool Is( ClassId type ) =>
		type is ClassId.BoxCollider or ClassId.SphereCollider or ClassId.CapsuleCollider or ClassId.MeshCollider;

	public ColliderData( ObjectRef self )
	{
		Type = self.Class;
		var reader = self.Open();
		reader.Skip( 12 );
		var material = reader.Reference();
		Surface = material.IsNull ? null : material.Name;
		bool layers = self.File.Fields.HasLayerOverrides( Type );
		if ( layers ) reader.Skip( 12 ); // include, exclude, priority
		bool trigger = reader.Bool();
		if ( layers ) reader.Align(); // provides contacts
		IsSolid = reader.Bool() && !trigger;
		reader.Align();
		switch ( Type )
		{
			case ClassId.BoxCollider:
				Size = reader.Vector3();
				Center = reader.Vector3();
				break;
			case ClassId.SphereCollider:
				Radius = reader.Single();
				Center = reader.Vector3();
				break;
			case ClassId.CapsuleCollider:
				Radius = reader.Single();
				Height = reader.Single();
				Axis = reader.Int32();
				Center = reader.Vector3();
				break;
			case ClassId.MeshCollider:
				IsConvex = reader.Bool();
				reader.Align();
				reader.Skip( 4 ); // cooking options
				Mesh = reader.Reference();
				break;
		}
	}
}

/// <summary>
/// What a physics object hangs from: another one, or the world if there is none. It turns around <paramref name="Axis"/> between
/// the two angles of <paramref name="Twist"/>, and tilts that axis by <paramref name="Swing"/>. Those are null where it's free.
/// </summary>
internal readonly record struct JointData( ObjectRef Body, Vector3 Anchor, Vector3 Axis, Vector2? Twist, float? Swing, bool Collision, Vector3? ConnectedAnchor )
{
	const int Limited = 1, Free = 2;

	public static bool Is( ClassId type ) => type is ClassId.CharacterJoint or ClassId.ConfigurableJoint or ClassId.HingeJoint;

	public static JointData Read( ObjectRef self )
	{
		var reader = self.Open();
		reader.Skip( 12 );
		var body = reader.Reference();
		reader.Skip( 12 ); // articulation body
		Vector3 anchor = reader.Vector3(), axis = reader.Vector3();
		bool auto = reader.Bool();
		reader.Align();
		var connected = reader.Vector3();
		if ( self.Class == ClassId.HingeJoint )
		{
			reader.Skip( 32 ); // spring and motor
			bool limited = reader.Bool();
			reader.Align();
			var limits = reader.Vector2();
			reader.Skip( reader.Remaining - 12 );
			return new( body, anchor, axis, limited ? limits : null, 0, reader.Bool(), auto ? null : connected );
		}

		var secondary = reader.Vector3();
		int twists = Limited, swingsY = Limited, swingsZ = Limited;
		if ( self.Class == ClassId.ConfigurableJoint )
		{
			reader.Skip( 12 ); // translation modes
			twists = reader.Int32();
			swingsY = reader.Int32();
			swingsZ = reader.Int32();
			reader.Skip( 8 + 12 ); // linear spring and limit
		}

		float Limit( int motion )
		{
			float limit = reader.Single();
			reader.Skip( 8 ); // bounce, contact distance
			return motion == Limited ? limit : 0;
		}
		reader.Skip( 8 ); // twist spring
		var twist = new Vector2( Limit( twists ), Limit( twists ) );
		reader.Skip( 8 ); // swing spring
		float y = Limit( swingsY ), z = Limit( swingsZ );
		// A circular cone halfway between the two limits minimizes the worst angular error.
		float swing = (y + z) * 0.5f;
		if ( twists != Free && twist == Vector2.Zero && swingsY != Free && swingsZ != Free && (y > 0) != (z > 0) )
		{
			// Only one swing axis moves. Represent it exactly as a hinge.
			var hinge = y > 0 ? secondary : Vector3.Cross( axis, secondary );
			if ( !hinge.IsNearZeroLength )
			{
				axis = hinge;
				twist = new( -(y + z), y + z );
				swing = 0;
			}
		}
		reader.Skip( reader.Remaining - 12 ); // drives, projection and break thresholds
		return new( body, anchor, axis, twists == Free ? null : twist, swingsY == Free || swingsZ == Free ? null : swing,
			reader.Bool(), auto ? null : connected );
	}
}

/// <summary>A component with one of the game's own scripts. Its fields come last.</summary>
internal readonly record struct ScriptData( string Name, ObjectReader Fields )
{
	public static ScriptData Read( ObjectRef self )
	{
		var reader = self.Open();
		reader.Skip( 12 + 4 ); // object, enabled
		var script = reader.Reference();
		reader.SkipBytes(); // name
		return new( script.IsNull ? "" : script.Name, reader );
	}
}

internal readonly record struct LightData( bool IsEnabled, int Type, Color Color, float Intensity, float Range, float SpotAngle, float InnerSpotAngle, bool HasShadows, bool IsBaked )
{
	public const int Spot = 0, Directional = 1, Point = 2;
	const int Baked = 2;

	public static LightData Read( ObjectRef self )
	{
		var reader = self.Open();
		reader.Skip( 12 );
		bool enabled = reader.Bool();
		reader.Align();
		int type = reader.Int32();
		reader.Skip( 4 ); // shape
		var light = new LightData( enabled, type, reader.Color(), reader.Single(), reader.Single(), reader.Single(), reader.Single(), false, false );
		reader.Skip( 4 ); // cookie size
		bool shadows = reader.Int32() != 0;
		reader.Skip( 24 + 64 + 4 ); // shadow settings
		reader.Skip( 12 ); // cookie
		reader.Skip( 4 + 20 ); // halo, baking
		reader.Skip( 12 ); // flare
		reader.Skip( 12 ); // mode, masks
		return light with { HasShadows = shadows, IsBaked = reader.Int32() == Baked };
	}
}

internal readonly record struct AudioSourceData( bool IsEnabled, ObjectRef Clip, bool PlayOnAwake, float Volume, float Pitch, bool Loop, bool Mute, float MaxDistance )
{
	public static AudioSourceData Read( ObjectRef self )
	{
		var reader = self.Open();
		reader.Skip( 12 );
		bool enabled = reader.Bool();
		reader.Align();
		reader.Skip( 12 ); // mixer group
		var clip = reader.Reference();
		bool playOnAwake = reader.Bool();
		reader.Align();
		float volume = reader.Single(), pitch = reader.Single();
		bool loop = reader.Bool(), mute = reader.Bool();
		reader.Align();
		reader.Skip( 12 ); // priority, doppler, min distance
		return new( enabled, clip, playOnAwake, volume, pitch, loop, mute, reader.Single() );
	}
}

internal readonly record struct ReflectionProbeData( bool IsEnabled, Vector3 Size, Vector3 Center, float Intensity, float BlendDistance, bool HasParallax, int Importance, ObjectRef Texture )
{
	public static ReflectionProbeData Read( ObjectRef self )
	{
		var reader = self.Open();
		reader.Skip( 12 );
		bool enabled = reader.Bool();
		reader.Align();
		reader.Skip( 24 ); // type and refresh settings
		var size = reader.Vector3();
		var center = reader.Vector3();
		reader.Skip( 12 + 4 + 16 + 4 ); // clip planes, shadows, background, culling
		float intensity = reader.Single(), blend = reader.Single();
		reader.Bool(); // HDR
		bool parallax = reader.Bool();
		reader.Skip( 2 );
		int importance = reader.Int16();
		reader.Align();
		var custom = reader.Reference();
		var baked = reader.Reference();
		return new( enabled, size, center, intensity, blend, parallax, importance, custom.IsNull ? baked : custom );
	}
}

internal sealed class RenderSettingsData
{
	public bool HasFog { get; }
	public Color FogColor { get; }
	public bool IsLinearFog { get; }
	public float FogStart { get; }
	public float FogEnd { get; }
	public ObjectRef Skybox { get; }

	/// <summary>Ambient light on a surface that faces sideways, and what to add to it for one that faces up.</summary>
	public Vector3 Ambient { get; }
	public Vector3 AmbientUp { get; }

	public RenderSettingsData( ObjectRef self )
	{
		var reader = self.Open();
		HasFog = reader.Bool();
		reader.Align();
		FogColor = reader.Color();
		IsLinearFog = reader.Int32() == 1;
		reader.Skip( 4 ); // density
		FogStart = reader.Single();
		FogEnd = reader.Single();
		reader.Skip( 48 + 8 + 16 ); // ambient intensity and mode, shadow colour
		Skybox = reader.Reference();
		reader.Skip( 64 ); // halo, flare, sun and reflection settings
		// Nine harmonics for each colour. The first is constant, the second is along Y.
		Span<float> probe = stackalloc float[27];
		for ( int i = 0; i < probe.Length; i++ ) probe[i] = reader.Single();
		Ambient = new( probe[0] - probe[6], probe[9] - probe[15], probe[18] - probe[24] );
		AmbientUp = new( probe[1], probe[10], probe[19] );
	}
}

internal readonly record struct AnimatorData( ObjectRef Avatar, ObjectRef Controller )
{
	public static AnimatorData Read( ObjectRef self )
	{
		var reader = self.Open();
		reader.Skip( 16 ); // owner, enabled
		return new( reader.Reference(), reader.Reference() );
	}
}

/// <summary>The clips of an animator controller, and the one it starts with.</summary>
internal sealed class AnimatorControllerData
{
	public ObjectRef[] Clips { get; }
	public ObjectRef DefaultClip { get; }

	public AnimatorControllerData( ObjectRef asset )
	{
		var reader = asset.Open();
		reader.SkipBytes();
		reader.Skip( 4 );
		for ( int i = reader.Count(); i > 0; i-- )
		{
			reader.Skip( 20 ); // state machine, body mask
			reader.SkipArray( 8 );
			reader.Skip( 16 ); // binding and flags
		}

		int first = -1;
		int machines = reader.Count();
		for ( int i = 0; i < machines; i++ )
		{
			var states = reader.Array( () => State( reader ) );
			SkipTransitions( reader );
			for ( int j = reader.Count(); j > 0; j-- )
			{
				for ( int k = reader.Count(); k > 0; k-- )
				{
					reader.Skip( 4 );
					reader.SkipArray( 16 );
				}
				reader.Skip( 8 );
			}
			uint start = reader.UInt32();
			reader.Skip( 4 );
			if ( i == 0 && start < states.Length ) first = states[start];
		}

		reader.SkipArray( 12 ); // parameters and their defaults
		reader.SkipArray( 12 );
		reader.SkipArray( 16 );
		reader.SkipArray( 12 );
		reader.SkipArray( 4 );
		reader.SkipArray( 4 );
		reader.Skip( reader.Count() );
		reader.Align();
		for ( int i = reader.Count(); i > 0; i-- )
		{
			reader.Skip( 4 );
			reader.SkipBytes();
		}

		Clips = reader.References();
		if ( (uint)first < Clips.Length ) DefaultClip = Clips[first];
	}

	/// <summary>Returns the index of the first clip that the state plays, or -1.</summary>
	static int State( ObjectReader reader )
	{
		SkipTransitions( reader );
		reader.SkipArray( 4 );
		int first = -1;
		for ( int tree = reader.Count(); tree > 0; tree-- )
		for ( int node = reader.Count(); node > 0; node-- )
		{
			reader.Skip( 12 );
			reader.SkipArray( 4 ); // children
			reader.SkipArray( 4 ); // thresholds
			reader.SkipArray( 8 ); // positions
			reader.SkipArray( 4 );
			reader.SkipArray( 8 );
			reader.SkipArray( 4 );
			for ( int i = reader.Count(); i > 0; i-- ) reader.SkipArray( 4 );
			reader.SkipArray( 4 );
			reader.Skip( 4 );
			int clip = reader.Int32();
			if ( first < 0 ) first = clip;
			reader.Skip( 12 ); // duration, offset, mirroring
		}
		reader.Skip( 44 ); // names, parameters, speed, flags
		return first;
	}

	static void SkipTransitions( ObjectReader reader )
	{
		for ( int i = reader.Count(); i > 0; i-- )
		{
			reader.SkipArray( 16 );
			reader.Skip( 40 );
		}
	}
}
