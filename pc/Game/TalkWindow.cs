using System.Text.Json;
using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The window in which people talk: portrait with moving eyes and mouth, name and text.</summary>
public partial class TalkWindow : Control
{
    const int TextSize = 48, FaceScale = 2;
    const double LettersPerSecond = 40;
    /// <summary>The original's speed of blinking and speaking was not measured.</summary>
    const double MouthTime = .11, BlinkEvery = 3.4, BlinkTime = .07;

    static readonly Dictionary<string, string?[]> Faces = Json<Dictionary<string, string?[]>>("portraits/scenarios.json");
    static readonly Dictionary<string, Movement> Movements = Json<Dictionary<string, Movement>>("portraits/movement/pieces.json");

    sealed record Piece(string File, int X, int Y);
    sealed record Movement(Piece?[]? Eyes, Piece?[]? Mouth);

    static T Json<T>(string file) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(Assets.File(file)), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    readonly TextureRect _face = Layer(), _eyes = Layer(), _mouth = Layer();
    readonly PanelContainer _box = new();
    readonly Label _name = Skin.Label("", Skin.Yellow, TextSize), _text = Skin.Label("", null, TextSize);
    readonly TextureRect _next = Skin.Picture(Assets.Dots("window/next_mark.png", 3), new Vector2(48, 24));
    string? _picture;
    double _time, _letters;
    TaskCompletionSource? _read;

    static TextureRect Layer() => new() { MouseFilter = MouseFilterEnum.Ignore };

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        foreach (var layer in new[] { _face, _eyes, _mouth })
            AddChild(layer);
        AddChild(_box);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 0);
        rows.AddChild(_name);
        rows.AddChild(_text);
        _box.AddChild(rows);
        _next.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        _next.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        _box.AddChild(_next);
        Visible = false;
    }

    static string? PictureOf(int scenario, int face) =>
        face > 0 && Faces.TryGetValue(scenario.ToString(), out var list) && face <= list.Length ? list[face - 1] : null;

    public bool IsReading => _read != null;

    /// <summary>Shows one page and returns when the reader goes on.</summary>
    public async Task Page(int scenario, Speaker who, string name, string text)
    {
        _picture = PictureOf(scenario, who.Face);
        _box.AddThemeStyleboxOverride("panel", Skin.Window((WindowColour)who.Colour));
        _name.Text = name;
        _name.Visible = name != "";
        _text.Text = text;
        _text.VisibleCharacters = 0;
        _letters = _time = 0;
        Place();
        Visible = true;
        _read = new TaskCompletionSource();
        await _read.Task;
    }

    public void Close() => Visible = false;

    void Place()
    {
        var screen = GetViewportRect().Size;
        float left = 60;
        foreach (var layer in new[] { _face, _eyes, _mouth })
            layer.Texture = null;
        if (_picture != null)
        {
            _face.Texture = Assets.Dots($"portraits/{_picture}.png", FaceScale);
            var size = _face.Texture.GetSize();
            _face.Size = size;
            _face.Position = new Vector2(24, screen.Y - size.Y);
            left = 24 + size.X - 24;
        }
        _box.Size = new Vector2(screen.X - left - 40, 288);
        _box.Position = new Vector2(left, screen.Y - 288 - 24);
    }

    public override void _Process(double delta)
    {
        if (!Visible || _read == null)
            return;
        _time += delta;
        _letters += delta * LettersPerSecond;
        int all = _text.GetTotalCharacterCount();
        bool speaking = _letters < all;
        _text.VisibleCharacters = speaking ? (int)_letters : -1;
        _next.Modulate = new Color(1, 1, 1, !speaking && _time % .55 < .3 ? 1 : 0);
        Move(speaking);
        if (Pace.Skipping && !speaking)
            GoOn();
    }

    void Move(bool speaking)
    {
        if (_picture == null || !Movements.TryGetValue(_picture, out var m))
            return;
        // mouth: shut, half open, open, half open
        int beat = (int)(_time / MouthTime) % 4;
        Set(_mouth, m.Mouth, !speaking || beat == 0 ? -1 : beat == 2 ? 1 : 0);
        double blink = _time % BlinkEvery - 1;
        int eye = blink < 0 || blink > 3 * BlinkTime ? -1 : blink < BlinkTime || blink > 2 * BlinkTime ? 0 : 1;
        Set(_eyes, m.Eyes, eye);
    }

    void Set(TextureRect layer, Piece?[]? pieces, int n)
    {
        layer.Texture = null;
        if (pieces == null || n < 0 || n >= pieces.Length || pieces[n] is not { } p)
            return;
        layer.Texture = Assets.Dots($"portraits/movement/{p.File}", FaceScale);
        layer.Size = layer.Texture.GetSize();
        layer.Position = _face.Position + new Vector2(p.X, p.Y) * FaceScale;
    }

    public override void _Input(InputEvent e)
    {
        if (_read == null || !Pace.IsConfirm(e))
            return;
        GetViewport().SetInputAsHandled();
        if (_letters < _text.GetTotalCharacterCount())
            _letters = int.MaxValue;
        else
            GoOn();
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
    public static bool Skipping => !Held && (Automatic || Input.IsKeyPressed(Key.Ctrl));

    public static bool IsConfirm(InputEvent e) => e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }
        or InputEventKey { Keycode: Key.Enter or Key.KpEnter or Key.Space or Key.Z, Pressed: true, Echo: false };

    public static async Task Seconds(Node node, double seconds)
    {
        if (Skipping)
            seconds /= 8;
        if (seconds > 0)
            await node.ToSignal(node.GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
    }

    public static async Task Frame(Node node) => await node.ToSignal(node.GetTree(), SceneTree.SignalName.ProcessFrame);
}
