using System.Buffers.Binary;

namespace Langrisser.Rules;

/// <summary>
/// One commander with up to seven others under them, in the original's 104 byte record (0x0609CDB0, "유닛 메모리" in
/// docs/FORMATS.md). Keeping the bytes keeps the original's overflows, makes saves simple and lets every value be looked up
/// in the docs. Setting a property stores its low byte, as the original does.
/// </summary>
public sealed class Unit
{
    public const int Size = 104, Members = 8;
    /// <summary>Slot 0 is the commander, 1 to 6 the soldiers, 7 a summoned monster.</summary>
    public const int Commander = 0, Monster = 7;
    public const int NoClass = 0xFFFF;

    readonly byte[] _b = new byte[Size];
    readonly Member[] _members = new Member[Members];

    public Unit()
    {
        for (int k = 0; k < Members; k++)
            _members[k] = new Member(this, k);
        for (int k = 0; k < Members; k++)
            (this[k].Class, this[k].Hp) = (NoClass, 10);
    }

    public Unit(ReadOnlySpan<byte> record) : this() => record[..Size].CopyTo(_b);

    /// <summary>The raw record, for saving, for comparing with the original and for events that change a byte by number.</summary>
    public byte[] Bytes => _b;

    /// <summary>One figure on the map. A view into the record, always the same object for the same k.</summary>
    public Member this[int k] => _members[k];
    public IReadOnlyList<Member> All => _members;

    public uint Spells
    {
        get => BinaryPrimitives.ReadUInt32BigEndian(_b.AsSpan(64));
        set => BinaryPrimitives.WriteUInt32BigEndian(_b.AsSpan(64), value);
    }
    public UnitStatus Status
    {
        get => (UnitStatus)(_b[68] << 8 | _b[69]);
        set => (_b[68], _b[69]) = ((byte)((int)value >> 8), (byte)value);
    }
    public int Slot { get => _b[70]; set => _b[70] = (byte)value; }
    /// <summary>Who this is: 1 to 19 are the heroes with a record of their own.</summary>
    public int Id { get => _b[71]; set => _b[71] = (byte)value; }
    public int Item1 { get => _b[72]; set => _b[72] = (byte)value; }
    public int Item2 { get => _b[73]; set => _b[73] = (byte)value; }
    public int Resistance { get => _b[74]; set => _b[74] = (byte)value; }
    /// <summary>0 fight, 1 charge, 2 defend, 3 manual: how the computer leads the unit.</summary>
    public int Order { get => _b[75]; set => _b[75] = (byte)value; }
    public int AiBits { get => _b[76]; set => _b[76] = (byte)value; }
    /// <summary>Bits: 1 player, 3 friends led by the computer, 4 and 8 enemies. Sides that share a bit are allies.</summary>
    public int Side { get => _b[77]; set => _b[77] = (byte)value; }
    public int AiTarget { get => _b[78]; set => _b[78] = (byte)value; }
    public int AiGoalX { get => _b[79]; set => _b[79] = (byte)value; }
    public int AiGoalY { get => _b[80]; set => _b[80] = (byte)value; }
    public int AiPartner { get => _b[81]; set => _b[81] = (byte)value; }
    public int AiDistance { get => _b[82]; set => _b[82] = (byte)value; }
    public int At { get => _b[83]; set => _b[83] = (byte)value; }
    public int Df { get => _b[84]; set => _b[84] = (byte)value; }
    public int Move { get => _b[85]; set => _b[85] = (byte)value; }
    public int Mp { get => _b[86]; set => _b[86] = (byte)value; }
    public int MaxMp { get => _b[87]; set => _b[87] = (byte)value; }
    public int SpellChance { get => _b[88]; set => _b[88] = (byte)value; }
    public int Level { get => _b[89]; set => _b[89] = (byte)value; }
    public int Exp { get => _b[90]; set => _b[90] = (byte)value; }
    public int CommandRange { get => _b[91]; set => _b[91] = (byte)value; }
    /// <summary>What the commander adds to A and D of the soldiers in range.</summary>
    public int ABonus { get => _b[92]; set => _b[92] = (byte)value; }
    public int DBonus { get => _b[93]; set => _b[93] = (byte)value; }
    /// <summary>The own side while the unit is charmed, otherwise 0.</summary>
    public int CharmedFrom { get => _b[94]; set => _b[94] = (byte)value; }
    public int MonsterMp { get => _b[95]; set => _b[95] = (byte)value; }
    /// <summary>Kills of a friend. For an enemy anything but 0 means: fell to a fight or a player's spell, may be looted.</summary>
    public int Kills { get => _b[96] << 8 | _b[97]; set => (_b[96], _b[97]) = ((byte)(value >> 8), (byte)value); }
    public int Face { get => _b[98]; set => _b[98] = (byte)value; }
    public int SmallFace { get => _b[99]; set => _b[99] = (byte)value; }
    public Facing Facing { get => (Facing)_b[100]; set => _b[100] = (byte)value; }

