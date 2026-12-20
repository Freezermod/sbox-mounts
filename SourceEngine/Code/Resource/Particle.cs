using System;

namespace Source1;

/// <summary>Converts a Source particle system definition to the engine's ordinary particle components.</summary>
internal sealed class SourceParticlePrefabLoader( string sourcePath, Lazy<PcfFile> file, string name ) : ResourceLoader<SourceGameMount>
{
	private PrefabFile prefab;
	private readonly SortedSet<string> unsupported = new( StringComparer.OrdinalIgnoreCase );

	protected override object Load()
	{
		var definition = file.Value.Systems.First( system => system.Name == name );
		unsupported.Clear();
		var builder = new PrefabBuilder().WithName( Path );
		using ( builder.Scope() )
		{
			Game.ActiveScene.Enabled = false;
			Build( definition, null, 0, [], null );
		}

		if ( unsupported.Count > 0 )
			Log.Trace( $"{sourcePath}/{definition.Name}: particle features not imported: {string.Join( ", ", unsupported )}" );

		prefab = builder.Create() ?? throw new InvalidOperationException( $"{Path}: could not create particle prefab." );
		return prefab;
	}

	GameObject Build( PcfFile.Element system, GameObject parent, float delay, HashSet<PcfFile.Element> ancestors, SystemImport parentImport )
	{
		if ( ancestors.Count >= 32 || !ancestors.Add( system ) )
			throw new InvalidDataException( "Cyclic or excessively deep particle children." );

		var root = parent is null ? new GameObject( true, system.Name ) : new GameObject( parent, true, system.Name );
		if ( parent is null ) root.AddComponent<TemporaryEffect>().BecomeOrphan = true;

		var import = new SystemImport( this, system, root, parentImport );
		import.Run( delay );

		// A child placed at its parent's particles, whose particles die on their collision trace, starts where each one lands:
		// a shell coming to rest. The parent's collision spawns a copy of it there.
		var landing = root.Components.Get<ParticleEffect>( true ) is { DieOnCollisionChance.ConstantValue: >= 1 } parentEffect
			&& system.Elements( "operators" ).Any( op => op.Text( "functionName", op.Name ).Equals( "Set child control points from particle positions", StringComparison.OrdinalIgnoreCase ) )
			? parentEffect : null;
		foreach ( var child in system.Elements( "children" ) )
		{
			if ( child.Attributes.GetValueOrDefault( "child" ) is not PcfFile.Element childSystem ) continue;
			var built = Build( childSystem, root, delay + child.Number( "delay" ), ancestors, import );
			if ( landing is null ) continue;
			built.Enabled = false;
			built.AddComponent<TemporaryEffect>();
			landing.CollisionPrefab = [.. landing.CollisionPrefab ?? [], built];
			landing.UsePrefabFeature = true;
		}

		ancestors.Remove( system );
		return root;
	}

	bool TryMaterial( string material, bool rope, out VmtFile source, out VmtParameters parameters, out SourceTexture texture )
	{
		source = null;
		parameters = default;
		texture = null;
		try
		{
			var asset = Host.GetSourceMaterial( material );
			source = asset.Source;
			parameters = new VmtParameters( VmtFile.SelectParameters( source ), material );
			var path = rope ? asset.BeamTexturePath : asset.BaseTexturePath;
			if ( string.IsNullOrWhiteSpace( path ) )
			{
				unsupported.Add( $"{source.ShaderName} material without a base texture: {material}" );
				return false;
			}

			texture = Host.GetSourceTexture( path );
			return true;
		}
		catch ( FileNotFoundException e )
		{
			// Some shipped PCFs keep optional children whose art belongs to another game.
			unsupported.Add( $"missing particle art: {e.FileName}" );
			return false;
		}
	}

	/// <summary>Maps one system's operators. Fallbacks are the Source SDK's unpack defaults.</summary>
	sealed class SystemImport( SourceParticlePrefabLoader loader, PcfFile.Element system, GameObject root, SystemImport parentImport )
	{
		readonly ParticleEffect effect = root.AddComponent<ParticleEffect>();
		readonly SourceParticleVelocity velocity = new();
		readonly List<SourceParticleInitializer> initializers = new();
		readonly Dictionary<(int Point, int Group), SourceParticleWorldRepulsion> repulsionOutputs = new();
		readonly List<SourceParticleAlphaOperator> alphaOperators = new();
		readonly List<PcfFile.Element> radiusOps = new();
		readonly List<PcfFile.Element> spinOps = new();
		PcfFile.Element rotationSpeed;
		bool basicRotation;
		readonly List<PcfFile.Element> yawSpinOps = new();
		readonly List<PcfFile.Element> rotationOscillations = new();
		readonly List<PcfFile.Element> colorFades = new();
		readonly List<Func<float, float?>> radiusGraphs = new();
		readonly List<Func<float, float?>> alphaGraphs = new();
		PcfFile.Element ropePercentageAlpha;
		PcfFile.Element ropePercentageAlpha2;
		readonly List<Func<float, float?>> alpha2Graphs = new();
		readonly record struct TimedField( float End, Func<float, (float Min, float Max)> Evaluate );
		readonly Dictionary<int, TimedField> timedFields = new();
		PcfFile.Element sphere;
		int? modelPoint;
		GameObject emissionPoint;
		SourceParticleSphereWarp sphereWarp;
		SourceParticleRadiusAlpha radiusAlpha;
		PcfFile.Element box;
		PcfFile.Element sequenceLifetime;
		PcfFile.Element boneLock;
		ParticleFloat trailLength;
		int sequenceMin;
		int sequenceMax;
		float alphaMin = 1;
		float alphaMax = 1;
		float emissionStart;
		float emissionDuration;
		bool emissionForever;
		const float LoopDuration = 86400;
		bool spriteCard;

		SortedSet<string> Unsupported => loader.unsupported;

		public void Run( float delay )
		{
			effect.MaxParticles = Math.Clamp( (int)system.Number( "max_particles", 1000 ), 1, 16384 );
			effect.ApplyShape = true;
			// Source stores the sprite's radius; the engine's scale is its full width.
			effect.InitialScale = MathF.Max( 0, system.Number( "radius", 5 ) * 2 );
			effect.ApplyColor = true;
			effect.ApplyAlpha = true;
			effect.Gradient = ColorValue( system, "color", Color.White );
			effect.ApplyRotation = true;
			effect.InitialRoll = system.Number( "rotation" );
			trailLength = system.Number( "trail_length", 0.1f );
			sequenceMin = (int)system.Number( "sequence_number" );
			sequenceMax = sequenceMin;

			ReadEmissionTiming();
			foreach ( var op in Ops( "initializers" ) ) Initializer( op );
			if ( initializers.Count > 0 ) root.AddComponent<SourceParticleInitialization>().Steps = initializers.ToArray();
			ApplyTimedFields();
			foreach ( var op in Ops( "operators" ) ) Operator( op, delay );
			foreach ( var op in Ops( "constraints" ) ) Constraint( op );
			foreach ( var op in Ops( "forces" ) )
			{
				if ( Name( op ).Equals( "random force", StringComparison.OrdinalIgnoreCase ) )
				{
					CheckStrengthFade( op );
					root.AddComponent<SourceParticleRandomForce>().Acceleration = VectorRange( Vector( op, "min force" ), Vector( op, "max force" ) );
				}
				else if ( Name( op ).ToLowerInvariant() is "pull towards control point" or "twist around axis" )
				{
					if ( !ControlPointZero( op, "control point number" ) ) continue;
					var force = root.AddComponent<SourceParticleRadialForce>();
					force.Twist = Name( op ).Equals( "twist around axis", StringComparison.OrdinalIgnoreCase );
					force.Amount = op.Number( "amount of force" );
					// The particle format evaluates distance powers in quarter steps.
					force.Falloff = (int)(op.Number( "falloff power", 2 ) * 4) * 0.25f;
					force.Axis = Vector( op, "twist axis", Vector3.Up );
					force.LocalAxis = op.Boolean( "object local space axis 0/1" );
					force.FadeIn = new( op.Number( "operator start fadein" ), op.Number( "operator end fadein" ) );
					force.FadeOut = new( op.Number( "operator start fadeout" ), op.Number( "operator end fadeout" ) );
					force.Period = op.Number( "operator fade oscillate" );
				}
				else Skip( op );
			}
			// Respawn's particles (Titanfall 2) without a decaying operator never die of age, as in Source; its lights and
			// cores ride their projectile for its whole flight. Other mounts keep their imported lifetimes.
			if ( loader.Host?.Ident == "r2" && !Ops( "operators" ).Any( op => Name( op ).Contains( "decay", StringComparison.OrdinalIgnoreCase )
				|| Name( op ).StartsWith( "cull", StringComparison.OrdinalIgnoreCase ) ) )
				effect.Lifetime = 3600;

			effect.Alpha = new ParticleFloat( alphaMin, alphaMax );
			// Respawn's alpha graphs write across the whole lifetime after the fade operators.
			if ( alphaGraphs.Count > 0 )
			{
				effect.ApplyAlpha = true;
				effect.Alpha = new ParticleFloat
				{
					Type = ParticleFloat.ValueType.CurveRange,
					Evaluation = ParticleFloat.EvaluationType.Life,
					CurveA = SourceParticleMath.Timeline( alphaGraphs, alphaMin ),
					CurveB = SourceParticleMath.Timeline( alphaGraphs, alphaMax )
				};
			}
			else if ( alphaOperators.Count > 0 || radiusAlpha is not null )
			{
				var alpha = root.AddComponent<SourceParticleAlpha>();
				alpha.Operators = alphaOperators.ToArray();
				alpha.RadiusAlpha = radiusAlpha;
				effect.ApplyAlpha = false;
			}
			ApplyRadius();
			ApplyRotation();
			ApplyVelocity();

			foreach ( var op in Ops( "emitters" ) ) Emitter( op, delay );
			foreach ( var op in Ops( "renderers" ) ) Renderer( op );
			ApplyColor();
			if ( boneLock is not null ) ApplyBoneLock( boneLock );
		}

		/// <summary>
		/// A group's operators that run while the system plays: later PCFs (Titanfall 2's) can mute an operator, or keep it
		/// for the end cap (operator end cap state 1), which starts as the system is stopped.
		/// </summary>
		IEnumerable<PcfFile.Element> Ops( string group ) => system.Elements( group ).Where( op => !op.Boolean( "mute" ) && op.Number( "operator end cap state", -1 ) != 1 );

