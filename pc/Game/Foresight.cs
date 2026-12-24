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

    const int Tile = OrderWindows.Tile, Across = 26, Down = 5, TextSize = OrderWindows.LargeText, Row = 68, Top = 30;
    const int NameAt = 50, HpAt = 400, FallsAt = 712;

    readonly PanelContainer _box = Skin.Panel(WindowColour.Dark);
    readonly Control _lines = new() { MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.Nearest };
    (Member Attacker, Member Defender)? _shown;
    Outlook _outlook;

    public override void _Ready()
    {
        MouseFilter = _box.MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AddChild(_box);
        AddChild(_lines);
        _box.Size = Size = new Vector2(Across, Down) * Tile;
        _lines.Draw += () =>
        {
            if (_shown is not { } s)
                return;
            Line(s.Attacker, _outlook.Attacker, 0);
            Line(s.Defender, _outlook.Defender, 1);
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
        _outlook = Combat.Foresee(scene.Battle, attacker, defender, Settings.Now.FightScenes);
        var screen = GetViewportRect().Size;
        bool low = pointOf(new Vector2(defender.X, defender.Y)).Y < Size.Y + 3 * Tile;
        Position = new Vector2(MathF.Round((screen.X - Size.X) / 2), low ? screen.Y - StatusBar.Height - Size.Y - 10 : 10);
        _lines.QueueRedraw();
    }

    void Line(Member m, Foreseen end, int row)
    {
        string name = m.IsCommander ? texts.Name(m.Unit.Id) : texts.Class(m.Class);
        float y = Top + row * Row;
        Write(name, NameAt, y, (m.Unit.Side & 12) != 0 ? new Color(1, .62f, .55f) : new Color(.65f, .85f, 1));
        Write($"{m.Hp,2} ▶ {end.Hp,2}", HpAt, y, Colors.White);
        if (end.Falls > 0)
            Write($"격파 {end.Falls}%", FallsAt, y, Skin.Yellow);
    }

    void Write(string text, float x, float y, Color colour)
    {
        var at = new Vector2(x, y + TextSize * .84f + 2);
        _lines.DrawString(Skin.Font, at + new Vector2(2, 2), text, fontSize: TextSize, modulate: Colors.Black);
        _lines.DrawString(Skin.Font, at, text, fontSize: TextSize, modulate: colour);
    }
}
