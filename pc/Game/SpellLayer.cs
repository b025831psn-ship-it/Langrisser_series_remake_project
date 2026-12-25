using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// The pieces of a spell over the map or the stage, with the remastered dots of the original's pictures. The original draws them all into
/// one picture, where the later ones cover the earlier ones, and mixes that picture half and half with what is behind.
/// </summary>
/// <param name="placeOf">The middle of a piece in the window, and how many pixels a dot has there.</param>
public partial class SpellLayer(GameTables tables, Func<SpellPiece, (Vector2 Middle, float Dot)> placeOf) : Node2D
{
    public SpellLayer() : this(null!, null!) { }

    const int Enlarge = 2;                      // the remastered pictures have twice as many dots as the original
    const int CellSize = 24, Middle = CellSize / 2;
    /// <summary>In the original a figure's feet are this far below the middle of its cell.</summary>
    const int FeetBelowMiddle = 11;
    const int Speck = 8;
    /// <summary>
    /// A mistake of the original that is not copied: with some rays of sleep it reads before its table (0x060758E8) and shows
    /// violet squares out of the cloud instead of a letter.
    /// </summary>
    const int Stray = 130;
    /// <summary>The entry of IMG.DAT with the explosion that several spells share.</summary>
    const string Explosion = "231";

    readonly CanvasGroup _group = new() { SelfModulate = Colors.White with { A = .5f }, FitMargin = 0, ClearMargin = 0 };
    readonly Pieces _pieces = new();
    readonly ColorRect _white = new()
    {
        MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, ZIndex = 100,            // over the panels, too
        Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
    };
    static readonly Dictionary<(string Entry, int Tile, int Width, int Height, bool Mesh), Texture2D> Textures = [];
    static readonly Dictionary<int, Texture2D> Mists = [];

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
        // 0x06047BD0
        bool solid = spell is Spells.Meteor or Spells.Earthquake or SpellShow.Summon || onStage && spell == Spells.Again;
        _group.SelfModulate = Colors.White with { A = solid ? 1 : .5f };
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

    /// <summary>The pieces of this moment once more, on something else.</summary>
    public void DrawOn(CanvasItem canvas) => DrawPieces(canvas);

    void DrawPieces(CanvasItem canvas)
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
            canvas.DrawTextureRect(PictureOf(p), rect, false);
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
        Spells.Meteor when onStage => "25",
        Spells.Zone when onStage => "09",
        Spells.Blast or SpellShow.Petrify => "08",
        Spells.Meteor => "10",
        Spells.Blizzard => "11",
        Spells.Tornado => "12",
        Spells.Earthquake => "14",
        Spells.Sleep => "16",
        Spells.Mute => "17",
        Spells.Zone or Spells.Teleport or SpellShow.Vanish or SpellShow.Appear => "22",
        Spells.Decline or SpellShow.Summon => "25",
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
        if (_spell == Spells.Sleep && !_onStage)
            return Mist(_now!.Turn);
        var (entry, tile) = p.Tile >= SpellShow.Explosion ? (Explosion, p.Tile - SpellShow.Explosion) : (EntryOf(_spell, _onStage), p.Tile);
        if (_spell == Spells.Sleep && tile >= Stray)
            tile = 0;
        bool mesh = _spell == Spells.Tornado || _spell == Spells.Thunder && entry != Explosion && (p.Width, p.Height) != (Speck, Speck);
        var key = (entry, tile, p.Width, p.Height, mesh);
        if (!Textures.TryGetValue(key, out var t))
        {
            var picture = Cut(entry, tile, p.Width, p.Height);
            Textures[key] = t = mesh ? Meshed(picture) : picture;
        }
        return t;
    }

    sealed record Sheet(string File, int Tile, int W, int H, bool Columns);
    static ILookup<string, Sheet>? _sheets;
    static readonly System.Text.Json.JsonSerializerOptions Names = new(System.Text.Json.JsonSerializerDefaults.Web);

    /// <summary>
    /// The original keeps the dots of an entry one behind the other, 64 to a tile, and reads them in any width it likes. So a
    /// piece is put together from the pictures that hold its dots; most lie in one picture of their own size.
    /// </summary>
    static ImageTexture Cut(string entry, int tile, int width, int height)
    {
        const int perTile = 64, column = 16;
        _sheets ??= System.Text.Json.JsonSerializer.Deserialize<Sheet[]>(System.IO.File.ReadAllBytes(Assets.File("magic/effects.json")), Names)!
            .ToLookup(s => s.File[..s.File.IndexOf('_')]);
        string name = $"magic/{entry}_{tile:000}.png";
        if (entry == Explosion || entry == "09r")
            return Assets.Dots(name, 1);
        var image = Image.CreateEmpty(width * Enlarge, height * Enlarge, false, Image.Format.Rgba8);
        foreach (var s in _sheets[entry])
        {
            int first = s.Tile * perTile, start = tile * perTile - first;
            if (start + width * height <= 0 || start >= s.W * s.H)
                continue;
            var from = Assets.Dots($"magic/{s.File}", 1).GetImage();
            for (int i = Math.Max(0, -start); i < width * height && start + i < s.W * s.H; i++)
            {
                int at = start + i, strip = s.Columns ? column : s.W;
                int x = at % strip + at / (strip * s.H) * strip, y = at / strip % s.H;
                image.BlitRect(from, new Rect2I(x * Enlarge, y * Enlarge, Enlarge, Enlarge), new Vector2I(i % width, i / width) * Enlarge);
            }
        }
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>0x060151D8: the cloud of sleep, whose picture holds the numbers of its colours; 14 of them go round.</summary>
    Texture2D Mist(int turn)
    {
        const int bank = 0x060707FC + 8 * 32, still = 2, round = 14;
        if (Mists.TryGetValue(turn, out var known))
            return known;
        var image = Assets.Dots("magic/16n_016.png", 1).GetImage();
        for (int y = 0; y < image.GetHeight(); y++)
            for (int x = 0; x < image.GetWidth(); x++)
                if (image.GetPixel(x, y) is { A: > 0 } c)
                {
                    int number = c.R8 / 16, v = new Colours(bank).In(tables, number < still ? number : still + (number - still + turn) % round);
                    image.SetPixel(x, y, Color.Color8((byte)((v & 31) << 3), (byte)((v >> 5 & 31) << 3), (byte)((v >> 10 & 31) << 3)));
                }
        return Mists[turn] = ImageTexture.CreateFromImage(image);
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
