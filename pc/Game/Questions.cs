using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// The start of a new game (0x06010FEC): the goddess asks who the hero is, his record comes out of the answers, and if the
/// player likes it she offers to explain the rules of war.
/// </summary>
public partial class Questions(GameTables tables, Figures figures) : Control
{
    public Questions() : this(null!, null!) { }

    const int Enlarge = 2, FaceX = 160, FaceY = 48, EyesX = 112, EyesY = 80, MouthY = 112;     // in the pictures' dots
    const int FrameWidth = 640, FrameHeight = 448;
    /// <summary>The steps are the original's; how long one of its drawings took was not measured.</summary>
    const double Drawing = 2 / 60.0;
    static readonly int[] Steps = [0, 1, 2, 1];

    readonly TextureRect _face = new() { MouseFilter = MouseFilterEnum.Ignore };
    readonly TalkWindow _talk = new();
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
        do
        {
            save = ScenarioStart.NewGame(tables);
            var hero = (await Play(ScenarioFile.Questions, save)).Units[0];
            _talk.Close();
            await _windows.Tell(About(hero, save), WindowColour.Dark, figures.Icon(hero[0]), seconds: 0);
        }
        while (await _windows.Ask("이 모습으로 시작하시겠습니까?", [new("예"), new("아니오, 다시 대답하기")], mayCancel: false) != 0);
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
        var near = new Vector2(GetViewportRect().Size.X * .62f, GetViewportRect().Size.Y * .3f);
        foreach (var show in ScenarioStart.Begin(new ScenarioEvents(battle, file)))
            switch (show)
            {
                case Say s: await Talk(texts, scenario, s.Speaker, s.Text, s.Voices); break;
                case AskOfThree q:
                    q.Answer = await _windows.Ask("", [.. q.Texts.Select(t => new Choice(texts.Line("dialogue", t)))], mayCancel: false, near: near);
                    break;
                case AskYesNo q:
                    await Talk(texts, scenario, q.Speaker, q.Text, q.Voices);
                    q.Answer = await _windows.Ask("", [new(texts.System(2)), new(texts.System(3))], mayCancel: false, near: near);
                    break;
            }
        // the units again, now that the answers are in the hero's record
        return new Battle(tables, save, UnitLoader.Load(tables, save, file), new Ground(0, 0, [], []), new Rng(0));
    }

    async Task Talk(Texts texts, int scenario, Speaker who, int text, IReadOnlyList<int> voices)
    {
        int n = 0;
        foreach (var page in texts.Pages("dialogue", text))
        {
            if (n < voices.Count)
                Sounds.Voice(voices[n]);
            n++;
            await _talk.Page(scenario, who, texts.Name(who.Id), page);
            Sounds.Hush();
        }
    }

    string About(Unit u, SaveData save)
    {
        var texts = new Texts(tables, 1);
        var h = save.Hero(u.Id);
        var things = Enumerable.Range(0, Bag.Size).Select(i => save.Bag[i].Item).Where(i => i != 0).Select(texts.Item).DefaultIfEmpty("없음");
        var spells = Enumerable.Range(0, Spells.Count).Where(s => (h.Spells & 1u << s) != 0).Select(texts.Spell).DefaultIfEmpty("없음");
        return $"{texts.Name(u.Id)}  {texts.Class(u[0].Class)}  레벨 {u.Level}\n\nAT {u.At}  DF {u.Df}  MP {u.MaxMp}  이동 {u.Move}\n"
            + $"고용할 수 있는 용병 수  {h.HireLimit}\n마법  {string.Join(", ", spells)}\n아이템  {string.Join(", ", things)}\n소지금  {save.Money * 10}P";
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
