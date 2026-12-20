using System;

namespace Source1;

internal sealed partial class PcfFile
{
	// Earlier Source branches saved these functions under their original particle editor names.
	static readonly Dictionary<string, string> OperatorAliases = new( StringComparer.OrdinalIgnoreCase )
	{
		["alpha_fade"] = "Alpha Fade and Decay",
		["alpha_fade_in_random"] = "Alpha Fade In Random",
		["alpha_fade_out_random"] = "Alpha Fade Out Random",
		["basic_movement"] = "Movement Basic",
		["color_fade"] = "Color Fade",
		["lifespan_decay"] = "Lifespan Decay",
		["postion_lock_to_controlpoint"] = "Movement Lock to Control Point",
		["oscillate_scalar"] = "Oscillate Scalar",
		["oscillate_vector"] = "Oscillate Vector",
		["radius_scale"] = "Radius Scale",
		["rotation_movement"] = "Rotation Basic",
		["rotation_spin"] = "Rotation Spin Roll",
		["alpha_random"] = "Alpha Random",
		["color_random"] = "Color Random",
		["position_offset_random"] = "Position Modify Offset Random",
		["create from parent particles"] = "Position From Parent Particles",
		["random position on model"] = "Position on Model Random",
		["position_warp_random"] = "Position Modify Warp Random",
		["position_within_box"] = "Position Within Box Random",
		["position_within_sphere"] = "Position Within Sphere Random",
		["Initial Velocity Noise"] = "Velocity Noise",
		["Initial Scalar Noise"] = "Remap Noise to Scalar",
		["lifetime_random"] = "Lifetime Random",
		["radius_random"] = "Radius Random",
		["random yaw"] = "Rotation Yaw Random",
		["Randomly Flip Yaw"] = "Rotation Yaw Flip Random",
		["rotation_random"] = "Rotation Random",
		["sequence_random"] = "Sequence Random",
		["trail_length_random"] = "Trail Length Random",
	};
}
