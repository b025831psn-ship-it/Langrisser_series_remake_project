using System.Buffers.Binary;

namespace Langrisser.Rules;

/// <summary>One of a scenario's maps: size, picture of every cell, and what the 256 pictures are.</summary>
/// <param name="Tile">Metatile of every cell, row by row.</param>
/// <param name="TerrainOf">Terrain of each metatile.</param>
/// <param name="Broken">What each metatile becomes when a spell smashes it.</param>
/// <param name="Unbreakable">This number there means that it stays as it is.</param>
public sealed record MapLayer(int Width, int Height, byte[] Tile, byte[] TerrainOf, byte[] Broken, int Unbreakable = -1)
{
    /// <summary>A new ground that events may change without touching this one.</summary>
    public Ground NewGround() => new(Width, Height, [.. Tile], [.. Tile.Select(t => TerrainOf[t])], TerrainOf, Broken, Unbreakable);
}

/// <summary>
/// Everything about one scenario, from data/original/scenarioNNN.bin, which tools/pcdata.py makes from the user's own disc:
/// the sections of the original unpacked, behind a table of offsets.
/// 1 to 98 are scenarios, 99 is the opening questions, 100 the words after them, 102 to 106 the closing scenes. 101 and 107 are
/// leftovers in another form that nothing leads to.
/// Langrisser I has 1 to 20, the opening questions as 21 and the words after them as 22 (<see cref="Edition"/>).
/// </summary>
public sealed class ScenarioFile
{
    const int EventSection = 0, UnitSection = 1, TextSection = 2, FirstMapSection = 3, SectionsPerMap = 5;
    /// <summary>The words after the questions lie in scenario 99's file, where others have the terrain of their first map.</summary>
    public const int AfterQuestions = 100, Questions = 99;
    /// <summary>Text blocks: names of people, items, classes and more, common phrases, lines of the scripts, objectives, briefing.</summary>
    public const int SystemText = 0, Names = 1, Items = 2, Classes = 3, Phrases = 4, Dialogue = 5, Objectives = 6, Briefing = 7, Title = 8;

    readonly byte[][] _sections;
    readonly byte[] _units;

    /// <summary>The numbers from 93 to 98 are leftovers without a victory; then come the scenes.</summary>
    public const int LastPlayed = 92;
    /// <summary>In Langrisser II.</summary>
    public static bool IsPlayed(int number) => number is >= 1 and <= LastPlayed;

    public int Number { get; }
    public Edition Edition { get; }
    bool IsAfterQuestions => Number == Edition.AfterQuestions;
    public EventScript Events { get; }
    /// <summary>Music of both phases at the start.</summary>
    public int PlayerMusic => _units[0];
    public int EnemyMusic => _units[1];
    /// <summary>The heroes of the player, in the order of their units.</summary>
    public IReadOnlyList<int> Party { get; }
    /// <summary>True if every hero has his cell; otherwise the player distributes them over the cells.</summary>
    public bool CellsAreFixed { get; }
    public IReadOnlyList<Cell> StartCells { get; }
    /// <summary>Everybody else.</summary>
    public IReadOnlyList<UnitRecord> Placed { get; }

    public ScenarioFile(int number, ReadOnlySpan<byte> file, Edition? edition = null)
    {
        (Number, Edition) = (number, edition ?? Edition.Second);
        int count = (int)BinaryPrimitives.ReadUInt32BigEndian(file);
        _sections = new byte[count][];
        for (int k = 0; k < count; k++)
        {
            int start = (int)BinaryPrimitives.ReadUInt32BigEndian(file[(4 + 4 * k)..]);
            int end = k + 1 < count ? (int)BinaryPrimitives.ReadUInt32BigEndian(file[(8 + 4 * k)..]) : file.Length;
            _sections[k] = file[start..end].ToArray();
        }
        Events = new EventScript(_sections[IsAfterQuestions ? FirstMapSection : EventSection], Edition);
        _units = _sections[UnitSection];

        int party = U16(_units, 2), cells = U16(_units, 4), placed = U16(_units, 6);
        Party = [.. _units.AsSpan(party + 1, _units[party]).ToArray().Select(b => (int)b)];
        CellsAreFixed = _units[cells] != 0;
        StartCells = [.. Enumerable.Range(0, Party.Count).Select(i => cells + 1 + 2 * i).Where(p => p + 1 < _units.Length)
            .Select(p => new Cell(_units[p], _units[p + 1]))];
        Placed = [.. Enumerable.Range(0, _units[placed])
            .Select(i => new UnitRecord(_units.AsSpan(placed + 1 + UnitRecord.Size * i, UnitRecord.Size).ToArray()))];
    }

