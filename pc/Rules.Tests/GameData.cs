using System.Collections.Concurrent;

namespace Langrisser.Rules.Tests;

/// <summary>The files made from the user's own disc in pc/data. They are not in git; without them tests are skipped.</summary>
static class GameData
{
    static readonly string? Folder = Find();
    public static bool Exists => Folder != null;
    public static string Original => Path.Combine(Folder!, "original");
    public static string EventCases => Path.Combine(Folder ?? "", "golden", "events.bin.gz");

    public static string BattleCases => Path.Combine(Folder ?? "", "golden", "battle.json.gz");

    public static string SpellCases => Path.Combine(Folder ?? "", "golden", "spells.json.gz");
    public static string WholeGames => Path.Combine(Folder ?? "", "golden", "games.json.gz");

    public const string Missing = "pc/data/original is missing (made by tools/pcdata.py from the user's disc)";

    static string? Find()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "data", "original", "scenario001.bin")))
                return Path.Combine(d.FullName, "data");
        return null;
    }

    static readonly Lazy<GameTables> LoadedTables = new(() => GameTables.Load(Original));
    static readonly ConcurrentDictionary<int, ScenarioFile> Loaded = new();
    public static GameTables Tables => LoadedTables.Value;
    public static ScenarioFile Scenario(int number) => Loaded.GetOrAdd(number, n => ScenarioFile.Load(Original, n));
}

/// <summary>Needs pc/data/original.</summary>
sealed class GameDataFactAttribute : FactAttribute
{
    public GameDataFactAttribute() => Skip = GameData.Exists ? null : GameData.Missing;
}

/// <summary>The same with several sets of arguments.</summary>
sealed class GameDataTheoryAttribute : TheoryAttribute
{
    public GameDataTheoryAttribute() => Skip = GameData.Exists ? null : GameData.Missing;
}
