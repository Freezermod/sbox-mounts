namespace Unity;

internal sealed class MaterialData : IShaderBindings<Color, MaterialData.TextureSlot>
{
	public readonly record struct TextureSlot( ObjectRef Texture, Vector2 Scale, Vector2 Offset );

	public ObjectRef Shader { get; }
	public HashSet<string> Keywords { get; }
	public int RenderQueue { get; }
	public Dictionary<string, TextureSlot> Textures { get; } = [];
	public Dictionary<string, float> Floats { get; } = [];
	public Dictionary<string, Color> Colors { get; } = [];

	/// <summary>Resolve shader inputs for rendering while retaining raw material data for scripts.</summary>
	public MaterialData( MaterialData saved, ShaderProperties declarations )
	{
		Shader = saved.Shader;
		RenderQueue = saved.RenderQueue;
		Keywords = [.. saved.Keywords];
		declarations.Resolve( saved, this, v => new Color( v.X, v.Y, v.Z, v.W ) );
	}

	public MaterialData( ObjectReader reader )
	{
		reader.SkipBytes(); // name
		Shader = reader.Reference();
		Keywords = [.. reader.Array( reader.String )];
		reader.SkipStrings(); // keywords the shader doesn't have
		reader.Skip( 8 ); // lightmap flags, instancing, double sided lighting
		RenderQueue = reader.Int32();
		for ( int i = reader.Count(); i > 0; i-- )
		{
			reader.SkipBytes();
			reader.SkipBytes();
		}
		reader.SkipStrings(); // disabled passes
		for ( int i = reader.Count(); i > 0; i-- )
			Textures[reader.String()] = new( reader.Reference(), reader.Vector2(), reader.Vector2() );
		for ( int i = reader.Count(); i > 0; i-- )
			Floats[reader.String()] = reader.Int32();
		for ( int i = reader.Count(); i > 0; i-- )
			Floats[reader.String()] = reader.Single();
		for ( int i = reader.Count(); i > 0; i-- )
			Colors[reader.String()] = reader.Color();
	}

	public float Float( string name, float fallback = 0 ) => Floats.GetValueOrDefault( name, fallback );
	public Color Color( string name, Color fallback ) => Colors.GetValueOrDefault( name, fallback );
	public ObjectRef Texture( string name ) => Textures.GetValueOrDefault( name ).Texture;
}
