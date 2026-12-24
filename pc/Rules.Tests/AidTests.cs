using System.Diagnostics;

namespace Langrisser.Rules.Tests;

/// <summary>What the original does not have: it must help without changing anything of the game itself.</summary>
public class AidTests
{
    static (Battle Battle, ScenarioEvents Events, TurnFlow Flow) Begin(int scenario)
    {
        var file = GameData.Scenario(scenario);
        var battle = ScenarioStart.Create(GameData.Tables, ScenarioStart.NewGame(GameData.Tables), file, new Rng(7), Fixes.Decided);
        for (int i = 0; i < file.StartCells.Count; i++)
            ScenarioStart.Deploy(battle, battle.Units[i], file.StartCells[i]);
        var events = new ScenarioEvents(battle, file);
        var flow = new TurnFlow(battle, events);
        ScenarioStart.Begin(events).Concat(flow.BeginTurn()).Run(Answer);
        return (battle, events, flow);
    }

    static void Answer(Show show)
    {
        if (show is Question q)
            q.Answer = 0;
    }

    [GameDataFact]
    public void SearchFindsWhatIsLeft()
    {
        const int potion = 0x52;
        var (battle, events, flow) = Begin(1);
        Assert.Equal([new Cell(24, 5), new Cell(18, 25)], events.HiddenPlaces().Order(Comparer<Cell>.Create((a, b) => a.Y - b.Y)));
        battle.Units[0].Mp = 8;
        var found = flow.Search(battle.Units[0]).ToList().OfType<PlacesFound>().Single();
        Assert.Equal(2, found.Places.Count);
        Assert.Equal(8 - TurnFlow.SearchMp, battle.Units[0].Mp);
        Assert.False(TurnFlow.CanAct(battle.Units[0][0]));
        var story = battle.Save.Story;
        story[potion] = true;
        Assert.Equal([new Cell(24, 5)], events.HiddenPlaces());

        var saved = SavedGame.Read(SavedGame.Of(battle, events, ScenarioStart.NewGame(GameData.Tables), DateTime.Now).Write());
        Assert.True(saved!.Resume(GameData.Tables, GameData.Scenario(1), new Rng(), Fixes.Decided).Events.State.Searched);
    }

    [GameDataFact]
    public void SmashedGroundIsStillKnownAsSuchAfterLoading()
    {
        var (battle, events, _) = Begin(1);
        var tree = Enumerable.Range(0, battle.Ground.Tile.Length).First(i => battle.Ground.Tile[i] == 1);
        battle.Ground.Break(new Cell(tree % battle.Ground.Width, tree / battle.Ground.Width));
        var saved = SavedGame.Read(SavedGame.Of(battle, events, ScenarioStart.NewGame(GameData.Tables), DateTime.Now).Write());
        var ground = saved!.Resume(GameData.Tables, GameData.Scenario(1), new Rng(), Fixes.Decided).Battle.Ground;
        Assert.Equal(1, ground.Untouched[tree]);
        Assert.Equal(battle.Ground.Tile, ground.Tile);
        Assert.NotEqual(1, ground.Tile[tree]);
    }

    [GameDataFact]
    public void LookingAheadChangesNothing()
    {
        var (battle, _, _) = Begin(1);
        var (own, enemy) = (battle.Units[0], battle.Units.First(u => u.OnMap && u.Side == 4));
        TurnFlow.Put(own[0], new Cell(enemy[1].X, enemy[1].Y + 1));
        var before = battle.Units.SelectMany(u => u.Bytes).ToArray();
        int dice = battle.Rng.Value;
        var time = Stopwatch.StartNew();
        var outlook = Combat.Foresee(battle, own[0], enemy[1], animation: true);
        double fights = time.Elapsed.TotalMilliseconds;
        time.Restart();
        var struck = Combat.Threatened(battle, battle.Units.Where(u => u.Side == 4));
        double threat = time.Elapsed.TotalMilliseconds;
        Assert.Equal(dice, battle.Rng.Value);
        Assert.Equal(before, battle.Units.SelectMany(u => u.Bytes).ToArray());
        Assert.InRange(outlook.Defender.Hp, 0, 10);
        Assert.Contains(new Cell(own[0].X, own[0].Y), struck);
        Assert.True(fights < 1000 && threat < 1000, $"{fights} ms, {threat} ms");
        Console.WriteLine($"foresee {fights:F0} ms, threat {threat:F0} ms, {outlook}");
    }
}
