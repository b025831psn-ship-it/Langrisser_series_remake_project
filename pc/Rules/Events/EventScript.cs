namespace Langrisser.Rules;

/// <summary>When a script runs: the five tables of conditions at the front of a scenario's events.</summary>
public enum ConditionTable
{
    /// <summary>A commander begins to act: unit (255 anybody), turn (0 any).</summary>
    UnitActs = 0,
    /// <summary>Before a fight: attacker, mode, defender, mode.</summary>
    BeforeFight = 1,
    /// <summary>After a fight: 255 and the same four values; or n and n units that must all be defeated.</summary>
    AfterFight = 2,
    /// <summary>Places: 240 to 243 for any unit of a side, or a unit; the unit it must be near to; distance; x1, y1, x2, y2.</summary>
    Place = 3,
    /// <summary>A phase begins: 1 player or 4 enemy; turn, 0 any.</summary>
    PhaseStarts = 4,
}

/// <param name="Values">The row without the address; the first byte is the flag that is set once the script has run.</param>
public sealed record EventCondition(ConditionTable Table, byte[] Values, int Script)
{
    public int Flag => Values[0];
}

/// <summary>The event section of a scenario: conditions and scripts. Numbers of two bytes are little endian.</summary>
public sealed class EventScript
{
    public const byte End = 0xFF;
    const int Tables = 5;

    readonly byte[] _bytes;

    readonly byte[] _lengths;

    /// <param name="edition">Whose commands these are; null = Langrisser II.</param>
    public EventScript(byte[] bytes, Edition? edition = null)
    {
        _bytes = bytes;
        _lengths = edition is { IsFirst: true } ? LengthsOfFirst : Lengths;
        var conditions = new List<EventCondition>();
        for (int table = 0; table < Tables && bytes.Length > 12; table++)
            for (int p = U16(2 * table); this[p] != End;)
            {
                int size = table switch { 0 or 4 => 6, 1 => 8, 3 => 10, _ => this[p + 1] == 255 ? 8 : 4 + this[p + 1] };
                conditions.Add(new((ConditionTable)table, bytes[p..(p + size - 2)], U16(p + size - 2)));
                p += size;
            }
        Conditions = conditions;
        Opening = bytes.Length > 12 ? U16(U16(2 * Tables)) : bytes.Length;
    }

    public IReadOnlyList<EventCondition> Conditions { get; }
    /// <summary>Where the script of the scenario's start begins.</summary>
    public int Opening { get; }
    public int Length => _bytes.Length;
    /// <summary>Behind the end everything reads as the end of a script.</summary>
    public byte this[int address] => address >= 0 && address < _bytes.Length ? _bytes[address] : End;
    public int U16(int address) => this[address] | this[address + 1] << 8;
    public byte[] ToArray() => [.. _bytes];

    static readonly byte[] Lengths =
    [
        4, 2, 6, 2, 4, 4, 4, 4, 3, 4, 4, 3, 3, 4, 2, 1, 4, 3, 3, 1, 2, 1, 3, 3, 1, 4, 4, 1, 2, 8, 2, 5,
        5, 4, 4, 2, 4, 4, 6, 0, 1, 4, 9, 5, 6, 1, 3, 1, 2, 1, 2, 13, 2, 1, 4, 3, 2, 1, 3, 2, 4, 2, 3, 4,
        3, 1, 4, 12, 3, 2, 2, 3, 2, 3, 3, 2, 2, 1, 3, 1, 2, 3, 2, 4, 3, 1, 1,
    ];

    static readonly byte[] LengthsOfFirst =
    [
        4, 2, 6, 2, 4, 4, 4, 4, 3, 4, 4, 3, 3, 4, 2, 1, 4, 3, 3, 1, 2, 1, 3, 3, 1, 4, 4, 1, 2, 8, 2, 5,
        5, 4, 4, 2, 4, 4, 6, 0, 1, 4, 9, 5, 6, 1, 3, 1, 2, 1, 2, 13, 2, 1, 4, 3, 2, 1, 3, 2, 4, 2, 3, 4,
        3, 4, 4, 12, 3, 2, 2, 2, 1, 3, 3, 2, 2, 1, 3, 1, 1, 3, 2, 2, 3, 1, 1, 2,
    ];

    /// <summary>Length of the command at an address, its number included; 0 if there is no such command.</summary>
    public int CommandLength(int address) =>
        this[address] == 0x27 ? 5 + this[address + 2] : this[address] < _lengths.Length ? _lengths[this[address]] : 0;
}
