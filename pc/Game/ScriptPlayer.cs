using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Plays a list of actions for checks without a person: `Game -- --script "cell 20,32; shot a.png"`.
/// Actions: cell x,y (as if that cell were clicked), click x,y (window pixels), look x,y, zoom n, view, turn, wait seconds,
/// shot file, quit.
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
        await Wait(.5);
        foreach (var action in actions)
        {
            var (verb, rest) = action.Split(' ', 2) is [var v, var r] ? (v, r) : (action, "");
            var n = verb is "shot" ? [] : rest.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(float.Parse).ToArray();
            switch (verb)
            {
                case "cell": game.Choose(new Cell((int)n[0], (int)n[1])); break;
                case "click":
                    foreach (var down in new[] { true, false })
                        Input.ParseInputEvent(new InputEventMouseButton
                        {
                            ButtonIndex = MouseButton.Left, Pressed = down, Position = new Vector2(n[0], n[1]),
                            GlobalPosition = new Vector2(n[0], n[1]),
                        });
                    break;
                case "look": game.View.Focus(new Vector2(n[0], n[1])); break;
                case "zoom": game.View.Zoom((int)n[0]); break;
                case "view": game.SwitchView(); break;
                case "turn": game.EndTurn(); break;
                case "wait": await Wait(n[0]); break;
                case "shot":
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    GetViewport().GetTexture().GetImage().SavePng(rest);
                    break;
                case "quit": GetTree().Quit(); return;
                default: GD.PushError($"unknown action: {action}"); break;
            }
            await Wait(.05);
        }
    }

    async Task Wait(double seconds) =>
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
}
