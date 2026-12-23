namespace Langrisser.Rules.Tests;

/// <summary>The table of cells still says where everybody stands after somebody walked and was then summoned or sent.</summary>
public class OccupancyTests
{
    static (Battle, TurnFlow, Unit) Begin()
    {
        var file = GameData.Scenario(1);
        var battle = ScenarioStart.Create(GameData.Tables, ScenarioStart.NewGame(GameData.Tables), file, new Rng(1), Fixes.None);
        for (int i = 0; i < file.StartCells.Count; i++)
        {
            Trade.Hire(battle, battle.Units[i], Trade.Hirable(battle, battle.Units[i])[0]);
            ScenarioStart.Deploy(battle, battle.Units[i], file.StartCells[i]);
        }
        var events = new ScenarioEvents(battle, file);
        var flow = new TurnFlow(battle, events);
        foreach (var _ in ScenarioStart.Begin(events).Concat(flow.BeginTurn())) { }
        return (battle, flow, battle.Find(1)!);
    }

    static void Walk(Battle battle, Member m)
    {
        var at = new Cell(m.X, m.Y);
        at = Movement.Around(at).First(c => Movement.Playable(battle, c) && battle.At(c) == null);
        (m.X, m.Y) = (at.X, at.Y);
    }

    static void Same(Battle battle)
    {
        battle.Cells.Follow();
        var right = new Occupancy(battle);
        Assert.Equal(right.Owner[..Occupancy.Size], battle.Cells.Owner[..Occupancy.Size]);
        Assert.Equal(right.Slot[..Occupancy.Size], battle.Cells.Slot[..Occupancy.Size]);
    }

    [GameDataFact]
    public void Summoned()
    {
        var (battle, flow, u) = Begin();
        u.Mp = 90;
        for (int i = 0; i < 3; i++)         // the second and third take the place of the one before
        {
            foreach (var _ in flow.Summon(u, 0)) { }
            Same(battle);
            Walk(battle, u[Unit.Monster]);
            Walk(battle, u[1]);
        }
        Same(battle);
    }

    [GameDataFact]
    public void Sent()
    {
        var (battle, flow, u) = Begin();
        u.Mp = 90;
        var home = new Cell(u[0].X, u[0].Y);
        foreach (var m in u.All.Where(m => m.Alive))
            Walk(battle, m);
        foreach (var _ in flow.Send(battle.Find(1)![0], u, home)) { }
        Same(battle);
        Walk(battle, u[1]);
        Same(battle);
    }
}
