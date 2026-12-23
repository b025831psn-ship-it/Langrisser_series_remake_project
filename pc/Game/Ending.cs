using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>What is shown when a scenario is over, won or lost.</summary>
public sealed class Ending(Control screen, Theatre theatre, Texts texts)
{
    /// <summary>True: once more from the preparations.</summary>
    public async Task<bool> Show(ScenarioEvents events)
    {
        bool won = events.Outcome.Kind == EndKind.Cleared;
        Finished?.Invoke(won);
        theatre.Hud.Visible = false;
        var back = new ColorRect { Color = Colors.Black with { A = 0 } };
        back.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        screen.AddChild(back);
        for (int i = 1; i <= 20; i++)
        {
            back.Color = Colors.Black with { A = i * .04f };
            await Pace.Seconds(back, .03);
        }
        var windows = new Windows();
        back.AddChild(windows);
        int turns = events.Battle.Save.Turn;
        await windows.Tell(won ? "승리!" : "GAME OVER", won ? WindowColour.Player : WindowColour.Enemy, seconds: 0);
        if (won)
            Sounds.Music(Sounds.MusicSettled);
        if (won && ScenarioEnd.Finish(events) is { } s)
            await windows.Tell(Summary(events.Battle, s, turns), WindowColour.Dark, seconds: 0);
        int answer = await windows.Ask(won ? "시나리오 1을 끝냈습니다.\n시험판은 여기까지입니다." : "주인공 일행이 패배했습니다.",
            [new("처음부터 다시"), new("제목으로")], mayCancel: false);
        back.QueueFree();
        return answer == 0;
    }

    /// <summary>For checks.</summary>
    public static Action<bool>? Finished { get; set; }

    string Summary(Battle battle, Settlement s, int turns)
    {
        var lines = new List<string> { $"걸린 턴              {turns}턴", $"시나리오 상금        {s.Bonus * 10}P" };
        foreach (var group in s.Prizes.GroupBy(p => (Name: p.Member.IsCommander ? texts.Name(p.Member.Unit.Id) : texts.Class(p.Member.Class), p.Money)))
            lines.Add($"{group.Key.Name} 격파  {group.Count()} x {group.Key.Money * 10}P");
        foreach (var t in s.Saved.Where(t => t.Soldiers > 0))
            lines.Add($"{texts.Name(t.Unit.Id)}: 살아 돌아온 용병 {t.Soldiers}명" + (t.AGained > 0 ? $", A 수정 +{t.AGained}" : ""));
        lines.Add($"소지금               {s.Money * 10}P");
        return string.Join("\n", lines);
    }
}
