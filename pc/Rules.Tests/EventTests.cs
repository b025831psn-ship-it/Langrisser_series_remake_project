using System.Collections.Concurrent;

namespace Langrisser.Rules.Tests;

/// <summary>Runs all cases of tools/golden_events.py once; the tests look at the results.</summary>
public sealed class EventCaseResults
{
    const int ScriptAddress = 3000;

    internal ConcurrentDictionary<CaseKind, int> Done { get; } = new();
    internal ConcurrentQueue<(CaseKind Kind, string Text)> Failures { get; } = new();

    public EventCaseResults()
    {
        if (GameData.Exists && File.Exists(GameData.EventCases))
            Parallel.ForEach(EventCase.ReadAll(GameData.EventCases), Try);
    }

    void Try(EventCase c)
    {
        Done.AddOrUpdate(c.Kind, 1, (_, n) => n + 1);
        string what = $"case {c.Number}, scenario {c.Scenario}, arguments {Convert.ToHexString(c.Arguments)}: ";
        try
        {
            var script = c.Section.Length > 0 ? new EventScript(c.Section) : null;
            var events = EventCaseState.Restore(c.Before, GameData.Scenario(Math.Max(1, c.Scenario)), script);
            var answers = new Answers(c);
            Work(c, ref events).Run(answers.Give);
            if (c.Undefined)
                return;
            var wrong = EventCaseState.Compare(EventCaseState.Take(events), c.After);
            if (!answers.AllUsed)
                wrong.Add("not every question was asked");
            var fired = events.State.Fired.SelectMany(f => new[] { (byte)f.Table, (byte)f.Flag }).ToArray();
            if (!fired.AsSpan().SequenceEqual(c.Fired))
                wrong.Add($"conditions {Convert.ToHexString(fired)} instead of {Convert.ToHexString(c.Fired)}");
            if (wrong.Count > 0)
                Failures.Enqueue((c.Kind, what + string.Join("; ", wrong)));
        }
        catch (Exception e)
        {
            Failures.Enqueue((c.Kind, what + e));
        }
    }

    static IEnumerable<Show> Work(EventCase c, ref ScenarioEvents events)
    {
        var battle = events.Battle;
        battle.Cursor.InEvent = c.Kind == CaseKind.Command;     // else Check does it
        switch (c.Kind)
        {
            case CaseKind.Check:
                return events.Check((EventRequests)c.Arguments[0]);
            case CaseKind.Command:
                battle.Cursor.InEvent = true;
                return events.Run(ScriptAddress);
            case CaseKind.Levels:
                return Growth.LevelUps(battle);
            case CaseKind.Loot:
                return Aftermath.Loot(battle);
            case CaseKind.Clear:
                return Aftermath.ClearFallen(battle);
            case CaseKind.Give:
                return Bag.Add(battle, c.Arguments[0]);
            case CaseKind.Fight:
                Aftermath.AfterFight(battle, events.State.Acting!, events.State.Target!);
                break;
            case CaseKind.Create:
                events = new(ScenarioStart.Create(battle.Tables, battle.Save, events.Scenario, battle.Rng), events.Scenario);
                break;
            case CaseKind.Hide:
                ScenarioStart.ClearStage(battle);
                break;
            case CaseKind.ClearExp:
                ScenarioEnd.ClearExperience(battle);
                break;
            case CaseKind.Result:
                ScenarioEnd.Settle(battle);
                break;
            case CaseKind.SaveHeroes:
                ScenarioEnd.SaveHeroes(battle);
                break;
            case CaseKind.NewGame:
                ScenarioStart.NewGame(battle.Tables).Bytes.CopyTo(battle.Save.Bytes, 0);
                break;
        }
        return [];
    }

    /// <summary>Gives the answers the model drew. Where the case has none any answer will do.</summary>
    sealed class Answers(EventCase c)
    {
        int _next;
        public bool AllUsed => _next == c.Answers.Length;
        int Next() => _next < c.Answers.Length ? c.Answers[_next++] : c.Undefined ? 0 : throw new InvalidOperationException("one question too many");

        public void Give(Show show)
        {
            if (show is EventFight fight)
                fight.HpAfter = (Next(), Next());
            else if (show is Question q && !(q is AskClass { Classes.Count: 1 }))
                q.Answer = Next();
        }
    }
}

/// <summary>
/// The rules of events, levels, units and scenarios against the Python models that were checked with the original's own code
/// (tools/event_model.py and others). See tools/golden_events.py for what the cases are.
/// </summary>
public class EventTests(EventCaseResults results) : IClassFixture<EventCaseResults>
{
    sealed class CasesTheoryAttribute : TheoryAttribute
    {
        public CasesTheoryAttribute()
        {
            if (!GameData.Exists || !File.Exists(GameData.EventCases))
                Skip = "pc/data/golden/events.bin.gz is missing (made by tools/golden_events.py)";
        }
    }

    [CasesTheory]
    [InlineData(CaseKind.Check, 10000)]
    [InlineData(CaseKind.Command, 1000)]
    [InlineData(CaseKind.Levels, 1000)]
    [InlineData(CaseKind.Fight, 50)]
    [InlineData(CaseKind.Loot, 50)]
    [InlineData(CaseKind.Clear, 1000)]
    [InlineData(CaseKind.Give, 50)]
    [InlineData(CaseKind.Create, 200)]
    [InlineData(CaseKind.Hide, 200)]
    [InlineData(CaseKind.ClearExp, 50)]
    [InlineData(CaseKind.Result, 50)]
    [InlineData(CaseKind.SaveHeroes, 50)]
    [InlineData(CaseKind.NewGame, 1)]
    public void SameAsTheOriginal(CaseKind kind, int atLeast)
    {
        var wrong = results.Failures.Where(f => f.Kind == kind).Select(f => f.Text).ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {results.Done.GetValueOrDefault(kind)} differ:\n{string.Join("\n", wrong.Take(8))}");
        Assert.True(results.Done.GetValueOrDefault(kind) >= atLeast, "too few cases: make them again");
    }
}
