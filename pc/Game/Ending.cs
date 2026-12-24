using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>0x06020194: what comes when a scenario is over, won or lost. After the last chapter <see cref="Finale"/> follows.</summary>
public sealed class Ending(Control screen, Theatre theatre, Texts texts)
{
    /// <summary>The next scenario, or null: back to the title.</summary>
    /// <param name="playable">Whether a scenario can be played already.</param>
    public async Task<SavedGame?> Show(ScenarioEvents events, Func<int, bool> playable)
    {
        const double before = 0x78 / 60.0, fade = 4 * 8 / 60.0;
        bool won = events.Outcome.Kind == EndKind.Cleared;
        Finished?.Invoke(won);
        Sounds.EndMusic();
        if (won)
            await Pace.Seconds(screen, before);
        var dark = new ColorRect { Color = Colors.Black with { A = 0 } };
        dark.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        screen.AddChild(dark);
        for (double t = 0; t < fade; t += screen.GetProcessDeltaTime())
        {
            dark.Color = Colors.Black with { A = (float)(t / fade) };
            await Pace.Frame(screen);
        }
        dark.Color = Colors.Black;
        theatre.Hud.Visible = false;
        try
        {
            return won ? await Settle(events, playable, dark) : null;
        }
        finally
        {
            dark.QueueFree();
        }
    }

    async Task<SavedGame?> Settle(ScenarioEvents events, Func<int, bool> playable, Control over)
    {
        var battle = events.Battle;
        if (ScenarioEnd.Finish(events) is { } settlement)
        {
            var page = new SettlementScreen(battle, settlement, theatre.Scene.Figures, texts);
            over.AddChild(page);
            await page.Run();
            page.QueueFree();
        }
        else
            return null;                        // no money, no saving: the last chapter is over
        var save = battle.Save;
        save.Scenario = events.Outcome.Next;
        var places = new SaveScreen(save, texts, battle.Tables);
        over.AddChild(places);
        await places.Run();
        places.QueueFree();
        if (playable(save.Scenario))
            return SavedGame.Of(save, DateTime.Now);
        var windows = new Windows();
        over.AddChild(windows);
        await windows.Tell("다음 시나리오는 아직 만드는 중입니다.", WindowColour.Dark, seconds: 0);
        return null;
    }

    /// <summary>For checks.</summary>
    public static Action<bool>? Finished { get; set; }
}
