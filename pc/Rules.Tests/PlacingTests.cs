namespace Langrisser.Rules.Tests;

/// <summary>0x06041800: the player distributes the commanders over the start cells.</summary>
public class PlacingTests
{
    static (Battle Battle, ScenarioFile File, Unit[] Party) Begin(int scenario)
    {
        var file = GameData.Scenario(scenario);
        var battle = ScenarioStart.Create(GameData.Tables, ScenarioStart.NewGame(GameData.Tables), file, new Rng(1), Fixes.None);
        var party = battle.Units[..file.Party.Count];
        foreach (var u in party)
        {
            ScenarioStart.TakeAway(battle, u);
            Trade.Hire(battle, u, Trade.Hirable(battle, u)[0]);
        }
        return (battle, file, party);
    }

    static Cell? CellOf(Unit u) => ScenarioStart.IsPlaced(u) ? new Cell(u[0].X, u[0].Y) : null;

    static void TablesAreRight(Battle battle, Unit[] party)
    {
        foreach (var m in party.Where(ScenarioStart.IsPlaced).SelectMany(u => u.All).Where(m => m.Alive))
            Assert.True(battle.Cells.IsAt(m, battle.Cells.Index(m)));
    }

    [GameDataFact]
    public void CommandersChangePlaces()
    {
        var (battle, file, party) = Begin(2);
        Assert.False(file.CellsAreFixed);
        var (a, b) = (file.StartCells[0], file.StartCells[1]);
        Assert.True(ScenarioStart.PlaceAt(battle, party[0], a));
        Assert.False(ScenarioStart.PlaceAt(battle, party[0], a));
        Assert.True(ScenarioStart.PlaceAt(battle, party[1], a));        // the newcomer had no cell, so the other has none now
        Assert.Equal((null, a), (CellOf(party[0]), CellOf(party[1])));
        ScenarioStart.PlaceAt(battle, party[0], b);
        ScenarioStart.PlaceAt(battle, party[0], a);
        Assert.Equal((a, b), (CellOf(party[0]), CellOf(party[1])));
        TablesAreRight(battle, party);
    }

    /// <summary>Whoever was placed by hand, in whatever order, stands there when the scenario's own opening is over.</summary>
    [GameDataFact]
    public void EveryScenarioCanBePlaced()
    {
        for (int n = 1; n <= 92; n++)
        {
            var (battle, file, party) = Begin(n);
            if (file.CellsAreFixed)
                continue;
            for (int i = 0; i < party.Length; i++)
                ScenarioStart.PlaceAt(battle, party[i], file.StartCells[^(i + 1)]);
            Assert.All(party, u => Assert.True(ScenarioStart.IsPlaced(u), $"scenario {n}"));
            Assert.Equal(party.Length, party.Select(CellOf).Distinct().Count());
            TablesAreRight(battle, party);
            Assert.All(party.Select((u, i) => (u, i)), p => Assert.Equal(file.StartCells[^(p.i + 1)], CellOf(p.u)));
        }
    }

    [GameDataFact]
    public void AbsentHeroesLayDownWhatTheyWear()
    {
        var save = ScenarioStart.NewGame(GameData.Tables);
        (save.Bag[0], save.Bag[1]) = ((1, 1), (2, 5));
        (save.Hero(1).Item1, save.Hero(5).Item2) = (1, 2);
        Bag.ReturnFromAbsent(save, [1, 2]);
        Assert.Equal(((1, 1), (2, Bag.Nobody)), (save.Bag[0], save.Bag[1]));
        Assert.Equal((1, 0), (save.Hero(1).Item1, save.Hero(5).Item2));
    }

    /// <summary>The original asks whether to save when the preparations are over; from that save the scenario begins like without it.</summary>
    [GameDataFact]
    public void SavedBeforeTheOpening()
    {
        for (int n = 1; n <= 92; n++)
        {
            var (battle, file, party) = Begin(n);
            for (int i = 0; i < party.Length; i++)
                ScenarioStart.PlaceAt(battle, party[i], file.StartCells[file.CellsAreFixed ? i : ^(i + 1)]);
            var events = new ScenarioEvents(battle, file);
            var saved = SavedGame.Read(SavedGame.Of(battle, events, ScenarioStart.NewGame(GameData.Tables), DateTime.Now).Write())!;
            Assert.Equal(0, saved.Save.Turn);
            var (again, moreEvents) = saved.Resume(GameData.Tables, file, new Rng(battle.Rng.Value), Fixes.None);
            foreach (var (b, e) in new[] { (battle, events), (again, moreEvents) })
            {
                foreach (var show in ScenarioStart.Begin(e))
                    WholeScenarioTests.Answer(show);
                foreach (var show in new TurnFlow(b, e).BeginTurn())
                    WholeScenarioTests.Answer(show);
            }
            Assert.Equal(battle.Save.Bytes, again.Save.Bytes);
            Assert.Equal(battle.Units.SelectMany(u => u.Bytes), again.Units.SelectMany(u => u.Bytes));
            Assert.Equal(battle.Ground.Tile, again.Ground.Tile);
            Assert.Equal(events.Outcome, moreEvents.Outcome);
        }
    }
}
