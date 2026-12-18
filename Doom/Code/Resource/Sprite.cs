using System;
using Doom.Wad;

namespace Doom;

/// <summary>
/// The shared frame every picture of a thing is drawn into. Doom places each sprite frame by its own
/// patch offsets, so frames of one animation differ in size and sit at different spots around the
/// thing's origin. A sprite renderer has one size and origin for every frame, so each frame is padded
/// into a canvas big enough for all of them, with the thing's origin at the same pixel in each.
/// Coordinates are pixels relative to the origin, x right and y down.
/// </summary>
public readonly record struct SpriteCanvas( int MinX, int MinY, int Width, int Height, int Lift = 0 )
{
	/// <summary>
	/// The sprite origin in normalized canvas coordinates, measured from the top left. Lowering the origin lifts the sprite.
	/// </summary>
	public Vector2 Origin( ThingType type ) => type.Id is StarterWeapon.Fist or StarterWeapon.Pistol
		? new Vector2( 0.5f, 1f ) : new Vector2( -MinX / (float)Width, (-MinY + Lift) / (float)Height );

	internal static SpriteCanvas ForThing( ThingType type, SpriteFrame[] idle, SpriteFrame[] all )
	{
		var bounds = Around( all );
		return type.Category is ThingCategory.Projectile or ThingCategory.Effect || type.Flags.HasFlag( ThingTypeFlags.Hanging )
			? bounds : bounds.OnFloor( idle );
	}

	/// <summary>
	/// Raises the sprite so none of these frames reach below the origin. Many lumps hang a few pixels
	/// below it: vanilla never clipped sprites against the floor under them, but a depth buffer does,
	/// so source ports lift them onto the floor. Sprites drawn wholly above their origin (floating
	/// things) are left where they are.
	/// </summary>
	public SpriteCanvas OnFloor( IEnumerable<SpriteFrame> frames )
		=> this with { Lift = Math.Max( 0, frames.Max( f => f.Patch.Height - f.Patch.TopOffset ) ) };

	public static SpriteCanvas Around( IEnumerable<SpriteFrame> frames )
	{
		int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;

		foreach ( var f in frames )
		{
			// A mirrored frame is flipped around the origin, so its left offset becomes its right.
			int left = f.Left;
			minX = Math.Min( minX, left );
			maxX = Math.Max( maxX, left + f.Patch.Width );
			minY = Math.Min( minY, -f.Patch.TopOffset );
			maxY = Math.Max( maxY, f.Patch.Height - f.Patch.TopOffset );
		}

		return new SpriteCanvas( minX, minY, Math.Max( 1, maxX - minX ), Math.Max( 1, maxY - minY ) );
	}

	internal void WritePixels( Picture picture, Palette palette, int left, int top, bool flipped, int? seed, Span<byte> pixels )
	{
		var noise = seed.HasValue ? new Random( seed.Value ) : null;
		int x = left - MinX + (flipped ? picture.Width - 1 : 0);
		int y = -top - MinY;
		int step = flipped ? -1 : 1;
		int source = 0;
		for ( int row = 0; row < picture.Height; row++ )
		{
			int target = (y + row) * Width + x;
			for ( int column = 0; column < picture.Width; column++, source++, target += step )
			{
				if ( picture.Opaque is not null && !picture.Opaque[source] ) continue;
				if ( noise is null )
				{
					var color = palette.Colors[picture.Pixels[source]];
					pixels[target * 4] = color.r;
					pixels[target * 4 + 1] = color.g;
					pixels[target * 4 + 2] = color.b;
					pixels[target * 4 + 3] = 255;
				}
				else pixels[target * 4 + 3] = noise.Next( 2 ) == 0 ? (byte)0 : (byte)96;
			}
		}
	}

}

/// <summary>One frame on the shared sprite canvas, mirrored for reversed views.</summary>
public sealed class SpriteFrameTextureLoader( Lazy<Palette> palette, SpriteFrame frame, Lazy<SpriteCanvas> bounds, bool fuzz ) : ResourceLoader<GameMount>
{
	public SpriteFrameTextureLoader( Palette palette, SpriteFrame frame, SpriteCanvas canvas, bool fuzz )
		: this( new Lazy<Palette>( palette ), frame, new Lazy<SpriteCanvas>( canvas ), fuzz ) { }

	protected override object Load()
	{
		var canvas = bounds.Value;
		var colors = palette.Value;
		var picture = frame.Patch.Picture;
		int left = frame.Left, top = frame.Patch.TopOffset;
		bool flipped = frame.Flipped;
		int? seed = fuzz ? frame.Patch.Lump.Index : null;
		return Texture.Create( canvas.Width, canvas.Height, ImageFormat.RGBA8888 )
			.WithName( Path )
			.WithPixelSource( pixels => canvas.WritePixels( picture, colors, left, top, flipped, seed, pixels ) )
			.WithMips()
			.Finish();
	}
}

/// <summary>
/// The spawn animation plays by default. Killable things also have a death sequence. All frames share one origin.
/// </summary>
public sealed class SpriteLoader( ThingType type, string[][] views, string[] death, Lazy<SpriteCanvas> canvas ) : ResourceLoader<GameMount>
{
	public SpriteLoader( ThingType type, string[][] views, string[] death, SpriteCanvas canvas )
		: this( type, views, death, new Lazy<SpriteCanvas>( canvas ) ) { }
	public const string DeathAnimation = "death";

	protected override object Load()
	{
		var sprite = new Sprite();
		sprite.Animations.Clear();
		for ( int i = 0; i < views.Length; i++ )
			sprite.Animations.Add( CreateAnimation( i == 0 ? type.Name : $"{type.Name}_{i + 1}", views[i], type.Tics, loop: true ) );

		if ( death is { Length: > 0 } && type.Death is { } d )
			sprite.Animations.Add( CreateAnimation( DeathAnimation, death, d.Tics, loop: d.Loop ) );

		if ( death is not null && Corpse.RaiseSequence( type.Id ) is { Frames: not null } raise && raise.Frames.All( type.Death.Frames.Contains ) )
		{
			var frames = raise.Frames.Select( c => death[type.Death.Frames.IndexOf( c )] ).ToArray();
			sprite.Animations.Add( CreateAnimation( "raise", frames, raise.Tics, loop: false ) );
		}
		return sprite;
	}

	private Sprite.Animation CreateAnimation( string name, string[] textures, int tics, bool loop ) => new()
	{
		Name = name,
		FrameRate = tics > 0 ? 35f / tics : 0f,
		LoopMode = loop && textures.Length > 1 ? Sprite.LoopMode.Loop : Sprite.LoopMode.None,
		Origin = canvas.Value.Origin( type ),
		Frames = textures.Select( t => new Sprite.Frame { Texture = Texture.Load( t, false ) } ).ToList(),
	};
}