		// Constant points relative to the effect origin can be resolved while building the prefab.
		static readonly (string Name, Vector3 Default)[] PointSlots = [
			("First", Vector3.Forward * 128), ("Second", Vector3.Left * 128),
			("Third", Vector3.Backward * 128), ("Fourth", Vector3.Right * 128)
		];

		bool TryLocalPoint( int index, out Vector3 point )
		{
			point = Vector3.Zero;
			if ( index == 0 ) return true;
			foreach ( var op in Ops( "operators" ).Reverse() )
			{
				if ( !Name( op ).Equals( "Set Control Point Positions", StringComparison.OrdinalIgnoreCase ) ) continue;
				for ( int i = PointSlots.Length - 1; i >= 0; --i )
				{
					var (name, fallback) = PointSlots[i];
					if ( op.Number( $"{name} Control Point Number", i + 1 ) != index ) continue;
					if ( op.Boolean( "Set positions in world space" ) || op.Number( "Control Point to offset positions from" ) != 0 ) return false;
					point = Vector( op, $"{name} Control Point Location", fallback );
					return true;
				}
			}
			return parentImport is not null && parentImport.TryLocalPoint( index, out point );
		}

		void ApplyBoneLock( PcfFile.Element op )
		{
			if ( modelPoint is null ) { Skip( op, "requires model particles" ); return; }
			var end = op.Number( "lifetime fade end" );
			if ( end <= 0 ) { effect.LocalSpace = 1; return; }

			// Sequence-based lifetimes are known after the sprite sheet is loaded. Convert seconds to normalized age.
			var life = effect.Lifetime;
			if ( !life.IsConstant && !(life.Type == ParticleFloat.ValueType.Range && life.ConstantA == life.ConstantB) )
			{
				Skip( op, "fade in seconds with variable particle lifetimes" );
				return;
			}
			var duration = life.ConstantA;
			var start = op.Number( "lifetime fade start" );
			if ( duration <= 0 || MathF.Min( start, end ) >= duration ) { effect.LocalSpace = 1; return; }
			if ( start >= end )
			{
				effect.LocalSpace = new ParticleFloat { Type = ParticleFloat.ValueType.Curve, Evaluation = ParticleFloat.EvaluationType.Life,
					CurveA = new Curve( new Curve.Frame( 0, 1 ) { Mode = Curve.HandleMode.Stepped }, new Curve.Frame( end / duration, 0 ) ) };
				return;
			}
			float Weight( float time ) => ((end - time) / (end - start)).Clamp( 0, 1 );
			var first = MathF.Max( 0, start );
			var last = MathF.Min( duration, end );
			effect.LocalSpace = LifeCurve( (0, Weight( 0 )), (first / duration, Weight( first )), (last / duration, Weight( last )), (1, Weight( duration )) );
		}

		static string Name( PcfFile.Element op ) => op.FunctionName;

		void Skip( PcfFile.Element op, string detail = null )
		{
			Unsupported.Add( detail is null ? Name( op ) : $"{Name( op )} ({detail})" );
		}

		bool ControlPointZero( PcfFile.Element op, string key )
		{
			if ( op.Number( key ) == 0 ) return true;
			Skip( op, "control point other than 0" );
			return false;
		}

		void CheckStrengthFade( PcfFile.Element op )
		{
			if ( op.Number( "operator start fadein" ) != 0 || op.Number( "operator end fadein" ) != 0
				|| op.Number( "operator start fadeout" ) != 0 || op.Number( "operator end fadeout" ) != 0 )
				Skip( op, "operator strength fade" );
		}

		void Initializer( PcfFile.Element op )
		{
			var name = Name( op ).ToLowerInvariant();
			if ( name is not ("color random" or "pre-age noise" or "lifetime pre-age noise") ) CheckStrengthFade( op );
			switch ( name )
			{
				case "pre-age noise":
				case "lifetime pre-age noise":
					var age = root.AddComponent<SourceParticleAgeNoise>();
					age.Range = new( op.Number( "start age minimum" ), op.Number( "start age maximum", 1 ) );
					age.TimeScale = op.Number( "time noise coordinate scale", 1 );
					age.TimeOffset = op.Number( "time coordinate offset" );
					age.PositionScale = op.Number( "spatial noise coordinate scale", 1 );
					age.PositionOffset = Vector( op, "spatial coordinate offset" );
					age.Absolute = op.Boolean( "absolute value" );
					age.Invert = op.Boolean( "invert absolute value" );
					break;
				case "lifetime random":
					timedFields.Remove( LifetimeField );
					effect.Lifetime = Range( op, "lifetime_min", "lifetime_max", 0, "lifetime_random_exponent" );
					break;
				case "trail length random":
					trailLength = Range( op, "length_min", "length_max", 0.1f, "length_random_exponent" );
					break;
				case "radius random":
					timedFields.Remove( RadiusField );
					effect.InitialScale = Range( op, "radius_min", "radius_max", 1, "radius_random_exponent", 2 );
					break;
				case "alpha random":
					timedFields.Remove( AlphaField );
					alphaMin = op.Number( "alpha_min", 255 ) / 255;
					alphaMax = op.Number( "alpha_max", 255 ) / 255;
					break;
				case "color random":
					if ( op.Number( "tint_perc" ) != 0 ) Skip( op, "world lighting tint" );
					// It writes the tint; alpha is Source's separate attribute, which keeps the system color's.
					var systemAlpha = ColorValue( system, "color", Color.White ).a;
					effect.Gradient = new ParticleGradient
					{
						Type = ParticleGradient.ValueType.Range,
						Evaluation = ParticleGradient.EvaluationType.Particle,
						ConstantA = ColorValue( op, "color1", Color.White ).WithAlpha( systemAlpha ),
						ConstantB = ColorValue( op, "color2", Color.White ).WithAlpha( systemAlpha )
					};
					break;
				case "rotation random":
					timedFields.Remove( RollField );
					effect.InitialRoll = RandomAngle( op, "rotation" );
					break;
				case "rotation speed random":
					rotationSpeed = op;
					break;
				case "rotation yaw random":
					effect.InitialYaw = RandomAngle( op, "yaw" );
					effect.Yaw = 0;
					break;
				case "rotation yaw flip random":
					effect.Yaw = Flip( op.Number( "Flip Percentage", 0.5f ) );
					break;
				case "sequence random":
					sequenceMin = (int)op.Number( "sequence_min" );
					sequenceMax = (int)op.Number( "sequence_max" );
					break;
				case "lifetime from sequence":
					sequenceLifetime = op;
					break;
				case "velocity repulse from world":
					AddWorldRepulsion( op );
					break;
				case "velocity noise":
					if ( ControlPointZero( op, "Control Point Number" ) ) velocity.AddNoise( op );
					break;
				case "velocity random":
					if ( ControlPointZero( op, "control_point_number" ) ) velocity.AddRandom( op );
					break;
				case "position on model random":
					modelPoint = (int)op.Number( "control_point_number" );
					if ( op.Number( "hitbox scale", 1 ) != 1 || Vector( op, "direction bias" ) != Vector3.Zero )
						Skip( op, "hitbox scale or direction bias" );
					break;
				case "position within sphere random":
					sphere = op;
					velocity.AddSphere( op );
					if ( op.Number( "create in model" ) != 0
						|| op.Boolean( "randomly distribute to highest supplied Control Point" ) || op.Number( "scale cp (distance/speed/local speed)", -1 ) >= 0 )
						Skip( op, "control point or model constraints" );
					break;
				case "position within box random":
					if ( ControlPointZero( op, "control point number" ) ) box = op;
					break;
				case "move particles between 2 control points":
					var speed = op.Number( "minimum speed", 1 );
					var maxSpeed = op.Number( "maximum speed", 1 );
					if ( op.Number( "end control point", 1 ) != 1 || op.Boolean( "bias lifetime by trail length" )
						|| speed <= 0 || maxSpeed < speed || (speed != maxSpeed && !EmitsSingleParticle()) || op.Number( "end spread" ) != 0
						|| box is not null || sphere?.Number( "distance_max" ) > 0 )
					{
						Skip( op );
						break;
					}
					var travel = root.AddComponent<SourceParticleTravel>();
					travel.Speed = speed;
					travel.MaxSpeed = maxSpeed;
					travel.StartOffset = op.Number( "start offset" );
					travel.EndOffset = op.Number( "end offset" );
					break;
				case "position from parent particles":
					var parent = AddInitializer<SourceParticleParentPosition>();
					parent.Source = parentImport?.effect;
					parent.RandomParent = op.Boolean( "Random Parent Particle Distribution" );
					parent.Increment = (int)op.Number( "Particle Increment Amount", 1 );
					parent.VelocityScale = op.Number( "Inherited Velocity Scale" );
					break;
				case "position along path random":
				case "position along path sequential":
					var endPoint = (int)op.Number( "end control point number" );
					var localEnd = TryLocalPoint( endPoint, out var end );
					if ( !TryLocalPoint( (int)op.Number( "start control point number" ), out var start )
						|| (!localEnd && endPoint != 1)
						|| op.Boolean( "Use sequential CP pairs between start and end point" )
						|| op.Boolean( "randomly select sequential CP pairs between start and end points" ) || op.Boolean( "Save Offset" ) )
					{
						Skip( op );
						break;
					}
					var path = AddInitializer<SourceParticleSequentialPath>();
					path.Start = start;
					path.End = end;
					path.UseTarget = !localEnd;
					path.RandomOrder = name == "position along path random";
					path.Bulge = op.Number( "bulge" );
					path.BulgeControl = (int)op.Number( "bulge control 0=random 1=orientation of start pnt 2=orientation of end point" );
					path.Midpoint = op.Number( "mid point position", 0.5f );
					path.Count = op.Number( "particles to map from start to end", 100 );
					path.Loop = op.Boolean( "restart behavior (0 = bounce, 1 = loop )", true );
					path.Spread = op.Number( "maximum distance" );
					break;
				case "position modify warp random":
					var warp = Vector( op, "warp min", Vector3.One );
					if ( sphere is null || sphere.Number( "distance_max" ) <= 0 || op.Number( "control point number" ) != 0
						|| op.Number( "warp transition time (treats min/max as start/end sizes)" ) != 0 || warp != Vector( op, "warp max", Vector3.One ) )
					{
						Skip( op );
						break;
					}
					sphereWarp ??= AddInitializer<SourceParticleSphereWarp>();
					sphereWarp.AxisScale *= warp;
					break;
				case "position modify offset random":
					if ( ControlPointZero( op, "control_point_number" ) ) PositionOffset( op );
					break;
				case "remap initial distance to control point to scalar":
					if ( (int)op.Number( "output field", RadiusField ) != RadiusField || op.Number( "control point" ) != 0 || op.Boolean( "ensure line of sight" ) )
					{
						Skip( op, "requires radius output at the effect origin without a visibility trace" );
						break;
					}
					var size = AddInitializer<SourceParticleDistanceSize>();
					size.Distance = new( op.Number( "distance minimum" ), op.Number( "distance maximum", 128 ) );
					size.Radius = new( op.Number( "output minimum" ), op.Number( "output maximum", 1 ) );
					size.ScaleInitial = op.Boolean( "output is scalar of initial random range" );
					size.OnlyInRange = op.Boolean( "only active within specified distance" );
					break;
				case "remap noise to scalar":
					// Approximation: coherent noise becomes a uniform random value in its output range.
					var noiseField = (int)op.Number( "output field", RadiusField );
					if ( IsScalarField( noiseField ) ) SetField( noiseField, op.Number( "output minimum" ), op.Number( "output maximum", 1 ) );
					else Skip( op, $"output field {noiseField}" );
					break;
				case "remap initial scalar":
					if ( (int)op.Number( "input field", 8 ) == RadiusField && (int)op.Number( "output field", RadiusField ) == AlphaField
						&& (op.Number( "emitter lifetime start time (seconds)", -1 ) == -1 || op.Number( "emitter lifetime end time (seconds)", -1 ) == -1)
						&& Ops( "initializers" ).Last() == op )
					{
						// A final remap can read StartScale throughout the fade, without storing a second alpha per particle.
						radiusAlpha = AddInitializer<SourceParticleRadiusAlpha>();
						radiusAlpha.Radius = new( op.Number( "input minimum" ), op.Number( "input maximum", 1 ) );
						radiusAlpha.Output = new( op.Number( "output minimum" ).Clamp( 0, 1 ), op.Number( "output maximum", 1 ).Clamp( 0, 1 ) );
						radiusAlpha.ScaleInitial = op.Boolean( "output is scalar of initial random range" );
						radiusAlpha.OnlyInRange = op.Boolean( "only active within specified input range" );
					}
					else RemapCreationTime( op );
					break;
				default:
					Skip( op );
					break;
			}
		}

