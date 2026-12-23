using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// The pieces of a spell over the map or the stage, with the remastered dots of the original's pictures. The original draws them all into
/// one picture, where the later ones cover the earlier ones, and mixes that picture half and half with what is behind.
/// </summary>
/// <param name="placeOf">The middle of a piece in the window, and how many pixels a dot has there.</param>
public partial class SpellLayer(Func<SpellPiece, (Vector2 Middle, float Dot)> placeOf) : Node2D
{
    public SpellLayer() : this(null!) { }

    const int Enlarge = 2;                      // the remastered pictures have twice as many dots as the original
    const int CellSize = 24, Middle = CellSize / 2;
    /// <summary>In the original a figure's feet are this far below the middle of its cell.</summary>
    const int FeetBelowMiddle = 11;
    const int Speck = 8;
    /// <summary>The entry of IMG.DAT with the explosion that several spells share.</summary>
    const string Explosion = "231";

    readonly CanvasGroup _group = new() { SelfModulate = Colors.White with { A = .5f }, FitMargin = 0, ClearMargin = 0 };
    readonly Pieces _pieces = new();
    readonly ColorRect _white = new()
    {
        MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, ZIndex = 100,            // over the panels, too
        Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
    };
    static readonly Dictionary<(string, bool), Texture2D> Textures = [];

    sealed partial class Pieces : Node2D
    {
        public Action<Pieces> Draws = _ => { };
        public override void _Draw() => Draws(this);
    }

    int _spell;
    bool _onStage;
    SpellPicture? _now;

    public bool Busy => _now != null;

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        _pieces.Draws = DrawPieces;
        AddChild(_group);
        _group.AddChild(_pieces);
        AddChild(_white);
    }

    public void Show(int spell, SpellPicture picture, bool onStage = false)
    {
        (_spell, _now, _onStage) = (spell, picture, onStage);
        // 0x06047BD0: only the hourglass on the stage is solid
        _group.SelfModulate = Colors.White with { A = onStage && spell == Spells.Again ? 1 : .5f };
        _white.Visible = picture.White > 0;
        _white.Color = Color.Color8((byte)picture.White, (byte)picture.White, (byte)picture.White);
        _white.Size = GetViewportRect().Size;
        _pieces.QueueRedraw();
    }

    public void Clear()
    {
        _now = null;
        _white.Visible = false;
        _pieces.QueueRedraw();
    }

    void DrawPieces(Pieces canvas)
    {
        if (_now == null)
            return;
        foreach (var p in _now.Pieces)
        {
            var size = new Vector2(p.Width, p.Height);
            var (middle, dot) = placeOf(p);
            var drawn = (size + 2 * p.Grow * Vector2.One) * dot;
            var rect = new Rect2(middle - drawn / 2, drawn);
            if (p.FlipX)
                rect.Size = rect.Size with { X = -rect.Size.X };
            if (p.FlipY)
                rect.Size = rect.Size with { Y = -rect.Size.Y };
            canvas.DrawTextureRectRegion(PictureOf(p), rect, new Rect2(Vector2.Zero, size * Enlarge));
        }
    }

    /// <summary>
    /// Where the middle of a piece is seen. One that belongs to a cell keeps its distance to whoever stands there, in the
    /// size of the figures; one that flies about goes over the ground like a figure would.
    /// </summary>
    public static (Vector2 Middle, float Dot) OnMap(IMapView map, SpellPiece p)
    {
        var middle = new Vector2(p.X + p.Width / 2f, p.Y + p.Height / 2f);
        var feet = new Vector2(0, FeetBelowMiddle * map.DotSize);
        if (p.At is { } c)
            return (map.PointOf(new Vector2(c.X, c.Y)) - feet
                + (middle - new Vector2(c.X * CellSize + Middle, c.Y * CellSize + Middle)) * map.DotSize, map.DotSize);
        return (map.PointOf((middle - new Vector2(Middle, Middle)) / CellSize) - feet, map.DotSize);
    }

    /// <summary>The entry of IMG.DAT with a spell's picture (0x06075694).</summary>
    static string EntryOf(int spell, bool onStage) => spell switch
    {
        Spells.Fireball when onStage => "09r",          // the thunder's in red
        Spells.Again when onStage => "24",
        Spells.MagicArrow or Spells.Fireball => "07",
        Spells.Thunder => "09",
        Spells.TurnUndead => "13",
        Spells.Protection1 or Spells.Protection2 => "18",
        Spells.Attack1 or Spells.Attack2 => "19",
        Spells.Resist => "20",
        Spells.Quick => "21",
        Spells.Charm => "23",
        _ => "15",
    };

    Texture2D PictureOf(SpellPiece p)
    {
        var (entry, tile) = p.Tile >= SpellShow.Explosion ? (Explosion, p.Tile - SpellShow.Explosion) : (EntryOf(_spell, _onStage), p.Tile);
        bool mesh = _spell == Spells.Thunder && entry != Explosion && (p.Width, p.Height) != (Speck, Speck);
        string name = $"magic/{entry}_{tile:000}.png";
        if (!Textures.TryGetValue((name, mesh), out var t))
            Textures[(name, mesh)] = t = mesh ? Meshed(Assets.Dots(name, 1)) : Assets.Dots(name, 1);
        return t;
    }

    /// <summary>The original leaves out every other dot of the bolts, like a chessboard.</summary>
    static ImageTexture Meshed(ImageTexture picture)
    {
        var image = picture.GetImage();
        for (int y = 0; y < image.GetHeight(); y++)
            for (int x = 0; x < image.GetWidth(); x++)
                if ((x / Enlarge + y / Enlarge) % 2 == 1)
                    image.SetPixel(x, y, Colors.Transparent);
        return ImageTexture.CreateFromImage(image);
    }
}
