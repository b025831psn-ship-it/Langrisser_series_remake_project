using Godot;

namespace Langrisser.Game;

/// <summary>
/// The movies, by the original's numbers: 0 the opening, 1 before scenario 1, 2 to 16 and 26 in the story (0x060125BC).
/// Langrisser I has 17 and 18 for these two, and 19 and 20 in the story.
/// They lie in data/movies, made by tools/pcmovies.py; one that is not there is silently left out.
/// </summary>
public partial class Movies : CanvasLayer
{
    public static int Opening => Assets.IsFirst ? 17 : 0;
    public static int NewGame => Assets.IsFirst ? 18 : 1;

    /// <summary>Above everything else, also above the black of the story's fades.</summary>
    const int Top = 20;
    /// <summary>The original shows its movies on the whole television picture.</summary>
    const float Shape = 4 / 3f;
    /// <summary>0x060125BC: after the last picture the screen stays black for 21 pictures.</summary>
    const double BlackAfter = 21 * Pace.Picture;

    /// <summary>For checks: movies are also shown when nobody plays, with `--movies` after the script.</summary>
    static readonly bool EvenAlone = OS.GetCmdlineUserArgs().Contains("--movies");

    /// <summary>The words under the picture, for the original only speaks them, in Japanese.</summary>
    const int LetterSize = 48, LetterEdge = 12, UnderWords = 44;

    readonly TaskCompletionSource<bool> _done = new();
    readonly bool _anyButton;
    readonly Label _words = Skin.Label("", size: LetterSize);
    (double From, double To, string Text)[] _spoken = [];
    VideoStreamPlayer? _player;

    public Movies() : this(false) { }
    Movies(bool anyButton) => (_anyButton, Layer) = (anyButton, Top);

    /// <summary>A movie covers everything, so nothing behind it needs to be drawn.</summary>
    public static bool Showing { get; private set; }

    const string Usual = "movies";
    static string PathOf(int number, string folder) => Assets.File($"{folder}/{number:D2}.ogv");

    /// <summary>Shows a movie over everything and returns whether the player broke it off. The music ends with its beginning.</summary>
    /// <param name="anyButton">The opening ends with any button, all others only with the start button: Enter or Escape.</param>
    /// <param name="folder">Movies that must not come up in the story, which names some that the Saturn does not play, lie elsewhere.</param>
    public static async Task<bool> Play(Node over, int number, bool anyButton = false, string folder = Usual)
    {
        Sounds.Hush();
        Sounds.Music(-1);
        if (Pace.Automatic && !EvenAlone || !File.Exists(PathOf(number, folder)))
            return false;
        if (EvenAlone)
            GD.Print($"movie {number}");
        var screen = new Movies(anyButton);
        over.AddChild(screen);
        var player = screen.Fill(number, folder);
        Input.MouseMode = Input.MouseModeEnum.Hidden;
        player.Play();
        Showing = true;
        bool broken = await screen._done.Task;
        player.Stop();
        player.Visible = false;
        await Pace.Seconds(screen, BlackAfter);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Showing = false;
        screen.QueueFree();
        return broken;
    }

    /// <summary>The picture goes dark, or comes back from it; the black goes away with what it covers.
    /// 0x0601004C: a fade takes eight pictures times its speed, 2 around the title and the opening questions.</summary>
    public static async Task Fade(Control over, bool toBlack, int speed = 2)
    {
        var curtain = Black();
        over.AddChild(curtain);
        var tween = curtain.CreateTween();
        var (from, to) = toBlack ? (0f, 1f) : (1f, 0f);
        curtain.Color = Colors.Black with { A = from };
        tween.TweenProperty(curtain, "color:a", to, speed * 8 / 60.0);
        await curtain.ToSignal(tween, Tween.SignalName.Finished);
        if (!toBlack)
            curtain.QueueFree();
    }

    static ColorRect Black()
    {
        var black = new ColorRect { Color = Colors.Black };
        black.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return black;
    }

    VideoStreamPlayer Fill(int number, string folder)
    {
        var back = Black();
        AddChild(back);
        var middle = new AspectRatioContainer { Ratio = Shape };
        middle.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        back.AddChild(middle);
        var player = new VideoStreamPlayer { Stream = new VideoStreamTheora { File = PathOf(number, folder) }, Expand = true, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };  // the movies are in dots
        player.Finished += () => _done.TrySetResult(false);
        middle.AddChild(player);
        _words.HorizontalAlignment = HorizontalAlignment.Center;
        _words.VerticalAlignment = VerticalAlignment.Bottom;
        _words.AddThemeFontOverride("font", Skin.Font);         // nothing above a layer hands down the game's theme
        _words.AddThemeColorOverride("font_outline_color", Colors.Black);
        _words.AddThemeConstantOverride("outline_size", LetterEdge);
        _words.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _words.OffsetBottom = -UnderWords;
        back.AddChild(_words);
        _spoken = folder == Usual ? Texts.Spoken(number) : [];
        return _player = player;
    }

    public override void _Process(double delta)
    {
        double now = _player is { Visible: true } ? _player.StreamPosition : -1;
        string words = _spoken.FirstOrDefault(s => s.From <= now && now < s.To).Text ?? "";
        if (words != _words.Text)
            _words.Text = words;
    }

    public override void _Input(InputEvent e)
    {
        if (e is not (InputEventKey { Keycode: not Key.F11 } or InputEventMouseButton))
            return;
        GetViewport().SetInputAsHandled();
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter or Key.Escape }
            || _anyButton && (Pace.IsConfirm(e) || e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.X }
                or InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }))
            _done.TrySetResult(true);
    }
}
