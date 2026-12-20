using System;

namespace Source1.Css;

/// <summary>
/// Counter-Strike player models select leg animations by activity and upper-body weapon layers by name,
/// &lt;stance&gt;_&lt;layer&gt;_&lt;extension&gt;, such as Walk_Upper_AK.
/// </summary>
[Title( "CS:S NPC Animator" )]
public sealed class PlayerAnimState : NpcAnimator
{
	protected override IReadOnlyList<string> WeaponActions => Npc.Weapon is GrenadeWeapon ? GrenadeWeapon.ThrowSequences : [];

	protected override void UpdateWeaponAction( AnimationPlayer player )
	{
		if ( Npc.Weapon is not GrenadeWeapon { NpcThrowAge: { } age } grenade ) return;
		var clip = GrenadeWeapon.ThrowSequences[grenade.NpcReleased ? 1 : 0];
		if ( !Npc.Renderer.Model.AnimationClips().TryGetValue( clip, out var animation ) ) return;
		if ( grenade.NpcReleased && age >= animation.Duration )
			player.StopOverlay( WeaponActionLayer );
		else
			player.SampleOverlay( WeaponActionLayer, clip, age / animation.Duration );
	}

	protected override NpcWeaponLayers ResolveWeaponLayers( Model model, ModelSequences sequences, BaseCombatWeapon weapon, Model worldModel, NpcWeaponLayers legs ) =>
		Resolve( model, sequences, weapon, worldModel, legs ) ?? legs;

	// CS player models switch activities at fixed horizontal speeds, independent of their stride lengths.
	protected override int MovementStance( float speed, float walkSpeed, float runSpeed ) => speed > 175 ? 2 : speed > 0.5f ? 1 : 0;

	protected override float StanceGroundSpeed( int stance, BaseCombatWeapon weapon ) => stance switch
	{
		1 => 100,
		2 => Npc is Bot bot ? bot.RunSpeed : 250,
		4 => 85,
		_ => 0
	};

	protected override string ReloadOverlay( NpcWeaponLayers layers, int stance, BaseCombatWeapon weapon )
	{
		if ( weapon is ShotgunWeapon shotgun && layers.ReloadLoops )
		{
			if ( shotgun.StartingReload ) return layers.ReloadStarts[stance] ?? layers.Reloads[stance];
			if ( shotgun.Clip1 + 1 == shotgun.PrimaryClipSize ) return layers.ReloadEnds[stance] ?? layers.Reloads[stance];
		}
		return layers.Reloads[stance];
	}

	static readonly string[] Stances = ["Idle", "Walk", "Run", "Crouch_Idle", "Crouch_Walk"];

	/// <summary>A shotgun reloads by looping a shell insert.</summary>
	const string ReloadLoopSuffix = "_loop";

	/// <summary>After firing, an even magazine count selects the left Elite and an odd count selects the right.</summary>
	static readonly string[] AlternatingShotSuffixes = ["_L", "_R"];

	const string UpperPrefix = "Idle_Upper_";

	/// <summary>The acttable's legs with the player model's weapon layers over them, or null for a model without weapon sequences.</summary>
	public static NpcWeaponLayers Resolve( Model model, ModelSequences sequences, BaseCombatWeapon weapon, Model weaponModel, NpcWeaponLayers legs )
	{
		var extension = PlayerAnimationExtension( sequences, weapon, weaponModel );
		if ( extension is null && sequences.FindActivity( "ACT_HOP" ) is null )
			return null;

		string SequenceName( string name ) => sequences.Get( name ) is { } sequence && model.AnimationClips().ContainsKey( sequence.Name ) ? sequence.Name : null;

		var upper = new string[Stances.Length];
		var reloads = new string[Stances.Length];
		var shots = new string[Stances.Length][];
		var starts = new string[Stances.Length];
		var ends = new string[Stances.Length];
		var loops = false;
		for ( var i = 0; i < Stances.Length; i++ )
		{
			if ( extension is null )
			{
				shots[i] = [];
				continue;
			}
			var stance = Stances[i];
			upper[i] = SequenceName( $"{stance}_Upper_{extension}" );
			reloads[i] = SequenceName( $"{stance}_Reload_{extension}" );
			if ( reloads[i] is null && SequenceName( $"{stance}_Reload_{extension}{ReloadLoopSuffix}" ) is { } loop )
			{
				reloads[i] = loop;
				starts[i] = SequenceName( $"{stance}_Reload_{extension}_start" );
				ends[i] = SequenceName( $"{stance}_Reload_{extension}_end" );
				loops = true;
			}

			shots[i] = SequenceName( $"{stance}_Shoot_{extension}" ) is { } single ? [single]
				: AlternatingShotSuffixes.Select( x => SequenceName( $"{stance}_Shoot_{extension}{x}" ) ).Where( x => x is not null ).ToArray();
		}

		return legs with
		{
			BlendWeaponStances = true, Upper = upper, Reloads = reloads, ReloadStarts = starts, ReloadEnds = ends, Shots = shots, ReloadLoops = loops,
			CrouchIdle = sequences.FindActivity( "ACT_CROUCHIDLE" ),
			CrouchWalk = sequences.FindActivity( "ACT_RUN_CROUCH" ),
			Hop = sequences.FindActivity( "ACT_HOP" )
		};
	}

