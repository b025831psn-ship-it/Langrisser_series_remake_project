using Godot;

namespace Langrisser.Game;

/// <summary>Windows over the map that all lie in one layer, as in the original: an upper one hides what is below it.</summary>
public abstract partial class MapWindows : Control
{
    protected const int Side = OrderWindows.Tile;
    readonly CanvasGroup _page = new() { FitMargin = 40, ClearMargin = 40 };

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(_page);
        _page.Position = new Vector2(MathF.Round((GetViewportRect().Size.X - OrderWindows.Across * Side) / 2), 0);
    }

    /// <summary>A window at its place on the original's screen, but never over the status bar.</summary>
    protected Sheet Open(int column, int row, int across, int down, Action<Sheet> draw, bool silent = false)
    {
        float lowest = (GetViewportRect().Size.Y - StatusBar.Height - 10) / Side - down;
        var sheet = new Sheet(column, Math.Max(0, Math.Min(row - OrderWindows.RowsAbove, lowest)), across, down, draw) { Side = Side };
        _page.AddChild(sheet);
        if (!silent)
            Sounds.Effect(Sounds.Opened);
        return sheet;
    }

    protected void CloseAll()
    {
        foreach (var window in _page.GetChildren())
            window.QueueFree();
    }

    protected async Task Button()
    {
        var reader = new Reader { AlsoCancel = true };
        AddChild(reader);
        await reader.Done;
        reader.QueueFree();
        Sounds.Effect(Sounds.Decide);
    }
}
