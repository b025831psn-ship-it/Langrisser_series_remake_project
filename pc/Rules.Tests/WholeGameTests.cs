using System.IO.Compression;
using System.Text.Json;

namespace Langrisser.Rules.Tests;

/// <summary>
/// Whole games of all scenarios against the original's own program: tools/verify/check_game.py gives it the same orders and
/// writes down what it does, from the opening to the end, line by line.
/// </summary>
public class WholeGameTests
{
    static string GoldenFile => GameData.WholeGames;

    /// <summary>93 to 98 are leftovers without an end.</summary>
    const int LastScenario = 98;
    static readonly int[] Scenarios = [.. Enumerable.Range(1, LastScenario)];

    static void Each(IEnumerable<int> scenarios, int first, int count, Action<int, int> play) =>
        Parallel.ForEach(scenarios.SelectMany(s => Enumerable.Range(first, count).Select(seed => (s, seed))), g => play(g.s, g.seed));

    /// <summary>
    /// Writes games for check_game.py if LANG_GAMES = "folder first count [first scenario [last scenario]]" is set; otherwise
    /// only sees that they end.
    /// </summary>
    [GameDataFact]
    public void GamesForTheOriginal()
    {
        var wish = Environment.GetEnvironmentVariable("LANG_GAMES")?.Split(' ');
        int Wish(int k, int otherwise) => wish != null && k < wish.Length ? int.Parse(wish[k]) : otherwise;
        Each(Scenarios.Where(s => s >= Wish(3, 1) && s <= Wish(4, LastScenario)), Wish(1, 0), Wish(2, 1), (scenario, seed) =>
        {
            var game = GameRecord.Play(scenario, seed, Fixes.None);
            Assert.StartsWith("end ", game.Lines[^1]);
            if (wish != null)
                File.WriteAllLines(Path.Combine(wish[0], $"s{scenario:D3}_{seed:D4}.txt"), game.Lines);
        });
    }

    /// <summary>The game as it is played, with the original's bugs put right, comes to an end as well.</summary>
    [GameDataFact]
    public void GamesWithTheFixes() => Each(Scenarios, 0, 2, (scenario, seed) =>
    {
        var lines = GameRecord.Play(scenario, seed, Fixes.Decided).Lines;
        Assert.StartsWith("end ", lines[^1]);
        Assert.DoesNotContain(lines, l => l.StartsWith("unexpected "));
    });

    [GameDataFact]
    public void SameAsTheOriginal()
    {
        if (!File.Exists(GoldenFile))
            return;         // made by check_game.py -o
        using var file = new GZipStream(File.OpenRead(GoldenFile), CompressionMode.Decompress);
        var games = JsonSerializer.Deserialize<Dictionary<string, string[]>>(file)!;
        Assert.NotEmpty(games);
        Parallel.ForEach(games, game =>
        {
            var ours = GameRecord.Repeat(game.Value, Fixes.None).Lines;
            for (int i = 0; i < Math.Max(ours.Count, game.Value.Length); i++)
            {
                string a = game.Value.ElementAtOrDefault(i) ?? "nothing", b = ours.ElementAtOrDefault(i) ?? "nothing";
                Assert.True(Comparable(a) == Comparable(b), $"{game.Key}, line {i + 1}: the original {a}, ours {b}");
            }
        });
    }

    /// <summary>A state without what only the picture needs: whether a figure is drawn (bit 2) and where it looks.</summary>
    static string Comparable(string line)
    {
        var words = line.Split(' ');
        if (words[0] is not ("created" or "start" or "state"))
            return line;
        var units = Convert.FromHexString(words[1]);
        for (int i = 0; i < units.Length; i++)
            if (i % Unit.Size is var k && k is 100 or 101)
                units[i] = 0;
            else if (k < 64 && k % 8 == 2)
                units[i] &= 0xFD;
        words[1] = Convert.ToHexString(units);
        return string.Join(' ', words);
    }
}
