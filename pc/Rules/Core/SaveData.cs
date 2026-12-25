using System.Buffers.Binary;

namespace Langrisser.Rules;

/// <summary>
/// What lasts from one scenario to the next: the original's block 0x0609C960 to 0x0609CD8B (docs/program/01.md, "저장").
/// Offsets in the code are the original's address less 0x0609C960.
/// </summary>
public sealed class SaveData
{
    /// <summary>The heroes are those of Langrisser II; the first game has 10 and leaves the other records unused.</summary>
    public const int Base = 0x0609C960, Size = 0x42C, HeroCount = 19, BagSize = 40;
    const int Heroes = 0x90 - 40, BagAt = 0x388;      // heroes count from 1

    public byte[] Bytes { get; } = new byte[Size];

    public SaveData() { }
    public SaveData(ReadOnlySpan<byte> bytes) => bytes[..Size].CopyTo(Bytes);

    int Get32(int at) => BinaryPrimitives.ReadInt32BigEndian(Bytes.AsSpan(at));
    void Set32(int at, int v) => BinaryPrimitives.WriteInt32BigEndian(Bytes.AsSpan(at), v);
    int Get16(int at) => BinaryPrimitives.ReadUInt16BigEndian(Bytes.AsSpan(at));
    void Set16(int at, int v) => BinaryPrimitives.WriteUInt16BigEndian(Bytes.AsSpan(at), (ushort)v);

    public int Scenario { get => Get32(0); set => Set32(0, value); }
    public int Map { get => Get32(4); set => Set32(4, value); }
    public int Turn { get => Get32(8); set => Set32(8, value); }
    public int PlayerMusic { get => Get16(0x24); set => Set16(0x24, value); }
    public int EnemyMusic { get => Get16(0x26); set => Set16(0x26, value); }
    public int TotalTurns { get => Get16(0x6C); set => Set16(0x6C, value); }
    /// <summary>In units of 10P.</summary>
    public int Money { get => Get16(0x6E); set => Set16(0x6E, value); }

    /// <summary>Turns needed for each chapter (0x0609C99A + 2 x chapter).</summary>
    public void SetChapterTurns(int chapter, int turns)
    {
        int at = 0x3A + 2 * chapter;
        if (at >= 0 && at < Size - 1)
            Set16(at, turns);
    }

    /// <summary>Flags that last for the whole game (commands 09 to 0B).</summary>
    public Flags Story => new(Bytes, 0x28);
    /// <summary>Flags of the running scenario (commands 06 to 08 and the event conditions).</summary>
    public Flags Progress => new(Bytes, 0x70);
    /// <summary>All flags of the scenario off, when a new one starts.</summary>
    public void ClearProgress() => Bytes.AsSpan(0x70, 30).Clear();

    /// <summary>The 40 byte record of hero 1 to 19; 0x0609C9F0 + 40 x (number - 1).</summary>
    public HeroRecord Hero(int id) => new(Bytes, Heroes + 40 * id);
    /// <summary>In Langrisser II; the rules ask <see cref="Edition.IsHero"/>.</summary>
    public static bool IsHero(int id) => id is > 0 and <= HeroCount;
    /// <summary>40 entries of 4 bytes: item, id of the owner (255 = nobody), two unused.</summary>
    public Bag Bag => new(Bytes, BagAt);
    public Span<byte> BagBytes => Bytes.AsSpan(BagAt, 4 * BagSize);
}

public readonly struct Flags(byte[] bytes, int at)
{
    public bool this[int n]
    {
        get => (bytes[at + (n >> 3)] >> (n & 7) & 1) != 0;
        set
        {
            int bit = 1 << (n & 7);
            bytes[at + (n >> 3)] = (byte)(value ? bytes[at + (n >> 3)] | bit : bytes[at + (n >> 3)] & ~bit);
        }
    }
}

/// <summary>
/// What a hero keeps between scenarios. The troops are not in it: they are hired anew every time.
/// Setting a property stores its low byte, as with <see cref="Unit"/>.
/// </summary>
public readonly struct HeroRecord(byte[] bytes, int at)
{
    /// <summary>The 40 raw bytes; the columns are listed in docs/program/03.md and 10.md.</summary>
    public Span<byte> Bytes => bytes.AsSpan(at, 40);

    int Get16(int k) => bytes[at + k] << 8 | bytes[at + k + 1];
    void Set16(int k, int v) => (bytes[at + k], bytes[at + k + 1]) = ((byte)(v >> 8), (byte)v);

    public int Class { get => Get16(0); set => Set16(0, value); }
    public int MaxMp { get => bytes[at + 2]; set => bytes[at + 2] = (byte)value; }
    public int Exp { get => bytes[at + 3]; set => bytes[at + 3] = (byte)value; }
    public int At { get => bytes[at + 4]; set => bytes[at + 4] = (byte)value; }
    public int Df { get => bytes[at + 5]; set => bytes[at + 5] = (byte)value; }
    /// <summary>Troops that can be hired. The hiring screen keeps it between 3 and 6.</summary>
    public int HireLimit { get => bytes[at + 6]; set => bytes[at + 6] = (byte)value; }
    public int ExtraA { get => bytes[at + 7]; set => bytes[at + 7] = (byte)value; }
    public int ExtraD { get => bytes[at + 8]; set => bytes[at + 8] = (byte)value; }
    public int ExtraMove { get => bytes[at + 9]; set => bytes[at + 9] = (byte)value; }
    public int Level { get => bytes[at + 10]; set => bytes[at + 10] = (byte)value; }
    public int Order { get => bytes[at + 11]; set => bytes[at + 11] = (byte)value; }
    public uint Spells
    {
        get => BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at + 12));
        set => BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at + 12), value);
    }
    public UnitStatus Status { get => (UnitStatus)Get16(16); set => Set16(16, (int)value); }
    public int Face { get => bytes[at + 18]; set => bytes[at + 18] = (byte)value; }
    public int SmallFace { get => bytes[at + 19]; set => bytes[at + 19] = (byte)value; }
    /// <summary>Which troops can be hired: number n is the class n + <see cref="FirstTroopClass"/>.</summary>
    public Flags Troops => new(bytes, at + 20);
    public const int FirstTroopClass = 0x77;
    public int Item1 { get => bytes[at + 31]; set => bytes[at + 31] = (byte)value; }
    public int Item2 { get => bytes[at + 32]; set => bytes[at + 32] = (byte)value; }
    /// <summary>How often saved soldiers have raised A, 0 to 8, and how many were saved since the last time.</summary>
    public int GuardSteps { get => bytes[at + 33]; set => bytes[at + 33] = (byte)value; }
    public int Kills { get => Get16(34); set => Set16(34, value); }
    public int SavedSoldiers { get => Get16(36); set => Set16(36, value); }
    public int Defeats { get => Get16(38); set => Set16(38, value); }
}
