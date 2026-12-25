using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>From the title to the end of a scenario: puts the screens together and hands mouse and keyboard to whoever waits.</summary>
public partial class Main : Node
{
    /// <summary>A saved game from elsewhere may name something that is none.</summary>
    internal static bool Playable(int scenario) => scenario >= 1 && scenario <= Assets.Edition.LastPlayed;
    /// <summary>For checks: `-- --scenario N` begins a new game there.</summary>
    static readonly int? FirstScenario = OS.GetCmdlineUserArgs() is var a && Array.IndexOf(a, "--scenario") is >= 0 and var i ? int.Parse(a[i + 1]) : null;

    const int PicturesPerStep = 32; // of each of the two walking frames, 60 a second
    const float PanSpeed = 900;     // pixels per second

    GameTables _tables = null!;
    Texts _texts = null!;
    Figures _figures = null!;
    readonly Control _screen = new() { MouseFilter = Control.MouseFilterEnum.Ignore };

    // the running battle, null on the title
    Theatre? _theatre;
    Node? _battleNodes;
    PlayerTurn? _turn;
    ScenarioEvents? _events;
    IMapView _view = null!, _stage = null!, _saturn = null!;
    /// <summary>The view chosen last; it stays through loading and into the battle.</summary>
    bool _likesSaturn;
    TaskCompletionSource<Act>? _input;
    double _time;
    Vector2? _drag;
    Vector2 _mouse;

    public Main()
    {
        if (OS.GetCmdlineUserArgs() is var args && Array.IndexOf(args, "--game") is >= 0 and var i && args[i + 1] == "1")
            Assets.Choose(Edition.First);           // for checks, which begin with the title of the game
        Open();
    }

    /// <summary>What belongs to the game that is chosen.</summary>
    void Open()
    {
        _tables = Assets.Tables();
        _texts = new Texts(_tables, 1);
        _figures = new Figures(_tables);
    }

