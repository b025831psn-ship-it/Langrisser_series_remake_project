using System.Diagnostics;
using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Plays one scenario on the screen from the world map to the settlement without a person, and takes pictures of what comes up:
/// `godot --path pc/Game res://tour.tscn -- --plain --scenario N --tour SEED FOLDER`. Not part of the game; tools/tour.sh runs many.
/// Seeds: every third knows other decisions of the story; odd ones first look for places where something happens.
/// With --words it takes a picture of every talk and arrival after the first turn instead of fights and spells, and prints HIDDEN
/// when the speaker is not to be seen beside his window.
/// Prints one line for each picture, STUCK if nothing goes on any more, and at the end what came up and what has no picture yet.
/// </summary>
public partial class Tour : Node
{
    const int MostTurns = 45, MostFaces = 14, MostFights = 5, MostSpells = 6, MostOfAKind = 2;
    const double Haste = 8, Patience = 90, Slow = 2;

    readonly Main _game = new();
    readonly Stopwatch _watch = Stopwatch.StartNew(), _quiet = Stopwatch.StartNew();
    readonly SortedDictionary<string, int> _counts = [];
    readonly Queue<string> _last = new();
    readonly HashSet<string> _seen = [];
    Show? _now;
    readonly bool _words = OS.GetCmdlineUserArgs().Contains("--words");
    int _seed, _pictures, _fights, _spells, _faces;
    bool _over;
    string _folder = "";
    Pilot? _pilot;

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(args, "--tour");
        (_seed, _folder) = (int.Parse(args[i + 1]), args[i + 2]);
        _game.Seed = _seed;
        _game.BeforeScenario = save => Pilot.LivedThrough(save, new Random(save.Scenario * 1009 + _seed), _seed);
        _game.BeforeStory = Story;
        _game.Autopilot = Lead;
        (Pace.Automatic, Windows.Automatic) = (true, (_, _) => 0);
        Director.Watched = Watch;
        Ending.Finished = won => End(won ? "won" : "lost");
        OS.LowProcessorUsageModeSleepUsec = 1;
        Engine.MaxFps = 0;
        Engine.TimeScale = Haste;
        Draw(false);
        ProcessPriority = 100;
        GetViewport().Msaa3D = Viewport.Msaa.Disabled;
        RenderingServer.DirectionalShadowAtlasSetSize(1024, true);
        AddChild(_game);
    }

    public override void _Process(double delta)
    {
        if (_quiet.Elapsed.TotalSeconds < Patience)
            return;
        GD.Print($"STUCK after {string.Join(" | ", _last)}");
        _quiet.Restart();
        End("stuck");
    }

    static void Press()
    {
        foreach (var down in new[] { true, false })
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.Space, PhysicalKeycode = Key.Space, Pressed = down });
    }

    async Task Wait(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    /// <summary>Without a graphics card everything is much quicker undrawn; the loop alone goes on drawing around fights.</summary>
    void Draw(bool on)
    {
        RenderingServer.RenderLoopEnabled = on;
        RenderingServer.ViewportSetActive(GetViewport().GetViewportRid(), on);
    }

    async Task Shot(string what)
    {
        Engine.TimeScale = .01;
        Draw(true);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{_folder}/{_pictures:D3}.png");
        GD.Print($"picture {_pictures++:D3} turn {_game.Flow?.Battle.Save.Turn ?? 0} {what}");
        if (OS.GetCmdlineUserArgs().Contains("--clock"))
            GD.Print($"clock {_watch.Elapsed.TotalSeconds:F1} s, {Engine.GetProcessFrames()} frames");
        Draw(false);
        Engine.TimeScale = Haste;
        _quiet.Restart();
    }

    // ------------------------------------------------------------ before the battle

    /// <summary>The world map and what is told on it, each page once.</summary>
    async void Story()
    {
        Pace.Automatic = false;
        StoryScreen? Screen() => _game.Screen.GetChildren().OfType<StoryScreen>().FirstOrDefault(s => !s.IsQueuedForDeletion());
        string Read(Node from) => string.Concat(from.FindChildren("*", nameof(Label), true, false).OfType<Label>().Select(l => l.Text));
        string before = "", shown = "";
        while (Screen() == null)
            await Pace.Frame(this);
        while (Screen() is { } s)
        {
            string now = Read(s);
            if (now != "" && now == before && now != shown)
            {
                shown = now;
                await Shot("story");
                Press();
            }
            before = now;
            await Wait(1);
        }
        Pace.Automatic = true;
    }

    // ------------------------------------------------------------ what is shown

    async Task Watch(Director director, Show show, bool after)
    {
        if (_quiet.Elapsed.TotalSeconds > Slow)
            GD.Print($"slow: {_quiet.Elapsed.TotalSeconds:F1} s before {(after ? "the end of " : "")}{show.GetType().Name} after {_last.LastOrDefault()}");
        _quiet.Restart();
        if (_over)
            await new TaskCompletionSource().Task;          // the end has come: nothing more happens
        string kind = show.GetType().Name;
        var stage = _game.Theatre!;
        _now = after ? null : show;
        if (!after)
        {
            _counts[kind] = _counts.GetValueOrDefault(kind) + 1;
            _last.Enqueue(show is Say t ? $"Say {t.Text}" : kind);
            if (_last.Count > 6)
                _last.Dequeue();
        }
        if (_words)
        {
            await WatchWords(director, show, after);
            return;
        }
        switch (show)
        {
            case Say { Speaker: var who } s when !after && _faces < MostFaces && _seen.Add($"face {who.Id} {who.Face}"):
                _faces++;
                Pace.Held = true;
                During(async () =>
                {
                    while (!stage.Talk.IsReading || stage.Talk.Speaking)
                        await Pace.Frame(this);
                    await Shot($"talk {stage.Texts.Name(who.Id)} text {s.Text}");
                });
                break;
            case FightScene or EventFight when !after:
                var (a, d) = show is FightScene f ? (f.Attacker, f.Defender) : (((EventFight)show).Attacker, ((EventFight)show).Defender);
                director.FightScenes = _fights < MostFights && _seen.Add($"fight {a.Class} {d.Class}") || show is EventFight && Few(kind);
                if (!director.FightScenes)
                    break;
                _fights++;
                Pace.Held = true;
                During(async () =>
                {
                    while (!stage.Fights.Visible)
                        await Pace.Frame(this);
                    foreach (double pause in new[] { 1.5, 1.3 })
                    {
                        await Wait(pause);
                        if (stage.Fights.Visible)
                            await Shot($"{kind} {stage.Texts.Class(a.Class)} - {stage.Texts.Class(d.Class)}");
                    }
                });
                break;
            case SpellCast or EventSpell when !after:
                int spell = show is SpellCast c ? c.Spell : ((EventSpell)show).Spell;
                director.FightScenes = _spells < MostSpells && _seen.Add($"spell {spell}");
                if (!director.FightScenes)
                    break;
                _spells++;
                Pace.Held = true;
                During(async () =>
                {
                    await Wait(1.6);
                    await Shot($"{kind} {stage.Texts.Spell(spell)}");
                });
                break;
            case AskClass or AskDiscard when !after && Few(kind):
                Pace.Held = true;
                During(async () =>
                {
                    for (int i = 0; _now == show; i++)      // through all its windows with the first choice each time
                    {
                        await Wait(1.5);
                        if (_now == show && i < 5)
                            await Shot(kind);
                        Press();
                    }
                });
                break;
            case LevelUp or ItemGained or ItemEquipped or AskYesNo or AskOfThree or StoryWindow or RiseAsVampire or Summoned
                or Teleport or ClearBanner or GameOver or ShakeScreen or WhiteScreen { On: true } when !after && Few(kind):
                Pace.Held = true;
                During(async () =>
                {
                    await Wait(show is ShakeScreen or WhiteScreen ? .3 : 1.2);
                    await Shot(kind);
                });
                break;
            case ChangeMap or ChangeTiles or Appear or ClassChanged or PlacesFound or Fall or DimLayer { On: true } when after && !stage.Curtain.Visible && Few(kind):
                await Shot($"after {kind}{(show is Appear p ? $" {stage.Texts.Name(p.Unit.Id)}" : "")}");
                break;
        }
        // whoever holds the pace lets go when his picture is taken; what lasts longer than the picture is hurried on
    }

    async Task WatchWords(Director director, Show show, bool after)
    {
        var stage = _game.Theatre!;
        director.FightScenes = false;
        bool later = _game.Flow?.Battle is { Save.Turn: > 1 };
        switch (show)
        {
            case Say s when !after && later && _faces < MostWords && _seen.Add($"text {s.Text}"):
                _faces++;
                Pace.Held = true;
                During(async () =>
                {
                    while (!stage.Talk.IsReading || stage.Talk.Speaking)
                        await Pace.Frame(this);
                    string hidden = "";
                    if (s.Speaker.At is { } at)
                    {
                        var body = _game.View.PointOf(new Vector2(at.X, at.Y)) - new Vector2(0, 12 * _game.View.DotSize);
                        if (!GetViewport().GetVisibleRect().HasPoint(body) || stage.Talk.Box.HasPoint(body) || stage.Talk.Face.HasPoint(body)
                            && body.X < TalkWindow.BesideFace(GetViewport().GetVisibleRect().Size.X) - 20)     // hair and hats may touch him
                            hidden = $" HIDDEN at {body}";
                        if (!_game.Flow!.Battle.Units.Any(u => u.OnMap && u.All.Any(m => m.Exists && m.X == at.X && m.Y == at.Y)))
                            hidden += " NOBODY there";
                    }
                    await Shot($"talk {stage.Texts.Name(s.Speaker.Id)} text {s.Text}{hidden}");
                });
                break;
            case Appear or ChangeTiles or ChangeMap when after && later && !stage.Curtain.Visible && _spells < MostWords:
                _spells++;
                await Shot($"after {show.GetType().Name}{(show is Appear p ? $" {stage.Texts.Name(p.Unit.Id)}" : "")}");
                break;
        }
    }

    const int MostWords = 60;

    bool Few(string kind)
    {
        for (int i = 0; i < MostOfAKind; i++)
            if (_seen.Add($"{kind} {i}"))
                return true;
        return false;
    }

    async void During(Func<Task> photograph)
    {
        await photograph();
        Pace.Held = false;
    }

    // ------------------------------------------------------------ playing

    async Task Lead(Director director, TurnFlow flow)
    {
        var battle = flow.Battle;
        if (_pilot == null)
        {
            _pilot = new Pilot(flow, new Random(battle.Save.Scenario * 1013 + _seed), explores: _seed % 2 == 1) 
            {
                Overwhelms = OS.GetCmdlineUserArgs().Contains("--strong"),
                Spares = Array.IndexOf(OS.GetCmdlineUserArgs(), "--spare") is >= 0 and var at
                    ? battle.Units.FirstOrDefault(u => director.Texts.Name(u.Id) == OS.GetCmdlineUserArgs()[at + 1])?.Id ?? 0 : 0,
            };
            _pilot.Strengthen();
            await Shot($"map {StageInfo.FolderOf(battle.Save.Map)}");
            _game.SwitchView();
            await Pace.Frame(this);
            await Shot("map in the Saturn's view");
            _game.SwitchView();
        }
        else if (battle.Save.Turn % 5 == 0)
            await Shot("map");
        if (battle.Save.Turn % 5 == 0)
            GD.Print($"turn {battle.Save.Turn}, enemies left: " + string.Join(", ", battle.Units.Where(u => u.OnMap && (u.HomeSide & Pilot.Hostile) != 0)
                .Select(u => $"{u.Id:X2} at {u[0].X},{u[0].Y} HP {u[0].Hp}")));
        _quiet.Restart();
        await _pilot.Turn(director);
        if (battle.Save.Turn >= MostTurns && !flow.Over)
            End("given up");
    }

    async void End(string how)
    {
        if (_over)
            return;
        _over = how != "won";
        GD.Print($"end: {how} in turn {_game.Flow?.Battle.Save.Turn} after {_watch.Elapsed.TotalSeconds:F0} s; not shown: {string.Join(", ", Director.Missing)}");
        GD.Print($"came up: {string.Join(", ", _counts.Select(c => $"{c.Key} {c.Value}"))}");
        Pace.Held = true;
        await Wait(1);
        if (how == "won")
            await Wait(5);
        await Shot($"end, {how}");
        GetTree().Quit();
    }
}
