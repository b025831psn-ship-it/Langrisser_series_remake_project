using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The original's screen of 40 x 28 tiles in the middle of the window, for <see cref="Sheet"/>s to stand on.</summary>
public partial class SheetScreen : Control
{
    const int Across = 40, Down = 28;
    /// <summary>The windows are drawn together first, so that an upper one can take away what is below it.</summary>
    readonly CanvasGroup _page = Skin.Layer();

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_page);
        _page.Position = ((GetViewportRect().Size - new Vector2(Across, Down) * Sheet.Tile) / 2).Round();
    }

    /// <summary>`sounds`: the original opens some windows with a sound and some without (0x0603E6B0, 0x0603E70C).</summary>
    protected Sheet Open(int column, int row, int across, int down, Action<Sheet> draw, bool sounds = false, bool solid = false)
    {
        var sheet = new Sheet(column, row, across, down, draw, solid);
        _page.AddChild(sheet);
        if (sounds)
            Sounds.Effect(Sounds.Opened);
        return sheet;
    }

    protected Task Pictures(int n) => Pace.Pictures(this, n);

    /// <summary>0x0603F1EC and its like: lines that wait for a button.</summary>
    protected async Task<bool> Say(int row, int down, bool sounds, bool solid, params string[] lines)
    {
        int across = down < 8 ? 32 : 34, room = (int)((across - 2 * Sheet.Margin) * Sheet.Tile);
        const int single = 4;
        if (lines.Length == 1 && down > single)          // the original's window for three lines would be empty around one
            (row, down) = (row + down / 2 - 1, single);  // just under the name and class
        var box = Open((Across - across) / 2, row, across, down, s =>
        {
            for (int i = 0; i < lines.Length; i++)          // the Korean words are sometimes longer
                if (lines.Length == 1)
                    s.Line(lines[i], (down - 2) / 2f);
                else
                    s.Write(lines[i], Sheet.Margin, 1 + 2 * i, Fitting(s, lines[i], room));
        }, sounds, solid);
        var reader = new Reader { AlsoCancel = true };
        AddChild(reader);
        await reader.Done;
        reader.QueueFree();
        box.QueueFree();
        return !reader.Cancelled;
    }

    /// <summary>0: as large as everything else.</summary>
    static int Fitting(Sheet s, string line, float room) =>
        Skin.Font.GetStringSize(line, fontSize: Sheet.Large).X is var wide && wide > room ? (int)(Sheet.Large * room / wide) : 0;

    /// <summary>0x0603F27C: "no" is the first thing under the pointer.</summary>
    protected async Task<bool> Sure(Texts texts, bool solid, params string[] lines)
    {
        const int across = 34;
        string[] answers = [texts.System(2), texts.System(3)];
        var text = Open(3, 6, across, 8, s =>
        {
            for (int i = 0; i < lines.Length; i++)
                s.Write(lines[i], Sheet.Margin, 1 + 2 * i, Fitting(s, lines[i], (across - 2 * Sheet.Margin) * Sheet.Tile));
        }, solid: solid);
        var menu = Open(26, 11, 10, 6, s =>
        {
            for (int i = 0; i < answers.Length; i++)
                s.Write(answers[i], s.MiddleFor(answers), 1 + 2 * i);
        }, sounds: true, solid: solid);
        int answer = await menu.Choose(new(menu.MiddleFor(answers) - 1, 1, answers.Length), start: 1);
        text.QueueFree();
        menu.QueueFree();
        return answer == 0;
    }

    protected Task<bool> Message(string text, bool solid = true) => Say(6, 8, sounds: false, solid, text.Split('\n'));
}
