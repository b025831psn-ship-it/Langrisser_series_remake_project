using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Not in the original: while the player looks for somebody to attack, how the attack on the one under the cursor is likely
/// to end. It stands at the top of the screen, or above the status bar if the cursor is up there.
/// </summary>
public partial class Foresight(MapScene scene, Texts texts, Func<Vector2, Vector2> pointOf) : Control
{
    public Foresight() : this(null!, null!, null!) { }

    const int Tile = OrderWindows.Tile, High = 216, TextSize = OrderWindows.LargeText, Row = 70, Top = 38;
    /// <summary>So far words stand from the window's left and right edge, and the columns from each other.</summary>
    const int Inset = (int)(Sheet.Margin * Tile), Gap = 56;

    readonly PanelContainer _box = Skin.Panel(WindowColour.Dark);
    readonly Control _lines = new() { MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.Nearest };
    (Member Attacker, Member Defender)? _shown;
    /// <summary>Of the attacker, then of the one attacked: name, HP before and after, how likely he falls.</summary>
    readonly List<(string Name, string Hp, string Falls, Color Colour)> _rows = [];

    public override void _Ready()
    {
        MouseFilter = _box.MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AddChild(_box);
        AddChild(_lines);
        _lines.Draw += () =>
        {
            var columns = Columns();
            for (int i = 0; i < _rows.Count; i++)
            {
                var (name, hp, falls, colour) = _rows[i];
                Write(name, Inset, i, colour);
                Write(hp, columns.Hp, i, Colors.White);
                Write(falls, columns.Falls, i, Skin.Yellow);
            }
        };
    }

    public override void _Process(double delta)
    {
        (Member, Member)? now = Settings.Now.Foresees && scene.Attack is { } a && scene.Cursor is { } c
            && scene.Battle.At(c) is { } under && a.Targets.Contains(under) ? (a.Attacker, under) : null;
        Visible = now != null;
        if (now == _shown)
            return;
        _shown = now;
        if (now is not var (attacker, defender))
            return;
        var outlook = Combat.Foresee(scene.Battle, attacker, defender, Settings.Now.FightScenes);
        _rows.Clear();
        _rows.AddRange([Told(attacker, outlook.Attacker), Told(defender, outlook.Defender)]);
        _box.Size = Size = new Vector2(Columns().End, High);
        var screen = GetViewportRect().Size;
        bool low = pointOf(new Vector2(defender.X, defender.Y)).Y < Size.Y + 3 * Tile;
        Position = new Vector2(MathF.Round((screen.X - Size.X) / 2), low ? screen.Y - StatusBar.Height - Size.Y - 10 : 10);
        _lines.QueueRedraw();
    }

    (string, string, string, Color) Told(Member m, Foreseen end) =>
        (m.IsCommander ? texts.Name(m.Unit.Id) : texts.Class(m.Class), $"{m.Hp,2} ▶ {end.Hp,2}", end.Falls > 0 ? $"격파 {end.Falls}%" : "",
            (m.Unit.Side & 12) != 0 ? new Color(1, .62f, .55f) : new Color(.65f, .85f, 1));

    /// <summary>Where they begin: names are of very different length, so the window is as wide as its words need.</summary>
    (float Hp, float Falls, float End) Columns()
    {
        float Widest(Func<(string Name, string Hp, string Falls, Color), string> what) => _rows.Max(r => Skin.Font.GetStringSize(what(r), fontSize: TextSize).X);
        float hp = Inset + Widest(r => r.Name) + Gap, after = hp + Widest(r => r.Hp), falls = Widest(r => r.Falls);
        return (hp, after + Gap, (falls > 0 ? after + Gap + falls : after) + Inset);
    }

    void Write(string text, float x, int row, Color colour) =>
        Skin.Write(_lines, new Vector2(x, Top + row * Row + TextSize * .84f + 2), text, TextSize, colour);
}
