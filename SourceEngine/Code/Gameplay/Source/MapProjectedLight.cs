using System;
using System.Globalization;

namespace Source1;

/// <summary>
/// Source's env_projectedtexture: a shadowed, textured spot light the compiler does not bake.
/// Portal 2 lights most of its chambers with these, so without it the baked fill is all that remains.
/// </summary>
public sealed class MapProjectedLight : Component, IMapInput
{
	[Property] public string Mount { get; set; }
	[Property] public string TexturePath { get; set; }
	[Property] public string ContentRoot { get; set; }
	[Property] public bool StartOn { get; set; }
	[Property] public float FieldOfView { get; set; } = 90;
	[Property] public float FarZ { get; set; } = 750;
	/// <summary>Linear colour, already multiplied by the alpha channel and brightnessscale.</summary>
	[Property] public Color Tint { get; set; } = Color.White;
	[Property] public float Brightness { get; set; } = 1;
	/// <summary>
	/// Off by default even when the entity asks for shadows. The mount's hidden shadow blockers (nodraw
	/// backing kept for the sun) sit between Portal 2's projected lights and the chambers they light,
	/// and a native light can't skip them, so a shadowed beam reaches nothing.
	/// </summary>
	[Property] public bool CastShadows { get; set; }
	/// <summary>
	/// Native quadratic attenuation. Source's flashlight falls off far more gently than any non-zero
	/// native value (0.25 already cut a lit chamber from luma 145 to 44); the cookie and the farz
	/// radius window do the shaping.
	/// </summary>
	[Property] public float Attenuation { get; set; }

	SpotLight light;

	protected override void OnStart()
	{
		if ( Application.IsDedicatedServer ) return;
		light = GameObject.AddComponent<SpotLight>();
		light.ConeOuter = Math.Clamp( FieldOfView * 0.5f, 1, 89 );
		light.ConeInner = light.ConeOuter * 0.8f;
		light.Radius = Math.Max( 1, FarZ );
		light.Attenuation = Attenuation;
		light.Shadows = CastShadows;
		light.FogMode = Light.FogInfluence.Disabled;
		LoadCookie();
		Apply();
		light.Enabled = StartOn;
	}

	void LoadCookie()
	{
		if ( string.IsNullOrWhiteSpace( TexturePath ) || Sandbox.Mounting.Directory.Get( Mount ) is not SourceGameMount mount ) return;
		try
		{
			var texture = mount.GetSourceTexture( TexturePath, ContentRoot ).GetFrame( 0 );
			if ( texture is not null && !texture.IsError ) light.Cookie = texture;
		}
		catch ( Exception e ) when ( e is FileNotFoundException or InvalidDataException or NotSupportedException or KeyNotFoundException )
		{
			Log.Trace( $"Projected texture '{TexturePath}' could not load: {e.Message}" );
		}
	}

	void Apply()
	{
		if ( !light.IsValid() ) return;
		light.LightColor = new Color( Tint.r * Brightness, Tint.g * Brightness, Tint.b * Brightness );
		light.Attenuation = Attenuation;
	}

	public void TurnOn() { StartOn = true; if ( light.IsValid() ) light.Enabled = true; }
	public void TurnOff() { StartOn = false; if ( light.IsValid() ) light.Enabled = false; }
	public void Toggle() { if ( StartOn ) TurnOff(); else TurnOn(); }
	public void SetBrightness( float brightness ) { Brightness = Math.Max( 0, brightness ); Apply(); }
	public void SetLightColor( string value )
	{
		if ( !TryParseColor( value, out var color ) ) return;
		Tint = color;
		Apply();
	}

	/// <summary>Reads "r g b [a]" (0-255) as Source does: rgb scaled by a/255 when present.</summary>
	internal static bool TryParseColor( string value, out Color color )
	{
		color = Color.White;
		var parts = (value ?? "").Split( ' ', StringSplitOptions.RemoveEmptyEntries );
		if ( parts.Length < 3 ) return false;
		var numbers = new float[4] { 0, 0, 0, 255 };
		for ( int i = 0; i < Math.Min( parts.Length, 4 ); i++ )
			if ( !float.TryParse( parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i] ) || !float.IsFinite( numbers[i] ) ) return false;
		var scale = numbers[3] / 255f / 255f;
		color = new Color( numbers[0] * scale, numbers[1] * scale, numbers[2] * scale );
		return true;
	}

	Doo.Block IMapInput.BuildInput( string input, string parameter, bool hasUser )
	{
		switch ( input.ToLowerInvariant() )
		{
			case "turnon": return this.Call( nameof( TurnOn ) );
			case "turnoff": return this.Call( nameof( TurnOff ) );
			case "toggle": return this.Call( nameof( Toggle ) );
			case "setlightcolor":
				return TryParseColor( parameter, out _ ) ? this.Call( nameof( SetLightColor ), new Doo.LiteralExpression { LiteralValue = parameter } ) : null;
			case "setbrightness":
				return float.TryParse( parameter, NumberStyles.Float, CultureInfo.InvariantCulture, out var brightness ) && float.IsFinite( brightness )
					? this.Call( nameof( SetBrightness ), new Doo.LiteralExpression { LiteralValue = brightness } ) : null;
			default: return null;
		}
	}
}
