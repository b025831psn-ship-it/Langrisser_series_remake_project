namespace Langrisser.Rules;

/// <summary>
/// The number tables of the original program, read from the files of the user's own disc (folder data/original).
/// Tables inside the program are addressed as in docs/: the program starts at 0x06010000.
/// </summary>
public sealed class GameTables
{
    const int ProgramBase = 0x06010000;
    readonly byte[] _program, _classes;

    public byte[] Fight { get; }
    public string Folder { get; }

    GameTables(string folder)
    {
        Folder = folder;
        _program = File.ReadAllBytes(Path.Combine(folder, "program.bin"));
        _classes = File.ReadAllBytes(Path.Combine(folder, "class.bin"));
        Fight = File.ReadAllBytes(Path.Combine(folder, "fight.bin"));
    }

    public static GameTables Load(string folder) => new(folder);

    public int U8(int address) => _program[address - ProgramBase];
    public int S8(int address) => (sbyte)U8(address);
    public int U16(int address) => U8(address) << 8 | U8(address + 1);
    public int S16(int address) => (short)U16(address);
    public uint U32(int address) => (uint)U16(address) << 16 | (uint)U16(address + 2);
    public ReadOnlySpan<byte> Bytes(int address, int count) => _program.AsSpan(address - ProgramBase, count);

    /// <summary>One byte of CLASS.DAT. docs/FORMATS.md explains the columns; the named ones are below.</summary>
    public int Class(int id, int column) => _classes[28 * id + column];
    public int TroopType(int id) => Class(id, 2);
    public int ClassAt(int id) => Class(id, 4);
    public int ClassDf(int id) => Class(id, 5);
    public int ClassMove(int id) => Class(id, 6);
    /// <summary>Experience for the next level, in steps of 8.</summary>
    public int ExpNeeded(int id) => Class(id, 16);

    /// <summary>The number the game shows for a scenario, 1 to 21 (0x06073033). Chapter 21 is the last of every route.</summary>
    public int Chapter(int scenario) => U8(0x06073033 + scenario);
    public const int LastChapter = 21;
    /// <summary>What a hero adds to A, D and movement of his class (0x06070F90).</summary>
    public (int A, int D, int Move) HeroBonus(int id)
    {
        int a = 0x06070F90 + 4 * (id - 1);
        return SaveData.IsHero(id) ? (U8(a), U8(a + 1), U8(a + 2)) : (0, 0, 0);
    }
    /// <summary>A spell's row of four bytes at 0x06070ED8: range, area or kind of target, MP, side it is meant for.</summary>
    public (int Range, int Area, int Mp, int For) Spell(int id)
    {
        int a = 0x06070ED8 + 4 * id;
        return (U8(a), U8(a + 1), U8(a + 2), U8(a + 3));
    }

    /// <summary>Movement points to enter a terrain (0x0607120C); -1 = not possible.</summary>
    public int MoveCost(int troopType, int terrain) => S16(0x0607120C + 2 * (29 * troopType + terrain));
    /// <summary>Percent by which a terrain lowers the enemy's hits (0x060733E6).</summary>
    public int TerrainDefence(int troopType, int terrain) => U8(0x060733E6 + 29 * troopType + terrain);
    /// <summary>What the original's status bar shows for the ground alone (0x06070A20).</summary>
    public int TerrainBase(int terrain) => U8(0x06070A20 + terrain);
    /// <summary>Percent on AT and DF of a troop type against another one (0x0607315E).</summary>
    public (int At, int Df) Affinity(int own, int enemy)
    {
        int a = 0x0607315E + 36 * own + 2 * enemy;
        return (U8(a), U8(a + 1));
    }

    /// <summary>
    /// The sum of one kind of effect over both pieces of equipment (0x0601D004, table 0x06070FDC).
    /// Kinds: 0 AT, 1 DF, 2 movement, 3 command range, 4 A, 5 D, 6 spell range, 7 spell damage, 8 resistance, 9 summon.
    /// </summary>
    public int ItemEffect(Unit u, int kind) => ItemEffect(u.Item1, kind) + ItemEffect(u.Item2, kind);
    public int ItemEffect(int item, int kind)
    {
        int sum = 0;
        if (item is > 0 and < 48)
            for (int i = 0; i < 4; i++)
                if (U16(0x06070FDC + 16 * (item - 1) + 4 * i) == kind)
                    sum += S16(0x06070FDC + 16 * (item - 1) + 4 * i + 2);
        return sum;
    }
}
