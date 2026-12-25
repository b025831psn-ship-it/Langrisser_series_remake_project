using System.Buffers.Binary;

namespace Langrisser.Rules;

/// <summary>
/// The number tables of the original program, read from the files of the user's own disc (folder data/original).
/// Tables inside the program are addressed as in docs/: the program starts at 0x06010000. The addresses are those of
/// Langrisser II; <see cref="At"/> finds the same table in the program that is loaded.
/// </summary>
public sealed class GameTables
{
    const int ProgramBase = 0x06010000;
    /// <summary>Marks an address that is already one of the loaded program and not of LANG2.BIN.</summary>
    const int Found = 0x40000000;
    readonly byte[] _program, _classes;
    readonly int _spells, _moveCost, _defence, _affinity, _effects;

    public Edition Edition { get; }
    public bool IsFirst => Edition.IsFirst;
    public bool IsHero(int id) => Edition.IsHero(id);

    public byte[] Fight { get; }
    public string Folder { get; }

    GameTables(string folder, Edition edition)
    {
        (Folder, Edition) = (folder, edition);
        _program = File.ReadAllBytes(Path.Combine(folder, "program.bin"));
        _classes = File.ReadAllBytes(Path.Combine(folder, "class.bin"));
        Fight = File.ReadAllBytes(Path.Combine(folder, "fight.bin"));
        (_spells, _moveCost, _defence, _affinity, _effects) = (At(0x06070ED8), At(0x0607120C), At(0x060733E6), At(0x0607315E), At(0x06070FDC));
    }

    /// <param name="edition">Whose files these are; null = Langrisser II.</param>
    public static GameTables Load(string folder, Edition? edition = null) => new(folder, edition ?? Edition.Second);

    /// <summary>Where a table lies in the loaded program, for the reading methods below.</summary>
    /// <param name="table">Its beginning in LANG2.BIN.</param>
    public int At(int table) => (table & Found) != 0 ? table : Edition.Find(table) | Found;
    /// <summary>An address the program itself holds there; 0 if it is none.</summary>
    public int Pointer(int address) => U32(address) is var a && a >= ProgramBase && a < ProgramBase + _program.Length ? (int)a | Found : 0;
    /// <summary>Without <see cref="At"/> an address means LANG2.BIN and is right only there, or for the first byte of a table.</summary>
    int Index(int address) => (At(address) & ~Found) - ProgramBase;

    public int U8(int address) => _program[Index(address)];
    public int S8(int address) => (sbyte)U8(address);
    public int U16(int address) => Index(address) is var i ? _program[i] << 8 | _program[i + 1] : 0;
    public int S16(int address) => (short)U16(address);
    public uint U32(int address) => BinaryPrimitives.ReadUInt32BigEndian(_program.AsSpan(Index(address)));
    public ReadOnlySpan<byte> Bytes(int address, int count) => _program.AsSpan(Index(address), count);

    /// <summary>One byte of CLASS.DAT. docs/FORMATS.md explains the columns; the named ones are below.</summary>
    public int Class(int id, int column) => _classes[28 * id + column];
    public int TroopType(int id) => Class(id, 2);
    public int ClassAt(int id) => Class(id, 4);
    public int ClassDf(int id) => Class(id, 5);
    public int ClassMove(int id) => Class(id, 6);
    /// <summary>Experience for the next level, in steps of 8.</summary>
    public int ExpNeeded(int id) => Class(id, 16);

    /// <summary>The number the game shows for a scenario, 1 to 21 (0x06073033). Chapter 21 is the last of every route.</summary>
    public int Chapter(int scenario) => U8(At(0x06073033) + scenario);
    public const int LastChapter = 21;
    public bool IsLastChapter(int scenario) => Chapter(scenario) == Edition.LastChapter;
    /// <summary>What a hero adds to A, D and movement of his class (0x06070F90).</summary>
    public (int A, int D, int Move) HeroBonus(int id)
    {
        int a = At(0x06070F90) + 4 * (id - 1);
        return IsHero(id) ? (U8(a), U8(a + 1), U8(a + 2)) : (0, 0, 0);
    }
    /// <summary>A spell's row of four bytes at 0x06070ED8: range, area or kind of target, MP, side it is meant for.</summary>
    public (int Range, int Area, int Mp, int For) Spell(int id)
    {
        int a = _spells + 4 * id;
        return (U8(a), U8(a + 1), U8(a + 2), U8(a + 3));
    }

    /// <summary>Movement points to enter a terrain (0x0607120C); -1 = not possible.</summary>
    public int MoveCost(int troopType, int terrain) => S16(_moveCost + 2 * (29 * troopType + terrain));
    /// <summary>Percent by which a terrain lowers the enemy's hits (0x060733E6).</summary>
    public int TerrainDefence(int troopType, int terrain) => U8(_defence + 29 * troopType + terrain);
    /// <summary>What the original's status bar shows for the ground alone (0x06070A20).</summary>
    public int TerrainBase(int terrain) => U8(At(0x06070A20) + terrain);
    /// <summary>Percent on AT and DF of a troop type against another one (0x0607315E).</summary>
    public (int At, int Df) Affinity(int own, int enemy)
    {
        int a = _affinity + 36 * own + 2 * enemy;
        return (U8(a), U8(a + 1));
    }

    /// <summary>
    /// A value with what both pieces of equipment add to it, one after the other (0x0601D004, table 0x06070FDC). A piece that
    /// has this kind of effect brings the value to 99 at most, resistance to 100.
    /// Kinds: 0 AT, 1 DF, 2 movement, 3 command range, 4 A, 5 D, 6 spell range, 7 spell damage, 8 resistance, 9 summon.
    /// </summary>
    public int WithItems(Unit u, int kind, int own) => WithItems(u.Item1, u.Item2, kind, own);
    public int WithItems(int first, int second, int kind, int own) => WithItem(second, kind, WithItem(first, kind, own));

    /// <summary>0x0601CF98</summary>
    int WithItem(int item, int kind, int own) =>
        ItemEffect(item, kind) is { } more ? Math.Min(kind == 8 ? 100 : 99, own + more) : own;

    /// <summary>The first effect of this kind among the four of a piece of equipment, null without any.</summary>
    public int? ItemEffect(int item, int kind)
    {
        if (item is > 0 and < 48)
            for (int i = 0; i < 4; i++)
                if (U16(_effects + 16 * (item - 1) + 4 * i) == kind)
                    return S16(_effects + 16 * (item - 1) + 4 * i + 2);
        return null;
    }
}
