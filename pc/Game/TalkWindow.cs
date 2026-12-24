using System.Text.Json;
using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The window in which people talk: portrait with moving eyes and mouth, name and text.</summary>
public partial class TalkWindow : Control
{
    const int TextSize = OrderWindows.LargeText, FaceScale = 2, BoxHeight = 320, Below = StatusBar.Height + 4, Rim = 10, AboveFace = 4;
    /// <summary>So much of the screen's height lies behind the window.</summary>
    public const int Covered = BoxHeight + Below;
    /// <summary>In tiles, as in the original: 33 wide from column 4 on, the words two tiles from its edge.</summary>
    const int Column = 4, Across = 33, Inset = 2;
    /// <summary>The window lies in a layer of its own, for the answers that hide a part of it.</summary>
    public CanvasGroup Layer { get; } = Skin.Layer();
    /// <summary>
    /// 0x0603CCB0: every portrait has a point of its own, which comes to (0x6F, 0x6C) of the screen, just inside the window that
    /// begins at dot 32. So all of them stand on the window, and the top of the tallest is above the screen. Here (the user's wish, 2026-12-25) the
    /// tallest stand lower instead, a part of the chest behind the window, so that no helmet is cut off.
    /// </summary>
    const int PointFromWindow = 0x6F - 32, UsualPoint = 63, FaceDot = 2 * FaceScale;
    static readonly Dictionary<string, int[]> Points = File.Exists(Assets.File("portraits/points.json")) ? Json<Dictionary<string, int[]>>("portraits/points.json") : [];
    /// <summary>0x0603CCB0: a letter every five pictures of the screen; every four while a voice speaks (0x0602BCCC).</summary>
    const double SilentLetters = 60 / 5.0, SpokenLetters = 60 / 4.0;
    /// <summary>Eyes and mouth go on every third picture.</summary>
    const double FaceTime = 3 / 60.0;

    static readonly Dictionary<string, string?[]> Faces = Json<Dictionary<string, string?[]>>("portraits/scenarios.json");
    static readonly Dictionary<string, Movement> Movements = Json<Dictionary<string, Movement>>("portraits/movement/pieces.json");

    sealed record Piece(string File, int X, int Y);
    sealed record Movement(Piece?[]? Eyes, Piece?[]? Mouth);

    static T Json<T>(string file) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(Assets.File(file)), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    readonly TextureRect _face = new()
    {
        MouseFilter = MouseFilterEnum.Ignore, ClipContents = true, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Keep,
    };
    readonly PanelContainer _box = new() { Theme = Skin.Theme };
    readonly Label _name = Skin.Label("", Skin.Yellow, TextSize), _text = Skin.Label("", null, TextSize);
    readonly TextureRect _next = Skin.Picture(Skin.Mark(pointer: false, large: true), new Vector2(2, 1) * Tile);
    string? _picture;
    double _time, _letters, _faceTime;
    /// <summary>0 at rest, then 1 to 5: open, half, shut, half, open (the mouth the other way round).</summary>
    int _eyes, _mouth, _eyesHeld;
    bool _mouthHeld;
    TaskCompletionSource? _read;
    /// <summary>A line with a voice goes on by itself; whoever breaks the voice off goes on with a button.</summary>
    bool _voiced;
    /// <summary>Messages of the game show a portrait that does not speak.</summary>
    bool _still;
    /// <summary>A question waits for its answer only, not for a button (0x0603CCB0).</summary>
    bool _asks;
    double _silence;
    /// <summary>In the scenes after the last chapter the pages turn by themselves, buttons do nothing and no window is heard (0x0603CB64).</summary>
    public bool Unattended { get; init; }
    const double UnattendedRest = 0x4D / 60.0;
    bool FastText => Settings.Now.FastText && !Unattended;
    /// <summary>At the fast text setting the lines come whole; so many are to be seen, and so long until the next.</summary>
    int _lines;
    double _lineWaits;
    const double LineTime = 0x16 / 60.0;
    /// <summary>0x06013504: so long after letters and voice.</summary>
    public const double AfterVoice = 0x16 / 60.0;
    /// <summary>There too: two voices are cut off so long after the letters, because the recording goes on into the next line.</summary>
    public const double CutAfter = 0x3D / 60.0;

