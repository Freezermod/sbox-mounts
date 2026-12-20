namespace Source1.Tf2;

/// <summary>
/// TF2 gloves are a single skinned mesh spanning both hands. Map each wrist separately
/// onto the holder instead of parenting the whole pair to a single grip.
/// </summary>
[Hide]
public sealed class ArmWearable : Component
{
	readonly List<(GameObject Part, GameObject Anchor, Rotation Offset)> _bindings = [];
	SkinnedModelRenderer _mesh;
	SkinnedModelRenderer _body;
	Model _bound;

	internal static void Fit( GameObject worldModel, SkinnedModelRenderer body )
	{
		if ( !worldModel.IsValid() || !body.IsValid() ) return;
		var wearable = worldModel.AddComponent<ArmWearable>();
		wearable._mesh = worldModel.GetComponentInChildren<SkinnedModelRenderer>( true );
		wearable._body = body;
	}

	protected override void OnUpdate()
	{
		if ( !_mesh.IsValid() || !_body.IsValid() || _mesh.Model is not { IsError: false } model ) return;
		if ( _bound != model )
		{
			_bound = model;
			_bindings.Clear();
			// The two rigs use different axes at the elbows and wrists.
			Bind( "bip_lowerArm_R", "arm_lower_R", new Angles( 0, 0, 180 ) );
			Bind( "weapon_targe", "arm_lower_L", new Angles( 0, 0, -90 ) );
			Bind( "bip_lowerArm_L", "arm_lower_L", new Angles( 0, 0, -90 ) );
			Bind( "bip_hand_R", "hand_R", new Angles( 75, 180, -90 ) );
			Bind( "bip_hand_L", "hand_L", new Angles( 75, 0, -90 ) );
		}

		// Heavy's gloves are sized for his much larger fists. The Engineer's arm uses full scale.
		var scale = _bindings.Count == 1 ? 1f : 0.7f;
		foreach ( var (part, anchor, offset) in _bindings )
			if ( part.IsValid() && anchor.IsValid() )
				part.WorldTransform = new Transform( anchor.WorldPosition, anchor.WorldRotation * offset, scale );
	}

	void Bind( string bone, string target, Angles angles )
	{
		if ( _mesh.GetBoneObject( bone ) is not { } part || _body.GetBoneObject( target ) is not { } anchor ) return;
		part.Flags |= GameObjectFlags.ProceduralBone;
		_bindings.Add( (part, anchor, angles.ToRotation()) );
	}
}
