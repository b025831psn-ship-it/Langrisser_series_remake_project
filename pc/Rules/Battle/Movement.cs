namespace Langrisser.Rules;

/// <summary>Movement points left on every cell of the map, 0 where one cannot get.</summary>
public sealed class Steps(int width, int height)
{
    readonly int[] _left = new int[width * height];
    public int Width { get; } = width;
    public int Height { get; } = height;

    public int this[Cell c]
    {
        get => c.X >= 0 && c.Y >= 0 && c.X < Width && c.Y < Height ? _left[c.Y * Width + c.X] : 0;
        internal set => _left[c.Y * Width + c.X] = value;
    }
    public bool Contains(Cell c) => this[c] > 0;

    /// <summary>All reached cells, from the top and from the left.</summary>
    public IEnumerable<Cell> Cells
    {
        get
        {
            for (int i = 0; i < _left.Length; i++)
                if (_left[i] > 0)
                    yield return new Cell(i % Width, i / Width);
        }
    }

    internal void TakeFromAll(int points)
    {
        for (int i = 0; i < _left.Length; i++)
            _left[i] = Math.Max(0, _left[i] - points);
    }
}

/// <summary>Where figures can go.</summary>
public static class Movement
{
    /// <summary>The original's order of neighbours when it spreads out.</summary>
    static readonly (int X, int Y)[] Directions = [(1, 0), (-1, 0), (0, -1), (0, 1)];
    static readonly (int X, int Y)[] WayBack = [(-1, 0), (1, 0), (0, -1), (0, 1)];
    const int QuickBonus = 3, SpeedBoots = 32;

    public static IEnumerable<Cell> Around(Cell c)
    {
        foreach (var (dx, dy) in Directions)
            yield return new Cell(c.X + dx, c.Y + dy);
    }

    /// <summary>The outermost row and column of a map cannot be entered.</summary>
    public static bool Playable(Battle battle, Cell c) =>
        c.X > 0 && c.Y > 0 && c.X < battle.Ground.Width - 1 && c.Y < battle.Ground.Height - 1;

    /// <summary>Movement points of a figure. The commander's equipment (effect 2) counts for himself, the boots for his troops.</summary>
    public static int Points(Battle battle, Member m)
    {
        var u = m.Unit;
        int points = m.IsCommander ? u.Move + battle.Tables.ItemEffect(u, 2)
            : battle.Tables.ClassMove(m.Class) + (u.Item2 == SpeedBoots ? 2 : 0);
        return Combat.AsByte(battle, points + ((u.Status & UnitStatus.Quick) != 0 ? QuickBonus : 0));
    }

    /// <summary>Cells a player's figure may stop on, its own included.</summary>
    public static Steps Range(Battle battle, Member m) => Free(battle, m, Spread(battle, m, StartValue(battle, m)));

    /// <summary>The search counts the start as one point more, so that 0 can mean "not reached".</summary>
    internal static int StartValue(Battle battle, Member m) => battle.Fixes[Fixes.NegativeValues] ? Math.Min(255, Points(battle, m) + 1)
        : Points(battle, m) + 1 & 255;

    static Steps Free(Battle battle, Member m, Steps steps)
    {
        foreach (var c in steps.Cells.ToList())
            if (battle.At(c) is { } other && other != m)
                steps[c] = 0;
        return steps;
    }

    /// <summary>
    /// 0x0601A8xx: spreads out from the figure. Enemies stop it unless `ghost`. With a goal (a distance around a cell) the
    /// points are cut down when it is reached, so that only the shortest ways there stay.
    /// </summary>
    internal static Steps Spread(Battle battle, Member m, int points, bool ghost = false, (Cell Cell, int Distance)? goal = null)
    {
        var steps = new Steps(battle.Ground.Width, battle.Ground.Height);
        int type = battle.TroopType(m);
        bool everybodyIsAFriend = ghost || Ai.Leader(battle, m.Unit) != null;
        var blocked = everybodyIsAFriend ? [] : Blocked(battle, m.Unit);
        var start = Combat.Of(m);
        if (points <= 0 || !battle.Ground.Inside(start))
            return steps;
        steps[start] = points;
        var queue = new Queue<Cell>([start]);
        while (queue.TryDequeue(out var c))
        {
            int here = steps[c];
            foreach (var next in Around(c))
            {
                if (!Playable(battle, next) || blocked.Contains(next))
                    continue;
                int cost = battle.Tables.MoveCost(type, battle.Ground.TerrainAt(next));
                if (cost < 0 || here - cost <= steps[next])
                    continue;
                steps[next] = here - cost;
                queue.Enqueue(next);
            }
            if (goal is { } g && c.Distance(g.Cell) == g.Distance && steps[c] > 1)
                steps.TakeFromAll(steps[c] - 1);
        }
        return steps;
    }

    static HashSet<Cell> Blocked(Battle battle, Unit mover)
    {
        var cells = new HashSet<Cell>();
        foreach (var u in battle.Units)
            if (u.OnMap && !Ai.TreatedAsFriend(battle, u, mover.Side))
                foreach (var other in u.All)
                    if (other.Alive)
                        cells.Add(Combat.Of(other));
        return cells;
    }

    /// <summary>
    /// 0x0601A000: the way from the figure to a cell, the start not included. It is traced back from the goal, and between
    /// equally good cells the left one comes first, then right, upper, lower. A cell one step beyond the range still has a
    /// way (story walks use that), one further away has none.
    /// </summary>
    public static List<Cell> Path(Battle battle, Member m, Cell to)
    {
        var steps = Spread(battle, m, StartValue(battle, m));
        var path = new List<Cell>();
        int type = battle.TroopType(m);
        Cell? c = to;
        while (c is { } here && here != Combat.Of(m) && path.Count < 256)
        {
            int before = steps[here] + battle.Tables.MoveCost(type, battle.Ground.TerrainAt(here));
            c = null;
            foreach (var (dx, dy) in WayBack)
                if (c == null && new Cell(here.X + dx, here.Y + dy) is var n && steps[n] > steps[here] && steps[n] == before)
                    c = n;
            if (c != null)
                path.Add(here);
        }
        path.Reverse();
        return path;
    }
}