    /// <summary>The goddess's talk (0x0603CC90 for scenarios 99 and 100): along the bottom, without portrait, lower text and
    /// wider lines. The original takes eight pictures for a letter of hers; the user wants her as quick as everybody (2026-12-24).</summary>
    public bool OfGoddess { get; init; }
    const int Tile = OrderWindows.Tile;
    /// <summary>How high it is there, and how far down the text begins, in tiles.</summary>
    public float Down { get; set; } = 10;
    public int FirstRow { get; set; } = 2;
    public Vector2 Corner => _box.Position;
    readonly Control _above = new();

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_face);
        AddChild(Layer);
        Layer.AddChild(_box);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 0);
        rows.AddChild(_above);
        rows.AddChild(_name);
        _text.AddThemeConstantOverride("line_spacing", 0);
        if (OfGoddess)
        {
            _text.AddThemeConstantOverride("line_spacing", 2 * Tile - (int)Skin.Font.GetHeight(TextSize));
        }
        rows.AddChild(_text);
        var inset = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        inset.AddThemeConstantOverride("margin_left", Inset * Tile - (int)Skin.Window(WindowColour.Player).ContentMarginLeft);
        inset.AddChild(rows);
        _box.AddChild(inset);
        _next.Size = _next.CustomMinimumSize;
        Layer.AddChild(_next);
        Visible = false;
    }

    internal static string? PictureOf(int scenario, int face) =>
        face > 0 && Faces.TryGetValue(scenario.ToString(), out var list) && face <= list.Length ? list[face - 1] : null;

    string _whole = "";

    /// <summary>Fast text: another line when its time has come. Whether some are still missing.</summary>
    void NextLine(double delta)
    {
        var lines = _whole.Split('\n');
        if (_letters >= int.MaxValue || (_lineWaits -= delta) > 0 && !Pace.Hurries)
            return;
        _lineWaits = LineTime;
        if (++_lines >= lines.Length)
            _letters = _text.GetTotalCharacterCount();
        _text.Text = string.Join("\n", lines.Take(_lines));
    }

    public bool IsReading => _read != null;
    /// <summary>Letters are still appearing.</summary>
    public bool Speaking => Visible && _read != null && !AllThere;
    bool AllThere => FastText ? _lines >= _whole.Split('\n').Length || _letters >= int.MaxValue : _letters >= _text.GetTotalCharacterCount();

    /// <summary>Shows one page and returns when the reader goes on.</summary>
    /// <param name="voiced">A voice goes with it (<see cref="Sounds.Voice"/> has been called).</param>
    /// <param name="still">The mouth does not move.</param>
    /// <param name="asks">"Yes" and "no" come as soon as the letters are there.</param>
    public async Task Page(int scenario, Speaker who, string name, string text, bool voiced = false, bool still = false, bool asks = false)
    {
        if (!Visible && !voiced && !Unattended)
            Sounds.Effect(Sounds.Opened);
        (_voiced, _still, _asks, _silence) = (voiced, still, asks, 0);
        _picture = PictureOf(scenario, who.Face);
        _box.AddThemeStyleboxOverride("panel", Skin.Window((WindowColour)who.Colour));
        _name.Text = name;
        _name.Visible = name != "";
        _text.Text = _whole = text;
        _text.VisibleCharacters = 0;
        _letters = _time = _lineWaits = 0;
        _lines = 0;
        (_eyes, _mouth) = (0, 0);
        _next.Modulate = Colors.Transparent;            // not the last page's sign over the new, still empty one
        Place();
        Visible = true;
        _read = new TaskCompletionSource();
        await _read.Task;
    }

    public void Close() => Visible = false;

    /// <summary>A line that is there at once and does not wait: somebody else asks.</summary>
    public void Shows(string text, WindowColour colour)
    {
        _box.AddThemeStyleboxOverride("panel", Skin.Window(colour));
        (_name.Visible, _text.Text, _text.VisibleCharacters, _picture) = (false, _whole = text, -1, null);
        _next.Modulate = Colors.Transparent;
        Place();
        Visible = true;
    }

    void Place()
    {
        PlaceWindow();
        _next.Position = _box.Position + new Vector2(30 * Tile, _box.Size.Y - 2 * Tile);
    }

    void PlaceWindow()
    {
        var screen = GetViewportRect().Size;
        _face.Texture = null;
        float left = MathF.Round((screen.X - OrderWindows.Across * Tile) / 2) + Column * Tile;
        if (OfGoddess)
        {
            _above.CustomMinimumSize = new Vector2(0, FirstRow * Tile - _box.GetThemeStylebox("panel").GetMargin(Side.Top));
            _box.Size = new Vector2(Across * Tile, Down * Tile);
            _box.Position = new Vector2(left, screen.Y - _box.Size.Y);
            return;
        }
        if (_picture != null)
        {
            _face.Texture = Assets.Dots($"portraits/{_picture}.png", FaceScale);
            var size = _face.Texture.GetSize();
            int point = Points.TryGetValue(_picture, out var p) ? p[0] : UsualPoint;
            float foot = screen.Y - Covered + Rim, top = Math.Max(foot - size.Y, AboveFace);
            _face.Size = new Vector2(size.X, foot - top);        // the window lets the map through, but not him
            _face.Position = new Vector2(left + (PointFromWindow - point) * FaceDot, top);
        }
        _box.Size = new Vector2(Across * Tile, BoxHeight);
        _box.Position = new Vector2(left, screen.Y - Covered);
    }

    public override void _Process(double delta)
    {
        if (!Visible || _read == null)
            return;
        _time += delta;
        bool byLines = FastText && _lines < _whole.Split('\n').Length && _letters < int.MaxValue && !Pace.Skipping;
        if (byLines)
            NextLine(delta);
        else
        {
            _letters = Pace.Skipping ? int.MaxValue : _letters + delta * (_voiced ? SpokenLetters : SilentLetters);
            if (FastText)
                _text.Text = _whole;
        }
        int all = _text.GetTotalCharacterCount();
        bool speaking = byLines && _lines < _whole.Split('\n').Length || !FastText && _letters < all;
        _text.VisibleCharacters = speaking && !byLines ? (int)_letters : -1;
        _next.Modulate = new Color(1, 1, 1, !speaking && !_voiced && !_asks && !Unattended && _time % .55 < .3 ? 1 : 0);
        for (_faceTime += delta; _faceTime >= FaceTime; _faceTime -= FaceTime)
            Move(speaking && !_still);
        ShowFace();
        bool isCut = _voiced && Sounds.IsCut;
        if (!speaking && _voiced && (isCut || !Sounds.Speaking) && (_silence += delta) >= (isCut ? CutAfter : AfterVoice))
            GoOn();
        if (_read != null && !speaking && _asks && !_voiced)
            GoOn();
        if (_read != null && !speaking && Unattended && (_silence += delta) >= UnattendedRest)
            GoOn();
        if (_read != null && !speaking && (Pace.Skipping || Pace.Shown && !Sounds.Speaking && _letters > all + SilentLetters * .9))
            GoOn();
    }

    /// <summary>One step of the eyes (0x060155E4) and the mouth (0x060156D8).</summary>
    void Move(bool speaking)
    {
        const int shut = 3, last = 5;
        if (_eyes == 0)
            _eyes = Random.Shared.Next(20) == 0 ? 1 : 0;
        else if (_eyes != shut || --_eyesHeld <= 0)
            _eyes = _eyes == last ? 0 : _eyes + 1;
        if (_eyes == shut && _eyesHeld <= 0)
            _eyesHeld = Random.Shared.Next(4) + 4;

        if (!speaking)
            _mouth = 0;
        else if (_mouth == 0)
            (_mouth, _mouthHeld) = (Random.Shared.Next(3) == 0 ? 1 : 0, true);
        else if (_mouthHeld)
            _mouthHeld = false;
        else
            (_mouth, _mouthHeld) = (_mouth == last ? 0 : _mouth + 1, true);
    }

    void ShowFace()
    {
        if (_picture == null || !Movements.TryGetValue(_picture, out var m))
            return;
        // what is laid over the resting face: nothing, half, fully moved, half, nothing
        static int Over(int stage) => stage switch { 2 or 4 => 0, 3 => 1, _ => -1 };
        var over = new[] { PieceAt(m.Eyes, Over(_eyes)), PieceAt(m.Mouth, Over(_mouth)) }.OfType<Piece>();
        _face.Texture = Assets.Dots($"portraits/{_picture}.png", FaceScale,
            [.. over.Select(p => ($"portraits/movement/{p.File}", new Vector2I(p.X, p.Y)))]);
    }

    static Piece? PieceAt(Piece?[]? pieces, int n) => pieces != null && n >= 0 && n < pieces.Length ? pieces[n] : null;

    public override void _Input(InputEvent e)
    {
        if (Unattended)
            return;
        if (_read != null && _voiced && !Sounds.IsCut && Pace.IsCancel(e))
        {
            GetViewport().SetInputAsHandled();
            Sounds.Hush();
            _voiced = false;
        }
        if (_read == null || !Pace.IsConfirm(e))
            return;
        GetViewport().SetInputAsHandled();
        if (!AllThere)
            _letters = int.MaxValue;
        else if (!_voiced)
        {
            Sounds.Effect(Sounds.Choose);
            GoOn();
        }
    }

    public void GoOn()
    {
        var read = _read;
        _read = null;
        read?.TrySetResult();
    }
}