    public int HomeSide => CharmedFrom != 0 ? CharmedFrom : Side;
    /// <summary>The commander stands on the map (0x0601CA64).</summary>
    public bool OnMap => this[0].Alive && (Status & UnitStatus.OffMap) == 0;
    /// <summary>He fell in this battle; who was only taken away, or has not come yet, still has his HP.</summary>
    public bool FellHere => !OnMap && this[0] is { Exists: true, Hp: 0 };
    public bool AlliedWith(Unit other) => (Side & other.Side) != 0;
}

/// <summary>Figure k of a unit: 8 bytes, class u16, state, HP, x, y.</summary>
public sealed class Member(Unit unit, int index)
{
    public Unit Unit => unit;
    public int Index => index;

    byte[] B => Unit.Bytes;
    int O => 8 * Index;

    public int Class { get => B[O] << 8 | B[O + 1]; set => (B[O], B[O + 1]) = ((byte)(value >> 8), (byte)value); }
    public MemberState State { get => (MemberState)B[O + 2]; set => B[O + 2] = (byte)value; }
    public int Hp { get => B[O + 3]; set => B[O + 3] = (byte)value; }
    public int X { get => B[O + 4]; set => B[O + 4] = (byte)value; }
    public int Y { get => B[O + 5]; set => B[O + 5] = (byte)value; }

    public bool Exists => Class != Unit.NoClass;
    public bool Alive => Exists && (State & MemberState.Fallen) == 0;
    public bool IsCommander => Index == 0;
    /// <summary>x = 255: he has no place. Only Langrisser I asks for it, where whole units may stay without one.</summary>
    internal bool HasPlace => X != 255;
    public bool Has(MemberState s) => (State & s) != 0;
    public void Set(MemberState s, bool on = true) => State = on ? State | s : State & ~s;
}

/// <summary>Only in Langrisser I somebody is petrified: he stands in the way of all, does nothing, and nothing can happen to him.</summary>
[Flags]
public enum MemberState { Acted = 1, Shown = 2, Sleep = 8, Mute = 0x10, Charmed = 0x20, Petrified = 0x40, Fallen = 0x80 }

/// <summary>Bits of the unit's status (+68). The turn start clears all spells here except Zone (mask 0xE1F8).</summary>
[Flags]
public enum UnitStatus
{
    Attack1 = 1, Protection1 = 2, Resist = 4, Zone = 8, VampireMark = 0x10, Vampire = 0x20, OffMap = 0x80,
    Talked = 0x100, Attack2 = 0x200, Protection2 = 0x400, Quick = 0x800, Decline = 0x1000,
}

/// <summary>Direction of a figure as the original stores it (upper half of the 16 bit value at +100).</summary>
public enum Facing { Up = 0x10, Down = 0x20, Left = 0x40, Right = 0x80 }
