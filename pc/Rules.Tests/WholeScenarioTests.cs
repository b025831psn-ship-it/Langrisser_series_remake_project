namespace Langrisser.Rules.Tests;

/// <summary>Scenario 1 from its opening to its end with real fights, the player's side led by a simple plan.</summary>
public class WholeScenarioTests
{
    [GameDataTheory]
    [InlineData(1), InlineData(2), InlineData(3), InlineData(4), InlineData(5), InlineData(6), InlineData(7), InlineData(8)]
    public void ScenarioOneEnds(int seed)
    {
        var fixes = Fixes.Of([.. Enumerable.Range(1, 29).Where(n => n != Fixes.FriendSpellReward)]);
        var file = GameData.Scenario(1);
        var battle = ScenarioStart.Create(GameData.Tables, ScenarioStart.NewGame(GameData.Tables), file, new Rng(seed * 1000), fixes);
        for (int i = 0; i < file.StartCells.Count; i++)
        {
            while (Trade.Hire(battle, battle.Units[i], Trade.Hirable(battle, battle.Units[i])[0])) { }
            ScenarioStart.Deploy(battle, battle.Units[i], file.StartCells[i]);
        }
        var events = new ScenarioEvents(battle, file);
        var flow = new TurnFlow(battle, events);
        ScenarioStart.Begin(events).Concat(flow.BeginTurn()).Run(Answer);
        while (!flow.Over && battle.Save.Turn < 60)
        {
            foreach (var m in battle.Units.SelectMany(u => u.All.Reverse()).ToList())
                if (!flow.Over && TurnFlow.CanAct(m))
                    Lead(flow, m);
            flow.EndTurn().Run(Answer);
            Check(battle);
        }
        Assert.True(flow.Over, "still going on after 60 turns");
    }

    /// <summary>A battle that is saved, read again and played on goes exactly as the one that was never left.</summary>
    [GameDataTheory]
    [InlineData(1, 1), InlineData(2, 2), InlineData(3, 4), InlineData(4, 6), InlineData(5, 3)]
    public void SavedBattleGoesOnTheSame(int seed, int savedAfter)
    {
        var fixes = Fixes.Of([.. Enumerable.Range(1, 29).Where(n => n != Fixes.FriendSpellReward)]);
        var file = GameData.Scenario(1);
        var battle = ScenarioStart.Create(GameData.Tables, ScenarioStart.NewGame(GameData.Tables), file, new Rng(seed * 1000), fixes);
        for (int i = 0; i < file.StartCells.Count; i++)
        {
            while (Trade.Hire(battle, battle.Units[i], Trade.Hirable(battle, battle.Units[i])[0])) { }
            ScenarioStart.Deploy(battle, battle.Units[i], file.StartCells[i]);
        }
        var events = new ScenarioEvents(battle, file);
        var flow = new TurnFlow(battle, events);
        ScenarioStart.Begin(events).Concat(flow.BeginTurn()).Run(Answer);
        for (int turn = 0; turn < savedAfter; turn++)
            Turn(flow);

        var time = new DateTime(2026, 12, 24, 1, 2, 3);
        var bytes = SavedGame.Of(battle, events, ScenarioStart.NewGame(GameData.Tables), time).Write();
        var saved = SavedGame.Read(bytes);
        Assert.NotNull(saved);
        Assert.Equal(time, saved.Time);
        Assert.Equal(ScenarioStart.NewGame(GameData.Tables).Bytes, saved.FromTheStart.Save.Bytes);
        var (again, moreEvents) = saved.Resume(GameData.Tables, file, new Rng(battle.Rng.Value), fixes);
        var more = new TurnFlow(again, moreEvents);
        more.BeginTurn(loaded: true).Run(Answer);
        for (int turn = 0; turn < 3; turn++)
        {
            Turn(flow);
            Turn(more);
            Assert.Equal(battle.Save.Bytes, again.Save.Bytes);
            Assert.Equal(battle.Units.SelectMany(u => u.Bytes), again.Units.SelectMany(u => u.Bytes));
            Assert.Equal(battle.Rng.Value, again.Rng.Value);
            Assert.Equal(events.Outcome, moreEvents.Outcome);
        }

        bytes[100] ^= 1;
        Assert.Null(SavedGame.Read(bytes));
        Assert.Null(SavedGame.Read(bytes[..50]));
    }

    static void Turn(TurnFlow flow)
    {
        foreach (var m in flow.Battle.Units.SelectMany(u => u.All.Reverse()).ToList())
            if (!flow.Over && TurnFlow.CanAct(m))
                Lead(flow, m);
        if (!flow.Over)
            flow.EndTurn().Run(Answer);
    }

    static void Lead(TurnFlow flow, Member m)
    {
        var battle = flow.Battle;
        flow.Select(m).Run(Answer);
        if (flow.Over || !TurnFlow.CanAct(m))
            return;
        var enemies = battle.Units.Where(u => u.OnMap && (u.Side & 12) != 0).SelectMany(u => u.All).Where(e => e.Alive).ToList();
        var cells = Movement.Range(battle, m).Cells.ToList();
        var hit = cells.SelectMany(c => Combat.Targets(battle, m, c).Select(t => (c, t)))
            .OrderByDescending(x => Combat.Forecast(battle, m, x.c, x.t) is var (a, d) ? a.Expected - d.Expected : 0).FirstOrDefault();
        if (hit.t != null && m.Hp > 5)
        {
            TurnFlow.Put(m, hit.c);
            flow.Attack(m, hit.t).Run(Answer);
            return;
        }
        if (m.IsCommander && m.Hp < 8)
        {
            flow.Rest(m.Unit).Run(Answer);
            return;
        }
        if (enemies.Count > 0)
            TurnFlow.Put(m, cells.MinBy(c => enemies.Min(e => c.Distance(new Cell(e.X, e.Y)))));
        flow.Stay(m).Run(Answer);
    }

    static void Answer(Show show)
    {
        if (show is EventFight f)
            f.HpAfter = (f.Attacker.Hp, 0);
        else if (show is Question { Answered: false } q)
            q.Answer = 0;
    }

    static void Check(Battle battle)
    {
        var standing = battle.Units.Where(u => u.OnMap).SelectMany(u => u.All).Where(m => m.Alive).ToList();
        Assert.All(standing, m => Assert.InRange(m.Hp, 1, 10));
        Assert.Equal(standing.Count, standing.Select(m => (m.X, m.Y)).Distinct().Count());
    }
}
