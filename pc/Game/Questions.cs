using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// The start of a new game (0x06010FEC): the goddess asks who the hero is, his record comes out of the answers, and if the
/// player likes it she offers to explain the rules of war.
/// </summary>
public partial class Questions(GameTables tables) : Control
{
    public Questions() : this(null!) { }

    const int Enlarge = 2, FaceX = 160, FaceY = 48, EyesX = 112, EyesY = 80, MouthY = 112;     // in the pictures' dots
    const int FrameWidth = 640, FrameHeight = 448;
    /// <summary>The steps are the original's; how long one of its drawings took was not measured.</summary>
    const double Drawing = 2 / 60.0;
    static readonly int[] Steps = [0, 1, 2, 1];

    readonly TextureRect _face = new() { MouseFilter = MouseFilterEnum.Ignore };
    readonly TalkWindow _talk = new() { OfGoddess = true };
    readonly Windows _windows = new();
    double _eyes = 80 * Drawing, _mouth;
    int _eyeStep, _mouthStep;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var back = new ColorRect { Color = new Color(.02f, .06f, .03f) };
        AddChild(back);
        back.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        float left = (GetViewportRect().Size.X - FrameWidth * Enlarge) / 2;
        for (int side = -1; side <= 1; side++)          // the frame goes on beside itself, mirrored and darker and darker
            AddChild(new TextureRect
            {
                Texture = Assets.Dots("goddess/frame.png", Enlarge), FlipH = side != 0, Position = new Vector2(left + side * FrameWidth * Enlarge, 0),
                MouseFilter = MouseFilterEnum.Ignore,
            });
        for (int side = 0; side <= 1; side++)
            AddChild(new TextureRect
            {
                Texture = new GradientTexture2D { Gradient = new Gradient { Colors = [Colors.Black with { A = .9f }, Colors.Black with { A = 0 }] } },
                FlipH = side == 1, Position = new Vector2(side * (left + FrameWidth * Enlarge), 0), Size = new Vector2(left, GetViewportRect().Size.Y),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore,
            });
        _face.Position = new Vector2(left + FaceX * Enlarge, FaceY * Enlarge);
        AddChild(_face);
        AddChild(_talk);
        AddChild(_windows);
    }

    /// <summary>Returns the game that begins with scenario 1.</summary>
    public async Task<SavedGame> Run()
    {
        Sounds.Music(Sounds.MusicTitle);
        SaveData save;
        while (true)
        {
            await Movies.Fade(this, toBlack: false, speed: 4);
            save = ScenarioStart.NewGame(tables);
            var battle = await Play(ScenarioFile.Questions, save);
            var hero = battle.Units[0];
            _talk.Close();
            if (await Likes(battle, hero))
                break;
            await Movies.Fade(this, toBlack: true);
            foreach (var curtain in GetChildren().OfType<ColorRect>().Skip(1))
                curtain.QueueFree();
        }
        await Play(ScenarioFile.AfterQuestions, save);
        _talk.Close();
        await Movies.Fade(this, toBlack: true);
        await Movies.Play(this, Movies.NewGame);
        (save.Scenario, save.Map) = (1, 1);
        return SavedGame.Of(save, DateTime.Now);
    }

    async Task<Battle> Play(int scenario, SaveData save)
    {
        var file = ScenarioFile.Load(Assets.Original, scenario);
        var texts = new Texts(tables, scenario);
        var battle = ScenarioStart.Create(tables, save, file, new Rng(0));
        foreach (var show in ScenarioStart.Begin(new ScenarioEvents(battle, file)))
            switch (show)
            {
                case Say s: await Talk(texts, scenario, s.Speaker, s.Text, s.Voices); break;
                case AskOfThree q:
                    _talk.Close();
                    q.Answer = await OrderWindows.AskOfThree(_windows, [.. q.Texts.Select(t => texts.Line("dialogue", t))], _talk.Corner);
                    break;
                case AskYesNo q:
                    await Talk(texts, scenario, q.Speaker, q.Text, q.Voices, asks: true);
                    q.Answer = await OrderWindows.AskYesNo(_windows, texts, _talk, BesideTalk);
                    break;
            }
        // the units again, now that the answers are in the hero's record
        return new Battle(tables, save, UnitLoader.Load(tables, save, file), new Ground(0, 0, [], []), new Rng(0));
    }

    async Task Talk(Texts texts, int scenario, Speaker who, int text, IReadOnlyList<int> voices, bool asks = false)
    {
        int n = 0;
        var pages = texts.Pages("dialogue", text).ToList();
        foreach (var page in pages)
        {
            if (n < voices.Count)
                Sounds.Voice(voices[n]);
            _talk.FirstRow = scenario == ScenarioFile.Questions || n == 0 ? 2 : 1;
            n++;
            await _talk.Page(scenario, who, texts.Name(who.Id), page, voiced: Sounds.Speaking, asks: asks && n == pages.Count);
            Sounds.Hush();
        }
    }

    /// <summary>"Yes" and "no" stand on the talk window's left end.</summary>
    Vector2 BesideTalk => _talk.Corner + new Vector2(-1, -7) * OrderWindows.Tile;

    /// <summary>The hero as the answers made him, and whether the player begins with him (the end of 0x06010FEC).</summary>
    async Task<bool> Likes(Battle battle, Unit hero)
    {
        var texts = new Texts(tables, ScenarioFile.Questions);
        // the wide screen has fewer rows than the original's: the talk is a little lower for once
        (_talk.Down, _talk.FirstRow) = (8.5f, 2);
        _talk.Shows(texts.System(0x65), WindowColour.Player);
        var about = new CommanderWindow(battle, hero, texts) { At = new Vector2(14, 1) * OrderWindows.Tile, Faces = 1 };
        _windows.Layer.AddChild(about);
        bool likes = await OrderWindows.AskYesNo(_windows, texts, _talk, BesideTalk) == 0;
        about.QueueFree();
        _talk.Close();
        _talk.Down = 10;
        return likes;
    }

    // ------------------------------------------------------------ her face

    public override void _Process(double delta)
    {
        if ((_eyes -= delta) <= 0)
        {
            _eyeStep = (_eyeStep + 1) % 4;
            _eyes = Drawing * (_eyeStep == 0 ? Random.Shared.Next(4) * 40 + 45 : 5);
        }
        if (!_talk.Speaking)
            (_mouthStep, _mouth) = (0, 10 * Drawing);
        else if ((_mouth -= delta) <= 0)
        {
            _mouthStep = (_mouthStep + 1) % 4;
            _mouth = Drawing * (Random.Shared.Next(4) * 2 + 6);
        }
        var over = new List<(string, Vector2I)>();
        if (Steps[_eyeStep] is > 0 and var e)
            over.Add(($"goddess/eyes{e}.png", new Vector2I(EyesX, EyesY)));
        if (Steps[_mouthStep] is > 0 and var m)
            over.Add(($"goddess/mouth{m}.png", new Vector2I(EyesX, MouthY)));
        _face.Texture = Assets.Dots("goddess/face.png", Enlarge, [.. over]);
    }
}
