namespace Langrisser.Rules;

/// <summary>
/// Who stands on which cell, as the original keeps it beside the units: owner and member (0x06097150) and the side of the
/// cell (lower half of 0x06091DB0). The tables may differ from the units for a while, and events depend on that: a commander
/// who was walked by a script leaves the mark 15 instead of his side, and one who was teleported away stays in his old cell.
/// <see cref="Battle.At"/> looks at the units alone and is what movement and fights should use.
/// </summary>
public sealed class Occupancy
{
    /// <summary>The original's tables have 2048 cells. One more takes the places outside the map (255, 255).</summary>
    public const int Size = 2048;
    public const byte Nobody = 255, Reserved = 15;

    public byte[] Owner { get; } = new byte[Size + 1];
    public byte[] Slot { get; } = new byte[Size + 1];
    public byte[] Side { get; } = new byte[Size + 1];

    /// <summary>
    /// Units whose cells carry the mark 15 while a unit of the computer acts, so that nobody stands in their way
    /// (0x06028368). It is decided when that unit begins: somebody taken along by an event in the middle of the turn is
    /// still in the way until the turn of the unit is over.
    /// </summary>
    internal HashSet<Unit> Escorted { get; } = [];

    /// <summary>Cells the computer marked in its last search (bit 0x20 of the same table); see <see cref="Ai"/>.</summary>
    internal HashSet<Cell> WayMarks { get; set; } = [];

    readonly Battle _battle;
    readonly int[] _knownCell = new int[Battle.UnitCount * Unit.Members];
    readonly int[] _knownSide = new int[Battle.UnitCount];

    public Occupancy(Battle battle)
    {
        _battle = battle;
        Rebuild();
    }

    /// <summary>Index of a cell. Coordinates are signed bytes in the original, so 255 is -1.</summary>
    public int Index(int x, int y)
    {
        int c = (sbyte)y * _battle.Ground.Width + (sbyte)x;
        return c is >= 0 and < Size ? c : Size;
    }
    public int Index(Member m) => Index(m.X, m.Y);

    public bool IsAt(Member m, int cell) => Owner[cell] == IndexOf(m.Unit) && Slot[cell] == m.Index;
    int IndexOf(Unit u) => Array.IndexOf(_battle.Units, u);

    /// <summary>
    /// Is the cell taken for whoever moves or thinks? The original asks the tables, so a mark a script left behind stands in
    /// the way like a figure; <see cref="Fixes.LostWalkers"/> asks the units instead. Call <see cref="Follow"/> first.
    /// </summary>
    internal bool Taken(Cell c) => _battle.Fixes[Fixes.LostWalkers] ? _battle.At(c) != null : Side[Index(c.X, c.Y)] != 0;

    /// <summary>Does the cell stop somebody of this side? The mark 15 stops nobody.</summary>
    internal bool Stops(Cell c, int side) => _battle.Fixes[Fixes.LostWalkers]
        ? _battle.At(c) is { } m && !Ai.TreatedAsFriend(_battle, m.Unit, side)
        : Side[Index(c.X, c.Y)] is var s && s != 0 && (s & side) == 0;

    /// <summary>Whom the computer finds on the cell. See <see cref="Taken"/>.</summary>
    internal Member? Found(Cell c) => _battle.Fixes[Fixes.LostWalkers] ? _battle.At(c)
        : Index(c.X, c.Y) is var i && Owner[i] < _battle.Units.Length ? _battle.Units[Owner[i]][Slot[i]] : null;

    /// <summary>Empties the three tables (command 39).</summary>
    public void Clear()
    {
        Array.Fill(Owner, Nobody, 0, Size);
        Array.Fill(Slot, Nobody, 0, Size);
        Array.Clear(Side, 0, Size);
        WayMarks.Clear();
    }

    public void Empty(int cell) => (Owner[cell], Slot[cell], Side[cell]) = (Nobody, Nobody, 0);

    public void Put(Member m) => Put(m, IndexOf(m.Unit));
    void Put(Member m, int unit)
    {
        int c = Index(m);
        (Owner[c], Slot[c], Side[c]) = ((byte)unit, (byte)m.Index, (byte)(m.Unit.Side & 15));
    }

    /// <summary>Everything anew from the units.</summary>
    public void Rebuild()
    {
        Clear();
        Refresh();
        Remember();
    }

    /// <summary>0x0601CA90 and 0x0601CB2C: writes everybody on the map into the tables, but never empties a cell.</summary>
    public void Refresh()
    {
        for (int i = 0; i < _battle.Units.Length; i++)
            foreach (var m in Standing(_battle.Units[i]))
            {
                int c = Index(m);
                (Owner[c], Slot[c]) = ((byte)i, (byte)m.Index);
            }
        RefreshSides();
    }

    /// <summary>0x0601CB2C: every occupied cell gets the side of its unit.</summary>
    public void RefreshSides()
    {
        Escorted.Clear();
        for (int c = 0; c < Size; c++)
            if (Owner[c] < _battle.Units.Length)
                Side[c] = (byte)(_battle.Units[Owner[c]].Side & 15);
    }

    /// <summary>
    /// Takes over what the rules outside the events (moves, fights, spells, summoning) changed since <see cref="Remember"/>.
    /// The events call both by themselves, so nobody else has to look after these tables.
    /// </summary>
    public void Follow()
    {
        var moved = new List<(Member Member, int Unit)>();
        for (int i = 0; i < _battle.Units.Length; i++)
        {
            var u = _battle.Units[i];
            for (int k = 0; k < Unit.Members; k++)
            {
                int now = Cell(u[k]), before = _knownCell[Unit.Members * i + k];
                if (now == before)
                {
                    if (now >= 0 && u.Side != _knownSide[i] && IsAt(u[k], now))
                        Side[now] = (byte)(u.Side & 15);
                    continue;
                }
                if (before >= 0 && IsAt(u[k], before))
                    Empty(before);
                if (now >= 0)
                    moved.Add((u[k], i));
            }
        }
        foreach (var (m, unit) in moved)
        {
            Put(m, unit);
            if (Escorted.Contains(m.Unit))
                Side[Index(m)] = 15;
        }
        Remember();
    }

    /// <summary>0x06028368, when a unit of the computer begins.</summary>
    internal void MarkEscorted(IEnumerable<Unit> units)
    {
        Follow();
        foreach (var u in units)
        {
            Escorted.Add(u);
            foreach (var m in Standing(u))
                Side[Index(m)] |= 15;
        }
    }

    /// <summary>The unit is done: every occupied cell has the side of its unit again.</summary>
    internal void UnmarkEscorted()
    {
        Follow();
        RefreshSides();
    }

    /// <summary>The present places count as entered in the tables.</summary>
    public void Remember()
    {
        for (int i = 0; i < _battle.Units.Length; i++)
        {
            _knownSide[i] = _battle.Units[i].Side;
            for (int k = 0; k < Unit.Members; k++)
                _knownCell[Unit.Members * i + k] = Cell(_battle.Units[i][k]);
        }
    }

    int Cell(Member m) => m.Unit.OnMap && m.Alive ? Index(m) : -1;
    static IEnumerable<Member> Standing(Unit u) => u.OnMap ? u.All.Where(m => m.Alive) : [];
}
