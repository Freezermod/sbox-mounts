namespace Source1.Tf2;

/// <summary>TF2's healing particles travel from the muzzle (control point 0) to the patient (control point 1).</summary>
sealed class HealingBeam( GameObject owner, bool blue )
{
	GameObject _effect, _target;
	bool _boosted;

	public void Update( Vector3 origin, Rotation direction, GameObject patient, bool boosted = false )
	{
		if ( !_effect.IsValid() || boosted != _boosted )
		{
			Stop();
			_boosted = boosted;
			var name = blue ? "medicgun_beam_blue" : "medicgun_beam_red";
			_effect = MountedEffects.Attach( boosted ? name + "_invun" : name, owner, "tf2" );
			if ( !_effect.IsValid() ) return;

			// The end glow is itself anchored to the patient. Use it as the endpoint for all three trails and the crosses.
			_target = _effect.Children.FirstOrDefault( x => x.Name == name + (boosted ? "_invulnbright" : "_healing") )
				?? new GameObject( _effect, true, "Patient" ) { NetworkMode = NetworkMode.Never };
			foreach ( var path in _effect.GetComponentsInChildren<SourceParticlePathConstraint>() )
			{
				path.Start = _effect;
				path.End = _target;
			}
			foreach ( var path in _effect.GetComponentsInChildren<SourceParticleSequentialPath>() )
				path.SetTarget( new SceneAnchor { Parent = _target } );
		}
		_effect.WorldTransform = new Transform( origin, direction );
		_target.WorldPosition = Npcs.CapturePoint( patient );
	}

	public void Stop()
	{
		if ( _effect.IsValid() ) Component.ITemporaryEffect.DisableLoopingEffects( _effect );
		_effect = _target = null;
	}
}
