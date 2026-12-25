using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>What the panel below a scene says about one side.</summary>
public sealed record PanelSide(Member Who, int Hp, string At, string Df, string Cover)
{
    /// <summary>0x06036BA0: the value and what is added to it; the ground's own cover and what the kind of troop has more or less.</summary>
    /// <param name="place">Where it counts as standing, if not in its own cell.</param>
    public static PanelSide Of(Battle battle, Member m, int hp, Cell? place = null)
    {
        var c = place ?? new Cell(m.X, m.Y);
        var v = Combat.Values(battle, m, c);
        int terrain = battle.Ground.TerrainAt(c), cover = battle.Tables.TerrainBase(terrain);
        int more = battle.Tables.TerrainDefence(battle.TroopType(m), terrain) - cover;
        return new(m, hp, $"{v.At,2}+{v.A,2}", $"{v.Df,2}+{v.D,2}", $"{cover,2}{(more < 0 ? '-' : '+')}{Math.Abs(more),2}%");
    }
}

/// <summary>
/// 0x06037FA8: the panel below fights and the scenes of spells. The groups stand in the original's columns; there is less
/// height than on its screen, so its signs are a little smaller and the lines closer together.
/// </summary>
public partial class FightPanel(GameTables tables, Texts texts) : OrnateFrame
{
    public FightPanel() : this(null!, null!) { }

    /// <summary>So many dots of the scene are not seen, to have a higher panel below.</summary>
    public const int CutOff = 24;
    /// <summary>The feet are drawn so far below the ground's own height.</summary>
    public const int GroundShift = 10;

    /// <summary>
    /// How many of them are missing at the upper end: only sky on flat ground, but on a hill or a castle wall somebody stands
    /// there, so then the picture begins as high as it can with the feet of the front row still above the panel.
    /// </summary>
    public static int CutAbove(Stage stage)
    {
        const int high = 90;
        int[] ground = [.. Enumerable.Range(0, Stage.Width).Select(stage.GroundAt)];
        return ground.Min() >= high ? CutOff : Math.Max(0, ground.Max() + GroundShift - (StageHeight - CutOff));
    }

    const int StageHeight = 136, HpDigits = 0x06074418, HpSide = 3, Column = 40, Sign = 32;
    const int NameSize = 48, GaugeTop = 42, NameTop = 69, HpTop = 110, MiddleTop = 136, ValuesTop = 204, ValueStep = 31;
    const float MiddleGap = 40, FaceSize = 256, FaceEdge = 40, FaceTop = 37;

    (PanelSide Side, int Gauge, int Name, int Hp, int Values)[] _sides = [];
    int[] _hp = [], _exp = [];
    bool _magic;
    Texture2D? _cells, _signs, _letters;

    /// <summary>The panel's place on a screen of this size.</summary>
    public static Rect2 PlaceOn(Vector2 screen)
    {
        float top = (StageHeight - CutOff) * screen.X / Stage.Width;
        return new(0, top, screen.X, screen.Y - top);
    }

    public void Empty(Vector2 screen)
    {
        foreach (var child in GetChildren())
            child.QueueFree();
        (Position, Size) = (PlaceOn(screen).Position, PlaceOn(screen).Size);
        (_sides, _hp, _exp) = ([], [], []);
        QueueRedraw();
    }

    /// <param name="spell">The scene of a spell: its sign instead of VS, and its name if it is not for one unit.</param>
    public void Show(Vector2 screen, int scenario, PanelSide left, PanelSide? right, int? spell = null)
    {
        Empty(screen);
        _cells ??= Assets.Texture("screen/cells.png");
        _signs ??= Assets.Texture("screen/fight_signs.png");
        _letters ??= Assets.Texture("screen/fight_letters.png");
        _magic = spell != null;
        int need = Needed(left);
        _sides = [(left, 18 * Column - (need + 2) * Sign, 11, 13, 12)];
        if (right != null)
            _sides = [.. _sides, (right, 22 * Column, 29, 24, 23)];
        (_hp, _exp) = ([.. _sides.Select(s => s.Side.Hp)], [.. _sides.Select(s => s.Side.Who.Unit.Exp)]);
        for (int i = 0; i < _sides.Length; i++)
        {
            var who = _sides[i].Side.Who;
            Skin.AddPortrait(this, TalkWindow.PictureOf(scenario, who.Unit.Face << 8 | who.Unit.SmallFace), new Rect2(i == 0 ? FaceEdge : Size.X - FaceEdge - FaceSize, FaceTop, FaceSize, FaceSize));
            const float width = 400;
            float name = _sides[i].Name * Column;
            string cls = texts.Class(who.Class);
            // the two longest would meet in the middle
            float outward = Math.Max(0, Skin.Font.GetStringSize(cls, fontSize: NameSize).X + MiddleGap / 2 - (Size.X / 2 - 11 * Column));
            Write(cls, i == 0 ? name - outward : name - width + outward, NameTop, width, i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right, NameSize);
        }
        Write("지형", 18 * Column, ValuesTop + 2 * ValueStep, 4 * Column, HorizontalAlignment.Center, Sign, Skin.Yellow);
        if (_magic)
            Write("마법", 18 * Column, MiddleTop, 4 * Column, HorizontalAlignment.Center, OrderWindows.LargeText);
        if (spell is { } n && right == null)
            Write(texts.Spell(n), 22 * Column, MiddleTop, 17 * Column, HorizontalAlignment.Center, OrderWindows.LargeText);
    }

