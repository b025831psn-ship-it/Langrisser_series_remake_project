using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// The bar along the bottom of the map: the ground under the cursor and who stands there, else scenario and turn
/// (0x0601D840, 0x0601DED0). Five tiles high, as large a part of the screen as in the original; 10 more tiles than its 40 make
/// it as wide as the wide screen.
/// </summary>
public partial class StatusBar(MapScene scene, Texts texts) : Control
{
    public StatusBar() : this(null!, null!) { }

    const int Dot = 4, Tile = Letters.Dots * Dot, TextSize = 32, Across = 50, Down = 5;
    public const int Height = Down * Tile;
    /// <summary>Letters stand one tile inside the frame.</summary>
    const int Inside = 1;
    const int Gauge = 0xC4, GaugeEnd = 0xC3, GaugeStep = 8;
    static readonly int[] Scenario = [0x9A, 0x9B, 0x9C, 0x8D, 0x9D, 0x8C, 0x9E, 0x9F];

    readonly Texture2D _frame = Assets.Texture("screen/bar.png"), _cells = Assets.Texture("screen/cells.png");
    readonly Dictionary<string, Texture2D> _pictures = [];
    Cell _cell;

    /// <summary>
    /// The original's two lines stand below the middle of the bar; ours stand in it (the user's wish, 2026-12-24), so the bar of
    /// experience, there above them, is on the line of the names.
    /// </summary>
    const float Middle = Tile / 2f;
    /// <summary>So much higher the names and the bar beside them stand, clear of the values below.</summary>
    const int Clear = 2 * Dot;
    float _rise;

