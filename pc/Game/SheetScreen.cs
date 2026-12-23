using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The original's screen of 40 x 28 tiles in the middle of the window, for <see cref="Sheet"/>s to stand on.</summary>
public partial class SheetScreen : Control
{
    const int Across = 40, Down = 28;
    protected Control Page { get; } = new() { MouseFilter = MouseFilterEnum.Ignore };

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(Page);
        Page.Size = new Vector2(Across, Down) * Sheet.Tile;
        Page.Position = ((GetViewportRect().Size - Page.Size) / 2).Round();
    }

    /// <summary>`sounds`: the original opens some windows with a sound and some without (0x0603E6B0, 0x0603E70C).</summary>
    protected Sheet Open(int column, int row, int across, int down, Action<Sheet> draw, bool sounds = false, bool solid = false)
    {
        var sheet = new Sheet(column, row, across, down, draw, solid);
        Page.AddChild(sheet);
        if (sounds)
            Sounds.Effect(Sounds.Opened);
        return sheet;
    }

    protected Task Pictures(int n) => Pace.Seconds(this, n / 60.0);

    /// <summary>0x0603F1EC and its like: lines that wait for a button.</summary>
    protected async Task Say(int row, int down, bool sounds, bool solid, params string[] lines)
    {
        var box = Open(across: lines.Length > 0 && down < 8 ? 32 : 34, column: down < 8 ? 4 : 3, row: row, down: down, sounds: sounds, solid: solid,
            draw: s =>
            {
                for (int i = 0; i < lines.Length; i++)
                    s.Write(lines[i], 1, 1 + 2 * i);
            });
        var reader = new Reader { AlsoCancel = true };
        AddChild(reader);
        await reader.Done;
        reader.QueueFree();
        box.QueueFree();
    }

    protected Task Message(string text, bool solid = true) => Say(6, 8, sounds: false, solid, text.Split('\n'));
}
