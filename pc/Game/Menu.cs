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
        rows.AddThemeConstantOverride("separation", large ? 0 : 2);
        rows.Alignment = BoxContainer.AlignmentMode.Center;
        AddChild(rows);
        if (title != "")
            rows.AddChild(Skin.Label(title, Skin.Yellow));
        for (int i = 0; i < choices.Count; i++)
            rows.AddChild(Row(i));
        _pointer = Skin.Picture(Skin.Mark(pointer: true, large), large ? 2 * PointerSize : PointerSize);
        _pointer.TopLevel = false;
    }

    static readonly Vector2 PointerSize = new(20, 40);
    /// <summary>
    /// The original leaves half a letter between the lines of its menus, a line every three tiles. These letters are smaller, so
    /// two tiles are enough for the same look; with three the menus were empty (the user's wish, 2026-12-25).
    /// </summary>
    const int LargeRow = 80;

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
        _pointer.Position = _large ? new Vector2(_indent ?? -6, 0) : new Vector2(6, HasThemeStyleboxOverride("panel") && CustomMinimumSize.X > 0 ? 2 : -2);
        _pointer.SetSize(_large ? 2 * PointerSize : PointerSize);
        MoveTo(Math.Clamp(_at, 0, Math.Max(0, _choices.Count - 1)));
    }

    const int PointerWidth = 40, Apart = 6;

    float Widest => _choices.Max(c => Skin.Font.GetStringSize(c.Text, fontSize: OrderWindows.LargeText).X);
    float Inner => Size.X - GetThemeStylebox("panel").GetMargin(Side.Left) - GetThemeStylebox("panel").GetMargin(Side.Right);

    /// <summary>The lines, with the pointer before them, stand a little away from the window's left edge, or `middle`: in its middle.</summary>
    public void Indent(bool middle = false)
    {
        const int most = 28;
        float left = Mathf.Clamp(MathF.Round((Inner - Widest - PointerWidth) / 2), 0, middle ? Inner : most);
        Arrange(left, left + PointerWidth, HorizontalAlignment.Left);
    }

    /// <summary>The lines move together so that the whole window is not higher than that.</summary>
    public void Lower(float height)
    {
        var box = GetThemeStylebox("panel");
        float room = height - box.GetMargin(Side.Top) - box.GetMargin(Side.Bottom) - _choices.Count * LargeRow;
        ((VBoxContainer)GetChild(0)).AddThemeConstantOverride("separation", (int)(room / (_choices.Count - 1)));
        (CustomMinimumSize, Size) = (new Vector2(Size.X, height), new Vector2(Size.X, height));
    }

    /// <summary>Every line stands in the middle of the window, the pointer before the longest one.</summary>
    public void Center() => Arrange(MathF.Max(-12, MathF.Round((Inner - Widest) / 2) - PointerWidth - Apart), 0, HorizontalAlignment.Center);

    void Arrange(float pointer, float text, HorizontalAlignment alignment)
    {
        foreach (var b in _buttons)
        {
            b.Alignment = alignment;
            foreach (var state in new[] { "normal", "disabled", "focus", "hover", "pressed" })
            {
                var style = (StyleBox)b.GetThemeStylebox(state).Duplicate();
                (style.ContentMarginLeft, style.ContentMarginRight) = (text, 0);
                b.AddThemeStyleboxOverride(state, style);
            }
        }
        _indent = pointer;
        _pointer.Position = new Vector2(pointer, 0);
    }

    float? _indent;

    /// <summary>The small green window on the title picture (0x06010690), in dots of that picture.</summary>
    public Menu DressForTitle()
    {
        const int dot = 4, across = 75, row = 42, text = 8 * dot, left = 18 * dot;
        AddThemeStyleboxOverride("panel", Skin.TitleWindow(dot));
        CustomMinimumSize = new Vector2(across * dot, 0);
        ((VBoxContainer)GetChild(0)).AddThemeConstantOverride("separation", 0);
        var empty = new StyleBoxEmpty { ContentMarginLeft = left - 5 * dot };
        foreach (var b in _buttons)
        {
            foreach (var state in new[] { "normal", "disabled", "focus", "hover", "pressed", "hover_pressed" })
                b.AddThemeStyleboxOverride(state, empty);
            b.AddThemeFontSizeOverride("font_size", text);
            b.CustomMinimumSize = new Vector2(0, row);
            var shadow = Skin.Label(b.Text, new Color(.1f, 0, .12f), text);
            (shadow.ShowBehindParent, shadow.VerticalAlignment) = (true, VerticalAlignment.Center);
            shadow.Position = new Vector2(left - 5 * dot + dot, dot);
            shadow.CustomMinimumSize = new Vector2(0, row);
            b.AddChild(shadow);
            if (!b.Disabled)
                b.Material = new ShaderMaterial { Shader = Skin.TitleLetters };
        }
        _pointer.SelfModulate = new Color(1, .25f, .3f);
        return this;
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
