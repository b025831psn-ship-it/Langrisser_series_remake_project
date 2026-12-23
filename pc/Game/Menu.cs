using Godot;

namespace Langrisser.Game;

/// <summary>One line of a menu.</summary>
public sealed record Choice(string Text, bool Enabled = true, string Note = "", Texture2D? Picture = null);

/// <summary>A window with lines to choose from, by mouse or by keyboard.</summary>
public partial class Menu : PanelContainer
{
    public const int Cancelled = -1;

    readonly IReadOnlyList<Choice> _choices;
    readonly bool _mayCancel, _large;
    readonly List<Button> _buttons = [];
    readonly TaskCompletionSource<int> _done = new();
    readonly TextureRect _pointer;
    int _at;

    /// <summary>The line under the pointer changed.</summary>
    public event Action<int>? Moved;
    public IReadOnlyList<Choice> Choices => _choices;
    public Task<int> Chosen => _done.Task;

    public Menu() : this([], "") { }

    public Menu(IReadOnlyList<Choice> choices, string title, bool mayCancel = true, WindowColour colour = WindowColour.Player, int start = 0,
        bool large = false)
    {
        (_choices, _mayCancel, _at, _large) = (choices, mayCancel, start, large);
        AddThemeStyleboxOverride("panel", Skin.Window(colour));
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", large ? LargeGap : 2);
        AddChild(rows);
        if (title != "")
            rows.AddChild(Skin.Label(title, Skin.Yellow));
        for (int i = 0; i < choices.Count; i++)
            rows.AddChild(Row(i));
        _pointer = Skin.Picture(Skin.Mark(pointer: true, large), large ? 2 * PointerSize : PointerSize);
        _pointer.TopLevel = false;
    }

    static readonly Vector2 PointerSize = new(20, 40);
    /// <summary>Lines two tiles high and one tile apart, as the original's menus on the map.</summary>
    const int LargeRow = 80, LargeGap = 40;

    Button Row(int i)
    {
        var c = _choices[i];
        var b = new Button
        {
            Text = c.Text, Disabled = !c.Enabled, Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None,
            Icon = c.Picture, CustomMinimumSize = new Vector2(150, 0),
        };
        b.AddThemeConstantOverride("icon_max_width", 40);
        if (_large)
        {
            b.AddThemeFontSizeOverride("font_size", OrderWindows.LargeText);
            b.CustomMinimumSize = new Vector2(0, LargeRow);
        }
        if (c.Note != "")
        {
            var note = Skin.Label(c.Note, c.Enabled ? Skin.Green : Skin.Grey);
            note.HorizontalAlignment = HorizontalAlignment.Right;
            note.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            note.OffsetRight = -10;
            b.AddChild(note);
            var font = Skin.Font;
            b.CustomMinimumSize = new Vector2(font.GetStringSize(c.Text + "   " + c.Note, fontSize: Skin.TextSize).X + 60, 0);
        }
        b.Pressed += () => Decide(i);
        b.MouseEntered += () => MoveTo(i);
        _buttons.Add(b);
        return b;
    }

    public override void _Ready()
    {
        _pointer.Position = _large ? new Vector2(-6, 0) : new Vector2(6, -2);
        _pointer.SetSize(_large ? 2 * PointerSize : PointerSize);
        MoveTo(Math.Clamp(_at, 0, Math.Max(0, _choices.Count - 1)));
    }

    void MoveTo(int i)
    {
        if (_choices.Count == 0)
            return;
        _at = i;
        _pointer.GetParent()?.RemoveChild(_pointer);
        _buttons[i].AddChild(_pointer);
        Moved?.Invoke(i);
    }

    public override void _Input(InputEvent e)
    {
        if (_done.Task.IsCompleted || !IsVisibleInTree())
            return;
        switch (e)
        {
            case var _ when Pace.IsCancel(e):
                if (!_mayCancel)
                    return;
                GetViewport().SetInputAsHandled();
                Sounds.Effect(Sounds.Cancel);
                _done.TrySetResult(Cancelled);
                break;
            case InputEventKey { Keycode: Key.Up or Key.W, Pressed: true }: Step(-1); break;
            case InputEventKey { Keycode: Key.Down or Key.S, Pressed: true }: Step(1); break;
            case InputEventKey { Keycode: Key.Enter or Key.KpEnter or Key.Space or Key.Z, Pressed: true, Echo: false }:
                GetViewport().SetInputAsHandled();
                if (_choices.Count > 0 && _choices[_at].Enabled)
                    Decide(_at);
                break;
        }
    }

    void Step(int by)
    {
        GetViewport().SetInputAsHandled();
        if (_choices.Count > 0)
        {
            Sounds.Effect(Sounds.Choose);
            MoveTo((_at + by + _choices.Count) % _choices.Count);
        }
    }

    void Decide(int i)
    {
        Sounds.Effect(Sounds.Decide);
        _done.TrySetResult(i);
    }

    /// <summary>Chooses without a person, for checks.</summary>
    public void Choose(int i) => _done.TrySetResult(i);
}