/// <summary>How fast things go: holding Ctrl hurries everything on, and checks run without waiting for anybody.</summary>
public static class Pace
{
    public static bool Automatic { get; set; }
    /// <summary>Automatic checks stop hurrying to take a picture.</summary>
    public static bool Held { get; set; }
    /// <summary>For films: pages turn by themselves once they are read.</summary>
    public static bool Shown { get; set; }
    public static bool Skipping => !Held && (Automatic || Input.IsKeyPressed(Key.Ctrl));

    public static bool IsConfirm(InputEvent e) => e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }
        or InputEventKey { Keycode: Key.Enter or Key.KpEnter or Key.Space or Key.Z, Pressed: true, Echo: false };

    public static bool IsCancel(InputEvent e) => e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }
        or InputEventKey { Keycode: Key.Escape or Key.X, Pressed: true, Echo: false };

    /// <summary>The button that takes back is held: walks and pauses of the text are shorter (0x0601A3A4, 0x0602CDCC).</summary>
    public static bool Hurries => Input.IsKeyPressed(Key.X) || Input.IsMouseButtonPressed(MouseButton.Right);

    public static async Task Seconds(Node node, double seconds)
    {
        if (Skipping)
            seconds /= 8;
        if (seconds > 0)
            await node.ToSignal(node.GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
    }

    public static async Task Frame(Node node) => await node.ToSignal(node.GetTree(), SceneTree.SignalName.ProcessFrame);
}
