using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// A window of the original's preparations, filled tile by tile like there: places are tiles of 8 dots counted from the
/// window's own corner. What it shows is drawn anew by `draw` whenever <see cref="Fresh"/> asks for it.
/// </summary>
public partial class Sheet(float column, float row, int across, int down, Action<Sheet> draw, bool solid = false) : Control
{
    public Sheet() : this(0, 0, 1, 1, _ => { }) { }

    public const int Dot = 4, Tile = Letters.Dots * Dot, Small = 8 * Dot;
    /// <summary>As everywhere else: a line is two tiles high and the letters leave room above and below.</summary>
    public static int Large => OrderWindows.LargeText;
    static readonly Color Pale = new(1, 1, 1, .45f);

    /// <summary>A tile's side on the screen: over a map windows are as large as those of the battle.</summary>
    public int Side { get; init; } = Tile;

    readonly PanelContainer _box = Skin.Panel(WindowColour.Player);
    readonly Control _signs = new() { MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.Nearest };
    float _column = column;

    /// <summary>The window's left edge in tiles; windows swing sideways when a menu changes.</summary>
    public float Column
    {
        get => _column;
        set
        {
            _column = value;
            Position = new Vector2(value, row) * Side;
        }
    }

    public override void _Ready()
    {
        (Column, Size) = (_column, new Vector2(across, down) * Side);
        MouseFilter = MouseFilterEnum.Ignore;
        // the original has one layer for all windows: under this one only the map is seen
        AddChild(new ColorRect
        {
            Material = new ShaderMaterial { Shader = Skin.Nothing }, Position = Vector2.One * Dot, Size = Size - 2 * Dot * Vector2.One,
            MouseFilter = MouseFilterEnum.Ignore,
        });
        if (solid)                          // without a map behind it the colour is not mixed with anything
            AddChild(new ColorRect
            {
                Color = new Color(.03f, 0, .25f), Position = new Vector2(Dot, Dot) * 4, Size = Size - new Vector2(Dot, Dot) * 8,
                MouseFilter = MouseFilterEnum.Ignore,
            });
        _box.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_box);
        (_box.Position, _box.Size) = (Vector2.Zero, Size);
        _signs.Draw += () =>
        {
            draw(this);
            Shift(0);
            if (Pointer is { } at)
            {
                var place = new Rect2(at * Side, new Vector2(Side, 2 * Side));
                _signs.DrawTextureRect(Mark, place, false);
                Traces.Picture(_signs, Mark, new Rect2(Vector2.Zero, Mark.GetSize()), place, "pointer");
            }
        };
        AddChild(_signs);
    }

    static ImageTexture? _mark;
    static ImageTexture Mark => _mark ??= Skin.Mark(pointer: true, large: true);

    /// <summary>Where the orange pointer stands, in tiles.</summary>
    public Vector2? Pointer
    {
        get;
        set
        {
            field = value;
            Fresh();
        }
    }

    public void Fresh() => _signs.QueueRedraw();

    // ------------------------------------------------------------ what stands in it

    /// <summary>The font has more room above its letters than below: so much higher they stand in the middle of their two tiles.</summary>
    const int Raised = 5;

    public void Write(string text, float x, float y, int size = 0, bool pale = false, bool right = false, Color? colour = null)
    {
        float lower = size == 0 ? Side - Large / 2 : 0;         // in the middle of its two tiles
        size = size == 0 ? Large : size;
        var at = new Vector2(x, y) * Side + new Vector2(0, size * .84f + 2 + (lower > 0 ? lower - Raised : 0));
        if (right)
            at.X -= Skin.Font.GetStringSize(text, fontSize: size).X;
        Skin.Write(_signs, at, text, size, pale ? Pale : colour, shadow: !pale);
    }

    /// <summary>What is written from here on stands so many columns further to the right.</summary>
    public void Shift(float columns)
    {
        _signs.DrawSetTransform(new Vector2(columns * Side, 0));
        Traces.Shift(columns * Side);
    }

    /// <summary>So far a line stands from the frame; Korean words are shorter than the original's and need not cling to it.</summary>
    public const float Margin = 1.8f;

    /// <summary>
    /// A line that has the window for itself stands in its middle (the user's wish, 2026-12-25): the original's words filled such
    /// windows, the Korean ones are shorter. `left`: it belongs to what is below it and stands a little away from the left edge.
    /// </summary>
    public void Line(string text, float y, bool left = false)
    {
        int size = Skin.Fitting(text, (across - 2) * Side, Large);
        float width = Skin.Font.GetStringSize(text, fontSize: size).X / Side;
        Write(text, Mathf.Clamp((across - width) / 2, 1, left ? Margin : across), y, size == Large ? 0 : size);
    }

    /// <summary>The column where lines to choose from begin, with the pointer before them.</summary>
    public float ColumnFor(params IEnumerable<string> lines)
    {
        float widest = lines.Max(l => Skin.Font.GetStringSize(l, fontSize: Large).X) / Side;
        return Mathf.Clamp((across - widest + 1) / 2, 2, 1 + Margin);
    }

    /// <summary>The same for a small window with nothing else in it, yes and no: the lines and the pointer together stand in its middle.</summary>
    public float MiddleFor(params IEnumerable<string> lines)
    {
        float widest = lines.Max(l => Skin.Font.GetStringSize(l, fontSize: Large).X) / Side;
        return MathF.Max(2, (across - widest + 1) / 2);
    }

    /// <summary>In the original's own large letters.</summary>
    public void Capitals(string text, float x, float y) => LargeLetters.Draw(_signs, text, new Vector2(x, y) * Side + new Vector2(0, Side - Large / 2), Large / 2);

    public void Sign(int tile, float x, float y, Letters.Ink ink = Letters.Ink.Green, bool pale = false) =>
        Letters.Draw(_signs, tile, new Vector2(x, y) * Side, Side, ink, pale ? Pale.A : 1);

    public void Signs(float x, float y, Letters.Ink ink, params int[] tiles)
    {
        for (int i = 0; i < tiles.Length; i++)
            Sign(tiles[i], x + i, y, ink);
    }

    /// <summary>The last figure stands on `end`.</summary>
    public void Number(int n, int end, float y, bool zeros = false, bool pale = false)
    {
        string s = zeros ? $"{n:D2}" : $"{n}";
        for (int i = 0; i < s.Length; i++)
            Sign(Letters.Digits + s[i] - '0', end - s.Length + 1 + i, y, pale: pale);
    }

    const int LetterP = 9, SmallP = 0x28, TallDigits = 0x80, LowerHalves = 0x10;

    /// <summary>An amount as it is kept, a tenth of what is shown; the P stands on `end`.</summary>
    public void Price(int amount, int end, float y, bool hire = false, bool pale = false)
    {
        if (amount > 0)
            Number(amount, end - 2, y, pale: pale);
        Sign(Letters.Digits, end - 1, y, pale: pale);
        Sign(hire ? SmallP : LetterP, end, y, Letters.Ink.Yellow, pale);
    }

    /// <summary>Two tiles high; the last figure stands on `end`.</summary>
    public void TallNumber(int n, int end, float y)
    {
        string s = $"{n}";
        for (int i = 0; i < s.Length; i++)
        {
            Sign(TallDigits + s[i] - '0', end - s.Length + 1 + i, y);
            Sign(TallDigits + LowerHalves + s[i] - '0', end - s.Length + 1 + i, y + 1);
        }
    }

    /// <summary>The figures fill the lower part of their tiles: so much higher they stand level with the word before them.</summary>
    public void Money(int amount, int end, float y)
    {
        y -= .4f;
        string s = amount == 0 ? "0" : $"{amount}0";
        for (int i = 0; i < s.Length; i++)
        {
            Sign(TallDigits + s[i] - '0', end - s.Length + i, y);
            Sign(TallDigits + LowerHalves + s[i] - '0', end - s.Length + i, y + 1);
        }
        Sign(LetterP, end, y + 1, Letters.Ink.Yellow);
    }

    /// <summary>24 x 24 dots.</summary>
    public void Figure(Texture2D picture, float x, float y) => Picture(picture, new Rect2(new Vector2(x, y) * Side, new Vector2(3, 3) * Side), "figure");

    void Picture(Texture2D picture, Rect2 place, string what)
    {
        _signs.DrawTextureRect(picture, place, false);
        Traces.Picture(_signs, picture, new Rect2(Vector2.Zero, picture.GetSize()), place, what);
    }

    static readonly Dictionary<int, Texture2D> Things = [];

    /// <summary>0x0603F61C, 0x0601DD94: the two Holy Rods, items 13 and 14, share a picture, so all later ones are one lower.</summary>
    public static string PictureOf(int item) => $"icons/{(item < 14 ? item - 1 : item - 2):D2}.png";

    public void Thing(int item, float x, float y)
    {
        if (item is < 1 or > Trade.LastItem)
            return;
        if (!Things.TryGetValue(item, out var picture))
            Things[item] = picture = Assets.Texture(PictureOf(item));
        Picture(picture, new Rect2(new Vector2(x, y) * Side, new Vector2(2, 2) * Side), "thing");
    }

    static Texture2D? _cells;

    public void Gauge(Unit u, int needed, float x, float y) =>
        StatusBar.DrawGauge(_signs, _cells ??= Assets.Texture("screen/cells.png"), u, needed, new Vector2(x, y) * Side, Side);

    public void Shade(float x, float y, float wide, float high) =>
        _signs.DrawRect(new Rect2(new Vector2(x, y) * Side, new Vector2(wide, high) * Side), new Color(.03f, 0, .2f, .6f));

    // ------------------------------------------------------------ choosing a line

    public const int Cancelled = -1, Next = -2;

    /// <summary>What can be chosen: `Rows` lines on a page from `Row` on, `Step` tiles apart, the pointer in tile `Column`.</summary>
    public sealed record Lines(float Column, float Row, int Count, float Step = 2, int PerPage = 99)
    {
        public int Pages => Math.Max(1, (Count + PerPage - 1) / PerPage);
        public int On(int page) => Math.Min(PerPage, Count - page * PerPage);
        /// <summary>The pointer has moved.</summary>
        public Action<int>? Moved { get; init; }
        /// <summary>The key for more about a line.</summary>
        public Func<int, Task>? Explain { get; init; }
        public bool HasNext { get; init; }
    }

    Lines? _lines;
    TaskCompletionSource<int>? _done;
    public int At { get; private set; }
    public int Page => _lines == null ? 0 : At / _lines.PerPage;
    public int First => _lines == null ? 0 : Page * _lines.PerPage;

    /// <summary>0x0603EB28, 0x0603EE34. The line, or <see cref="Cancelled"/>, or <see cref="Next"/> for the next commander.</summary>
    public async Task<int> Choose(Lines lines, int start = 0)
    {
        _lines = lines;
        _done = new();
        MoveTo(Math.Clamp(start, 0, Math.Max(0, lines.Count - 1)));
        int answer = await _done.Task;
        _done = null;
        return answer;
    }

    /// <summary>The pointer stands at a line, but nothing can be chosen yet.</summary>
    public void Show(Lines lines, int at)
    {
        _lines = lines;
        MoveTo(at);
    }

    void MoveTo(int i)
    {
        At = i;
        Pointer = new Vector2(_lines!.Column, _lines.Row + _lines.Step * (i - First));
        _lines.Moved?.Invoke(i);
    }

    void Answer(int answer, int sound)
    {
        GetViewport().SetInputAsHandled();
        Sounds.Effect(sound);
        _done!.TrySetResult(answer);
    }

    int? LineAt(Vector2 point)
    {
        var at = (point - GlobalPosition) / Side;
        if (_lines == null || at.X < 0 || at.X > across || at.Y < _lines.Row)
            return null;
        int i = (int)((at.Y - _lines.Row) / _lines.Step);
        return i < _lines.On(Page) ? First + i : null;
    }

    public override void _Input(InputEvent e)
    {
        if (_done is not { Task.IsCompleted: false } || _lines is not { } lines)
            return;
        switch (e)
        {
            case InputEventMouseMotion m:
                if (LineAt(m.Position) is { } over && over != At)
                    MoveTo(over);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } b:
                GetViewport().SetInputAsHandled();
                if (LineAt(b.Position) is { } hit)
                {
                    MoveTo(hit);
                    Answer(hit, Sounds.Decide);
                }
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }: Turn(1); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }: Turn(-1); break;
            case var _ when Pace.IsCancel(e): Answer(Cancelled, Sounds.Cancel); break;
            case var _ when Pace.IsConfirm(e): Answer(At, Sounds.Decide); break;
            case InputEventKey { Keycode: Key.Up or Key.W, Pressed: true }: Step(-1); break;
            case InputEventKey { Keycode: Key.Down or Key.S, Pressed: true }: Step(1); break;
            case InputEventKey { Keycode: Key.Left or Key.A, Pressed: true }: Turn(-1); break;
            case InputEventKey { Keycode: Key.Right or Key.D, Pressed: true }: Turn(1); break;
            case InputEventKey { Keycode: Key.N, Pressed: true, Echo: false } when lines.HasNext: Answer(Next, Sounds.Cancel); break;
            case InputEventKey { Keycode: Key.C, Pressed: true, Echo: false } when lines.Explain != null: Explain(lines); break;
        }
    }

    void Step(int by)
    {
        GetViewport().SetInputAsHandled();
        int n = _lines!.On(Page);
        if (n < 2)
            return;
        Sounds.Effect(Sounds.Choose);
        MoveTo(First + (At - First + by + n) % n);
    }

    void Turn(int by)
    {
        GetViewport().SetInputAsHandled();
        if (_lines!.Pages < 2)
            return;
        Sounds.Effect(Sounds.Choose);
        int page = (Page + by + _lines.Pages) % _lines.Pages;
        MoveTo(Math.Min(page * _lines.PerPage + At - First, _lines.Count - 1));
    }

    async void Explain(Lines lines)
    {
        GetViewport().SetInputAsHandled();
        var waiting = _done;
        _done = null;
        await lines.Explain!(At);
        _done = waiting;
    }

    static readonly ImageTexture[] PageArrows = [Skin.PageArrow(back: true), Skin.PageArrow(back: false)];
    double _time;

    /// <summary>0x06038A50: the small arrows of a list with several pages come and go every 17 pictures.</summary>
    public void Arrows(int x)
    {
        if (_lines is not { Pages: > 1 } lines || !ArrowsShine)
            return;
        void Arrow(int which, float at, float y) => Picture(PageArrows[which], new Rect2(new Vector2(at, y) * Side, new Vector2(Side / 2f, Side)), "arrow");
        if (Page > 0)
            Arrow(0, x + .4f, lines.Row);
        if (Page < lines.Pages - 1)
            Arrow(1, x + .1f, down - 2);
    }

    bool ArrowsShine => (int)(_time * 60 / 17) % 2 == 0;

    public override void _Process(double delta)
    {
        bool shone = ArrowsShine;
        _time += delta;
        if (shone != ArrowsShine && _lines is { Pages: > 1 })
            Fresh();
    }
}