		const int LifetimeField = 1;
		const int RadiusField = 3;
		const int TrailLengthField = 10;
		const int RollField = 4;
		const int AlphaField = 7;
		/// <summary>Source's PARTICLE_ATTRIBUTE_ALPHA2, the alternate alpha.</summary>
		const int AlternateAlphaField = 16;

		static bool IsScalarField( int field ) => field is LifetimeField or RadiusField or RollField or AlphaField;

		// A one-particle burst can share its sampled travel speed with the effect's lifetime.
		bool EmitsSingleParticle() => Ops( "emitters" ).ToArray() is [var burst]
			&& Name( burst ) == "emit_instantaneously" && burst.Number( "num_to_emit", 100 ) == 1
			&& burst.Number( "emission count scale control point", -1 ) < 0;

		void ReadEmissionTiming()
		{
			var emitter = Ops( "emitters" ).FirstOrDefault( op => Name( op ) is "emit_continuously" or "emit_instantaneously" or "emit over distance" or "emit noise" );
			if ( emitter is null ) return;
			if ( Name( emitter ) == "emit over distance" )
			{
				emissionStart = emitter.Number( "emission start time" );
				emissionForever = true;
				return;
			}
			emissionStart = emitter.Number( "emission_start_time" );
			if ( Name( emitter ) == "emit_instantaneously" ) return;
			emissionDuration = emitter.Number( "emission_duration" );
			emissionForever = emissionDuration <= 0;
		}

		(float Min, float Max) CurrentField( int field )
		{
			static (float, float) Bounds( ParticleFloat value, float scale ) => value.Type switch
			{
				ParticleFloat.ValueType.Constant => (value.ConstantValue * scale, value.ConstantValue * scale),
				ParticleFloat.ValueType.Range => (value.ConstantA * scale, value.ConstantB * scale),
				_ => (value.Evaluate( 0, 0 ) * scale, value.Evaluate( 1, 1 ) * scale)
			};

			return field switch
			{
				LifetimeField => Bounds( effect.Lifetime, 1 ),
				RadiusField => Bounds( effect.InitialScale, 0.5f ),
				RollField => Bounds( effect.InitialRoll, 1 ),
				_ => (alphaMin, alphaMax)
			};
		}

		/// <summary>Sets a scalar initial value in Source units: seconds, radius, degrees or 0-1 alpha.</summary>
		void SetField( int field, float min, float max )
		{
			timedFields.Remove( field );
			switch ( field )
			{
				case LifetimeField:
					effect.Lifetime = new ParticleFloat( min, max );
					break;
				case RadiusField:
					effect.InitialScale = new ParticleFloat( min * 2, max * 2 );
					break;
				case RollField:
					effect.InitialRoll = new ParticleFloat( min, max );
					break;
				case AlphaField:
					alphaMin = Math.Clamp( min, 0, 1 );
					alphaMax = Math.Clamp( max, 0, 1 );
					break;
			}
		}

		/// <summary>C_INIT_RemapScalar from the particle's creation time, which is the system's age at emission.</summary>
		void RemapCreationTime( PcfFile.Element op )
		{
			var field = (int)op.Number( "output field", RadiusField );
			if ( (int)op.Number( "input field", 8 ) != 8 || !IsScalarField( field ) )
			{
				Skip( op, "input other than creation time, or unsupported output field" );
				return;
			}

			var start = op.Number( "emitter lifetime start time (seconds)", -1 );
			var end = op.Number( "emitter lifetime end time (seconds)", -1 );
			var inputMin = op.Number( "input minimum" );
			var inputMax = op.Number( "input maximum", 1 );
			var outputMin = op.Number( "output minimum" );
			var outputMax = op.Number( "output maximum", 1 );
			if ( field == AlphaField )
			{
				outputMin = Math.Clamp( outputMin, 0, 1 );
				outputMax = Math.Clamp( outputMax, 0, 1 );
			}
			else if ( field == RollField )
			{
				outputMin = outputMin.RadianToDegree();
				outputMax = outputMax.RadianToDegree();
			}

			var scale = op.Boolean( "output is scalar of initial random range" );
			var activeRange = op.Boolean( "only active within specified input range" );
			var current = CurrentField( field );
			var earlier = timedFields.GetValueOrDefault( field );
			var lastChange = MathF.Max( end, MathF.Max( inputMin, inputMax ) );
			timedFields[field] = new TimedField( MathF.Max( earlier.End, lastChange ), time =>
			{
				var value = earlier.Evaluate?.Invoke( time ) ?? current;
				if ( start != -1 && end != -1 && (time < start || time >= end) ) return value;
				if ( activeRange && (time < inputMin || time > inputMax) ) return value;
				var output = SourceParticleMath.RemapClamped( time, inputMin, inputMax, outputMin, outputMax );
				return scale ? (value.Min * output, value.Max * output) : (output, output);
			} );
		}

		/// <summary>
		/// Radius and roll follow the emitter's progress, as Source's creation time does. Lifetime and alpha are
		/// evaluated per particle in the engine, so they take the range of values over the emission.
		/// </summary>
		void ApplyTimedFields()
		{
			foreach ( var (field, remap) in timedFields.ToList() )
			{
				// Keep the authored time window even when the emitter runs indefinitely.
				var value = remap.Evaluate;
				var duration = emissionForever ? Math.Clamp( remap.End - emissionStart, 0, LoopDuration ) : emissionDuration;
				if ( duration <= 0 || (emissionForever && field is not (RadiusField or RollField)) )
				{
					var settled = value( emissionStart + duration );
					SetField( field, settled.Min, settled.Max );
					continue;
				}

				float Time( float progress ) => emissionStart + progress * duration;
				if ( field is RadiusField or RollField )
				{
					var scale = field == RadiusField ? 2 : 1;
					var window = emissionForever ? duration / LoopDuration : 1;
					var curve = new ParticleFloat
					{
						Type = ParticleFloat.ValueType.CurveRange,
						Evaluation = ParticleFloat.EvaluationType.Life,
						CurveA = SourceParticleMath.Sample( u => value( Time( u ) ).Min * scale, window ),
						CurveB = SourceParticleMath.Sample( u => value( Time( u ) ).Max * scale, window )
					};
					if ( field == RadiusField ) effect.InitialScale = curve;
					else effect.InitialRoll = curve;
					continue;
				}

				var samples = Enumerable.Range( 0, SourceParticleMath.Samples + 1 ).Select( i => value( Time( i / (float)SourceParticleMath.Samples ) ) ).ToList();
				SetField( field, samples.Min( s => s.Min ), samples.Max( s => s.Max ) );
			}
			timedFields.Clear();
		}

