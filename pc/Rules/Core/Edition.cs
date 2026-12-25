namespace Langrisser.Rules;

/// <summary>
/// Which of the two games of the disc is played. Both programs are nearly the same (docs/LANG1.md); this holds what differs in
/// numbers and places. The few rules that differ ask <see cref="IsFirst"/> where they are.
/// All addresses in the code and its comments are those of Langrisser II's program (LANG2.BIN); <see cref="Find"/> says where
/// the same table lies in the program of Langrisser I.
/// </summary>
public sealed class Edition
{
    public static readonly Edition First = new()
    {
        Number = 1, HeroCount = 10, LastChapter = 20, LastPlayed = 20, Questions = 21, AfterQuestions = 22,
        SpellCount = 27, LearnableMonsters = 5, SerpentRiders = 5, DragonRiders = 7, HiddenByScene = 9,
        FirstEnding = 80, LastEnding = 80, EpilogueScripts = 0x12, IsFirst = true,
        _tables = new()
        {
            [0x060709B3] = 0x0607094B,      // the map of a scenario
            [0x060486A0] = 0x06046938,      // changes of a bolt of lightning
            [0x060706DC] = 0x06070688,      // colours, 16 each
            [0x06070A20] = 0x06070960,      // what the status bar shows for the ground
            [0x06070ED8] = 0x06070980,      // spells
            [0x06070F44] = 0x060709F0,      // monsters
            [0x06070F90] = 0x06070A3C,      // what heroes add to their class
            [0x06070FDC] = 0x06070A68,      // effects of things
            [0x0607120C] = 0x06070C98,      // movement
            [0x060719D8] = 0x060711C8,      // pictures only heroes have
            [0x06071A30] = 0x060711F4,      // pictures of the classes
            [0x06071C30] = 0x060713F4,      // the heroes of a new game
            [0x06071DCC] = 0x060714DC,      // riders on serpents and dragons
            [0x06071DD4] = 0x060714E4,
            [0x06071FEC] = 0x060716F8,      // ways over the world map
            [0x06072F76] = 0x06072622,      // names
            [0x06073033] = 0x060726F7,      // chapters
            [0x06073097] = 0x0607270B,      // money for a victory, see Fixes.ClearMoney
            [0x060730FB] = 0x06072733,      // experience for a victory
            [0x0607315E] = 0x06072748,      // troops against troops
            [0x060733E6] = 0x060729D0,      // cover
            [0x06073620] = 0x06072C0C,      // the broken bridge
            [0x06073910] = 0x06072EFC,      // fights
            [0x06074418] = 0x06073A04,
            [0x0607447C] = 0x06073A68,
            [0x060744AC] = 0x06073A98,
            [0x060744C9] = 0x06073AB5,
            [0x06074812] = 0x06073DFE,
            [0x0607488A] = 0x06073E76,
            [0x0607493E] = 0x06073F2A,
            [0x06074D28] = 0x06074330,      // who may wear what
            [0x06074E5C] = 0x06074408,      // shops
            [0x06074FEE] = 0x06074462,
            [0x06075034] = 0x060744A8,      // prices
            [0x0607527C] = 0x0607455C,      // class changes
            [0x060752CB] = 0x0607458B,      // steps of the levels
            [0x060752F0] = 0x0607455C,      // the epilogue: only the entry of ending 80 is there, the program counts as if all were
            [0x0607546C] = 0x060746A0,
            [0x06075378] = 0x06074638,      // levels at which spells are learned
            [0x06075510] = 0x060746F4,
            [0x06075548] = 0x0607472C,      // ways of the spells' lights
            [0x060755A4] = 0x06074788,
            [0x06075658] = 0x0607483C,
            [0x0607567C] = 0x06074860,
            [0x06075688] = 0x0607486C,
            [0x06075808] = 0x060749F8,
            [0x06075880] = 0x06074A70,
            [0x060758E0] = 0x06074AD0,
            [0x060758E8] = 0x06074AD8,
            [0x060758F0] = 0x06074AE0,
        },
    };

    public static readonly Edition Second = new()
    {
        Number = 2, HeroCount = SaveData.HeroCount, LastChapter = GameTables.LastChapter, LastPlayed = ScenarioFile.LastPlayed,
        Questions = ScenarioFile.Questions, AfterQuestions = ScenarioFile.AfterQuestions,
        SpellCount = Spells.Count, LearnableMonsters = 6, SerpentRiders = 7, DragonRiders = 10, HiddenByScene = 8,
        FirstEnding = Epilogue.FirstEnding, LastEnding = Epilogue.LastEnding, EpilogueScripts = 0,
    };

    Dictionary<int, int>? _tables;
    Edition() { }

    public required int Number { get; init; }
    public bool IsFirst { get; private init; }
    /// <summary>Units with a record of their own in the save: 1 to this.</summary>
    public required int HeroCount { get; init; }
    public bool IsHero(int id) => id > 0 && id <= HeroCount;

    /// <summary>After this chapter comes the ending.</summary>
    public required int LastChapter { get; init; }
    public required int LastPlayed { get; init; }
    /// <summary>The scenario of the opening questions, and the number for the words after them, which lie in the same file.</summary>
    public required int Questions { get; init; }
    public required int AfterQuestions { get; init; }

    /// <summary>Spells of the table; Langrisser I has "Stone" as well. The bits after them are the monsters that can be learned.</summary>
    public required int SpellCount { get; init; }
    public required int LearnableMonsters { get; init; }

    internal int SerpentRiders { get; private init; }
    internal int DragonRiders { get; private init; }
    /// <summary>How many units step aside for a closing scene.</summary>
    internal int HiddenByScene { get; private init; }

    public required int FirstEnding { get; init; }
    public required int LastEnding { get; init; }
    /// <summary>Place of the first person's script among those of the epilogue.</summary>
    internal int EpilogueScripts { get; private init; }

    /// <summary>Where a table of LANG2.BIN lies in this program.</summary>
    internal int Find(int table) => _tables == null ? table : _tables.TryGetValue(table, out int at) ? at
        : throw new KeyNotFoundException($"no table of Langrisser {Number} is known for 0x{table:X8}");
}