    /// <param name="folder">Where tools/pcdata.py put the files, "data/original".</param>
    /// <param name="edition">Whose files these are; null = Langrisser II.</param>
    public static ScenarioFile Load(string folder, int number, Edition? edition = null)
    {
        edition ??= Edition.Second;
        int file = number == edition.AfterQuestions ? edition.Questions : number;
        return new(number, File.ReadAllBytes(Path.Combine(folder, $"scenario{file:D3}.bin")), edition);
    }

    static int U16(byte[] data, int at) => data[at] | data[at + 1] << 8;

    /// <summary>How many maps scripts can change between.</summary>
    public int MapCount
    {
        get
        {
            int n = 0;
            while (FirstMapSection + SectionsPerMap * n + 2 < _sections.Length && _sections[FirstMapSection + SectionsPerMap * n].Length == 512)
                n++;
            return n;
        }
    }

    public MapLayer Map(int layer = 0)
    {
        int k = FirstMapSection + SectionsPerMap * layer;
        var (kinds, map) = (_sections[k], _sections[k + 2]);
        var terrain = new byte[256];
        var broken = new byte[256];
        for (int i = 0; i < 256; i++)
            (terrain[i], broken[i]) = (kinds[2 * i], kinds[2 * i + 1]);
        return new(map[0], map[1], map[2..(2 + map[0] * map[1])], terrain, broken, Edition.IsFirst ? 255 : -1);
    }

    /// <summary>
    /// 0x0602BC34: one line of a text block, counted from 1, as raw Shift-JIS with the original's control codes
    /// (docs/FORMATS.md, "텍스트"). Codes 04 and 09 have an operand that may be 0. Like the original this counts on past the
    /// end of a block: in some closing scenes block 5 is empty and the lines are those of block 6.
    /// </summary>
    public ReadOnlySpan<byte> Text(int block, int line)
    {
        var text = _sections[TextSection];
        int blocks = (int)BinaryPrimitives.ReadUInt32BigEndian(text) / 4;
        if (block >= blocks || line < 1)
            return default;
        int p = (int)BinaryPrimitives.ReadUInt32BigEndian(text.AsSpan(4 * block));
        for (; line > 1 && p < text.Length; line--)
            p += LineLength(text, p) + 1;
        return p < text.Length ? text.AsSpan(p, LineLength(text, p)) : default;
    }

    static int LineLength(byte[] text, int start)
    {
        int p = start;
        while (p < text.Length && text[p] != 0)
            p += text[p] is 4 or 9 or >= 0x81 and <= 0x9F or >= 0xE0 and <= 0xFC ? 2 : 1;
        return Math.Min(p, text.Length) - start;
    }

    /// <summary>The block that <see cref="Say.Text"/> counts in: the words after the questions are in the block of objectives.</summary>
    public int DialogueBlock => IsAfterQuestions ? Objectives : Dialogue;

    /// <summary>The line of block <see cref="Names"/> with a unit's name (0x06072F76). Numbers from 200 on repeat the lower ones.</summary>
    public static int NameLine(GameTables tables, int unit) =>
        unit == 1 ? 2 : 1 + tables.U8(tables.At(0x06072F76) + (unit >= 200 ? unit - 200 : unit));
}