		void Operator( PcfFile.Element op, float delay )
		{
			var name = Name( op ).ToLowerInvariant();
			if ( name is not ("rotation spin roll" or "distance to control points scale" or "remap distance to control point to scalar")
				&& (name != "oscillate scalar" || (int)op.Number( "oscillation field", 7 ) != 7) ) CheckStrengthFade( op );
			switch ( name )
			{
				case "movement basic":
					effect.Force = true;
					effect.ForceDirection = Vector( op, "gravity" );
					effect.ForceSpace = ParticleEffect.SimulationSpace.World;
					effect.Damping = SourceParticleMath.DragToDamping( op.Number( "drag" ) );
					break;
				case "cull random":
					var cull = root.AddComponent<SourceParticleRandomCull>();
					cull.AgeRange = new( op.Number( "Cull Start Time" ), op.Number( "Cull End Time", 1 ) );
					cull.Chance = op.Number( "Cull Percentage", 0.5f );
					cull.Exponent = op.Number( "Cull Time Exponent", 1 );
					break;
				case "cull when crossing plane":
					if ( !ControlPointZero( op, "Control Point for point on plane" ) ) break;
					var plane = root.AddComponent<SourceParticlePlaneCull>();
					plane.Normal = Vector( op, "Plane Normal", Vector3.Up );
					plane.Offset = op.Number( "Cull plane offset" );
					break;
				case "lifespan decay":
					break;
				case "alpha fade in random":
				case "alpha fade out random":
				case "alpha fade and decay":
					AddAlphaFade( op );
					break;
				case "radius scale":
					radiusOps.Add( op );
					break;
				case "rotation basic":
					basicRotation = true;
					break;
				case "rotation spin roll":
					var fadeIn = new Vector2( op.Number( "operator start fadein" ), op.Number( "operator end fadein" ) );
					var fadeOut = new Vector2( op.Number( "operator start fadeout" ), op.Number( "operator end fadeout" ) );
					if ( fadeIn == Vector2.Zero && fadeOut == Vector2.Zero ) spinOps.Add( op );
					else
					{
						var spin = root.AddComponent<SourceParticleSpin>();
						spin.FadeIn = fadeIn;
						spin.FadeOut = fadeOut;
						spin.Period = op.Number( "operator fade oscillate" );
						spin.Rate = op.Number( "spin_rate_degrees" );
						spin.Minimum = op.Number( "spin_rate_min" );
						spin.StopTime = op.Number( "spin_stop_time" );
					}
					break;
				case "rotation spin yaw":
					yawSpinOps.Add( op );
					break;
				case "oscillate scalar":
					if ( (int)op.Number( "oscillation field", 7 ) == 7 )
						AddAlphaOscillation( op );
					else if ( (int)op.Number( "oscillation field", 7 ) == 4 && op.Boolean( "proportional 0/1", true ) && op.Boolean( "start/end proportional", true ) )
						rotationOscillations.Add( op );
					else
						Skip( op, "field other than rotation, or absolute time" );
					break;
				case "oscillate vector":
					if ( (int)op.Number( "oscillation field" ) != 0 || !op.Boolean( "proportional 0/1", true ) || !op.Boolean( "start/end proportional", true ) || !effect.Force )
					{
						Skip( op, "requires position after basic movement and proportional time" );
						break;
					}
					var oscillation = root.AddComponent<SourceParticlePositionOscillation>();
					oscillation.Rate = VectorRange( Vector( op, "oscillation rate min" ), Vector( op, "oscillation rate max" ) );
					oscillation.Frequency = VectorRange( Vector( op, "oscillation frequency min", Vector3.One ), Vector( op, "oscillation frequency max", Vector3.One ) );
					oscillation.Start = new( op.Number( "start time min" ), op.Number( "start time max" ) );
					oscillation.End = new( op.Number( "end time min", 1 ), op.Number( "end time max", 1 ) );
					oscillation.Multiplier = op.Number( "oscillation multiplier", 2 );
					oscillation.Phase = op.Number( "oscillation start phase", 0.5f );
					break;
				case "lerp initial scalar":
					if ( (int)op.Number( "output field" ) == TrailLengthField
						&& trailLength.Type is ParticleFloat.ValueType.Constant or ParticleFloat.ValueType.Range )
						LerpTrailLength( op );
					else
						Skip( op );
					break;
				case "color fade":
					if ( op.Number( "fade_start_time" ) < op.Number( "fade_end_time", 1 ) ) colorFades.Add( op );
					break;
				case "graph scalar":
					GraphScalar( op );
					break;
				case "set control point positions":
					if ( op.Boolean( "Set positions in world space" ) || op.Number( "Control Point to offset positions from" ) != 0 ) Skip( op );
					break;
				case "set control points from particle positions":
					// Feeds the rope's percentage remap below, control point 1 being its oldest particle.
					if ( (int)op.Number( "First control point to set", 1 ) != 1 ) Skip( op, "control point other than 1" );
					break;
				case "remap percentage between two control points to scalar":
					var percentField = (int)op.Number( "output field", RadiusField );
					if ( percentField is (AlphaField or AlternateAlphaField) && (int)op.Number( "starting control point" ) == 0
						&& (int)op.Number( "ending control point", 1 ) == 1 && Ops( "renderers" ).Any( r => Name( r ) == "render_rope" ) )
					{
						if ( percentField == AlphaField ) ropePercentageAlpha = op;
						else ropePercentageAlpha2 = op;
					}
					else
						Skip( op, "not alpha along a rope" );
					break;
				case "lerp endcap scalar":
					// Only runs in the end cap; a stopped effect here stops emitting and lets its particles finish.
					break;
				case "movement lock to control point":
					// With a second, rigidly locked point, emission and simulation have independent frames.
					// The caller binds the simulation frame when it supplies that second attachment.
					if ( op.Number( "control_point_number" ) == 1 && op.Boolean( "lock rotation" )
						&& op.Number( "start_fadeout_min", 1 ) >= 1 && op.Number( "distance fade range" ) == 0 )
					{
						emissionPoint ??= new GameObject( root, true, "Emission point" );
						break;
					}
					if ( !ControlPointZero( op, "control_point_number" ) ) break;
					var fadeStart = op.Number( "start_fadeout_min", 1 );
					var fadeEnd = op.Number( "end_fadeout_max", 1 );
					// Respawn's distance fade range lets go as the particle gets that far from the control point; at its launch
					// speed that's a share of its life.
					var speed = sphere is null ? 0 : ((Vector( sphere, "speed_in_local_coordinate_system_min" ) + Vector( sphere, "speed_in_local_coordinate_system_max" )) * 0.5f).Length
						+ (sphere.Number( "speed_min" ) + sphere.Number( "speed_max" )) * 0.5f;
					if ( op.Number( "distance fade range" ) is > 0 and var range && speed > 0 )
						(fadeStart, fadeEnd) = (0, Math.Min( fadeEnd, range / speed / MathF.Max( 0.01f, effect.Lifetime.Evaluate( 0.5f, 0.5f ) ) ));
					effect.LocalSpace = fadeStart >= 1 ? 1 : LifeCurve( (0, 1), (fadeStart, 1), (fadeEnd, 0) );
					break;
				case "lock to bone":
				case "movement lock to bone":
					boneLock = op;
					break;
				case "remap scalar" when op.Number( "input field" ) == 8 && op.Number( "output field" ) == AlphaField:
					// A delayed child starts its own clock when it begins emitting.
					var creation = AlphaOperator<SourceParticleCreationAlpha>();
					creation.Input = new( delay + op.Number( "input minimum" ), delay + op.Number( "input maximum", 1 ) );
					creation.Output = new( op.Number( "output minimum" ).Clamp( 0, 1 ), op.Number( "output maximum", 1 ).Clamp( 0, 1 ) );
					break;
				case "distance to control points scale":
				case "remap distance to control point to scalar":
					var point = (int)op.Number( "control point" );
					if ( (int)op.Number( "output field", RadiusField ) != AlphaField || op.Boolean( "ensure line of sight" ) || (point != 0 && point != modelPoint) )
					{
						Skip( op, "requires alpha output and a bound point without a visibility trace" );
						break;
					}
					var distance = AlphaOperator<SourceParticleAlphaDistance>();
					distance.ModelOrigin = point != 0;
					distance.Distance = new( op.Number( "distance minimum" ), op.Number( "distance maximum", 128 ) );
					distance.Output = new( op.Number( "output minimum" ).Clamp( 0, 1 ), op.Number( "output maximum", 1 ).Clamp( 0, 1 ) );
					distance.ScaleInitial = op.Boolean( "output is scalar of initial random range" );
					distance.ScaleCurrent = op.Boolean( "output is scalar of current value" );
					distance.OnlyInRange = op.Boolean( "only active within specified distance" );
					distance.FadeIn = new( op.Number( "operator start fadein" ), op.Number( "operator end fadein" ) );
					distance.FadeOut = new( op.Number( "operator start fadeout" ), op.Number( "operator end fadeout" ) );
					distance.Period = op.Number( "operator fade oscillate" );
					break;
				default:
					Skip( op );
					break;
			}
		}

		void LerpTrailLength( PcfFile.Element op )
		{
			var start = op.Number( "start time" );
			var end = op.Number( "end time", 1 );
			var target = op.Number( "value to lerp to" );
			var min = trailLength.ConstantA;
			var max = trailLength.IsConstant ? min : trailLength.ConstantB;
			trailLength = new ParticleFloat
			{
				Type = ParticleFloat.ValueType.CurveRange,
				Evaluation = ParticleFloat.EvaluationType.Life,
				CurveA = LifeCurve( (0, min), (start, min), (end, target) ).CurveA,
				CurveB = LifeCurve( (0, max), (start, max), (end, target) ).CurveA
			};
		}

		void Constraint( PcfFile.Element op )
		{
			CheckStrengthFade( op );
			if ( Name( op ).Equals( "Constrain distance to path between two control points", StringComparison.OrdinalIgnoreCase ) )
			{
				var path = root.AddComponent<SourceParticlePathConstraint>();
				path.Continuous = (emissionForever || emissionDuration > 0) && system.Number( "initial_particles" ) == 0;
				path.EmitFromEnd = sphere?.Number( "control_point_number" ) == 1 && op.Number( "end control point number" ) == 1;
				path.TravelTime = op.Number( "travel time", 10 );
				path.Midpoint = op.Number( "mid point position", 0.5f );
				path.Bulge = op.Number( "random bulge" );
				path.BulgeControl = (int)op.Number( "bulge control 0=random 1=orientation of start pnt 2=orientation of end point" );
				path.Minimum = op.Number( "minimum distance" );
				var first = op.Number( "maximum distance", 100 );
				var middle = op.Number( "maximum distance middle", -1 );
				var end = op.Number( "maximum distance end", -1 );
				if ( middle < 0 ) middle = first;
				path.Radii = new( first, middle, end < 0 ? middle : end );
				return;
			}
			if ( Name( op ).Equals( "Prevent passing through a plane", StringComparison.OrdinalIgnoreCase ) )
			{
				if ( !ControlPointZero( op, "control point number" ) ) return;
				var plane = root.AddComponent<SourceParticlePlaneConstraint>();
				plane.Point = Vector( op, "plane point" );
				plane.Normal = Vector( op, "plane normal", Vector3.Up );
				plane.GlobalPoint = op.Boolean( "global origin" );
				plane.GlobalNormal = op.Boolean( "global normal" );
				if ( system.Elements( "renderers" ).Any( r => Name( r ) == "render_sprite_trail" ) ) plane.RadiusScale = 1;
				return;
			}
			if ( !Name( op ).Equals( "Collision via traces", StringComparison.OrdinalIgnoreCase ) )
			{
				Skip( op );
				return;
			}

			// Approximation: the engine traces one radius for every particle and has its own slide model.
			effect.Collision = true;
			effect.Bounce = op.Number( "amount of bounce" );
			effect.Friction = 1 - Math.Clamp( op.Number( "amount of slide" ), 0, 1 );
			effect.CollisionRadius = MathF.Max( 0.01f, op.Number( "radius scale", 1 ) * system.Number( "radius", 5 ) );
			if ( op.Boolean( "kill particle on collision" ) ) effect.DieOnCollisionChance = 1;
			// The DEBRIS group (shells, chunks) and brush-only traces hit the world, not characters or other debris.
			if ( op.Boolean( "brush only" ) || op.Text( "collision group" ).Equals( "DEBRIS", StringComparison.OrdinalIgnoreCase ) )
			{
				effect.CollisionIgnore = new TagSet();
				foreach ( var tag in new[] { "trigger", "player", "playercontroller", "npc", "debris", "ragdoll", "weapon" } ) effect.CollisionIgnore.Add( tag );
			}
		}

