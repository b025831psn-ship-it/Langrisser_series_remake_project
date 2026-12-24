namespace Langrisser.Rules.Tests;

/// <summary>Whole scenarios as a game would run them, and <see cref="Fixes.ImpossibleScenarios"/>.</summary>
public class ScenarioTests
{
    const int LastScenario = 98, LastScene = 107;
    static readonly Fixes All = Fixes.Of([.. Enumerable.Range(1, Fixes.Count)]);

    static List<Playthrough> Play(int games, Func<int, Playthrough> start)
    {
        var played = new Playthrough[games];
        Parallel.For(0, games, i => (played[i] = start(i)).Play());
        return [.. played];
    }

    [GameDataFact]
    public void EveryScenarioRunsToItsEnd()
    {
        // 81 and 93 to 98 are not used and have no victory
        for (int scenario = 1; scenario <= LastScenario; scenario++)
        {
            int number = scenario;
            var games = Play(40, seed => new(number, seed, seed % 2 == 0 ? Fixes.None : All));
            if (number != 81 && number < 93)
                Assert.True(games.Any(g => g.Events.Outcome is { Kind: EndKind.Cleared, Next: > 0 }), $"scenario {number} was never won");
        }
    }

    [GameDataFact]
    public void EverySceneWithoutFightEnds()
    {
        for (int scene = LastScenario + 1; scene <= LastScene; scene++)
            for (int seed = 0; seed < 10; seed++)
            {
                var file = GameData.Scenario(scene);
                var battle = ScenarioStart.Create(GameData.Tables, ScenarioStart.NewGame(GameData.Tables), file, new Rng(seed));
                var events = new ScenarioEvents(battle, file);
                var random = new Random(seed);
                int parts = 0;
                ScenarioStart.Begin(events).Run(show =>
                {
                    parts += show is Say or AskYesNo or AskOfThree or Movie ? 1 : 0;
                    if (show is EventFight fight)
                        fight.HpAfter = (10, 0);
                    else if (show is AskOfThree q)
                        q.Answer = random.Next(3);
                    else if (show is Question { Answered: false } other)
                        other.Answer = 0;
                });
                if (scene is not (101 or 107))      // unused
                    Assert.True(parts > 0, $"nothing happens in scene {scene}");
            }
    }

    [GameDataFact]
    public void EverythingSaidIsInTheTextBlock()
    {
        for (int scenario = 1; scenario <= LastScenario; scenario++)
        {
            var file = GameData.Scenario(scenario);
            var save = ScenarioStart.NewGame(GameData.Tables);
            var events = new ScenarioEvents(ScenarioStart.Create(GameData.Tables, save, file, new Rng()), file);
            ScenarioStart.Begin(events).Run(show =>
            {
                if (show is Say say)
                    Assert.True(file.Text(file.DialogueBlock, say.Text).Length > 0, $"scenario {scenario}, line {say.Text}");
                else if (show is EventFight fight)
                    fight.HpAfter = (10, 0);
                else if (show is Question { Answered: false } q)
                    q.Answer = 0;
            });
        }
    }

    /// <summary>
    /// 7: the ally Leon (D5) falls before the last enemy. 30: Egbert (D8) falls before the player enters Bernhardt's area.
    /// 88: Sonia or Louga leaves after the nine commanders, without a talk.
    /// </summary>
    [GameDataTheory]
    [InlineData(7, 0xD5, 1, 5)]
    [InlineData(30, 0xD8, 6, 40)]
    [InlineData(88, 0, 99, 40)]
    public void ImpossibleScenariosCanBeWonWithTheFix(int scenario, int first, int walksFrom, int strength)
    {
        const int games = 200;
        List<Playthrough> With(Fixes fixes) =>
            Play(games, seed => new(scenario, seed, fixes) { First = first, WalksFrom = walksFrom, Strength = strength });

        var original = With(Fixes.None);
        var repaired = With(Fixes.Of(Fixes.ImpossibleScenarios));
        Assert.Contains(original, g => g.CannotBeWon);
        Assert.DoesNotContain(repaired, g => g.CannotBeWon);
        // whoever could win before still wins the same way
        for (int i = 0; i < games; i++)
            if (original[i].Events.Outcome.Kind == EndKind.Cleared)
                Assert.Equal(original[i].Events.Outcome, repaired[i].Events.Outcome);
    }

    [GameDataFact]
    public void TheFixesChangeThreeScriptsEachOnly()
    {
        for (int scenario = 1; scenario <= LastScenario; scenario++)
        {
            var script = GameData.Scenario(scenario).Events;
            Assert.Equal(scenario is 7 or 30 or 88, !ReferenceEquals(script, ScriptRepairs.Apply(scenario, script)));
            Assert.Equal(scenario is 11 or 20 or 21, !ReferenceEquals(script, ScriptRepairs.RightFaces(scenario, script)));
        }
    }
}
