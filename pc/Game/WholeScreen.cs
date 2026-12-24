using Godot;

namespace Langrisser.Game;

/// <summary>
/// A screen of the original without a map: a picture of 320 x 224 dots in the middle of the wide window, each dot four
/// pixels, and what stands on it in tiles of 8 dots. It comes out of the dark and goes back into it.
/// </summary>
public partial class WholeScreen : ColorRect
{
    protected const int Dot = 4, Tile = Letters.Dots * Dot, Across = 40, Down = 28, LargeText = 16 * Dot, SmallText = 8 * Dot;

    /// <summary>Everything is placed on this, in pixels from the picture's corner.</summary>
    protected Control Page { get; } = new() { Theme = Skin.Theme, Size = new Vector2(Across, Down) * Tile, MouseFilter = MouseFilterEnum.Ignore };
    readonly CanvasGroup _layer = Skin.Layer();
    readonly TextureRect _picture = new()
    {
        Size = new Vector2(Across, Down) * Tile, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore,
    };
    readonly ColorRect _dark = new() { Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };

    protected WholeScreen(string backdrop)
    {
        Color = Colors.Black;
        Backdrop = backdrop;
    }

    protected string Backdrop
    {
        set => _picture.Texture = Assets.Texture($"backdrops/{value}.png");
    }

    public WholeScreen() : this("13") { }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_picture);
        AddChild(_layer);
        _layer.AddChild(Page);
        _picture.Position = Page.Position = ((GetViewportRect().Size - Page.Size) / 2).Round();
        _dark.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_dark);
    }

    /// <summary>The picture behind everything loses brightness, 1 is as it was.</summary>
    protected float Brightness
    {
        set => _picture.Modulate = new Color(value, value, value);
    }

    /// <summary>`speed` as the original's fades count it: eight pictures each.</summary>
    protected Task Lighten(int speed) => Over(speed * 8, t => _dark.Color = Colors.Black with { A = 1 - t });
    protected Task Darken(int speed) => Over(speed * 8, t => _dark.Color = Colors.Black with { A = t });

    /// <summary>Calls `draw` with 0 to 1 during so many pictures.</summary>
    protected async Task Over(int pictures, Action<float> draw)
    {
        double all = pictures / 60.0 / (Pace.Skipping ? 8 : 1);
        for (double t = 0; t < all; t += GetProcessDeltaTime())
        {
            draw((float)(t / all));
            await Pace.Frame(this);
        }
        draw(1);
    }

    protected Task Pictures(int n) => Pace.Seconds(this, n / 60.0);

    protected PanelContainer Window(int column, int row, int across, int down)
    {
        var box = Skin.Covering(Skin.Panel(WindowColour.Player));
        (box.Position, box.Size) = (new Vector2(column, row) * Tile, new Vector2(across, down) * Tile);
        Page.AddChild(box);
        return box;
    }

    protected Label Write(Node on, string text, float column, float row, int size, Color? colour = null)
    {
        var label = Skin.Label(text, colour, size);
        label.Position = new Vector2(column, row) * Tile;
        on.AddChild(label);
        return label;
    }
}