		/// <summary>
		/// Respawn's C_OP_GraphScalar: the graph's (time, value) points, remapped to the output range, over each particle's life.
		/// </summary>
		void GraphScalar( PcfFile.Element op )
		{
			var field = (int)op.Number( "output field", RadiusField );
			var points = op.Attributes.GetValueOrDefault( "graph" ) is object[] values ? values.OfType<float[]>().Where( v => v.Length == 2 ).OrderBy( v => v[0] ).ToArray() : [];
			var rope = Ops( "renderers" ).Any( r => Name( r ) == "render_rope" );
			var alternate = field == AlternateAlphaField && rope && (int)op.Number( "output op" ) is 1 or 3;
			if ( !alternate && ((int)op.Number( "output op" ) != 1 || field is not (RadiusField or AlphaField))
				|| !op.Boolean( "graph time is in lifespans", true ) || points.Length == 0 )
			{
				Skip( op, $"output op {op.Number( "output op" )} on field {field}, or time in seconds" );
				return;
			}
			var min = op.Number( "output minimum" );
			var max = op.Number( "output maximum", 1 );
			float? Value( float life )
			{
				var after = Array.FindIndex( points, p => p[0] >= life );
				var graph = after switch
				{
					< 0 => points[^1][1],
					0 => points[0][1],
					_ => float.Lerp( points[after - 1][1], points[after][1], (life - points[after - 1][0]) / MathF.Max( points[after][0] - points[after - 1][0], 0.0001f ) )
				};
				return float.Lerp( min, max, graph );
			}
			(alternate ? alpha2Graphs : field == RadiusField ? radiusGraphs : alphaGraphs).Add( Value );
		}

		void PositionOffset( PcfFile.Element op )
		{
			var offset = AddInitializer<SourceParticlePositionOffset>();
			offset.LocalSpace = op.Boolean( "offset in local space 0/1" );
			offset.ScaleWithSize = op.Boolean( "offset proportional to radius 0/1" );
			// Source scales by radius; the engine's initial size is the full width.
			offset.Offset = VectorRange( Vector( op, "offset min" ), Vector( op, "offset max" ), offset.ScaleWithSize ? 0.5f : 1 );
		}

		T AddInitializer<T>() where T : SourceParticleInitializer, new()
		{
			var step = root.AddComponent<T>();
			initializers.Add( step );
			return step;
		}

		T AlphaOperator<T>() where T : SourceParticleAlphaOperator, new()
		{
			var controller = root.AddComponent<T>();
			alphaOperators.Add( controller );
			effect.ApplyAlpha = false;
			return controller;
		}

		void AddAlphaFade( PcfFile.Element op )
		{
			if ( Name( op ).Equals( "Alpha Fade and Decay", StringComparison.OrdinalIgnoreCase ) )
			{
				var a = op.Number( "start_fade_in_time" );
				var b = MathF.Max( a, op.Number( "end_fade_in_time", 0.5f ) );
				var c = op.Number( "start_fade_out_time", 0.5f );
				var d = MathF.Max( c, op.Number( "end_fade_out_time", 1 ) );
				if ( a > c ) (a, c) = (c, a);
				if ( b > d ) (b, d) = (d, b);
				SetWindow( false, a, b - a, op.Number( "start_alpha", 1 ) );
				SetWindow( true, 1 - d, d - c, op.Number( "end_alpha" ) );
				return;
			}

			var fadeOut = Name( op ).Equals( "Alpha Fade Out Random", StringComparison.OrdinalIgnoreCase );
			var prefix = fadeOut ? "fade out time" : "fade in time";
			var fade = SetWindow( fadeOut, 0, 0, 0 );
			fade.Duration = new( op.Number( $"{prefix} min", 0.25f ), op.Number( $"{prefix} max", 0.25f ) );
			fade.Exponent = op.Number( $"{prefix} exponent", 1 );
			fade.Proportional = op.Boolean( "proportional 0/1", true );
			fade.Ease = !fadeOut || op.Boolean( "ease in and out", true );
			fade.Bias = op.Number( "fade bias", 0.5f );

			SourceParticleAlphaFade SetWindow( bool outward, float offset, float duration, float edge )
			{
				var controller = AlphaOperator<SourceParticleAlphaFade>();
				controller.FadeOut = outward;
				controller.Offset = offset;
				controller.Duration = new( duration, duration );
				controller.Edge = edge;
				return controller;
			}
		}

		void AddAlphaOscillation( PcfFile.Element op )
		{
			var osc = AlphaOperator<SourceParticleAlphaOscillation>();
			osc.Start = new( op.Number( "start time min" ), op.Number( "start time max" ) );
			osc.End = new( op.Number( "end time min", 1 ), op.Number( "end time max", 1 ) );
			osc.Rate = new( op.Number( "oscillation rate min" ), op.Number( "oscillation rate max" ) );
			osc.Frequency = new( op.Number( "oscillation frequency min", 1 ), op.Number( "oscillation frequency max", 1 ) );
			osc.Phase = op.Number( "oscillation start phase", 0.5f );
			osc.Multiplier = op.Number( "oscillation multiplier", 2 );
			osc.Proportional = op.Boolean( "proportional 0/1", true );
			osc.ProportionalWindow = op.Boolean( "start/end proportional", true );
			osc.FadeIn = new( op.Number( "operator start fadein" ), op.Number( "operator end fadein" ) );
			osc.FadeOut = new( op.Number( "operator start fadeout" ), op.Number( "operator end fadeout" ) );
			osc.Period = op.Number( "operator fade oscillate" );
		}

		void ApplyRadius()
		{
			if ( radiusOps.Count == 0 && radiusGraphs.Count == 0 ) return;

			var scales = radiusOps.Select( op => SourceParticleMath.RadiusScale(
				op.Number( "start_time" ), op.Number( "end_time", 1 ),
				op.Number( "radius_start_scale", 1 ), op.Number( "radius_end_scale", 1 ),
				op.Boolean( "ease_in_and_out" ), op.Number( "scale_bias", 0.5f ) ) ).Concat( radiusGraphs ).ToList();

			effect.Scale = new ParticleFloat
			{
				Type = ParticleFloat.ValueType.Curve,
				Evaluation = ParticleFloat.EvaluationType.Life,
				CurveA = SourceParticleMath.Timeline( scales, 1 )
			};
		}

		(float Min, float Max) BasicSpinRange()
		{
			if ( !basicRotation || rotationSpeed is not { } speed ) return default;
			var offset = speed.Number( "rotation_speed_constant" );
			var min = offset + speed.Number( "rotation_speed_random_min" );
			var max = offset + speed.Number( "rotation_speed_random_max", 360 );
			// A random sign on [0, speed] gives a uniform range in both directions.
			if ( speed.Boolean( "randomly_flip_direction" ) )
			{
				if ( min == 0 ) min = -max;
				else if ( max == 0 ) max = -min;
				else if ( min != -max ) { Skip( speed, "asymmetric spin ranges" ); return default; }
			}
			if ( speed.Number( "rotation_speed_random_exponent", 1 ) != 1 ) { Skip( speed, "non-uniform spin" ); return default; }
			return (min, max);
		}

		void ApplyRotation()
		{
			var (minSpeed, maxSpeed) = BasicSpinRange();
			if ( spinOps.Count == 0 && rotationOscillations.Count == 0 && yawSpinOps.Count == 0 )
			{
				if ( minSpeed != 0 || maxSpeed != 0 ) effect.AngularVelocity = new ParticleVector3 { Z = new ParticleFloat( minSpeed, maxSpeed ) };
				return;
			}
			// Model particles also spin about their own up axis (Rotation Spin Yaw).
			float Yaw( float life ) => yawSpinOps.Sum( op => SourceParticleMath.SpinRate( life, op.Number( "yaw_rate_degrees" ), op.Number( "yaw_stop_time" ), op.Number( "yaw_rate_min" ) ) );

			// The random oscillation rate spans the two curves; frequency and window use their midpoints.
			float Rate( float life, bool maximum )
			{
				var rate = maximum ? maxSpeed : minSpeed;
				foreach ( var op in spinOps )
					rate += SourceParticleMath.SpinRate( life, op.Number( "spin_rate_degrees" ), op.Number( "spin_stop_time" ), op.Number( "spin_rate_min" ) );

				foreach ( var op in rotationOscillations )
				{
					var amplitude = op.Number( maximum ? "oscillation rate max" : "oscillation rate min" );
					var frequency = (op.Number( "oscillation frequency min", 1 ) + op.Number( "oscillation frequency max", 1 )) * 0.5f;
					var start = (op.Number( "start time min" ) + op.Number( "start time max" )) * 0.5f;
					var end = (op.Number( "end time min", 1 ) + op.Number( "end time max", 1 )) * 0.5f;
					rate += SourceParticleMath.OscillationRate( life, amplitude, frequency, op.Number( "oscillation multiplier", 2 ),
						op.Number( "oscillation start phase", 0.5f ), start, end );
				}

				return rate;
			}

			effect.AngularVelocity = new ParticleVector3
			{
				Y = yawSpinOps.Count == 0 ? 0 : new ParticleFloat { Type = ParticleFloat.ValueType.Curve, Evaluation = ParticleFloat.EvaluationType.Life, CurveA = SourceParticleMath.Sample( Yaw ) },
				Z = new ParticleFloat
				{
					Type = ParticleFloat.ValueType.CurveRange,
					Evaluation = ParticleFloat.EvaluationType.Life,
					CurveA = SourceParticleMath.Sample( life => Rate( life, false ) ),
					CurveB = SourceParticleMath.Sample( life => Rate( life, true ) )
				}
			};
		}