    /// <summary>During the opening scene there is no turn yet.</summary>
    public bool ShowsTurn { get; set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    /// <summary>The cell whose values are shown; it stays while there is no cursor.</summary>
    public void Point(Cell cell)
    {
        if (scene.Battle.Ground.Inside(cell))
            _cell = cell;
    }

    public override void _Process(double delta)
    {
        var screen = GetViewportRect().Size;
        Size = new Vector2(Across * Tile, Height);
        Position = new Vector2(MathF.Round((screen.X - Size.X) / 2), screen.Y - Height);
        QueueRedraw();
    }

    public override void _Draw()
    {
        const float dark = .3f;             // measured: the map shows through with seven tenths
        DrawRect(new Rect2(Tile / 2, Tile / 2, Size.X - Tile, Size.Y - Tile), new Color(0, 0, 0, dark));
        DrawFrame();
        var here = scene.PlacingOn.Contains(_cell) ? null : scene.SeenAt(_cell);
        // the signs of spells stand above the ground's picture and need the room
        _rise = here != null && Signs(here).Any(s => s.Shown) ? 0 : Middle;
        int terrain = scene.Battle.Ground.TerrainAt(_cell);
        if (Assets.Exists($"screen/terrain/{terrain:D2}.png"))
            DrawTextureRect(Picture($"screen/terrain/{terrain:D2}.png"), new Rect2(At(0, 1), 3 * Tile, 2 * Tile), false);
        int ground = scene.Battle.Tables.TerrainBase(terrain);
        if (here != null)
        {
            Number(ground, 4, 1, percent: true);
            ShowFigure(here, terrain, ground);
            return;
        }
        _rise = 0;                          // a single line is in the middle as it is
        Number(ground, 4, 1, percent: true);
        ShowScenario();
    }

    /// <summary>The original's frame, in tiles; plain ones are repeated on both sides of the ornaments.</summary>
    void DrawFrame()
    {
        const int plainLeft = 4, plainRight = 35;
        (int From, int Count, int Times)[] parts = [(0, plainLeft, 1), (plainLeft, 1, 4), (plainLeft + 1, 6, 1), (11, 1, 3), (12, 16, 1), (28, 1, 3), (29, 6, 1), (plainRight, 1, 4), (plainRight + 1, 4, 1)];
        int x = 0;
        foreach (var (from, count, times) in parts)
            for (int i = 0; i < times; i++, x += count)
                DrawTextureRectRegion(_frame, new Rect2(x * Tile, 0, count * Tile, Height),
                    new Rect2(from * Letters.Dots, 0, count * Letters.Dots, Down * Letters.Dots));
    }

    /// <summary>What spells do to somebody, and where the sign for it stands.</summary>
    static (bool Shown, int Tile, int X, int Y, Letters.Ink Ink)[] Signs(Member m)
    {
        var u = m.Unit;
        return
        [
            (u.Status.HasFlag(UnitStatus.Attack1), 0x25, 0, 0, Letters.Ink.Green), (u.Status.HasFlag(UnitStatus.Attack2), 0x26, 0, 0, Letters.Ink.Green),
            (u.Status.HasFlag(UnitStatus.Protection1), 0x27, 1, 0, Letters.Ink.Green), (u.Status.HasFlag(UnitStatus.Protection2), 0x28, 1, 0, Letters.Ink.Green),
            (u.Status.HasFlag(UnitStatus.Resist), 0x29, 2, 0, Letters.Ink.Green), (u.Status.HasFlag(UnitStatus.Quick), 0x2A, 3, 0, Letters.Ink.Green),
            (u.Status.HasFlag(UnitStatus.Zone), 0x2C, 5, 0, Letters.Ink.Yellow), (u.Status.HasFlag(UnitStatus.Decline), 0x2F, 7, 0, Letters.Ink.Yellow),
            (u.CharmedFrom != 0 && !u.Status.HasFlag(UnitStatus.Vampire), 0x2D, 7, 1, Letters.Ink.Yellow),
            (m.Has(MemberState.Sleep), 0x2B, 4, 0, Letters.Ink.Yellow), (m.Has(MemberState.Mute), 0x2E, 6, 0, Letters.Ink.Yellow),
        ];
    }

    const int LetterX = 0x8E;

    void ShowScenario()
    {
        for (int i = 0; i < Scenario.Length; i++)
            Sign(Scenario[i], 0xE + i, 1, Letters.Ink.Orange);
        int chapter = scene.Battle.Tables.Chapter(scene.Battle.Save.Scenario), hidden = chapter - scene.Battle.Edition.LastChapter;
        Number(hidden > 0 ? hidden : chapter, 0x17, 1);
        if (hidden > 0)
            Sign(LetterX, 0x17, 1, Letters.Ink.Green);
        if (!ShowsTurn)
            return;
        for (int i = 0; i < 4; i++)
            Sign(Letters.Turn + i, 0x1C + i, 1, Letters.Ink.Yellow);
        int turn = Math.Min(scene.Battle.Save.Turn, 999);
        if (turn >= 100)
            Sign(Letters.Digits + turn / 100, 0x20, 1);
        Number(turn % 100, 0x21, 1, zeros: turn >= 100);
    }

    void ShowFigure(Member m, int terrain, int ground)
    {
        var u = m.Unit;
        Number(scene.Battle.Tables.TerrainDefence(scene.Battle.TroopType(m), terrain) - ground, 3, 2, percent: true, sign: true);
        _rise = Middle;
        DrawTextureRect(scene.Figures.Icon(m, Facing.Right), new Rect2(new Vector2(At(8, 0).X - Tile, Tile), Vector2.One * 3 * Tile), false);
        // the bar of experience is on the line of the names here: a long name begins further to the left instead of under it
        float gauge = 0x1F - scene.Battle.Tables.ExpNeeded(m.Class);
        float Length(string t) => (Skin.Font.GetStringSize(t, fontSize: TextSize).X + Dot) / Tile;
        var (cls, name) = (texts.Class(m.Class), texts.Name(u.Id));
        float after = 0xB + Length(cls) + .5f, place = m.IsCommander ? Math.Max(after, Math.Min(0x15, gauge - Length(name) - .1f)) : 0x15;
        Write(cls, 0xB, 1);
        // three monsters are called what they are, and both words together would reach under the bar
        if (cls != name || place + Length(name) <= gauge)
            Write(name, place, 1);
        Sign(10, 0xB, 2);
        Sign(Letters.Digits + u.Level, 0xC, 2);
        var v = Combat.Values(scene.Battle, m, new Cell(m.X, m.Y));
        if (m.IsCommander)
            (v.At, v.Df) = Combat.Shown(scene.Battle, u);
        Sign(1, 0xE, 2, Letters.Ink.Yellow);
        Number(v.At, 0xF, 2);
        if (m.IsCommander)
        {
            Sign(3, 0x12, 2, Letters.Ink.Yellow);
            Number(v.Df, 0x13, 2);
            Hp(0x16);
            Sign(5, 0x1A, 2);
            Sign(6, 0x1B, 2);
            Number(u.Mp, 0x1C, 2);
            DrawGauge(this, _cells, u, scene.Battle.Tables.ExpNeeded(m.Class), At(0x1F - scene.Battle.Tables.ExpNeeded(m.Class), 1) - new Vector2(0, Clear), Tile);
            Item(u.Item1, 0x21);
            Item(u.Item2, 0x24);
        }
        else
        {
            Number(v.A, 0x11, 2, sign: true, zeros: true);
            Sign(3, 0x15, 2, Letters.Ink.Yellow);
            Number(v.Df, 0x16, 2);
            Number(v.D, 0x18, 2, sign: true, zeros: true);
            Hp(0x1C);
        }
        _rise = 0;
        foreach (var (shown, tile, x, y, ink) in Signs(m))
            if (shown)
                Sign(tile, x, y, ink);

        void Hp(int x)
        {
            Sign(8, x, 2, Letters.Ink.Yellow);
            Sign(9, x + 1, 2, Letters.Ink.Yellow);
            Sign(Letters.Digits + scene.HpOf(m), x + 2, 2);
        }
    }

    /// <summary>The additional tiles lie between ground, figure with its values, and things.</summary>
    static int Moved(float x) => x < 8 ? 1 : 5;
    Vector2 At(float x, int y) => new((x + Inside + Moved(x)) * Tile, (y + Inside) * Tile - _rise);

    void Sign(int tile, int x, int y, Letters.Ink ink = Letters.Ink.Green) => Letters.Draw(this, tile, At(x, y), Tile, ink);

    /// <summary>0x0601DB2C: two places, before them a sign if wanted.</summary>
    void Number(int n, int x, int y, bool percent = false, bool sign = false, bool zeros = false)
    {
        if (sign)
        {
            Sign(n < 0 ? Letters.Minus : Letters.Plus, x++, y);
            n = Math.Abs(n);
        }
        if (n >= 10 || zeros)
            Sign(Letters.Digits + n / 10, x, y);
        Sign(Letters.Digits + n % 10, x + 1, y);
        if (percent)
            Sign(Letters.Percent, x + 2, y);
    }

    void Write(string text, float x, int y)
    {
        var at = At(x, y) + new Vector2(0, Tile - 9 - Clear);
        Skin.Write(this, at, text, TextSize);
    }

    void Item(int item, int x)
    {
        if (item != 0)
        {
            var (picture, place) = (Picture(Sheet.PictureOf(item)), new Rect2(At(x + 4, 1), 2 * Tile, 2 * Tile));
            DrawTextureRect(picture, place, false);
            Traces.Picture(this, picture, new Rect2(Vector2.Zero, picture.GetSize()), place, "thing");
        }
    }

    Texture2D Picture(string file) => _pictures.TryGetValue(file, out var p) ? p : _pictures[file] = Assets.Texture(file);

    /// <summary>0x0601DCE8: one tile for every eight points of experience the class needs, filled in the colour of the side.</summary>
    public static void DrawGauge(CanvasItem on, Texture2D cells, Unit u, int needed, Vector2 at, float size, int? shown = null)
    {
        const int across = 16, player = 0xC5, friend = 0xCE, enemy = 0xD7;
        int full = u.Side switch { 1 => player, 3 => friend, _ => enemy }, exp = shown ?? u.Exp;
        Part(Gauge);
        for (int i = 0; i < needed; i++, exp = Math.Max(0, exp - GaugeStep))
            Part(full + Math.Min(exp, GaugeStep));
        Part(GaugeEnd);

        void Part(int tile)
        {
            Rect2 place = new(at, size, size), part = new(tile % across * Letters.Dots, tile / across * Letters.Dots, Letters.Dots, Letters.Dots);
            on.DrawTextureRectRegion(cells, place, part);
            Traces.Picture(on, cells, part, place, "gauge", Traces.Kind.Sign);
            at.X += size;
        }
    }
}
