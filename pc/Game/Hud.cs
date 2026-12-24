using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>What stands over the map all the time: the status bar and the windows that announce a turn.</summary>
public partial class Hud(MapScene scene, Texts texts, Func<Vector2, Vector2> pointOf) : Control
{
    public Hud() : this(null!, null!, null!) { }

    readonly StatusBar _bar = new(scene, texts);
    readonly PanelContainer _banner = Skin.Panel(WindowColour.Player);
    readonly Control _announced = new() { MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.Nearest };
    string _words = "";

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_bar);
        AddChild(new Foresight(scene, texts, pointOf));
        _announced.Draw += () => LargeLetters.Draw(_announced, _words, new Vector2(OrderWindows.Tile, OrderWindows.Tile) - _announced.Position, OrderWindows.Tile);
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
        var label = Skin.Label(text, null, Skin.Fitting(text, 10 * OrderWindows.Tile, OrderWindows.LargeText));
        (label.HorizontalAlignment, label.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        box.AddChild(label);
        AddChild(box);
        OrderWindows.Place(box, 14, 6, 12, 4);
        await meanwhile();
        box.QueueFree();
    }

    /// <summary>0x0603C728: the first thing after the opening scene, and after loading; a button ends it.</summary>
    public async Task ScenarioBanner(int chapter)
    {
        const int extra = 21, longest = 120;
        var reader = new Reader { AlsoCancel = true };
        AddChild(reader);
        await Task.WhenAny(Banner($"SCENARIO {(chapter > extra ? $"X{chapter - extra}" : $"{chapter,2}")}", 24, longest / 60.0), reader.Done);
        _banner.Visible = false;
        reader.QueueFree();
    }

    /// <summary>0x0603C864, 0x0603C9A8: a window of 4 tiles' height in the middle.</summary>
    /// <param name="words">In the large letters, each two tiles wide.</param>
    /// <param name="across">Its width in tiles.</param>
    public async Task Banner(string words, int across, double seconds)
    {
        const int row = 11, down = 4;
        Sounds.Effect(Sounds.Opened);
        _words = words;
        _announced.QueueRedraw();
        OrderWindows.Place(_banner, (OrderWindows.Across - across) / 2, row, across, down);
        _banner.Visible = true;
        int turn = ++_shown;
        await Pace.Seconds(this, seconds);
        if (turn == _shown)                     // another one may have come since
            _banner.Visible = false;
    }

    int _shown;
}