		void ApplyColor()
		{
			var gradient = effect.Gradient;
			var random = gradient.Type == ParticleGradient.ValueType.Range && gradient.ConstantA != gradient.ConstantB;
			if ( colorFades.Count == 0 && !spriteCard ) return;
			if ( colorFades.Count == 0 && !random )
			{
				effect.Gradient = SourceParticleMath.SpriteCardTint( gradient.ConstantValue );
				return;
			}

			// Each color fade writes from the birth color, so the last active operator wins.
			if ( random && colorFades.Count > 0 )
			{
				var fade = colorFades[^1];
				var controller = root.AddComponent<SourceParticleColorFade>();
				controller.Start = fade.Number( "fade_start_time" );
				controller.End = fade.Number( "fade_end_time", 1 );
				controller.Target = ColorValue( fade, "color_fade", Color.White );
				controller.Ease = fade.Boolean( "ease_in_and_out", true );
				controller.SpriteCard = spriteCard;
				effect.ApplyColor = false;
				return;
			}

			// Bake single-axis changes once. Only randomized colors with a fade need a controller.
			var startColor = gradient.ConstantValue;
			var frames = new Gradient.ColorFrame[SourceParticleMath.Samples + 1];
			var color = startColor;
			for ( var i = 0; i < frames.Length; i++ )
			{
				var time = i / (float)(frames.Length - 1);
				if ( random ) color = gradient.Evaluate( 0, time );
				foreach ( var fade in colorFades )
				{
					var t = SourceParticleMath.Window( time, fade.Number( "fade_start_time" ), fade.Number( "fade_end_time", 1 ) );
					if ( t is null ) continue;
					var amount = fade.Boolean( "ease_in_and_out", true ) ? SourceParticleMath.SimpleSpline( t.Value ) : t.Value;
					color = Color.Lerp( startColor, ColorValue( fade, "color_fade", Color.White ).WithAlpha( startColor.a ), amount );
				}
				frames[i] = new Gradient.ColorFrame( time, spriteCard ? SourceParticleMath.SpriteCardTint( color ) : color );
			}

			effect.Gradient = new ParticleGradient
			{
				Type = ParticleGradient.ValueType.Gradient,
				Evaluation = random ? ParticleGradient.EvaluationType.Particle : ParticleGradient.EvaluationType.Life,
				GradientA = new Gradient( frames )
			};
		}

		void AddWorldRepulsion( PcfFile.Element op )
		{
			var point = (int)op.Number( "control_point_number" );
			var offset = Vector3.Zero;
			SourceParticleWorldRepulsion source = null;
			if ( op.Boolean( "Per Particle World Collision Tests" ) )
			{
				Skip( op, "per-particle collision probes" );
				return;
			}
			if ( op.Boolean( "Inherit from Parent" ) )
			{
				if ( parentImport is null || !parentImport.repulsionOutputs.TryGetValue( (point, (int)system.Number( "group id" )), out source ) )
				{
					Skip( op, "unresolved repulsion control points" );
					return;
				}
			}
			else if ( !TryLocalPoint( point, out offset ) )
			{
				Skip( op, "unresolved probe origin" );
				return;
			}

			var probe = AddInitializer<SourceParticleWorldRepulsion>();
			probe.Source = source;
			probe.Offset = offset;
			probe.Distance = op.Number( "Trace Length", 64 );
			probe.Minimum = Vector( op, "minimum velocity" );
			probe.Maximum = Vector( op, "maximum velocity", Vector3.One );
			probe.OffsetOnly = op.Boolean( "Offset instead of accelerate" );
			probe.ScaleWithRadius = op.Boolean( "Offset proportional to radius 0/1" );
			var output = (int)op.Number( "control points to broadcast to children (n + 1)", -1 );
			if ( source is null && output >= 0 ) repulsionOutputs[(output, (int)op.Number( "Child Group ID to affect" ))] = probe;
		}

		void ApplyVelocity()
		{
			if ( velocity.HasWorld ) effect.InitialVelocity = VectorRange( velocity.WorldMin, velocity.WorldMax );
			if ( !velocity.HasLocal ) return;

			var local = root.AddComponent<SourceParticleInitialVelocity>();
			local.LocalSpace = true;
			local.Velocity = VectorRange( velocity.LocalMin, velocity.LocalMax );
		}

		void Emitter( PcfFile.Element op, float delay )
		{
			var name = Name( op );
			if ( name == "emit over distance" )
			{
				// One particle per "distance between emissions" (Respawn's default 100) the control point moves.
				var over = Shape();
				over.Loop = true;
				over.Duration = LoopDuration;
				over.Delay = delay + op.Number( "emission start time" );
				over.Rate = 0;
				over.Burst = 0;
				// The engine counts particles per 100 units.
				var spacing = MathF.Max( op.Number( "distance between emissions", 100 ), 0.01f );
				over.RateOverDistance = 100 / spacing;
				// "base speed (added to real speed)" emits as though the control point moved that much faster.
				over.Rate = op.Number( "base speed (added to real speed)" ) / spacing;
				if ( op.Number( "distance scale control point", -1 ) >= 0 ) Skip( op, "distance scale" );
				return;
			}
			if ( name is not ("emit_continuously" or "emit noise" or "emit_instantaneously") )
			{
				Skip( op );
				return;
			}

			var continuous = name != "emit_instantaneously";
			var noisy = name == "emit noise";
			var fadeIn = new Vector2( op.Number( "operator start fadein" ), op.Number( "operator end fadein" ) );
			var fadeOut = new Vector2( op.Number( "operator start fadeout" ), op.Number( "operator end fadeout" ) );
			var fade = continuous && (noisy || fadeIn != Vector2.Zero || fadeOut != Vector2.Zero) ? root.AddComponent<SourceParticleEmissionFade>() : null;
			if ( !continuous ) CheckStrengthFade( op );
			var emitter = Shape();
			var duration = op.Number( "emission_duration" );
			emitter.Loop = continuous && duration <= 0;
			emitter.Duration = emitter.Loop ? LoopDuration : MathF.Max( 0, duration );
			emitter.Delay = delay + op.Number( "emission_start_time" );
			emitter.Rate = continuous ? Math.Clamp( op.Number( "emission_rate", 100 ), 0, 100000 ) : 0;
			if ( fade is not null )
			{
				fade.Emitter = emitter;
				if ( noisy )
				{
					fade.NoiseRange = new Vector2( op.Number( "emission minimum" ), op.Number( "emission maximum", 100 ) );
					fade.TimeScale = op.Number( "time noise coordinate scale", 0.1f );
					fade.WorldTimeScale = op.Number( "world time noise coordinate scale" );
					fade.TimeOffset = op.Number( "time coordinate offset" );
					fade.Absolute = op.Boolean( "absolute value" );
					fade.Invert = op.Boolean( "invert absolute value" );
				}
				fade.Rate = emitter.Rate.ConstantValue;
				fade.FadeIn = fadeIn;
				fade.FadeOut = fadeOut;
				fade.Period = op.Number( "operator fade oscillate" );
			}
			emitter.Burst = continuous ? system.Number( "initial_particles" ) : Math.Clamp( op.Number( "num_to_emit", 100 ), 0, effect.MaxParticles );
		}

		ParticleEmitter Shape()
		{
			var origin = emissionPoint ?? root;
			if ( modelPoint.HasValue ) return origin.AddComponent<ParticleModelEmitter>();
			if ( box is not null && sphere is null )
			{
				var min = Vector( box, "min" );
				var max = Vector( box, "max" );
				var shape = new GameObject( origin, true, "Box" );
				shape.LocalPosition = (min + max) * 0.5f;
				var boxEmitter = shape.AddComponent<ParticleBoxEmitter>();
				boxEmitter.Size = max - min;
				return boxEmitter;
			}

			if ( box is not null ) Skip( box, "combined with a sphere" );

			var emitter = origin.AddComponent<ParticleSphereEmitter>();
			emitter.Velocity = 0;
			emitter.Radius = sphere?.Number( "distance_max" ) ?? 0;
			emitter.MinimumRadius = sphere?.Number( "distance_min" ) ?? 0;
			emitter.NormalizeBias = true;
			if ( sphere is null ) return emitter;
			if ( sphere.Number( "control_point_number" ) != 0 && root.GetComponent<SourceParticlePathConstraint>( true ) is not { EmitFromEnd: true } )
				Skip( sphere, "unresolved emission control point" );

			emitter.RadialVelocity = Range( sphere, "speed_min", "speed_max", 0, "speed_random_exponent" );
			if ( sphereWarp is not null )
			{
				sphereWarp.RadialVelocity = emitter.RadialVelocity;
				emitter.RadialVelocity = 0;
			}
			emitter.DistanceBias = Vector( sphere, "distance_bias", Vector3.One );
			emitter.LocalDirection = sphere.Boolean( "bias in local system" );
			var absolute = Vector( sphere, "distance_bias_absolute_value" );
			emitter.OneSidedAxes = (absolute.x != 0 ? ParticleSphereEmitter.EmitAxes.X : 0)
				| (absolute.y != 0 ? ParticleSphereEmitter.EmitAxes.Y : 0)
				| (absolute.z != 0 ? ParticleSphereEmitter.EmitAxes.Z : 0);
			return emitter;
		}