    public override void _Ready()
    {
        var layer = new CanvasLayer { Layer = 2 };
        AddChild(layer);
        _screen.Theme = Skin.Theme;
        _screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_screen);
        if (Script.FromCommandLine() is { } script)
            AddChild(new ScriptPlayer(this, script));
        if (Measure.FromCommandLine() is { } measure)
            AddChild(measure);
        AddChild(new Sounds());
        AddChild(new Gamepad(() => _theatre != null && WaitsForInput));
        var settings = Settings.Now;
        (Sounds.Volume, StageView.Rich) = (settings.Volume, settings.Rich && StageView.Rich);
        Sounds.Choice = settings.Sound;
        Run();
    }

    async void Run()
    {
        try
        {
            bool shown = await StartUp.Run(_screen);
            Open();
            Sounds.Reload();
            for (bool fromBlack = shown; ; fromBlack = false)
            {
                var (play, from) = await new Title(_screen, _texts).Show(_tables, fromBlack);
                if (!play)
                    break;
                var next = from ?? await NewGame();
                if (from == null && FirstScenario is { } first)
                {
                    next.Save.Scenario = first;
                    BeforeScenario?.Invoke(next.Save);
                }
                while (next != null)
                    next = await PlayScenario(next) ?? (Again?.Invoke() == true ? next : null);
            }
        }
        catch (Exception e)
        {
            GD.PushError(e.ToString());
            GD.PrintErr(e);
            await Broken(e);
        }
        Leave(GetTree());
    }

    /// <summary>
    /// Ends the program. The picture, the sounds and what is no longer used are cleared away while everything still runs;
    /// otherwise Godot sometimes breaks off at the end.
    /// </summary>
    internal static async void Leave(SceneTree tree)
    {
        const int settle = 3;
        foreach (var node in tree.Root.GetChildren())
            node.QueueFree();
        for (int i = 0; i < settle; i++)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        tree.Quit();
    }

    /// <summary>A mistake in the program should not just freeze the picture.</summary>
    async Task Broken(Exception e)
    {
        var text = $"오류가 나서 계속할 수 없습니다.\n이 화면을 찍어 보내 주십시오.\n\n{e.GetType().Name}: {e.Message}\n"
            + string.Join("\n", (e.StackTrace ?? "").Split('\n').Take(6));
        if (Pace.Automatic)
            return;
        var windows = new Windows();
        _screen.AddChild(windows);
        await windows.Tell(text, WindowColour.Enemy, seconds: 0, size: Skin.TextSize);
    }

    async Task<SavedGame> NewGame()
    {
        var questions = new Questions(_tables);
        _screen.AddChild(questions);
        var game = await questions.Run();
        questions.QueueFree();
        return game;
    }

    // ------------------------------------------------------------ one scenario

    /// <summary>From its preparations or from the middle of its battle. Returns what to play next, null for the title.</summary>
    async Task<SavedGame?> PlayScenario(SavedGame from)
    {
        var fixes = Fixes.Decided;
        int scenario = from.Save.Scenario;
        var file = Assets.Scenario(scenario);
        var rng = new Rng(Seed ?? (int)(Time.GetTicksUsec() & 0xFFFF));
        _texts = new Texts(_tables, scenario);

        Battle battle;
        ScenarioEvents events;
        SavedGame Now() => SavedGame.Of(battle, events, from.FromTheStart.Save, DateTime.Now);
        if (from.Battle != null)
            (battle, events) = from.Resume(_tables, file, rng, fixes);
        else
        {
            battle = ScenarioStart.Create(_tables, new SaveData(from.Save.Bytes), file, rng, fixes);
            events = new ScenarioEvents(battle, file);
            for (int i = 0; file.CellsAreFixed && i < file.StartCells.Count; i++)
                ScenarioStart.Deploy(battle, battle.Units[i], file.StartCells[i]);
            BeforeStory?.Invoke();
            if (!Pace.Automatic)
            {
                var story = new StoryScreen(battle, from.Save.Map, _figures, _texts);
                _screen.AddChild(story);
                await story.Run();
                story.QueueFree();
            }
            var before = Build(battle);
            _theatre!.Curtain.Color = Colors.Black;
            _theatre.Curtain.Visible = true;
            var preparation = new Preparation(_theatre, file, NextInput, before, Now);
            _screen.AddChild(preparation);
            _screen.MoveChild(preparation, _theatre.Curtain.GetIndex());
            bool goes = await preparation.Run();
            preparation.QueueFree();
            TakeDown();
            if (!goes)
                return null;
        }

        bool begins = battle.Save.Turn == 0;            // also a game saved when the preparations were over
        _events = events;
        var director = Build(battle);
        var theatre = _theatre!;
        var flow = Flow = new TurnFlow(battle, events) { FightScenes = director.FightScenes };
        _turn = new PlayerTurn(theatre, director, flow, NextInput, Now);
        theatre.Curtain.Color = Colors.Black;
        theatre.Curtain.Visible = true;
        if (begins)
            await director.Play(ScenarioStart.Begin(events));
        else
            theatre.Curtain.Visible = false;
        theatre.Scene.CursorHidden = true;
        await theatre.Hud.ScenarioBanner(battle.Tables.Chapter(battle.Save.Scenario));
        await director.Play(flow.BeginTurn(loaded: !begins));
        bool toldOfSaving = false;
        while (!flow.Over)
        {
            if (Autopilot == null && !Saves.Write(Saves.Automatic, Now()) && !toldOfSaving)
            {
                toldOfSaving = true;
                await Saves.Report(theatre.Windows, done: false);
            }
            if (Autopilot != null)
                await Autopilot(director, flow);
            else
                await _turn.Run();
            if (_turn.Loaded is { } loaded)
            {
                TakeDown();
                return loaded;
            }
            if (!flow.Over)
                await director.Play(flow.EndTurn());
        }
        var next = await new Ending(_screen, theatre, _texts).Show(events);
        TakeDown();
        if (events.Outcome.Kind == EndKind.Cleared && _tables.IsLastChapter(scenario))
            await Finale(battle.Save, _tables.IsFirst ? _tables.Edition.FirstEnding : events.Outcome.Next);
        return next;
    }

    /// <summary>
    /// 0x06020194 after the last chapter: the scene that belongs to the ending (80 to 94) with its movies, in which everything
    /// goes on by itself (0x06010828), then what became of everybody. Ending 93 has no scene.
    /// </summary>
    internal async Task Finale(SaveData save, int ending)
    {
        const int after = 9;
        TakeDown();
        if (ScenarioEnd.EndingScene(_tables, ending) is { } scene)
        {
            int turn = save.Turn;
            var file = Assets.Scenario(scene);
            _texts = new Texts(_tables, scene);
            var battle = ScenarioStart.Create(_tables, save, file, new Rng(0), Fixes.Decided);
            save.Turn = turn;                       // the status bar still shows the last one
            var director = Build(battle, unattended: true);
            director.FightScenes = true;
            _theatre!.Scene.HideAll();
            (_theatre.Curtain.Color, _theatre.Curtain.Visible) = (Colors.Black, true);
            await director.Play(ScenarioStart.Begin(new ScenarioEvents(battle, file)));
            await Pace.Pictures(this, after);
            Sounds.Hush();
            Sounds.Music(-1);
            TakeDown();
        }
        await LastPages.Show(_screen, _tables, save, ending);
    }

    /// <summary>For checks: as if the scenario had just been won.</summary>
    internal void Win(int next) =>
        typeof(ScenarioEvents).GetProperty(nameof(ScenarioEvents.Outcome))!.SetValue(_events, new Outcome(EndKind.Cleared, next));

    internal Task ShowEnding()
    {
        Win(2);
        return new Ending(_screen, _theatre!, _texts).Show(_events!);
    }

    /// <summary>For checks: the start of the random numbers, and somebody who gives the orders instead of the player.</summary>
    internal int? Seed { get; set; }
    internal Action? BeforeStory { get; set; }
    /// <summary>For checks: what the heroes bring into a scenario played on its own.</summary>
    internal Action<SaveData>? BeforeScenario { get; set; }
    /// <summary>Whether a scenario that has led to nothing begins again.</summary>
    internal Func<bool>? Again { get; set; }
    internal Func<Director, TurnFlow, Task>? Autopilot { get; set; }
    internal TurnFlow? Flow { get; private set; }
    internal bool IsLastChapter => Flow != null && _tables.IsLastChapter(Flow.Battle.Save.Scenario);
    internal Theatre? Theatre => _theatre;
    internal Control Screen => _screen;

    /// <param name="unattended">Nobody has to turn the pages.</param>
    Director Build(Battle battle, bool unattended = false)
    {
        var scene = new MapScene(battle, _figures);
        var nodes = _battleNodes = new Node();
        AddChild(nodes);
        MoveChild(nodes, 0);
        var stage = new StageView(scene);
        var saturn = new SaturnView(scene);
        nodes.AddChild(stage);
        nodes.AddChild(saturn);
        (_stage, _saturn, _view) = (stage, saturn, _likesSaturn ? saturn : stage);
        (_stage.Shown, _saturn.Shown) = (!_likesSaturn, _likesSaturn);

        var overlay = new Overlay(scene, () => _view);
        var hud = new Hud(scene, _texts, c => _view.PointOf(c));
        var (talk, fights, windows) = (new TalkWindow { Unattended = unattended }, new FightScreen(_tables, _figures, _texts), new Windows());
        var entrance = new Entrance(scene, () => _view);
        var curtain = new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore };
        curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (var part in new Control[] { overlay, hud, talk, entrance, fights, curtain, windows })
        {
            _screen.AddChild(part);
            nodes.TreeExiting += part.QueueFree;
        }
        _theatre = new Theatre(scene, _texts, overlay, hud, talk, fights, windows, curtain, () => _view, entrance, stage, saturn);
        var director = new Director(_theatre) { FightScenes = Settings.Now.FightScenes };
        nodes.AddChild(director);
        var hero = battle.Units[0][0];
        _view.Focus(new Vector2(hero.X + .5f, hero.Y - 2));
        hud.ShowTurn();
        return director;
    }

    void TakeDown()
    {
        _battleNodes?.QueueFree();
        GetViewport().Disable3D = false;
        (_battleNodes, _theatre, _turn, Flow) = (null, null, null, null);
        // pictures are large but look small to the collector, which would let several hundred MB pile up
        Callable.From(GC.Collect).CallDeferred();
    }

    // ------------------------------------------------------------ mouse and keyboard

    Task<Act> NextInput()
    {
        _input = new TaskCompletionSource<Act>();
        return _input.Task;
    }

    internal bool WaitsForInput => _input is { Task.IsCompleted: false };

    internal void Give(Act act)
    {
        var input = _input;
        _input = null;
        input?.TrySetResult(act);
    }

    public override void _Process(double delta)
    {
        Hasten();
        RestMouse(delta);
        if (_theatre is not { } t)
            return;
        _time += delta;
        if (WaitsForInput)
        {
            var dir = new Vector2(Held(Key.D) - Held(Key.A), Held(Key.S) - Held(Key.W)) + Gamepad.Look;
            if (dir != Vector2.Zero)
                _view.Pan(dir.LimitLength() * PanSpeed * (float)delta);
            StepCursor(t.Scene, delta);
            PushMap(delta);
        }
        else
        {
            _pushed = 0;
            if (_view.Center != _seenAt)
                _mouseLeads = _pushes = false;      // the game has moved the view, the mouse that lies there says nothing about it
        }
        _seenAt = _view.Center;
        Point(t);
        _view.Paint((int)(_time * 60 / PicturesPerStep) % 2);
    }

    bool _hastened;

    /// <summary>
    /// The speed that was chosen holds while figures walk and fight, not for the story, the player's own cursor and windows.
    /// </summary>
    void Hasten()
    {
        bool runs = _theatre is { } t && _turn != null && Flow is { Over: false } && !WaitsForInput
            && !t.Scene.Story && !t.Scene.MenuOpen && !t.Talk.Visible;
        double speed = runs ? Settings.Now.Speed : 1;
        if (speed == 1 && !_hastened)
            return;                         // checks set a speed of their own
        (Engine.TimeScale, _hastened) = (speed, speed != 1);
    }

    static float Held(params Key[] keys) => keys.Any(k => Input.IsPhysicalKeyPressed(k)) ? 1 : 0;

    /// <summary>The mouse has moved; until then the cursor stays where the keys or the game have put it.</summary>
    bool _mouseLeads;

    /// <summary>What follows the cursor: the status bar and whose command range is shown (0x06017928).</summary>
    void Point(Theatre t)
    {
        t.Hud.Visible = t.Overlay.Visible = !t.Fights.Visible && !t.Entrance.Visible;
        GetViewport().Disable3D = t.Fights.Visible && !t.Entrance.Visible || Movies.Showing;         // the map is covered, so the graphics card may rest
        if (WaitsForInput && _mouseLeads && _mouse.Y < _screen.Size.Y - StatusBar.Height && _view.CellAt(_mouse, figures: false) is { } cell)
            PlayersCursor(t.Scene, cell);
        if (t.Scene.Cursor is not { } at)
            return;
        t.Hud.Point(at);
        if (!t.Scene.Story && t.Scene.Battle.At(at) is { } m && t.Scene.PoseOf(m).Cell == null)
            t.Scene.Led = m.Unit;
    }

    // ------------------------------------------------------------ the mouse at the edge of the screen

    /// <summary>So near an edge the mouse pushes the map, and after so long; whoever only passes there does not mean it.</summary>
    const float EdgeWidth = 12;
    const double BeforePush = .12;
    /// <summary>Where the mouse is, over windows and bars as well.</summary>
    Vector2 _pointer;
    /// <summary>The mouse has moved since a key or the game moved the view.</summary>
    bool _pushes;
    bool _outside, _behind;
    double _pushed;
    Vector2 _seenAt;

    /// <summary>The arrow of a mouse that is not used goes away, or it would lie over fights and talk; the first touch brings it back.</summary>
    const double MouseStays = 2;
    double _mouseRests;

    void RestMouse(double delta)
    {
        if (Movies.Showing)
            return;
        var mode = (_mouseRests += delta) < MouseStays || _behind ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Hidden;
        if (Input.MouseMode != mode)
            Input.MouseMode = mode;
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouse)
            _mouseRests = 0;
        if (e is InputEventMouseMotion m)
            (_pointer, _pushes, _outside) = (m.Position, true, false);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMMouseExit)
            _outside = true;
        else if (what == NotificationWMMouseEnter)
            _outside = false;
        else if (what == NotificationWMWindowFocusOut || what == NotificationApplicationFocusOut)
            _behind = true;
        else if (what == NotificationWMWindowFocusIn || what == NotificationApplicationFocusIn)
            _behind = false;
    }

    /// <summary>Above the picture lies the window's title bar: whoever goes up to the edge often ends there, and still means the edge.</summary>
    bool OnTitleBar()
    {
        var at = DisplayServer.MouseGetPosition();
        var inner = DisplayServer.WindowGetPosition();
        var outer = new Rect2I(DisplayServer.WindowGetPositionWithDecorations(), DisplayServer.WindowGetSizeWithDecorations());
        return at.Y < inner.Y && outer.HasPoint(at);
    }

    /// <summary>The map moves as with the keys, and the cursor stays under the mouse.</summary>
    void PushMap(double delta)
    {
        var size = _screen.Size;
        var at = _pointer;
        bool there = Settings.Now.EdgesMove && _pushes && !_behind && _drag == null;
        if (there && _outside)
        {
            there = OnTitleBar();
            at.Y = 0;
        }
        var to = !there ? Vector2.Zero : new Vector2(
            at.X < EdgeWidth ? -1 : at.X >= size.X - EdgeWidth ? 1 : 0, at.Y < EdgeWidth ? -1 : at.Y >= size.Y - EdgeWidth ? 1 : 0);
        if (to == Vector2.Zero)
        {
            _pushed = 0;
            return;
        }
        if ((_pushed += delta) < BeforePush)
            return;
        _view.Pan(to.Normalized() * PanSpeed * (float)delta);
        // over the status bar there is no map; the cursor goes along above it
        (_mouse, _mouseLeads) = (new Vector2(at.X, Math.Min(at.Y, size.Y - StatusBar.Height - 1)), true);
    }

    double _untilStep;
    bool _stepping;

    /// <summary>The rules keep the original's cursor as well: the computer looks at the command range that it showed last.</summary>
    static void PlayersCursor(MapScene scene, Cell to)
    {
        if (scene.Cursor == to)
            return;
        scene.Cursor = to;
        if (scene.Battle.Ground.Inside(to))
            scene.Battle.Cursor.MoveTo(to);
    }

    /// <summary>
    /// The arrow keys move the cursor, while they are held a cell every six pictures as in the original, or every three with the
    /// key that takes back. The first pause is two pictures longer, or a short push would already lead two cells away.
    /// </summary>
    void StepCursor(MapScene scene, double delta)
    {
        double step = (Pace.Hurries ? 3 : 6) * Pace.Picture, first = step + 2 * Pace.Picture;
        const int far = 5, high = 3;
        var dir = new Vector2I((int)(Held(Key.Right) - Held(Key.Left)), (int)(Held(Key.Down) - Held(Key.Up)));
        if (dir == Vector2I.Zero)
        {
            _stepping = false;
            return;
        }
        _untilStep -= delta;
        if (_stepping && !Pace.Due(-_untilStep, 0))
            return;
        _untilStep = _stepping ? _untilStep + step : first;
        _stepping = true;
        _mouseLeads = _pushes = false;
        var at = scene.Cursor ?? new Cell((int)_view.Center.X, (int)_view.Center.Y);
        var ground = scene.Battle.Ground;
        var to = new Cell(Math.Clamp(at.X + dir.X, 1, ground.Width - 2), Math.Clamp(at.Y + dir.Y, 1, ground.Height - 2));
        PlayersCursor(scene, to);
        var off = new Vector2(to.X + .5f, to.Y + .5f) - _view.Center;
        var beyond = off - off.Clamp(new Vector2(-far, -high), new Vector2(far, high));
        if (beyond != Vector2.Zero)
            _view.Focus(_view.Center + beyond);
        if (_view.Beyond(to, GetViewport().GetVisibleRect().Size) is var hidden && hidden != Vector2.Zero)
            _view.Pan(hidden);          // the lowest row stands right above the status bar, as in the original, also when enlarged
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F11 })
        {
            var full = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen;
            DisplayServer.WindowSetMode(full ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
        }
        if (_theatre == null)
            return;
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } b: Click(b.Position); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }: Give(new Act.Cancel()); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle } b: _drag = b.Pressed ? b.Position : null; break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }: _view.Zoom(1); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }: _view.Zoom(-1); break;
            case InputEventMouseMotion m when _drag is { } from:
                _view.Pan(from - m.Position);
                _drag = _mouse = m.Position;
                break;
            case InputEventMouseMotion m: (_mouse, _mouseLeads) = (m.Position, true); break;
            case InputEventKey { Pressed: true, Echo: false } k: Press(k.Keycode); break;
        }
    }

    void Press(Key key)
    {
        switch (key)
        {
            case Key.Tab: SwitchView(); break;
            case Key.Escape or Key.X: Give(new Act.Cancel()); break;
            case Key.Enter or Key.KpEnter or Key.Space or Key.Z when WaitsForInput && _theatre!.Scene.Cursor is { } c: Give(new Act.Pick(c)); break;
            case Key.C: Give(new Act.Range()); break;
            case Key.M: Give(new Act.Menu()); break;
            case Key.N:
                _mouseLeads = _pushes = false;
                Give(new Act.Next());
                break;
            case Key.T when WaitsForInput: _turn?.SwitchThreat(); break;
        }
    }

    internal void Click(Vector2 at)
    {
        _mouse = at;
        if (WaitsForInput && _view.CellAt(at, figures: false) is { } cell)
            PickCell(cell);
    }

    internal void PickCell(Cell cell)
    {
        PlayersCursor(_theatre!.Scene, cell);
        Give(new Act.Pick(cell));
    }

    internal void SwitchView()
    {
        if (_theatre == null)
            return;
        var center = _view.Center;
        _view.Shown = false;
        _likesSaturn = !_likesSaturn;
        _view = _likesSaturn ? _saturn : _stage;
        _view.Shown = true;
        _view.Focus(center);
    }

    internal IMapView View => _view;
}
