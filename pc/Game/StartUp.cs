using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// What comes before the title of the game itself, as the disc's first program shows it (0.BIN, 0x060A85BC): the maker's
/// logo, the title of both games, and the choice between them. Everything lies in data/start.
/// </summary>
public partial class StartUp : ColorRect
{
    const string Folder = "start";
    /// <summary>The movies by the original's numbers: the openings of both games and the logo.</summary>
    const int OpeningOfFirst = 17, OpeningOfSecond = 0, Logo = 30;
    /// <summary>Who does nothing for 600 pictures sees an opening. The sign is there for 32 pictures and away for 32.</summary>
    const double Patience = 600 * Pace.Picture, Blink = 32 * Pace.Picture;
    /// <summary>The original's screen in dots; everything is placed by them.</summary>
    const float Width = 320, Height = 224;
    /// <summary>
    /// Which of the two games can be played. The original begins on Langrisser I; until that one is finished it stays grey,
    /// is darker than the original's grey, and cannot be chosen (the user's decision, 2026-12-25).
    /// </summary>
    static readonly bool[] Playable = [false, true];
    const float NotReady = .5f;

    /// <summary>For checks, which begin with the title of the game: `--power-on` shows them this too.</summary>
    static readonly bool Wanted = OS.GetCmdlineUserArgs() is var args && (args.Length == 0 || args.Contains("--power-on"));

    readonly AspectRatioContainer _middle = new() { Ratio = Width / Height };
    readonly Control _board = new();
    readonly TextureRect _press, _arrow, _sign;
    readonly TextureRect[] _faces;
    TaskCompletionSource? _start, _chosen;
    int _choice = Array.IndexOf(Playable, true);

    public StartUp()
    {
        Color = Colors.Black;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _middle.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_middle);
        _middle.AddChild(_board);
        Place("title", new Rect2(0, 0, Width, Height));
        _press = Place("press", new Rect2(80, 152, 160, 16));
        _faces = [Place("face1", new Rect2(24, 96, 80, 80)), Place("face2", new Rect2(216, 96, 80, 80))];
        _arrow = Place("left", new Rect2(112, 112, 16, 32));
        _sign = Place("sign1", new Rect2(96, 152, 128, 16));
        _press.Visible = false;
        ShowChoice(false);
    }

    /// <summary>From power-on to the choice; returns whether it was shown. Without the pictures the game begins with its own title at once.</summary>
    public static async Task<bool> Run(Control screen)
    {
        if (!Wanted || !Assets.Exists($"{Folder}/title.png"))
            return false;
        var it = new StartUp();
        screen.AddChild(it);
        it._board.Visible = false;
        await Movies.Play(it, Logo, folder: Folder);
        it._board.Visible = true;
        await it.Title();
        await it.Choose();
        Assets.Choose(it._choice == 0 ? Edition.First : Edition.Second);
        await Movies.Fade(it, toBlack: true);
        it.QueueFree();
        return true;
    }

    /// <summary>The openings of I and II take turns until somebody presses a button, there or on the title.</summary>
    async Task Title()
    {
        for (bool first = true; ; first = !first)
        {
            Sounds.Music(Sounds.MusicTitle);
            await Movies.Fade(this, toBlack: false);
            _start = new TaskCompletionSource();
            var blinking = CreateTween().SetLoops();
            foreach (bool there in (bool[])[false, true])
            {
                blinking.TweenCallback(Callable.From(() => _press.Visible = there));
                blinking.TweenInterval(Blink);
            }
            bool started = await Task.WhenAny(_start.Task, Pace.Seconds(this, Patience)) == _start.Task;
            _start = null;
            blinking.Kill();
            if (started)
            {
                _press.Visible = false;
                Sounds.Effect(Sounds.Decide);
                return;
            }
            await Movies.Fade(this, toBlack: true);
            var dark = GetChild(-1);
            _press.Visible = false;
            bool broken = await (first ? Movies.Play(this, OpeningOfFirst, anyButton: true, folder: Folder) : Movies.Play(this, OpeningOfSecond, anyButton: true));
            if (broken)
                ShowChoice(true);       // goes straight on to it
            dark.QueueFree();
            if (!broken)
                continue;
            Sounds.Music(Sounds.MusicTitle);
            await Movies.Fade(this, toBlack: false);
            return;
        }
    }

    async Task Choose()
    {
        ShowChoice(true);
        _chosen = new TaskCompletionSource();
        await _chosen.Task;
        _chosen = null;
        Sounds.Effect(Sounds.Decide);
    }

    TextureRect Place(string name, Rect2 dots)
    {
        var picture = new TextureRect
        {
            Texture = Picture(name), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = dots.Position.X / Width, AnchorRight = dots.End.X / Width, AnchorTop = dots.Position.Y / Height, AnchorBottom = dots.End.Y / Height,
        };
        _board.AddChild(picture);
        return picture;
    }

    static ImageTexture Picture(string name) => Assets.Texture($"{Folder}/{name}.png");

    void ShowChoice(bool shown)
    {
        foreach (var part in (TextureRect[])[.. _faces, _arrow, _sign])
            part.Visible = shown;
        for (int i = 0; i < _faces.Length; i++)
        {
            _faces[i].Texture = Picture($"face{i + 1}{(i == _choice ? "" : "_grey")}");
            _faces[i].Modulate = Playable[i] ? Colors.White : Colors.White.Darkened(1 - NotReady);
        }
        _sign.Texture = Picture($"sign{_choice + 1}");
        _arrow.Texture = Picture(_choice == 0 ? "left" : "right");
        const float left = 112, right = 192, wide = 16;
        (_arrow.AnchorLeft, _arrow.AnchorRight) = _choice == 0 ? (left / Width, (left + wide) / Width) : (right / Width, (right + wide) / Width);
    }

    void Point(int game)
    {
        if (game == _choice)
            return;
        Sounds.Effect(Playable[game] ? Sounds.Choose : Sounds.Mistake);
        if (Playable[game])
            _choice = game;
        ShowChoice(true);
    }

    public override void _Input(InputEvent e)
    {
        bool confirm = Pace.IsConfirm(e);
        if (_start != null && (confirm || e is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false }))
            _start.TrySetResult();
        else if (_chosen != null && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            int hit = Array.FindIndex(_faces, f => f.GetGlobalRect().HasPoint(click.Position));
            if (hit >= 0)
                Point(hit);
            if (hit == _choice)
                _chosen.TrySetResult();
        }
        else if (_chosen != null && confirm)
            _chosen.TrySetResult();
        else if (_chosen != null && e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Left or Key.A or Key.Right or Key.D } k)
            Point(k.Keycode is Key.Left or Key.A ? 0 : 1);
        else
            return;
        GetViewport().SetInputAsHandled();
    }
}
