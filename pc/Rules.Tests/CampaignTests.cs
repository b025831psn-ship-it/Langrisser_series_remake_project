namespace Langrisser.Rules.Tests;

/// <summary>The whole way through the game: every scenario leads to the next one, with the same heroes, up to an ending.</summary>
public class CampaignTests
{
    const int Games = 60, Tries = 60, LongestWay = 25, Unused = 81;

    [GameDataFact]
    public void EveryWayLeadsToAnEnding()
    {
        // from the beginning again and again, then once from every scenario, because chance finds few of the hidden ones
        int[] starts = [.. Enumerable.Repeat(1, Games), .. Enumerable.Range(1, ScenarioFile.LastPlayed).Where(n => n != Unused)];
        var faults = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, starts.Length, i =>
        {
            if (Walk(starts[i], i) is { } fault)
                faults.Add(fault);
        });
        Assert.Empty(faults);
    }

    /// <summary>What went wrong, or null.</summary>
    static string? Walk(int scenario, int seed)
    {
        var save = ScenarioStart.NewGame(GameData.Tables);
        var way = new List<int>();
        while (way.Count < LongestWay)
        {
            way.Add(scenario);
            if (Win(scenario, seed, save) is not { } game)
                return $"{string.Join(" ", way)}: not won";
            bool last = GameData.Tables.Chapter(scenario) == GameTables.LastChapter;
            if (ScenarioEnd.Finish(game.Events) == null != last)
                return $"{string.Join(" ", way)}: wrong settlement";
            scenario = game.Events.Outcome.Next;
            if (last)
                return scenario is >= 80 and <= 94 ? null : $"{string.Join(" ", way)}: ending {scenario}";
            if (!ScenarioFile.IsPlayed(scenario))
                return $"{string.Join(" ", way)}: {scenario} follows";
            game.Battle.Save.Scenario = scenario;
            save = SavedGame.Read(SavedGame.Of(game.Battle.Save, DateTime.Now).Write())!.Save;
        }
        return $"{string.Join(" ", way)}: no end";
    }

    static Playthrough? Win(int scenario, int seed, SaveData save)
    {
        for (int i = 0; i < Tries; i++)
        {
            var game = new Playthrough(scenario, seed * Tries + i, Fixes.Decided, new SaveData(save.Bytes));
            game.Play();
            if (game.Events.Outcome.Kind == EndKind.Cleared)
                return game;
        }
        return null;
    }
}
