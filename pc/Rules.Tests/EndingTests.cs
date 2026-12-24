using System.Buffers.Binary;

namespace Langrisser.Rules.Tests;

/// <summary>What comes after the last chapter: which scene belongs to an ending, and the disc's movies in it.</summary>
public class EndingTests
{
    const int WonEverything = 0x3E, WithTheEmpire = 0x3F, Third = 0x56;

    [GameDataTheory]
    [InlineData(80, new int[0], new[] { 8 })]
    [InlineData(94, new int[0], new[] { 8 })]
    [InlineData(84, new int[0], new[] { 9, 11 })]
    [InlineData(84, new[] { WithTheEmpire }, new[] { 9, 11 })]
    [InlineData(84, new[] { WithTheEmpire, Third }, new[] { 9, 10, 11 })]
    [InlineData(85, new int[0], new[] { 12, 10 })]
    [InlineData(85, new[] { WithTheEmpire }, new[] { 12 })]
    [InlineData(87, new int[0], new[] { 13 })]
    [InlineData(88, new int[0], new[] { 14, 16 })]
    [InlineData(88, new[] { WonEverything }, new[] { 14, 15 })]
    public void EndingShowsItsMovies(int ending, int[] flags, int[] movies)
    {
        var save = ScenarioStart.NewGame(GameData.Tables);
        foreach (int flag in flags)
        {
            var story = save.Story;
            story[flag] = true;
        }
        var file = GameData.Scenario(ScenarioEnd.EndingScene(GameData.Tables, ending)!.Value);
        var events = new ScenarioEvents(ScenarioStart.Create(GameData.Tables, save, file, new Rng(0)), file);
        var shown = new List<int>();
        ScenarioStart.Begin(events).Run(show =>
        {
            if (show is Movie m)
                shown.Add(m.Number);
            else if (show is Say s)
                Assert.True(file.Text(file.DialogueBlock, s.Text).Length > 0);
        });
        Assert.Equal(movies, shown);
    }

    /// <summary>All movies of the scenarios themselves: 3 and 26 in openings, the others when it is won.</summary>
    [GameDataFact]
    public void ScenariosShowTheirMovies()
    {
        var expected = new Dictionary<int, int> { [1] = 2, [14] = 3, [17] = 5, [31] = 5, [33] = 5, [41] = 4, [45] = 26, [60] = 26 };
        for (int scenario = 1; scenario <= 92; scenario++)
        {
            var games = Enumerable.Range(0, 20).AsParallel().Select(seed =>
            {
                var game = new Playthrough(scenario, seed, Fixes.Decided);
                int opening = game.Movies.Count;
                game.Play();
                return (game, opening);
            }).ToList();
            if (!expected.TryGetValue(scenario, out int movie))
            {
                Assert.All(games, g => Assert.Empty(g.game.Movies));
                continue;
            }
            bool first = movie is 3 or 26;
            Assert.All(games, g => Assert.Equal(first ? 1 : 0, g.opening));
            var won = games.Where(g => g.game.Events.Outcome.Kind == EndKind.Cleared).ToList();
            Assert.NotEmpty(won);
            Assert.All(won, g => Assert.Equal([movie], g.game.Movies.Select(m => m.Number)));
        }
    }

    [GameDataFact]
    public void OnlyOneEndingHasNoScene() =>
        Assert.Equal([93], Enumerable.Range(80, 15).Where(e => ScenarioEnd.EndingScene(GameData.Tables, e) == null));
}
