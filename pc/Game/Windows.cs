using Godot;

namespace Langrisser.Game;

/// <summary>Opens menus and messages over everything else and waits for the answer.</summary>
public partial class Windows : Control
{
    /// <summary>Answers menus when nobody plays; gets what the menu is for and its lines.</summary>
    public static Func<string, IReadOnlyList<Choice>, int>? Automatic { get; set; }

    /// <summary>For the windows of the map, where an upper one hides what is below it.</summary>
    public CanvasGroup Layer { get; } = Skin.Layer();

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(Layer);
    }

    /// <param name="near">Where the window should open; without it, in the middle.</param>
    public async Task<int> Ask(string title, IReadOnlyList<Choice> choices, bool mayCancel = true, Vector2? near = null,
        WindowColour colour = WindowColour.Player, int start = 0, Action<int>? moved = null, bool quiet = false, bool onTitle = false)
    {
        var menu = new Menu(choices, title, mayCancel, colour, start);
        if (onTitle)
            menu.DressForTitle();
        if (moved != null)
            menu.Moved += moved;
        await Open(menu, near, quiet);
        int answer = await AnswerOf(menu, title);
        menu.QueueFree();
        return answer;
    }

    /// <summary>What the player chooses, or whoever plays instead of him.</summary>
    public async Task<int> AnswerOf(Menu menu, string title)
    {
        if (Pace.Automatic && Automatic != null)
        {
            await Pace.Frame(this);
            menu.Choose(Automatic(title, menu.Choices));
        }
        return await menu.Chosen;
    }

    /// <summary>The size is only known a frame later; until then the window stays unseen.</summary>
    /// <param name="quiet">Without the sound of a window that opens.</param>
    async Task Open(Control window, Vector2? near, bool quiet)
    {
        window.Modulate = Colors.Transparent;
        AddChild(window);
        await Pace.Frame(this);
        window.ResetSize();
        var (screen, size) = (GetViewportRect().Size, window.Size);
        window.Position = near is { } p ? p.Clamp(new Vector2(12, 90), screen - size - new Vector2(12, 12)) : (screen - size) / 2;
        window.Modulate = Colors.White;
        if (!quiet)
            Sounds.Effect(Sounds.Opened);
    }

    public Task<int> Ask(string title, params string[] lines) => Ask(title, [.. lines.Select(l => new Choice(l))]);

    /// <summary>A message in the middle, silent as the original's notices (0x06040828); it goes away by itself unless it has to be read.</summary>
    public async Task Tell(string text, WindowColour colour = WindowColour.Player, Texture2D? picture = null, double seconds = 1.6,
        int size = OrderWindows.LargeText)
    {
        var box = Skin.Panel(colour);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 20);
        box.AddChild(row);
        if (picture != null)
            row.AddChild(Skin.Picture(picture, new Vector2(96, 96)));
        var label = Skin.Label(text, null, size);
        label.HorizontalAlignment = picture == null ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        row.AddChild(label);
        await Open(box, null, quiet: true);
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
    /// <summary>The button that takes back goes on as well.</summary>
    public bool AlsoCancel { get; init; }
    public bool Cancelled { get; private set; }

    public override void _Process(double delta)
    {
        if (Pace.Skipping)
            _done.TrySetResult();
    }

    public override void _Input(InputEvent e)
    {
        if (!Pace.IsConfirm(e) && !(AlsoCancel && Pace.IsCancel(e)))
            return;
        GetViewport().SetInputAsHandled();
        Cancelled = Pace.IsCancel(e);
        _done.TrySetResult();
    }
}