		void Renderer( PcfFile.Element op )
		{
			CheckStrengthFade( op );
			var name = Name( op );
			if ( name == "Render light source" )
			{
				// A dynamic light per particle: its radius the particle's (the engine's size is the full width) times radius scale.
				var light = root.AddComponent<ParticleLightRenderer>();
				light.Scale = 0.5f * op.Number( "radius scale", 1 );
				light.Brightness = op.Number( "color scale", 1 );
				return;
			}
			if ( name == "Render models" )
			{
				ModelRenderer( op );
				return;
			}
			if ( name is not "render_animated_sprites" and not "render_sprite_trail" and not "render_rope" )
			{
				Skip( op );
				return;
			}

			var material = system.Text( "material" );
			if ( string.IsNullOrWhiteSpace( material ) ) return;
			if ( !loader.TryMaterial( material, name == "render_rope", out var source, out var parameters, out var sourceTexture ) ) return;

			// Visibility-proxy flashes are camera effects. Their flat texture would draw as a world-space rectangle.
			if ( parameters.Boolean( "$ignorez" ) && op.Number( "Visibility Proxy Input Control Point Number", -1 ) >= 0 )
			{
				Skip( op, "camera visibility proxy" );
				return;
			}

			if ( name == "render_rope" && loader.Host.Ident != "r2" )
			{
				var rope = root.AddComponent<SourceParticleSplineRope>();
				rope.MountName = loader.Host.Ident;
				rope.MaterialName = System.IO.Path.ChangeExtension( VmtFile.NormalizePath( material, ".vmt" )["materials/".Length..], null );
				rope.Additive = parameters.Boolean( "$additive" ) || parameters.Integer( "$spriterendermode", 0 ) == 5;
				rope.Subdivisions = Math.Clamp( (int)op.Number( "subdivision_count", 3 ), 1, 64 );
				var texelSize = op.Number( "texel_size", 4 );
				rope.TextureScale = 1f / (sourceTexture.GetFrame( 0 ).Height * (texelSize > 0 ? texelSize : 1));
				rope.ScrollRate = op.Number( "texture_scroll_rate" );
				rope.Offset = op.Number( "texture_offset" );
				return;
			}

			var trail = name == "render_sprite_trail";
			var rateAsFps = op.Boolean( "use animation rate as FPS" );
			if ( sourceTexture.Sheet is { } sheet )
			{
				sequenceMin = Math.Clamp( sequenceMin, 0, sheet.Sequences.Length - 1 );
				sequenceMax = Math.Clamp( sequenceMax, sequenceMin, sheet.Sequences.Length - 1 );
				effect.SheetSequence = true;
				effect.SnapToFrame = source.ShaderName.Equals( "SpriteCard", StringComparison.OrdinalIgnoreCase ) && !parameters.Boolean( "$blendframes", true );
				effect.SequenceTime = 0;
				effect.SequenceId = new ParticleFloat( sequenceMin, sequenceMax + 0.999f );
				effect.SequenceFitToLifetime = op.Boolean( "animation_fit_lifetime" );
				var span = sheet.Sequences[sequenceMin].FrameSpan;
				var rate = op.Number( "animation rate", trail ? 0.1f : 1 );
				effect.SequenceSpeed = effect.SequenceFitToLifetime ? 1 : rateAsFps ? rate / span : rate;
				if ( sequenceLifetime is not null ) effect.Lifetime = span / MathF.Max( 0.01f, sequenceLifetime.Number( "Frames Per Second", 30 ) );
				if ( (sequenceLifetime is not null || rateAsFps && !effect.SequenceFitToLifetime)
					&& Enumerable.Range( sequenceMin + 1, sequenceMax - sequenceMin ).Any( i => sheet.Sequences[i].FrameSpan != span ) )
					Unsupported.Add( "sequences with different durations (timed from the first)" );
			}

			if ( source.ShaderName.Equals( "Refract", StringComparison.OrdinalIgnoreCase ) )
			{
				Unsupported.Add( $"Refract material, not drawn ({material})" );
				return;
			}

			if ( name == "render_rope" )
			{
				var rope = root.AddComponent<SourceParticleRope>();
				rope.Texture = sourceTexture.GetFrame( 0 );
				rope.Additive = parameters.Boolean( "$additive" ) || parameters.Integer( "$spriterendermode", 0 ) == 5;
				rope.Brightness = parameters.Float( "$overbrightfactor", 1 ) * system.Number( "color HDR scale", 1 );
				// texel_size is texture per unit of rope when it scales with particle distance.
				var texel = op.Number( "texel_size", 1 );
				rope.UnitsPerTexture = op.Boolean( "scale texture by particle distance" ) && texel > 0 ? 1 / texel : 0;
				rope.Scroll = op.Number( "texture_scroll_rate" );
				static Vector4 Percentage( PcfFile.Element remap ) => new( remap.Number( "percentage minimum" ), remap.Number( "percentage maximum", 1 ),
					remap.Number( "output minimum" ), remap.Number( "output maximum", 1 ) );
				if ( ropePercentageAlpha is { } remap ) rope.PercentageAlpha = Percentage( remap );
				// Respawn's render_rope draws with the alternate alpha only when told to (its registration in client.dll).
				var alternate = op.Boolean( "post-multiply alpha with alpha alternate" );
				if ( alternate && ropePercentageAlpha2 is { } remap2 ) rope.PercentageAlpha2 = Percentage( remap2 );
				if ( alternate && alpha2Graphs.Count > 0 )
					rope.Alpha2OverLife = SourceParticleMath.Sample( life => alpha2Graphs.Aggregate( 1f, ( value, graph ) => value * (graph( life ) ?? 1) ) );
				return;
			}

			var renderer = AddRenderer( source, parameters, sourceTexture );
			spriteCard = source.ShaderName.Equals( "SpriteCard", StringComparison.OrdinalIgnoreCase );
			if ( SourceMaterialBuilder.SupportsAlpha( source.ShaderName.ToLowerInvariant() ) )
				effect.Tint = effect.Tint.WithAlpha( Math.Clamp( parameters.Float( "$alpha", 1 ), 0, 1 ) );
			// Respawn's systems carry an HDR color scale (Titanfall's bright energy glows) on top of the material's overbright.
			var overbright = parameters.Float( "$overbrightfactor", 1 ) * system.Number( "color HDR scale", 1 );
			if ( overbright != 1 ) effect.Brightness = overbright;

			var addSelf = parameters.Float( "$addself" );
			if ( addSelf != 0 && spriteCard )
			{
				renderer.Additive = false;
				root.GetOrAddComponent<SourceParticleSelfBlend>().Weight = overbright * addSelf;
			}

			// Source sorts translucent sprites back to front by default. Additive blending is order independent.
			if ( !renderer.Additive && system.Boolean( "Sort particles", true ) )
				renderer.SortMode = ParticleSpriteRenderer.ParticleSortMode.ByDistance;

			if ( trail )
			{
				// Source draws a trail as wide as the radius, not the diameter.
				effect.InitialScale = Scaled( effect.InitialScale, 0.5f );
				renderer.VelocityStretch = true;
				renderer.StretchTime = trailLength;
				renderer.StretchLengthLimits = new( op.Number( "min length" ), op.Number( "max length", 2000 ) );
				renderer.StretchFadeIn = op.Number( "length fade in time" );
				return;
			}

			var orientation = (int)op.Number( "orientation_type" );
			var alignment = ParticleSpriteRenderer.BillboardAlignment.LookAtCamera;
			if ( orientation == 1 )
			{
				alignment = ParticleSpriteRenderer.BillboardAlignment.RotateToCamera;
			}
			else if ( orientation == 2 && op.Number( "orientation control point", -1 ) < 0 )
			{
				// Without an orientation control point Source uses the world XY plane.
				alignment = ParticleSpriteRenderer.BillboardAlignment.Particle;
				effect.InitialPitch = 90;
			}
			else if ( orientation != 0 )
			{
				Unsupported.Add( $"{name} orientation {orientation}" );
			}

			renderer.Alignment = alignment;
		}

		/// <summary>Respawn's model particles (shells, debris): a model per particle, scaled by its radius.</summary>
		void ModelRenderer( PcfFile.Element op )
		{
			var path = op.Text( "sequence 0 model" ).Replace( '\\', '/' ).Trim().ToLowerInvariant();
			var model = path.Length == 0 ? null : Model.Load( $"mount://{loader.Host.Ident}/models/{path}.vmdl" );
			if ( model is null || model.IsError )
			{
				Skip( op, $"missing model {path}" );
				return;
			}
			var renderer = root.AddComponent<ParticleModelRenderer>();
			renderer.Choices = [model];
			// The engine's size is the particle's full width.
			renderer.Scale = 0.5f;
			renderer.CastShadows = false;
		}

		ParticleSpriteRenderer AddRenderer( VmtFile source, VmtParameters parameters, SourceTexture texture )
		{
			var renderer = root.AddComponent<ParticleSpriteRenderer>();
			renderer.Sprite = Sprite.FromTexture( texture.GetFrame( 0 ) );
			renderer.Sprite.EmbeddedResource = new Sandbox.Resources.EmbeddedResource { ResourceCompiler = "embed" };
			renderer.Additive = parameters.Boolean( "$additive" ) || parameters.Integer( "$spriterendermode", 0 ) == 5;
			renderer.Lighting = source.ShaderName.Equals( "VertexLitGeneric", StringComparison.OrdinalIgnoreCase );
			renderer.DepthFeather = parameters.DepthFeather( source.ShaderName );
			renderer.FogStrength = parameters.Boolean( "$nofog" ) ? 0 : 1;
			return renderer;
		}
	}

	static ParticleFloat RandomAngle( PcfFile.Element op, string field )
	{
		var initial = op.Number( $"{field}_initial" );
		return RandomRange( initial + op.Number( $"{field}_offset_min" ), initial + op.Number( $"{field}_offset_max", 360 ),
			op.Number( $"{field}_random_exponent", 1 ) );
	}

	static ParticleFloat Range( PcfFile.Element op, string min, string max, float fallback, string exponent = null, float scale = 1 )
	{
		var a = op.Number( min, fallback ) * scale;
		var b = op.Number( max, fallback ) * scale;
		return RandomRange( a, b, exponent is null ? 1 : op.Number( exponent, 1 ) );
	}

	static ParticleFloat RandomRange( float a, float b, float power )
	{
		power = Math.Max( 0, power );
		if ( power == 1 ) return new( a, b );

		return new ParticleFloat
		{
			Type = ParticleFloat.ValueType.Curve,
			Evaluation = ParticleFloat.EvaluationType.Seed,
			CurveA = SourceParticleMath.Sample( u => float.Lerp( a, b, MathF.Pow( u, power ) ) )
		};
	}

	static ParticleFloat Scaled( ParticleFloat value, float scale )
	{
		if ( value.Type is ParticleFloat.ValueType.Constant or ParticleFloat.ValueType.Range )
		{
			value.ConstantA *= scale;
			value.ConstantB *= scale;
			return value;
		}

		static Curve Scale( Curve curve, float scale ) => new( curve.Frames.Select( f => f.WithValue( f.Value * scale ) ) );
		value.CurveA = Scale( value.CurveA, scale );
		if ( value.Type == ParticleFloat.ValueType.CurveRange ) value.CurveB = Scale( value.CurveB, scale );
		return value;
	}

