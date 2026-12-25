using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Plays the real game with senseless mouse and keyboard, to find what freezes or breaks:
/// `godot --headless --path pc/Game res://monkey.tscn -- --plain SEED ACTIONS [SPEED]`. Not part of the game.
/// Everything goes through the engine's own input, so also clicks beside windows, two keys at once and keys at the wrong time.
/// Prints PROBLEM lines with the last actions; exceptions are printed by the engine itself.
/// </summary>
public partial class Monkey : Node
{
    const int PatienceInActions = 1500;

    readonly Main _game = new();
    readonly Queue<string> _last = new();
    readonly HashSet<string> _told = [];
    readonly Dictionary<string, int> _counts = [];
    Random _dice = new(1);
    int _actions, _done, _frame, _sinceChange, _seed;
    string _before = "";
    TurnFlow? _known;
    Vector2 _mouse;
    bool _ctrl;
    Key? _held;
    int _games, _highestTurn;
    double _haste;

    public override void _Ready()
    {
        var n = OS.GetCmdlineUserArgs().Where(a => int.TryParse(a, out _)).Select(int.Parse).ToArray();
        (_seed, _actions) = (n.ElementAtOrDefault(0), n.Length > 1 ? n[1] : 3000);
        _dice = new Random(_seed);
        Engine.TimeScale = _haste = n.Length > 2 ? n[2] : 20;
        Settings.Change(Settings.Now with { Speed = Settings.Speeds[_dice.Next(Settings.Speeds.Length)], FightScenes = _dice.Next(4) > 0, Foresees = _dice.Next(4) > 0, Searches = _dice.Next(4) > 0, Dives = _dice.Next(2) > 0 });
        _game.Seed = _seed;
        OS.LowProcessorUsageModeSleepUsec = 1;      // without a window the engine rests after every picture
        ProcessPriority = 100;          // after the game has drawn conclusions from what happened
        AddChild(_game);
    }

    // ------------------------------------------------------------ what is on the screen

    IEnumerable<T> All<T>(Node from) where T : Node
    {
        foreach (var child in from.GetChildren())
        {
            if (child.IsQueuedForDeletion())
                continue;
            if (child is T t)
                yield return t;
            foreach (var deeper in All<T>(child))
                yield return deeper;
        }
    }

    List<Menu> Menus => [.. All<Menu>(_game).Where(m => !m.Chosen.IsCompleted && m.IsVisibleInTree() && m.Modulate.A > .5f)];
    /// <summary>The original's windows with lines to choose from, and what is chosen in them.</summary>
    List<(Sheet Window, Sheet.Lines Lines)> Choosing => [.. All<Sheet>(_game).Where(w => w.IsVisibleInTree()
        && DoneOf.GetValue(w) is TaskCompletionSource<int> { Task.IsCompleted: false }).Select(w => (w, (Sheet.Lines)LinesOf.GetValue(w)!))];
    static readonly FieldInfo DoneOf = typeof(Sheet).GetField("_done", BindingFlags.NonPublic | BindingFlags.Instance)!,
        LinesOf = typeof(Sheet).GetField("_lines", BindingFlags.NonPublic | BindingFlags.Instance)!;
    bool Talking => All<TalkWindow>(_game).Any(t => t.IsReading && t.IsVisibleInTree());
    bool Message => All<Reader>(_game).Any();
    bool Fighting => _game.Theatre?.Fights.Visible ?? false;
    /// <summary>The player may choose any of his figures: nothing else is going on.</summary>
    bool Idle => _game.WaitsForInput && _game.Theatre is { Scene: { Open: null, Shape: CursorSign.Frame } };

