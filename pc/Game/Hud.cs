using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>What stands over the map all the time: the status bar and the windows that announce a turn.</summary>
public partial class Hud(MapScene scene, Texts texts) : Control
{
    public Hud() : this(null!, null!) { }

    readonly StatusBar _bar = new(scene, texts);
    readonly PanelContainer _banner = Skin.Panel(WindowColour.Player);
    readonly Label _announced = Skin.Label("", null, OrderWindows.LargeText);

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_bar);
        _announced.HorizontalAlignment = HorizontalAlignment.Center;
        _announced.VerticalAlignment = VerticalAlignment.Center;
        _banner.AddChild(_announced);
        _banner.Visible = false;
        AddChild(_banner);
    }

    /// <param name="always">Also before the first turn.</param>
    public void ShowTurn(bool always = false) => _bar.ShowsTurn = always || scene.Battle.Save.Turn > 0;

    public void Point(Cell cell) => _bar.Point(cell);

    /// <summary>0x0602857C: a small window for as long as something takes.</summary>
    public async Task Notice(string text, Func<Task> meanwhile)
    {
        var box = Skin.Panel(WindowColour.Player);
        var label = Skin.Label(text, null, OrderWindows.LargeText * 3 / 4);
        (label.HorizontalAlignment, label.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        box.AddChild(label);
        AddChild(box);
        OrderWindows.Place(box, 14, 6, 12, 4);
        await meanwhile();
        box.QueueFree();
    }

    /// <summary>0x0603C864, 0x0603C9A8: a window of 4 tiles' height in the middle.</summary>
    /// <param name="across">Its width in tiles.</param>
    public async Task Banner(string text, int across, double seconds)
    {
        const int row = 11, down = 4;
        Sounds.Effect(Sounds.Opened);
        _announced.Text = text;
        OrderWindows.Place(_banner, (OrderWindows.Across - across) / 2, row, across, down);
        _banner.Visible = true;
        await Pace.Seconds(this, seconds);
        _banner.Visible = false;
    }
}
