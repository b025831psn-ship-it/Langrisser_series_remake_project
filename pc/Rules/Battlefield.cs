namespace Langrisser.Rules;

/// <summary>
/// The state of a battle and what may be done in it. Knows nothing about pictures, so that the
/// remastered and the original screen can show the same game.
/// </summary>
public sealed class Battlefield
{
    public const int PlayerSide = 1;

    readonly RuleTables _rules;
    readonly Dictionary<Cell, Member> _at = [];
    (Member Member, Cell From, Facing Facing)? _last;

    public Scenario Scenario { get; }
    public int Turn { get; private set; } = 1;
    public IEnumerable<Member> Members => Scenario.Units.SelectMany(u => u.Members).Where(m => m.OnMap);

    public Battlefield(Scenario scenario, RuleTables rules)
    {
        Scenario = scenario;
        _rules = rules;
        foreach (var u in scenario.Units)
            if (u.Members[0].OnMap)
                _at.Add(u.Members[0].Cell, u.Members[0]);
        foreach (var u in scenario.Units)
        {
            // The original's default directions: the player's side looks left, all others right.
            foreach (var m in u.Members)
                m.Facing = u.Side == PlayerSide ? Facing.Left : Facing.Right;
            Deploy(u);
        }
    }

    public bool Inside(Cell c) => c.X >= 0 && c.Y >= 0 && c.X < Scenario.Width && c.Y < Scenario.Height;
    public int TerrainAt(Cell c) => Scenario.Terrain[c.Y * Scenario.Width + c.X];
    public string TerrainName(Cell c) => _rules.Terrains[TerrainAt(c)];
    public Member? MemberAt(Cell c) => _at.GetValueOrDefault(c);

    /// <summary>Movement points to enter a cell, or -1 when this troop type cannot stand there.</summary>
    public int Cost(int troopType, Cell c) => Inside(c) ? _rules.MoveCost[troopType][TerrainAt(c)] : -1;
    public int Defence(Member m) => _rules.Defence[m.TroopType][TerrainAt(m.Cell)];

    /// <summary>
    /// All cells within the member's movement (0x06019728): four directions, the costs add up to at most
    /// the movement, enemies block, allies may be passed. A cell with somebody on it is no place to stop.
    /// </summary>
    public MoveRange Reach(Member m) => Reach(m, m.Move);

    MoveRange Reach(Member m, int points)
    {
        var left = new Dictionary<Cell, int> { [m.Cell] = points };
        var from = new Dictionary<Cell, Cell>();
        var open = new PriorityQueue<Cell, int>();
        open.Enqueue(m.Cell, -points);
        while (open.TryDequeue(out var c, out var key))
        {
            if (-key < left[c])
                continue;
            foreach (var (dx, dy, _) in Cell.Steps)
            {
                var n = new Cell(c.X + dx, c.Y + dy);
                int cost = Cost(m.TroopType, n);
                if (cost < 0 || MemberAt(n) is { } other && !other.Unit.AlliedWith(m.Unit))
                    continue;
                int rest = left[c] - cost;
                if (rest < 0 || left.TryGetValue(n, out int best) && best >= rest)
                    continue;
                left[n] = rest;
                from[n] = c;
                open.Enqueue(n, -rest);
            }
        }
        var stops = left.Keys.Where(c => c == m.Cell || MemberAt(c) is null).ToHashSet();
        return new MoveRange(m.Cell, stops, left, from);
    }

    public bool CanMove(Member m) => m.Unit.Side == PlayerSide && !m.Moved && m.OnMap;

    /// <summary>Moves a member and returns the cells walked, start and end included. Empty = not allowed.</summary>
    public IReadOnlyList<Cell> Move(Member m, Cell to)
    {
        if (!CanMove(m) || to == m.Cell)
            return [];
        var range = Reach(m);
        if (!range.Stops.Contains(to))
            return [];
        var path = range.PathTo(to);
        _last = (m, m.Cell, m.Facing);
        _at.Remove(m.Cell);
        m.Cell = to;
        _at.Add(to, m);
        m.Facing = Direction(path[^2], to);
        m.Moved = true;
        return path;
    }

    public bool CanUndo => _last is not null;

    /// <summary>Takes back the latest move of this turn.</summary>
    public Member? Undo()
    {
        if (_last is not { } l)
            return null;
        _last = null;
        _at.Remove(l.Member.Cell);
        l.Member.Cell = l.From;
        l.Member.Facing = l.Facing;
        l.Member.Moved = false;
        _at.Add(l.From, l.Member);
        return l.Member;
    }

    public void EndTurn()
    {
        Turn++;
        _last = null;
        foreach (var m in Members)
            m.Moved = false;
    }

    public static Facing Direction(Cell a, Cell b) =>
        Cell.Steps.First(s => s.X == Math.Sign(b.X - a.X) && s.Y == Math.Sign(b.Y - a.Y)).Facing;

    /// <summary>Puts the troops on the nearest free cells they can walk to. The original's own order is not known yet.</summary>
    void Deploy(Unit u)
    {
        var leader = u.Members[0];
        if (!leader.OnMap)
            return;
        foreach (var t in u.Members.Skip(1))
        {
            t.Cell = leader.Cell;
            var range = Reach(t, 6);
            var free = range.Stops.Where(c => MemberAt(c) is null).ToList();
            if (free.Count == 0)
            {
                t.Cell = new Cell(-1, -1);
                continue;
            }
            t.Cell = free.MinBy(c => (Math.Abs(c.X - leader.X) + Math.Abs(c.Y - leader.Y), -range.Left[c], c.Y, c.X));
            _at.Add(t.Cell, t);
        }
    }
}

/// <param name="Stops">Cells where the member may end the move.</param>
/// <param name="Left">Movement points left on every cell that can be entered.</param>
public sealed record MoveRange(Cell Start, IReadOnlySet<Cell> Stops, IReadOnlyDictionary<Cell, int> Left,
    IReadOnlyDictionary<Cell, Cell> From)
{
    public IReadOnlyList<Cell> PathTo(Cell to)
    {
        var path = new List<Cell> { to };
        while (path[^1] != Start)
            path.Add(From[path[^1]]);
        path.Reverse();
        return path;
    }
}