	/// <summary>The extension each well-known hold's weapons share; the rest borrow a neighbour's (<see cref="WeaponHoldFallbacks"/>).</summary>
	static readonly Dictionary<string, string> HoldExtensions = new( StringComparer.OrdinalIgnoreCase )
	{
		[WeaponHolds.Pistol] = "PISTOL",
		[WeaponHolds.DualPistols] = "ELITES",
		[WeaponHolds.Smg] = "MP5",
		[WeaponHolds.Rifle] = "AK",
		[WeaponHolds.Shotgun] = "M3S90",
		[WeaponHolds.Melee] = "KNIFE",
		[WeaponHolds.Knife] = "KNIFE",
		[WeaponHolds.Throwable] = "GREN",
		[WeaponHolds.Item] = "C4",
	};

	/// <summary>
	/// The suffix of a player model's weapon sequences, such as AK in Idle_Upper_AK: the weapon script's PlayerAnimationExtension (for a
	/// Counter-Strike weapon without its script, the suffix its world model's name matches), else the weapon's HoldType when the model
	/// has it, else the suffix for its well-known hold or the closest one the model has, else a suffix the world model's name matches.
	/// Null for a model without weapon sequences, or when nothing fits and the weapon is held unarmed.
	/// </summary>
	static string PlayerAnimationExtension( ModelSequences sequences, BaseCombatWeapon weapon, Model weaponModel )
	{
		var extensions = sequences.All.Select( x => x.Name ).Where( x => x.StartsWith( UpperPrefix, StringComparison.OrdinalIgnoreCase ) ).Select( x => x[UpperPrefix.Length..] ).ToArray();
		if ( extensions.Length == 0 )
			return null;

		string Find( string name ) => extensions.FirstOrDefault( x => x.Equals( name, StringComparison.OrdinalIgnoreCase ) );

		var scripted = WeaponSetup.Of( weapon )?.Data?.PlayerAnimationExtension ?? weaponModel?.GetData<SourceModelWeaponData[]>()?.FirstOrDefault()?.PlayerAnimationExtension;
		if ( Find( scripted ) is { } match )
			return match;

		if ( Rules.Owns( weapon ) && NamedExtension( extensions, weaponModel ) is { } named )
			return named;

		if ( Find( weapon?.HoldType ) is { } holdType )
			return holdType;

		if ( WeaponHoldFallbacks.For( weapon ).Select( x => Find( HoldExtensions.GetValueOrDefault( x ) ) ).FirstOrDefault( x => x is not null ) is { } held )
			return held;

		return NamedExtension( extensions, weaponModel );
	}

	/// <summary>The model's suffix sharing the longest start with a part of the world model's name (w_rif_ak47 holds an AK, w_pist_usp a PISTOL).</summary>
	static string NamedExtension( string[] extensions, Model weaponModel )
	{
		var parts = System.IO.Path.GetFileName( weaponModel?.Name ?? "" ).Split( '.' )[0].Split( '_' );
		static int Shared( string a, string b )
		{
			var length = 0;
			while ( length < a.Length && length < b.Length && char.ToLowerInvariant( a[length] ) == char.ToLowerInvariant( b[length] ) )
				length++;
			return length;
		}

		var best = extensions.MaxBy( x => parts.Max( part => Shared( part, x ) ) );
		return parts.Max( part => Shared( part, best ) ) >= 2 ? best : null;
	}
}