    static IEnumerable<string> Texts(Node n) => n.FindChildren("*", nameof(Label), true, false).OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text);

    string Picture()
    {
        var parts = new List<string> { $"input {_game.WaitsForInput}", $"talk {Talking}", $"message {Message}", $"fight {Fighting}" };
        parts.AddRange(Menus.Select(m => $"menu {string.Join("/", All<Button>(m).Select(b => b.Text))}"));
        parts.AddRange(All<Sheet>(_game).Select(w => $"window {w.At} {w.Position}"));
        if (parts.Count == 4 && !_game.WaitsForInput)       // nothing known: which screens there are
            parts.Add("screens " + string.Join("/", All<Control>(_game).Where(c => c.IsVisibleInTree()).Select(c => c.GetType().Name).Distinct()));
        if (_game.Flow is { } f)
            parts.Add($"turn {f.Battle.Save.Turn} rng {f.Battle.Rng.Value} units {f.Battle.Units.Aggregate(17, (h, u) => u.Bytes.Aggregate(h, (x, b) => x * 31 + b))}");
        return string.Join("; ", parts);
    }

    // ------------------------------------------------------------ hands

    Vector2 OnScreen(Vector2 p) => GetViewport().GetScreenTransform() * p;

    void Move(Vector2 at)
    {
        _mouse = at;
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
    }

    void Press(MouseButton button, Vector2 at, bool both = true)
    {
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = true, Position = at, GlobalPosition = at });
        if (both)
            Release(button, at);
    }
    static void Release(MouseButton button, Vector2 at) =>
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = false, Position = at, GlobalPosition = at });

    static void Hold(Key key, bool down) => Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });
    void Pad(JoyButton button)
    {
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
        if (_dice.Next(12) > 0)                     // now and then it stays held
            Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false });
    }
    static void Tap(Key key)
    {
        Hold(key, true);
        Hold(key, false);
    }

    static readonly Key[] Keys = [Key.Enter, Key.Space, Key.Z, Key.X, Key.Escape, Key.N, Key.M, Key.Tab, Key.Up, Key.Down, Key.Left, Key.Right,
        Key.W, Key.S, Key.C, Key.C, Key.F1, Key.T, Key.T];
    /// <summary>These lines would end the program.</summary>
    static readonly string[] Avoided = ["끝내기", "게임 끝내기"];

    void Say(string action)
    {
        _last.Enqueue($"{_done}: {action}");
        if (_last.Count > 25)
            _last.Dequeue();
        var kind = action.Split(' ')[0];
        _counts[kind] = _counts.GetValueOrDefault(kind) + 1;
    }

    void Act()
    {
        int d = _dice.Next(100);
        if (_held is { } held && _dice.Next(4) == 0)
        {
            Hold(held, false);
            _held = null;
        }
        if (_dice.Next(150) == 0)
        {
            _ctrl = !_ctrl;
            Hold(Key.Ctrl, _ctrl);
            Say($"ctrl {_ctrl}");
        }
        var menus = Menus;
        if (menus.Count > 0 && d < 60)
        {
            var lines = All<Button>(menus[_dice.Next(menus.Count)]).ToList();
            if (lines.Any(l => l.Text == "정말"))
                return;
            var line = lines[_dice.Next(lines.Count)];
            if (Avoided.Contains(line.Text) || line.Text == "제목으로" && _dice.Next(10) > 0)
                return;
            Say($"line '{line.Text}'{(line.Disabled ? " (grey)" : "")}");
            var at = OnScreen(line.GetGlobalRect().GetCenter());
            Move(at);
            Press(MouseButton.Left, at);
            if (_dice.Next(10) == 0)
            {
                Say("again");
                Press(MouseButton.Left, at);
            }
            return;
        }
        var choosing = Choosing;
        const int ours = 7;             // the window whose last line ends the program
        if (choosing.Any(c => c.Lines.Count == 2) && All<Sheet>(_game).Any(w => LinesOf.GetValue(w) is Sheet.Lines { Count: ours, Row: 1, HasNext: false, Explain: null }))
        {
            Say("no");
            Tap(Key.X);
            return;
        }
        if (choosing.Count > 0 && d < 60)
        {
            var (window, lines) = choosing[_dice.Next(choosing.Count)];
            if (lines.Count == 0)
            {
                Tap(Key.X);
                return;
            }
            int i = _dice.Next(lines.On(window.Page));
            if (_game.Flow == null && window.Position.Y > 150 && _dice.Next(5) == 0)
                i = lines.Count - 1;                    // on to the battle
            Say($"window {window.Position} line {window.First + i} of {lines.Count}");
            if (_dice.Next(4) == 0)
                Pad(JoyButton.A);
            else
            {
                var at = OnScreen(window.GlobalPosition + new Vector2(lines.Column + 2, lines.Row + lines.Step * (i + .5f)) * window.Side);
                Move(at);
                Press(MouseButton.Left, at);
            }
            return;
        }
        if ((Talking || Message || Fighting) && d < 70)
        {
            if (Fighting && _dice.Next(5) > 0)
                return;
            Say("space");
            Tap(Key.Space);
            return;
        }
        // before the battle the commanders are put on their flags, which nobody hits by chance
        if (_game is { Flow: null, Theatre.Scene: { MenuOpen: false, PlacingOn.Count: > 0 } placing } && d < 60)
        {
            var c = placing.PlacingOn.ElementAt(_dice.Next(placing.PlacingOn.Count));
            Say($"flag {c.X},{c.Y}");
            _game.View.Focus(new Vector2(c.X, c.Y));
            var at = OnScreen(_game.View.PointOf(new Vector2(c.X, c.Y)) - new Vector2(0, 6 * _game.View.DotSize));
            Move(at);
            Press(MouseButton.Left, at);
            return;
        }
        if (_game.Theatre is { } t && _game.Flow is { } flow && d < 85)
        {
            // somewhere on the map: on somebody, on a coloured cell, on a button of the bar, anywhere
            var cells = _dice.Next(10) switch
            {
                < 3 => flow.Battle.Units.SelectMany(u => u.All).Where(TurnFlow.CanAct).Select(m => new Cell(m.X, m.Y)).ToList(),
                < 7 => t.Scene.Open?.ToList() ?? [],
                < 8 => t.Scene.Visible.Select(m => new Cell(m.X, m.Y)).ToList(),
                _ => [],
            };
            Vector2 at;
            if (cells.Count > 0)
            {
                var c = cells[_dice.Next(cells.Count)];
                if (_dice.Next(3) > 0)
                    _game.View.Focus(new Vector2(c.X, c.Y));
                at = _game.View.PointOf(new Vector2(c.X, c.Y)) - new Vector2(0, _dice.Next(1, 12) * _game.View.DotSize);
                Say($"map {c.X},{c.Y}");
            }
            else if (_dice.Next(3) == 0 && All<Button>(t.Hud).ToList() is { Count: > 0 } bar)
            {
                var b = bar[_dice.Next(bar.Count)];
                at = b.GetGlobalRect().GetCenter();
                Say($"bar {b.Text}");
            }
            else
            {
                at = new Vector2(_dice.Next(1600), _dice.Next(900));
                Say($"click {at}");
            }
            at = OnScreen(at);
            Move(at);
            Press(_dice.Next(12) == 0 ? MouseButton.Right : MouseButton.Left, at);
            if (_dice.Next(12) == 0)
            {
                Say("again");
                Press(MouseButton.Left, at);
            }
            return;
        }
        if (_dice.Next(4) == 0)
        {
            Say("pad");
            if (_dice.Next(3) == 0)
                Input.ParseInputEvent(new InputEventJoypadMotion { Axis = (JoyAxis)_dice.Next(6), AxisValue = _dice.Next(3) - 1 });
            else
                Pad((JoyButton)_dice.Next(15));
            return;
        }
        switch (_dice.Next(8))
        {
            case 0:
                Say("right");
                Press(MouseButton.Right, _mouse);
                break;
            case 1:
                var wheel = _dice.Next(2) == 0 ? MouseButton.WheelUp : MouseButton.WheelDown;
                Say($"{wheel}");
                Press(wheel, _mouse);
                break;
            case 2:
                Say("drag");
                Press(MouseButton.Middle, _mouse, both: false);
                Move(new Vector2(_dice.Next(1600), _dice.Next(900)));
                if (_dice.Next(4) > 0)
                    Release(MouseButton.Middle, _mouse);
                break;
            case 3 when _held == null:
                _held = Keys[8 + _dice.Next(6)];
                Say($"hold {_held}");
                Hold(_held.Value, true);
                break;
            default:
                var key = Keys[_dice.Next(Keys.Length)];
                if (key is Key.Enter or Key.Space or Key.Z && menus.Any(m => All<Button>(m).Any(b => Avoided.Contains(b.Text))))
                    key = Key.Escape;
                Say($"key {key}");
                Tap(key);
                break;
        }
    }

    // ------------------------------------------------------------ eyes

    void Problem(string kind, string text = "")
    {
        _counts[$"PROBLEM {kind}"] = _counts.GetValueOrDefault($"PROBLEM {kind}") + 1;
        if (!_told.Add(kind))
            return;
        GD.Print($"PROBLEM {kind} (seed {_seed}, action {_done}): {text}\n    {Picture()}\n    {string.Join("\n    ", _last)}");
    }

    TurnFlow? _helped, _ended;

    /// <summary>Sets the one who must fall beside the hero, nearly beaten: otherwise nobody ever sees the end of a victory.</summary>
    void HelpToWin(TurnFlow flow)
    {
        _helped = flow;
        const int baldo = 0x19;
        var (battle, hero) = (flow.Battle, flow.Battle.Units[0]);
        if (battle.Find(baldo) is not { OnMap: true } enemy)
            return;
        foreach (var c in Movement.Around(new Cell(hero[0].X, hero[0].Y)))
            if (battle.At(c) == null && Movement.Playable(battle, c))
            {
                (enemy[0].X, enemy[0].Y, enemy[0].Hp, enemy.Df, enemy.At, hero.At) = (c.X, c.Y, 1, 0, 0, 90);
                return;
            }
    }

    void Look()
    {
        var flow = _game.Flow;
        if (flow != _known)
        {
            _known = flow;
            _games += flow != null ? 1 : 0;
            if (flow != null && _dice.Next(2) == 0)
                foreach (var u in flow.Battle.Units.Where(u => u.Side == 1))
                    (u.At, u.Df, u.Mp, u.MaxMp) = (45, 45, 40, 40);
        }
        if (flow is { Over: false } && _game.WaitsForInput && flow.Battle.Save.Turn == 2 && _helped != flow && _dice.Next(3) == 0)
            HelpToWin(flow);
        if (flow is { Over: true } && _ended != flow)
        {
            _ended = flow;
            _counts[$"ENDED {flow.Events.Outcome.Kind}"] = _counts.GetValueOrDefault($"ENDED {flow.Events.Outcome.Kind}") + 1;
        }
        string now = Picture();
        _sinceChange = now == _before ? _sinceChange + 1 : 0;
        _before = now;
        if (_sinceChange == (flow == null ? 8 : 1) * PatienceInActions)
            Problem("nothing moves any more", $"{PatienceInActions} actions without effect");
        if (_game.Theatre is not { } t || flow == null)
            return;
        _highestTurn = Math.Max(_highestTurn, flow.Battle.Save.Turn);
        if (_game.WaitsForInput && (t.Talk.Visible || t.Fights.Visible))
            Problem("map takes orders while the story runs");
        if (_game.WaitsForInput && t.Scene.Poses.Count > 0)
            Problem("map takes orders while figures move");
        var center = _game.View.Center;
        if (!float.IsFinite(center.X) || !new Rect2(-1, -1, flow.Battle.Ground.Width + 2, flow.Battle.Ground.Height + 2).HasPoint(center))
            Problem("view left the map", $"{center}");
        if (!Idle)
            return;
        if (Menus.Count > 0 || All<Sheet>(_game).Any())
            Problem("menu left open");
        if (t.Scene.Attack != null)
            Problem("forecast left open");
        if (t.Hud.FindChildren("*", nameof(Foresight), true, false).OfType<Foresight>().Any(f => f.Visible))
            Problem("forecast still seen");
        if (flow.Events.State.Searched && Settings.Now.Searches)
            _counts["searched"] = _counts.GetValueOrDefault("searched") + 1;
        if (t.Scene.Threat != null)
            _counts["threat shown"] = _counts.GetValueOrDefault("threat shown") + 1;
        if (t.Scene.Poses.Count > 0)
            Problem("figure left in the middle of a movement", string.Join(" ", t.Scene.Poses.Keys.Select(m => $"{m.Unit.Id}.{m.Index}")));
        if (t.Overlay.Sprites.Count > 0)
            Problem("picture of a spell left on the map");
        if (t.Curtain.Visible)
            Problem("curtain left closed");
        if (t.Scene.MenuOpen || t.Scene.CursorHidden)
            Problem("cursor hidden although the player is to choose");
        if (_game.View is StageView && GetViewport().GetCamera3D() == null)
            Problem("no camera: the map is black");
        if (GetViewport().Disable3D)
            Problem("map not drawn");
        var standing = flow.Battle.Units.Where(u => u.OnMap).SelectMany(u => u.All).Where(m => m.Alive).ToList();
        if (standing.Any(m => m.Hp is < 1 or > 10))
            Problem("HP of somebody standing", string.Join(" ", standing.Where(m => m.Hp is < 1 or > 10).Select(m => $"{m.Unit.Id}.{m.Index} {m.Hp}")));
        if (standing.Select(m => (m.X, m.Y)).Distinct().Count() != standing.Count)
            Problem("two on one cell", string.Join(" ", standing.GroupBy(m => (m.X, m.Y)).Where(g => g.Count() > 1).Select(g => g.Key)));
    }

    public override void _Process(double delta)
    {
        if (Array.IndexOf(Settings.Speeds, Engine.TimeScale) >= 0)         // the game's own choice of speed
            Engine.TimeScale = _haste;
        // between two actions pass one to four pictures of the screen, so that some come while things move
        if (--_frame > 0)
            return;
        _frame = 1 + _dice.Next(4);
        Look();
        // the screens before a battle take their time; only now and then a senseless button there counts
        if (_game.Flow == null && _dice.Next(8) > 0 && Menus.Count == 0 && Choosing.Count == 0 && !Talking && !Message)
            return;
        if (_done++ >= _actions)
        {
            Report();
            Main.Leave(GetTree());
            return;
        }
        Act();
        if (_done % 5000 == 0)
            GD.Print($"action {_done}: nodes {Performance.GetMonitor(Performance.Monitor.ObjectNodeCount)}, orphans {Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount)}, objects {Performance.GetMonitor(Performance.Monitor.ObjectCount)}, memory {GC.GetTotalMemory(true) / 1000000} MB");
    }

    public override void _ExitTree()
    {
        if (_done < _actions)
            GD.Print($"the program was ended at action {_done}\n    {string.Join("\n    ", _last)}");
    }

    void Report() => GD.Print($"seed {_seed}: {_done - 1} actions, {_games} battles entered, highest turn {_highestTurn}; "
        + string.Join(", ", _counts.OrderByDescending(c => c.Value).Select(c => $"{c.Key} {c.Value}"))
        + $"\n    at the end: {Picture()}\n    {string.Join("\n    ", _last)}");
}
