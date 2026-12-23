using System.Diagnostics;
using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Plays a list of actions for checks without a person: `Game -- --script "start; cell 20,32; shot a.png"`.
/// Actions: start (title and preparations with all soldiers, story skipped), hurry 0/1 (nobody has to click texts away),
/// cell x,y (as if that cell were clicked), click x,y and point x,y (window pixels), key NAME, look x,y, zoom n, view, turn,
/// auto SEED FOLDER (plays the scenario to its end and takes pictures of what is new), wait seconds, shot file, quit.
/// </summary>
public static class Script
{
    public static string[]? FromCommandLine()
    {
        var args = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(args, "--script");
        return i >= 0 && i + 1 < args.Length ? args[i + 1].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : null;
    }
}

public partial class ScriptPlayer(Main game, string[] actions) : Node
{
    public ScriptPlayer() : this(null!, []) { }

    public override async void _Ready()
    {
        if (actions.FirstOrDefault(a => a.StartsWith("auto")) is { } auto)
            Prepare(auto.Split(' '));
        await Wait(.5);
        foreach (var action in actions)
        {
            var (verb, rest) = action.Split(' ', 2) is [var v, var r] ? (v, r) : (action, "");
            float[] n = verb is "cell" or "point" or "click" or "look" or "zoom" or "wait" or "hurry" ? [.. rest.Split(',').Select(float.Parse)] : [];
            switch (verb)
            {
                case "cell": game.Give(new Act.Pick(new Cell((int)n[0], (int)n[1]))); break;
                case "click": Click(new Vector2(n[0], n[1])); break;
                case "point": Input.ParseInputEvent(new InputEventMouseMotion { Position = new Vector2(n[0], n[1]), GlobalPosition = new Vector2(n[0], n[1]) }); break;
                case "key": Press(Enum.Parse<Key>(rest)); break;
                case "look": game.View.Focus(new Vector2(n[0], n[1])); break;
                case "zoom": game.View.Zoom((int)n[0]); break;
                case "view": game.SwitchView(); break;
                case "turn": game.Give(new Act.EndTurn()); break;
                case "hurry": Pace.Automatic = n[0] != 0; break;
                case "wait": await Wait(n[0]); break;
                case "shot": await Shot(rest); break;
                case "auto": return;
                case "quit": GetTree().Quit(); return;
                default: GD.PushError($"unknown action: {action}"); break;
            }
            await Wait(.05);
        }
    }

    static void Click(Vector2 at)
    {
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        foreach (var down in new[] { true, false })
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at });
    }

    static void Press(Key key)
    {
        foreach (var down in new[] { true, false })
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });
    }

    async Task Shot(string file)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(file);
    }

    async Task Wait(double seconds) =>
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    // ------------------------------------------------------------ a whole scenario

    string _folder = "";
    int _pictures;
    readonly Stopwatch _watch = Stopwatch.StartNew();

    void Prepare(string[] args)
    {
        game.Seed = int.Parse(args[1]);
        _folder = args[2];
        Pace.Automatic = true;
        game.Autopilot = Lead;
        Windows.Automatic = (_, _) => 0;
        Ending.Finished = async won =>
        {
            GD.Print($"end: {(won ? "won" : "lost")} in turn {game.Flow!.Battle.Save.Turn} after {_watch.Elapsed.TotalSeconds:F0} s; "
                + $"not shown: {string.Join(", ", Director.Missing)}");
            await Wait(1.5);
            await Shot($"{_folder}/end.png");
            GetTree().Quit();
        };
    }

    /// <summary>The same simple plan as in WholeScenarioTests: attack what is worth it, otherwise walk to the enemy.</summary>
    async Task Lead(Director director, TurnFlow flow)
    {
        var battle = flow.Battle;
        GD.Print($"turn {battle.Save.Turn}, {_watch.Elapsed.TotalSeconds:F0} s");
        await Shot($"{_folder}/turn{battle.Save.Turn:D2}.png");
        foreach (var m in battle.Units.SelectMany(u => u.All.Reverse()).ToList())
        {
            if (flow.Over || !TurnFlow.CanAct(m))
                continue;
            await director.Play(flow.Select(m));
            if (flow.Over || !TurnFlow.CanAct(m))
                continue;
            var cells = Movement.Range(battle, m).Cells.ToList();
            var hit = cells.SelectMany(c => Combat.Targets(battle, m, c).Select(t => (Cell: c, Target: t)))
                .OrderByDescending(x => Combat.Forecast(battle, m, x.Cell, x.Target) is var (a, d) ? a.Expected - d.Expected : 0).FirstOrDefault();
            if (hit.Target != null && m.Hp > 5)
            {
                await Go(director, battle, m, hit.Cell);
                await director.Play(flow.Attack(m, hit.Target));
            }
            else if (m.IsCommander && m.Hp < 8)
                await director.Play(flow.Rest(m.Unit));
            else
            {
                var enemies = battle.Units.Where(u => u.OnMap && (u.Side & 12) != 0).SelectMany(u => u.All).Where(e => e.Alive).ToList();
                if (enemies.Count > 0)
                    await Go(director, battle, m, cells.MinBy(c => enemies.Min(e => c.Distance(new Cell(e.X, e.Y)))));
                await director.Play(flow.Stay(m));
            }
        }
    }

    static async Task Go(Director director, Battle battle, Member m, Cell to)
    {
        var from = new Cell(m.X, m.Y);
        var way = Movement.Path(battle, m, to);
        TurnFlow.Put(m, to);
        await director.Walk(m, from, way);
    }
}