    /// <summary>0x06042E50: four lines that begin 48 dots from the left.</summary>
    public void Tell(Vector2 screen, string caption)
    {
        const float lines = 4;
        Empty(screen);
        float left = 48 * Dot, top = Edge * Dot, step = (Size.Y - 2 * top) / lines;
        foreach (var (text, i) in caption.Split('\n').Select((t, i) => (t, i)))
            Write(text, left, top + i * step, Size.X - 2 * left, HorizontalAlignment.Left, NameSize);
    }

    /// <summary>0x06036A00: experience is the commander's, so the bar is as long as his class needs, whoever fights.</summary>
    int Needed(PanelSide side) => tables.ExpNeeded(side.Who.Unit[0].Class);

    /// <summary>0x060374AC: the bars once more after the fight, with what was gained in it.</summary>
    public void SetExp(int side, int exp)
    {
        _exp[side] = exp;
        QueueRedraw();
    }

    public void SetHp(int side, int hp)
    {
        if (side < _hp.Length && _hp[side] != hp)
        {
            _hp[side] = hp;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        base._Draw();
        if (_sides.Length == 0)
            return;
        // the picture of the signs: VS two tiles high, below it AT and DF
        const int across = 32, high = 16;
        const float left = 20 * Column - 2 * Sign;
        if (!_magic)
        {
            DrawTextureRectRegion(_signs!, new Rect2(left, MiddleTop, 4 * Sign, 2 * Sign), new Rect2(0, 0, across, high));
            Traces.Picture(this, _signs!, new Rect2(0, 0, across, high), new Rect2(left, MiddleTop, 4 * Sign, 2 * Sign), "VS");
        }
        for (int row = 0; row < 2; row++)
            DrawTextureRectRegion(_signs!, new Rect2(left, ValuesTop + row * ValueStep, 4 * Sign, Sign), new Rect2(0, high + row * Letters.Dots, across, Letters.Dots));
        for (int i = 0; i < _sides.Length; i++)
        {
            var (side, gauge, _, hp, values) = _sides[i];
            StatusBar.DrawGauge(this, _cells!, side.Who.Unit, Needed(side), new Vector2(gauge, GaugeTop), Sign, _exp[i]);
            float x = hp * Column + HpSide * (Column - Sign) / 2f;
            for (int k = 0; k < HpSide * HpSide; k++)
                Put(tables.U8(HpDigits + HpSide * HpSide * Math.Clamp(_hp[i], 0, 10) + k), x + k % HpSide * Sign, HpTop + k / HpSide * Sign);
            foreach (var (text, row) in new[] { (side.At, 0), (side.Df, 1), (side.Cover, 2) })
                for (int k = 0; k < text.Length; k++)
                    if (text[k] != ' ')
                        Put(text[k] switch { '+' => Letters.Plus, '-' => Letters.Minus, '%' => Letters.Percent, var c => Letters.Digits + c - '0' },
                            values * Column + 3 * (Column - Sign) + k * Sign, ValuesTop + row * ValueStep);
        }

        void Put(int tile, float x, float y)
        {
            const int inRow = 16;
            Rect2 place = new(x, y, Sign, Sign), part = new(tile % inRow * Letters.Dots, tile / inRow * Letters.Dots, Letters.Dots, Letters.Dots);
            DrawTextureRectRegion(_letters!, place, part);
            Traces.Picture(this, _letters!, part, place, "#", Traces.Kind.Sign);
        }
    }

    void Write(string text, float x, float y, float width, HorizontalAlignment align, int size, Color? colour = null)
    {
        var l = Skin.Label(text, colour, size);
        (l.Position, l.Size, l.HorizontalAlignment) = (new Vector2(x, y), new Vector2(width, size), align);
        AddChild(l);
    }
}
