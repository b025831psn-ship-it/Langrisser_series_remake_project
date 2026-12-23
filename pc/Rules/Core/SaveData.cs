using System.Buffers.Binary;

namespace Langrisser.Rules;

/// <summary>
/// What lasts from one scenario to the next: the original's block 0x0609C960 to 0x0609CD8B (docs/program/01.md, "저장").
/// Offsets in the code are the original's address less 0x0609C960.
/// </summary>
public sealed class SaveData
{
    public const int Base = 0x0609C960, Size = 0x42C, HeroCount = 19, BagSize = 40;
    const int Heroes = 0x90 - 40, Bag = 0x388;      // heroes count from 1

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

    /// <summary>Flags that last for the whole game (commands 09 to 0B).</summary>
    public Flags Story => new(Bytes, 0x28);
    /// <summary>Flags of the running scenario (commands 06 to 08 and the event conditions).</summary>
    public Flags Progress => new(Bytes, 0x70);

    /// <summary>The 40 byte record of hero 1 to 19; 0x0609C9F0 + 40 x (number - 1).</summary>
    public HeroRecord Hero(int id) => new(Bytes, Heroes + 40 * id);
    /// <summary>40 entries of 4 bytes: item, id of the owner (255 = nobody), two unused.</summary>
    public Span<byte> BagBytes => Bytes.AsSpan(Bag, 4 * BagSize);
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

public readonly struct HeroRecord(byte[] bytes, int at)
{
    /// <summary>The 40 raw bytes; the columns are listed in docs/program/03.md and 10.md.</summary>
    public Span<byte> Bytes => bytes.AsSpan(at, 40);
    public int Class { get => bytes[at] << 8 | bytes[at + 1]; set => (bytes[at], bytes[at + 1]) = ((byte)(value >> 8), (byte)value); }
}
