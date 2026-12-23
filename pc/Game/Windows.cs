using Godot;

namespace Langrisser.Game;

/// <summary>Opens menus and messages over everything else and waits for the answer.</summary>
public partial class Windows : Control
{
    /// <summary>Answers menus when nobody plays; gets what the menu is for and its lines.</summary>
    public static Func<string, IReadOnlyList<Choice>, int>? Automatic { get; set; }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <param name="near">Where the window should open; without it, in the middle.</param>
    public async Task<int> Ask(string title, IReadOnlyList<Choice> choices, bool mayCancel = true, Vector2? near = null,
        WindowColour colour = WindowColour.Player, int start = 0, Action<int>? moved = null)
    {
        var menu = new Menu(choices, title, mayCancel, colour, start);
        if (moved != null)
            menu.Moved += moved;
        await Open(menu, near);
        if (Pace.Automatic && Automatic != null)
        {
            await Pace.Frame(this);
            menu.Choose(Automatic(title, choices));
        }
        int answer = await menu.Chosen;
        menu.QueueFree();
        return answer;
    }

    /// <summary>The size is only known a frame later; until then the window stays unseen.</summary>
    async Task Open(Control window, Vector2? near)
    {
        window.Modulate = Colors.Transparent;
        AddChild(window);
        await Pace.Frame(this);
        window.ResetSize();
        var (screen, size) = (GetViewportRect().Size, window.Size);
        window.Position = near is { } p ? p.Clamp(new Vector2(12, 90), screen - size - new Vector2(12, 12)) : (screen - size) / 2;
        window.Modulate = Colors.White;
    }

    public Task<int> Ask(string title, params string[] lines) => Ask(title, [.. lines.Select(l => new Choice(l))]);

    /// <summary>A message in the middle; it goes away by itself unless it has to be read.</summary>
    public async Task Tell(string text, WindowColour colour = WindowColour.Player, Texture2D? picture = null, double seconds = 1.6)
    {
        var box = Skin.Panel(colour);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 20);
        box.AddChild(row);
        if (picture != null)
            row.AddChild(Skin.Picture(picture, new Vector2(96, 96)));
        row.AddChild(Skin.Label(text));
        await Open(box, null);
        var reader = new Reader();
        AddChild(reader);
        await Task.WhenAny(reader.Done, seconds > 0 ? Pace.Seconds(this, seconds) : reader.Done);
        reader.QueueFree();
        box.QueueFree();
    }
}

/// <summary>Waits for a click or a key.</summary>
public partial class Reader : Node
{
    readonly TaskCompletionSource _done = new();
    public Task Done => _done.Task;

    public override void _Process(double delta)
    {
        if (Pace.Skipping)
            _done.TrySetResult();
    }

    public override void _Input(InputEvent e)
    {
        if (!Pace.IsConfirm(e))
            return;
        GetViewport().SetInputAsHandled();
        _done.TrySetResult();
    }
}
