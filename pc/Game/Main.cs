using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>From the title to the end of a scenario: puts the screens together and hands mouse and keyboard to whoever waits.</summary>
public partial class Main : Node
{
    const int Scenario = 1;
    const float StepTime = .3f;     // seconds each of the two walking frames is shown
    const float PanSpeed = 900;     // pixels per second

    readonly GameTables _tables = GameTables.Load(Assets.Original);
    readonly Texts _texts;
    readonly Figures _figures;
    readonly Control _screen = new() { MouseFilter = Control.MouseFilterEnum.Ignore };

    // the running battle, null on the title
    Theatre? _theatre;
    Node? _battleNodes;
    PlayerTurn? _turn;
    IMapView _view = null!, _stage = null!, _saturn = null!;
    TaskCompletionSource<Act>? _input;
    double _time;
    Vector2? _drag;
    Vector2 _mouse;

    public Main()
    {
        _texts = new Texts(_tables, Scenario);
        _figures = new Figures(_tables);
    }

    public override void _Ready()
    {
        var layer = new CanvasLayer { Layer = 2 };
        AddChild(layer);
        _screen.Theme = Skin.MakeTheme();
        _screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_screen);
        if (Script.FromCommandLine() is { } script)
            AddChild(new ScriptPlayer(this, script));
        AddChild(new Sounds());
        Run();
    }

    async void Run()
    {
        try
        {
            while (true)
            {
                if (!await new Title(_screen, _texts).Show())
                    break;
                while (await PlayScenario()) { }
            }
        }
        catch (Exception e)
        {
            GD.PushError(e.ToString());
            GD.PrintErr(e);
            await Broken(e);
        }
        GetTree().Quit();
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
        await windows.Tell(text, WindowColour.Enemy, seconds: 0);
    }

    // ------------------------------------------------------------ one scenario

    /// <summary>True: play it again.</summary>
    async Task<bool> PlayScenario()
    {
        var fixes = Fixes.Of([.. Enumerable.Range(1, 29).Where(n => n != Fixes.FriendSpellReward)]);     // as the user decided
        var file = ScenarioFile.Load(Assets.Original, Scenario);
        var save = ScenarioStart.NewGame(_tables);
        var battle = ScenarioStart.Create(_tables, save, file, new Rng(Seed ?? (int)(Time.GetTicksUsec() & 0xFFFF)), fixes);
        for (int i = 0; i < file.StartCells.Count; i++)
            ScenarioStart.Deploy(battle, battle.Units[i], file.StartCells[i]);

        var preparation = new Preparation(battle, file, _figures, _texts);
        _screen.AddChild(preparation);
        bool goes = await preparation.Run();
        preparation.QueueFree();
        if (!goes)
            return false;

        var director = Build(battle);
        var theatre = _theatre!;
        var events = new ScenarioEvents(battle, file);
        var flow = Flow = new TurnFlow(battle, events);
        _turn = new PlayerTurn(theatre, director, flow, NextInput);
        theatre.Curtain.Color = Colors.Black;
        theatre.Curtain.Visible = true;
        await director.Play(ScenarioStart.Begin(events));
        await director.Play(flow.BeginTurn());
        while (!flow.Over)
        {
            if (battle.Units.SelectMany(u => u.All).FirstOrDefault(TurnFlow.CanAct) is { } first)
                await director.LookAt(new Cell(first.X, first.Y));
            theatre.Hud.Commands = true;
            if (Autopilot != null)
                await Autopilot(director, flow);
            else
                await _turn.Run();
            theatre.Hud.Commands = false;
            if (!flow.Over)
                await director.Play(flow.EndTurn());
        }
        bool again = await new Ending(_screen, theatre, _texts).Show(events);
        TakeDown();
        return again;
    }

    /// <summary>For checks: the start of the random numbers, and somebody who gives the orders instead of the player.</summary>
    internal int? Seed { get; set; }
    internal Func<Director, TurnFlow, Task>? Autopilot { get; set; }
    internal TurnFlow? Flow { get; private set; }
    internal Theatre? Theatre => _theatre;

    Director Build(Battle battle)
    {
        var scene = new MapScene(battle, _figures);
        var nodes = _battleNodes = new Node();
        AddChild(nodes);
        MoveChild(nodes, 0);
        var stage = new StageView(scene);
        var saturn = new SaturnView(scene);
        nodes.AddChild(stage);
        nodes.AddChild(saturn);
        (_stage, _saturn, _view) = (stage, saturn, stage);
        _saturn.Shown = false;

        var overlay = new Overlay(scene, () => _view);
        var hud = new Hud(battle, _figures, _texts);
        var (talk, fights, windows) = (new TalkWindow(), new FightScreen(_tables, _figures, _texts), new Windows());
        var curtain = new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore };
        curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (var part in new Control[] { overlay, hud, talk, fights, curtain, windows })
        {
            _screen.AddChild(part);
            nodes.TreeExiting += part.QueueFree;
        }
        hud.EndTurn += () => Give(new Act.EndTurn());
        hud.OpenMenu += () => Give(new Act.Menu());
        hud.SwitchView += SwitchView;
        _theatre = new Theatre(scene, _texts, overlay, hud, talk, fights, windows, curtain, () => _view);
        var director = new Director(_theatre);
        nodes.AddChild(director);
        var hero = battle.Units[0][0];
        _view.Focus(new Vector2(hero.X + .5f, hero.Y - 2));
        hud.ShowTurn();
        hud.Commands = false;
        return director;
    }

    void TakeDown()
    {
        _battleNodes?.QueueFree();
        (_battleNodes, _theatre, _turn, Flow) = (null, null, null, null);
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
        if (_theatre is not { } t)
            return;
        _time += delta;
        if (WaitsForInput)
        {
            var dir = new Vector2(Held(Key.D, Key.Right) - Held(Key.A, Key.Left), Held(Key.S, Key.Down) - Held(Key.W, Key.Up));
            if (dir != Vector2.Zero)
                _view.Pan(dir.LimitLength() * PanSpeed * (float)delta);
        }
        Point(t);
        _view.Paint((int)(_time / StepTime) % 2);
    }

    static float Held(params Key[] keys) => keys.Any(k => Input.IsPhysicalKeyPressed(k)) ? 1 : 0;

    Cell? CellUnderMouse => _view.CellAt(_mouse, _turn is not { GroundOnly: true } || EnemyUnderMouse);
    /// <summary>A target may also be clicked on its body.</summary>
    bool EnemyUnderMouse => _turn?.Aiming is { } aim && _view.CellAt(_mouse, true) is { } c && _theatre!.Scene.Battle.At(c) is { } m && aim.From(m) != null;

    /// <summary>The cursor and everything that depends on where it is.</summary>
    void Point(Theatre t)
    {
        t.Hud.Visible = !t.Talk.Visible && !t.Fights.Visible;
        t.Overlay.Visible = !t.Fights.Visible;
        if (!WaitsForInput)
        {
            if (t.Talk.Visible || Autopilot == null)
                t.Scene.Cursor = null;
            t.Hud.ShowUnit(t.Scene.Selected);
            t.Hud.ShowGround(null, "");
            return;
        }
        var cell = CellUnderMouse;
        t.Scene.Cursor = cell;
        var who = cell is { } c ? t.Scene.Battle.At(c) : null;
        t.Hud.ShowUnit(who ?? t.Scene.Selected);
        t.Hud.ShowGround(cell, _turn!.Hint);
        t.Hud.ShowForecast(who != null && _turn.Aiming is { } aim && aim.From(who) is { } from ? (aim.Member, from, who) : null);
        if (_turn.AreaAt is { } area && cell != _areaShown)
        {
            _areaShown = cell;
            t.Scene.SetMark(Mark.Area, cell is { } a ? area(a) : []);
        }
    }

    Cell? _areaShown;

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
            case InputEventMouseMotion m: _mouse = m.Position; break;
            case InputEventKey { Pressed: true, Echo: false } k: Press(k.Keycode); break;
        }
    }

    void Press(Key key)
    {
        switch (key)
        {
            case Key.Tab: SwitchView(); break;
            case Key.Escape or Key.X: Give(new Act.Cancel()); break;
            case Key.Enter or Key.KpEnter: Give(new Act.EndTurn()); break;
            case Key.M: Give(new Act.Menu()); break;
            case Key.N: Give(new Act.Next()); break;
        }
    }

    internal void Click(Vector2 at)
    {
        _mouse = at;
        if (WaitsForInput && CellUnderMouse is { } cell)
            Give(new Act.Pick(cell));
    }

    internal void SwitchView()
    {
        if (_theatre == null)
            return;
        var center = _view.Center;
        _view.Shown = false;
        _view = _view == _stage ? _saturn : _stage;
        _view.Shown = true;
        _view.Focus(center);
    }

    internal IMapView View => _view;
}