	// 180 degrees for the given fraction of particles, picked by each particle's seed.
	static ParticleFloat Flip( float chance )
	{
		if ( chance <= 0 ) return 0;
		if ( chance >= 1 ) return 180;
		return new ParticleFloat
		{
			Type = ParticleFloat.ValueType.Curve,
			Evaluation = ParticleFloat.EvaluationType.Seed,
			CurveA = new Curve( new Curve.Frame( 0, 0 ) { Mode = Curve.HandleMode.Stepped }, new Curve.Frame( 1 - chance, 180 ) { Mode = Curve.HandleMode.Stepped } )
		};
	}

	static Vector3 Vector( PcfFile.Element op, string key, Vector3 fallback = default ) => op.Vector( key ) is { Length: 3 } v ? new( v[0], v[1], v[2] ) : fallback;

	static ParticleVector3 VectorRange( Vector3 a, Vector3 b, float scale = 1 )
	{
		a *= scale;
		b *= scale;
		return new() { X = new( a.x, b.x ), Y = new( a.y, b.y ), Z = new( a.z, b.z ) };
	}

	static Color ColorValue( PcfFile.Element op, string key, Color fallback ) => op.Attributes.GetValueOrDefault( key ) is byte[] { Length: 4 } c
		? new Color( c[0] / 255f, c[1] / 255f, c[2] / 255f, c[3] / 255f )
		: fallback;

	static ParticleFloat LifeCurve( params (float Time, float Value)[] points ) => new()
	{
		Type = ParticleFloat.ValueType.Curve,
		Evaluation = ParticleFloat.EvaluationType.Life,
		CurveA = new Curve( points.GroupBy( p => Math.Clamp( p.Time, 0, 1 ) ).OrderBy( g => g.Key )
			.Select( g => new Curve.Frame( g.Key, g.Last().Value ) { Mode = Curve.HandleMode.Linear } ) )
	};

	protected override void Shutdown()
	{
		PrefabBuilder.Destroy( prefab );
		prefab = null;
		base.Shutdown();
	}
}

/// <summary>Initial velocity contributions of Source initializers, split by the space they are applied in.</summary>
internal sealed class SourceParticleVelocity
{
	public Vector3 WorldMin { get; private set; }
	public Vector3 WorldMax { get; private set; }
	public Vector3 LocalMin { get; private set; }
	public Vector3 LocalMax { get; private set; }
	public bool HasWorld => WorldMin != Vector3.Zero || WorldMax != Vector3.Zero;
	public bool HasLocal => LocalMin != Vector3.Zero || LocalMax != Vector3.Zero;

	/// <summary>C_INIT_InitialVelocityNoise, with its noise treated as uniformly random within the output range.</summary>
	public void AddNoise( PcfFile.Element op )
	{
		var min = Read( op, "output minimum", Vector3.Zero );
		var max = Read( op, "output maximum", Vector3.One );
		if ( op.Boolean( "Apply Velocity in Local Space (0/1)" ) ) AddLocal( min, max );
		else AddWorld( min, max );
	}

	/// <summary>
	/// C_INIT_VelocityRandom: a speed along the control point's axes, plus a random speed in a random direction (taken as a
	/// box of that half-size).
	/// </summary>
	public void AddRandom( PcfFile.Element op )
	{
		AddSphere( op );
		var speed = MathF.Max( MathF.Abs( op.Number( "random_speed_min" ) ), MathF.Abs( op.Number( "random_speed_max" ) ) );
		if ( speed > 0 ) AddWorld( -Vector3.One * speed, Vector3.One * speed );
	}

	/// <summary>C_INIT_CreateWithinSphere's speed along the control point's forward, right and up vectors.</summary>
	public void AddSphere( PcfFile.Element op )
	{
		var min = Read( op, "speed_in_local_coordinate_system_min", Vector3.Zero );
		var max = Read( op, "speed_in_local_coordinate_system_max", Vector3.Zero );
		// Source's y here is the right vector; the engine's local y points left.
		AddLocal( new Vector3( min.x, -max.y, min.z ), new Vector3( max.x, -min.y, max.z ) );
	}

	void AddWorld( Vector3 min, Vector3 max )
	{
		WorldMin += min;
		WorldMax += max;
	}

	void AddLocal( Vector3 min, Vector3 max )
	{
		LocalMin += min;
		LocalMax += max;
	}

	static Vector3 Read( PcfFile.Element op, string key, Vector3 fallback ) => op.Vector( key ) is { Length: 3 } v ? new( v[0], v[1], v[2] ) : fallback;
}

/// <summary>Source particle operator math (Source SDK particles/builtin_particle_ops.cpp), sampled over normalized particle life.</summary>
internal static class SourceParticleMath
{
	public const int Samples = 64;

	// SpriteCard converts the packed vertex tint after randomization and fading, before overbright.
	static readonly float[] LinearTint = Enumerable.Range( 0, 256 ).Select( i => MathF.Pow( i / 255f, 2.2f ) ).ToArray();

	public static Color SpriteCardTint( Color color )
	{
		var tint = color.ToColor32();
		return new Color( LinearTint[tint.r], LinearTint[tint.g], LinearTint[tint.b], color.a );
	}

	/// <summary>Source's quadratic path bends less as the control point turns toward the other end.</summary>
	public static Vector3 PathMidpoint( Vector3 start, Vector3 end, float midpoint, float bulge, int control, Vector3 forward )
	{
		var span = end - start;
		var mid = start + span * midpoint;
		if ( bulge == 0 ) return mid;
		if ( control == 0 ) return mid + Particles.InCube( bulge );
		return mid + forward * (bulge * span.Length * (1 - MathF.Abs( span.Normal.Dot( forward ) )));
	}

	/// <summary>
	/// C_OP_BasicMovement scales velocity by (1 - drag) every 1/30 s. The engine's damping removes
	/// damping * dt of the speed per step, which is the same exponential decay for speeds of 100 units/s and above.
	/// </summary>
	public static float DragToDamping( float drag )
	{
		if ( drag <= 0 ) return 0;
		if ( drag >= 1 ) return 1000;
		return -30 * MathF.Log( 1 - drag );
	}

	public static float SimpleSpline( float x ) => x * x * (3 - 2 * x);

	internal static float Strength( float age, Vector2 fadeIn, Vector2 fadeOut, float period )
	{
		var time = period > 0 ? age / period % 1 : age;
		if ( time < fadeIn.x || (fadeOut.y > 0 && time > fadeOut.y) ) return 0;
		if ( time < fadeIn.y ) return RemapClamped( time, fadeIn.x, fadeIn.y, 0, 1 );
		var start = MathF.Max( fadeIn.y, fadeOut.x );
		return fadeOut.y > start ? RemapClamped( time, start, fadeOut.y, 1, 0 ) : 1;
	}

	/// <summary>Source's RemapValClamped.</summary>
	public static float RemapClamped( float value, float inputMin, float inputMax, float outputMin, float outputMax )
	{
		if ( inputMin == inputMax ) return value >= inputMax ? outputMax : outputMin;
		var t = Math.Clamp( (value - inputMin) / (inputMax - inputMin), 0, 1 );
		return outputMin + (outputMax - outputMin) * t;
	}

	/// <summary>The rational bias approximation Source uses in its SIMD operators.</summary>
	public static float Bias( float x, float bias ) => x / ((1 / bias - 2) * (1 - x) + 1);

	/// <summary>Where life falls within [start, end) as 0-1, or null outside it.</summary>
	public static float? Window( float life, float start, float end )
	{
		if ( life < start || life >= end ) return null;
		return (life - start) / (end - start);
	}

	/// <summary>C_OP_InterpolateRadius: radius multiplier within its window.</summary>
	public static Func<float, float?> RadiusScale( float start, float end, float startScale, float endScale, bool easeInAndOut, float bias )
	{
		if ( end <= start ) return _ => null;
		return life =>
		{
			if ( Window( life, start, end ) is not { } t ) return null;
			t = easeInAndOut ? SimpleSpline( t ) : bias == 0.5f ? t : Bias( t, bias );
			return float.Lerp( startScale, endScale, t );
		};
	}

	/// <summary>
	/// C_OP_Spin in degrees per second. Source converts the degrees to radians and then multiplies by 2 pi,
	/// slows linearly to zero over spin_stop_time of the life, and never turns slower than spin_rate_min.
	/// </summary>
	public static float SpinRate( float life, float rateDegrees, float stopTime, float minimumDegrees )
	{
		if ( rateDegrees == 0 ) return 0;
		var rate = rateDegrees * MathF.Tau;
		var minimum = MathF.Abs( minimumDegrees ) * MathF.Tau;
		var scale = stopTime == 0 ? 1 : MathF.Max( 0, 1 - life / stopTime );
		return MathF.Max( minimum, rate * scale );
	}

	/// <summary>C_OP_OscillateScalar on rotation (proportional): added rate, converted from radians to degrees per second.</summary>
	public static float OscillationRate( float life, float rate, float frequency, float multiplier, float phase, float start, float end )
	{
		if ( life < start || life >= end ) return 0;
		return rate.RadianToDegree() * OscillationWave( multiplier * life * frequency + phase );
	}

	// Source's oscillator uses alternating parabolic half-waves. A phase of 0.5 is the positive peak.
	public static float OscillationWave( float phase )
	{
		var t = phase - 2 * MathF.Floor( phase * 0.5f );
		return t < 1 ? 4 * t * (1 - t) : 4 * (t - 1) * (t - 2);
	}

	/// <summary>
	/// Runs operators in order over life, holding the last written value between their windows like Source's
	/// particle attributes do. Steps finer than the output so a held value matches its window's end.
	/// </summary>
	public static Curve Timeline( IReadOnlyList<Func<float, float?>> operators, float initial )
	{
		const int steps = 16;
		var held = 1f;
		var values = new float[Samples * steps + 1];
		for ( var i = 0; i < values.Length; i++ )
		{
			var life = i / (float)(values.Length - 1);
			foreach ( var op in operators )
			{
				if ( op( life ) is { } value ) held = value;
			}
			values[i] = initial * held;
		}
		return Sample( life => values[(int)MathF.Round( life * (values.Length - 1) )] );
	}

	public static Curve Sample( Func<float, float> value, float end = 1 )
	{
		var frames = new Curve.Frame[Samples + 1];
		for ( var i = 0; i <= Samples; i++ )
		{
			var life = i / (float)Samples;
			frames[i] = new Curve.Frame( life, value( life ) ) { Mode = Curve.HandleMode.Linear };
		}
		return new Curve( frames ) { TimeRange = new Vector2( 0, end ) };
	}
}
