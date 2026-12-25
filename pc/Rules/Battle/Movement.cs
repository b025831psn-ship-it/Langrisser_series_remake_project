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

    /// <summary>The same table read with the size of another map, as the original does when a script changes the map.</summary>
    internal Steps ReadAs(int width, int height)
    {
        var steps = new Steps(width, height);
        Array.Copy(_left, steps._left, Math.Min(_left.Length, steps._left.Length));
        return steps;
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
        int points = m.IsCommander ? battle.Tables.WithItems(u, 2, u.Move)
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
            if (c != Combat.Of(m) && battle.Cells.Taken(c))
                steps[c] = 0;
        return steps;
    }

    /// <summary>
    /// 0x0601A8xx: spreads out from the figure. Enemies stop it unless `ghost`. With a goal (a distance around a cell) the
    /// points are cut down when it is reached, so that only the shortest ways there stay.
    /// </summary>
    internal static Steps Spread(Battle battle, Member m, int points, bool ghost = false, (Cell Cell, int Distance)? goal = null,
        HashSet<Cell>? hostile = null)
    {
        if (hostile == null)            // a walk of a script takes the tables as they are
            battle.Cells.Follow();
        var steps = new Steps(battle.Ground.Width, battle.Ground.Height);
        int type = battle.TroopType(m);
        bool everybodyIsAFriend = ghost || Ai.Leader(battle, m.Unit) != null;
        var blocked = everybodyIsAFriend ? [] : hostile ?? Blocked(battle, m.Unit);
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
        if (battle.Fixes[Fixes.LostWalkers])            // the units themselves count: the same as below, but much quicker
            return battle.Units.Where(u => u.OnMap && !Ai.TreatedAsFriend(battle, u, mover.Side))
                .SelectMany(u => u.All).Where(m => m.Alive && !m.Has(MemberState.Petrified)).Select(Combat.Of).ToHashSet();
        var ground = battle.Ground;
        return Enumerable.Range(0, Math.Min(Occupancy.Size, ground.Width * ground.Height))
            .Select(i => new Cell(i % ground.Width, i / ground.Width)).Where(c => battle.Cells.Stops(c, mover.Side)).ToHashSet();
    }

    /// <summary>
    /// 0x0601A000: the way from the figure to a cell, the start not included. It is traced back from the goal, and between
    /// equally good cells the left one comes first, then right, upper, lower. A cell one step beyond the range still has a
    /// way (story walks use that), one further away has none.
    /// </summary>
    public static List<Cell> Path(Battle battle, Member m, Cell to)
    {
        var path = TraceBack(battle, m, to, Spread(battle, m, StartValue(battle, m)), out _);
        path.Reverse();
        return path;
    }

    /// <summary>From the goal to the cell where nothing leads further back, that one not included.</summary>
    static List<Cell> TraceBack(Battle battle, Member m, Cell to, Steps steps, out Cell source)
    {
        source = to;
        var path = new List<Cell>();
        int type = battle.TroopType(m);
        Cell? c = to;
        while (c is { } here && path.Count < 256)
        {
            int before = steps[here] + battle.Tables.MoveCost(type, battle.Ground.TerrainAt(here));
            c = null;
            foreach (var (dx, dy) in WayBack)
                if (c == null && new Cell(here.X + dx, here.Y + dy) is var n && steps[n] > steps[here] && steps[n] == before)
                    c = n;
            if (c is not { } next)
                break;
            path.Add(here);
            source = next;
        }
        return path;
    }

    /// <summary>
    /// 0x060271AC: the way of a walk in a script. Original bug, put right by <see cref="Fixes.LostWalkers"/>: how far one gets is
    /// looked up for whoever the tables have on the first cell. If they know nobody there, as after a teleport by a script,
    /// the numbers of the walk before (`last`) are used, and the figure strays or does not walk before it jumps to its goal.
    /// </summary>
    internal static List<Cell> StoryPath(Battle battle, Member m, Cell to, ref Steps? last)
    {
        var (ground, cells, from) = (battle.Ground, battle.Cells, Combat.Of(m));
        int at = cells.Index(m);
        var known = battle.Fixes[Fixes.LostWalkers] ? m
            : cells.Owner[at] < battle.Units.Length ? battle.Units[cells.Owner[at]][cells.Slot[at]] : null;
        if (known != null)
        {
            // who stands in the way is a matter of the tables, too: a script may have emptied the map
            var hostile = Enumerable.Range(0, ground.Width * ground.Height)
                .Where(c => cells.Side[c] != 0 && (cells.Side[c] & known.Unit.Side) == 0)
                .Select(c => new Cell(c % ground.Width, c / ground.Width)).ToHashSet();
            var (x, y) = (known.X, known.Y);
            (known.X, known.Y) = (from.X, from.Y);
            last = Spread(battle, known, StartValue(battle, known), hostile: hostile);
            (known.X, known.Y) = (x, y);
        }
        var back = TraceBack(battle, m, to, last?.ReadAs(ground.Width, ground.Height) ?? new Steps(ground.Width, ground.Height), out var source);
        // the original keeps directions and not cells, so a way that does not begin under the figure is walked beside it
        var way = new List<Cell>();
        for (int i = back.Count - 1; i >= 0; i--)
        {
            var before = i + 1 < back.Count ? back[i + 1] : source;
            from = new(from.X + back[i].X - before.X, from.Y + back[i].Y - before.Y);
            way.Add(from);
        }
        return way;
    }
}
