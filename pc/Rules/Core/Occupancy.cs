namespace Langrisser.Rules;

/// <summary>
/// Who stands on which cell, as the original keeps it beside the units: owner and member (0x06097150) and the side of the
/// cell (lower half of 0x06091DB0). The tables may differ from the units for a while, and events depend on that: a commander
/// who was walked by a script leaves the mark 15 instead of his side, and soldiers whom an opening set down twice stay in their
/// first cells as well. Movement, the computer and spells ask these tables, not the units; <see cref="Battle.At"/> looks at the
/// units alone.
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

    /// <summary>
    /// Cells somebody was teleported away from. The original writes F0 there, and nothing takes the bit 0x10 away again until
    /// somebody appears on the cell. The computer's choice of a cell notices it; see <see cref="Ai"/>.
    /// </summary>
    internal HashSet<Cell> LeftMarks { get; } = [];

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
        ? _battle.At(c) is { } m && !m.Has(MemberState.Petrified) && !Ai.TreatedAsFriend(_battle, m.Unit, side)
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
        LeftMarks.Clear();
    }

    public void Empty(int cell) => (Owner[cell], Slot[cell], Side[cell]) = (Nobody, Nobody, 0);

    /// <summary>
    /// 0x0604448C: a teleport takes the unit out of the tables. The original writes F0 as the mark, so the computer takes the
    /// cells for ones of its way.
    /// </summary>
    internal void Vanish(Unit unit, int members = Unit.Members)
    {
        foreach (var m in unit.All.Take(members).Where(m => m.Alive))
        {
            int at = Index(m);
            if (Owner[at] >= Battle.UnitCount)
                continue;
            _battle.Units[Owner[at]][Slot[at]].Set(MemberState.Shown, false);
            Leave(m);
        }
    }

    /// <summary>The cell of a figure becomes empty and gets the mark F0.</summary>
    internal void Leave(Member m)
    {
        Empty(Index(m));
        WayMarks.Add(new Cell(m.X, m.Y));
        LeftMarks.Add(new Cell(m.X, m.Y));
    }

    /// <summary>Whoever is petrified gets the mark 15: he is in the way, but nobody's enemy.</summary>
    static byte SideOf(Member m) => m.Has(MemberState.Petrified) ? Reserved : (byte)(m.Unit.Side & 15);

    public void Put(Member m) => Put(m, IndexOf(m.Unit));
    void Put(Member m, int unit)
    {
        int c = Index(m);
        (Owner[c], Slot[c], Side[c]) = ((byte)unit, (byte)m.Index, SideOf(m));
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
                Side[c] = SideOf(_battle.Units[Owner[c]][Slot[c] & 7]);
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
                        Side[now] = SideOf(u[k]);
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

    /// <summary>
    /// The original writes both tables anew when a side begins (end of 0x06022C24) and around every spell: whoever was
    /// overwritten by somebody passing in an event is entered again, and the mark 15 of a walk gives way to the side.
    /// </summary>
    internal void Renew()
    {
        Follow();
        Refresh();
    }

    /// <summary>0x06020918: the sides alone, when the player begins to move somebody.</summary>
    internal void RenewSides() => UnmarkEscorted();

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

    int Cell(Member m) => m.Unit.OnMap && m.Alive && Counts(m) ? Index(m) : -1;
    IEnumerable<Member> Standing(Unit u) => u.OnMap ? u.All.Where(m => m.Alive && Counts(m)) : [];
    /// <summary>Langrisser II enters also those without a place; that hits a cell outside the map.</summary>
    internal bool Counts(Member m) => m.HasPlace || !_battle.IsFirst;
}
