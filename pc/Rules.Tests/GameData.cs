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

    public static readonly GameFiles Second = new(Edition.Second, Folder ?? "");
    /// <summary>Langrisser I, in pc/data/lang1 with the same folders inside.</summary>
    public static readonly GameFiles First = new(Edition.First, Path.Combine(Folder ?? "", "lang1"));

    public static GameTables Tables => Second.Tables;
    public static ScenarioFile Scenario(int number) => Second.Scenario(number);
}

/// <summary>The files of one of the two games.</summary>
sealed class GameFiles(Edition edition, string folder)
{
    readonly Lazy<GameTables> _tables = new(() => GameTables.Load(Path.Combine(folder, "original"), edition));
    readonly ConcurrentDictionary<int, ScenarioFile> _loaded = new();

    public string Folder => folder;
    public bool Exist => File.Exists(Path.Combine(folder, "original", "scenario001.bin"));
    public GameTables Tables => _tables.Value;
    public ScenarioFile Scenario(int number) => _loaded.GetOrAdd(number, n => ScenarioFile.Load(Path.Combine(folder, "original"), n, edition));
    /// <summary>What tools/verify/check_game.py -o kept of the original.</summary>
    public string WholeGames => Path.Combine(folder, "golden", "games.json.gz");
}

/// <summary>Needs pc/data/original.</summary>
sealed class GameDataFactAttribute : FactAttribute
{
    public GameDataFactAttribute() => Skip = GameData.Exists ? null : GameData.Missing;
}

/// <summary>Needs pc/data/lang1/original.</summary>
sealed class FirstGameFactAttribute : FactAttribute
{
    public FirstGameFactAttribute() => Skip = GameData.First.Exist ? null : "pc/data/lang1/original is missing (made by tools/pcdata.py -1 from the user's disc)";
}

/// <summary>The same with several sets of arguments.</summary>
sealed class FirstGameTheoryAttribute : TheoryAttribute
{
    public FirstGameTheoryAttribute() => Skip = new FirstGameFactAttribute().Skip;
}

/// <summary>The same with several sets of arguments.</summary>
sealed class GameDataTheoryAttribute : TheoryAttribute
{
    public GameDataTheoryAttribute() => Skip = GameData.Exists ? null : GameData.Missing;
}
