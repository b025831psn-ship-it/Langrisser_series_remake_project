namespace Langrisser.Rules;

public sealed partial class Ai
{
    readonly record struct Aim(Cell From, Member Target);

    /// <summary>How to come near a goal.</summary>
    /// <param name="BesideTheWay">Cells next to the way are good enough.</param>
    /// <param name="Distance">So far from the goal is where he wants to be.</param>
    /// <param name="FreeGoal">Only cells on which nobody stands can be the goal.</param>
    /// <param name="ShortestOnly">The search is cut down to the shortest ways as soon as the goal is reached.</param>
    readonly record struct Approaching(bool BesideTheWay, int Distance = 0, bool FreeGoal = false, bool ShortestOnly = true);

    /// <summary>
    /// 0x0602B3B0: the best cell and target: little damage to himself, then much to the enemy, then good cover, then the last
    /// one seen. His own cell comes first (soldiers: only if it is marked), then the others in reading order.
    /// </summary>
    Aim? FindTarget(Member m, Unit? prey, HashSet<Cell> cells)
    {
        if (m.Hp <= 5)
            return null;
        _battle.Cells.Follow();
        var (u, here) = (m.Unit, Of(m));
        bool prefers = (_bits & PrefersTarget) != 0;
        int reach = _battle.TroopType(m) switch { 15 => 3, 16 => 6, _ => 1 };
        Aim? best = null, bestPreferred = null;
        (int, int, int) bestKey = default, preferredKey = default;

        var places = new List<Cell>();
        if (m.IsCommander || Marks.Contains(here))
            places.Add(here);
        places.AddRange(InReadingOrder(cells.Where(c => c != here)));
        foreach (var from in places)
            for (int dy = -reach; dy <= reach; dy++)
                for (int dx = Math.Abs(dy) - reach; dx <= reach - Math.Abs(dy); dx++)
                {
                    var at = new Cell(from.X + dx, from.Y + dy);
                    if (!Movement.Playable(_battle, at) || !_battle.Cells.Stops(at, u.Side) || _battle.Cells.Found(at) is not { } enemy
                        || Leader(_battle, enemy.Unit) != null)
                        continue;
                    if ((_bits & IgnoresNonAttackers) != 0 && (enemy.Unit.AiBits & NoAttack) != 0)
                        continue;
                    if (enemy.Has(MemberState.Petrified))
                        continue;       // 0x06029910 of LANG1.BIN asks the figure itself: the marks may still be the old ones
                    at = Of(enemy);
                    int distance = from.Distance(at);
                    bool answers = Combat.CanAnswerAsForecast(_battle, enemy, distance);
                    int deals = Combat.OddsOf(_battle, m, from, enemy, at, true).Expected;
                    int suffers = Combat.OddsOf(_battle, enemy, at, m, from, answers).Expected;
                    var key = (suffers & 255, -(deals & 255), -Cover(m, from));
                    if (prefers && (!enemy.IsCommander || !HasTroops(enemy.Unit)) && (prey == null || prey == enemy.Unit))
                    {
                        if (bestPreferred == null || key.CompareTo(preferredKey) <= 0)
                            (bestPreferred, preferredKey) = (new Aim(from, enemy), key);
                    }
                    else if (WorthIt(m, m.Hp - suffers, enemy.Hp - deals, answers, prefers)
                             && (best == null || key.CompareTo(bestKey) <= 0))
                        (best, bestKey) = (new Aim(from, enemy), key);
                }
        if (bestPreferred != null && (best == null || !m.IsCommander || HasTroops(u) || preferredKey.CompareTo(bestKey) <= 0))
            return bestPreferred;
        return best;
    }

    static bool WorthIt(Member m, int left, int enemyLeft, bool answers, bool prefers)
    {
        if (m.Hp <= WoundedHp && answers)
            return false;
        if (m.IsCommander)
            return left > 6;
        if (prefers)
            return left > 4;
        return Mood(m.Unit) != Charge || left > 0 && (enemyLeft <= 0 || left > 6);
    }

    /// <summary>
    /// 0x06019728: the first enemy met when spreading out from the commander. Original bug, put right by
    /// <see cref="Fixes.NonAttackerBit"/>: whoever ignores units that do not attack goes towards them all the same, because
    /// the program looks at his own bit instead of theirs (0x060199BA).
    /// </summary>
    Cell? NearestEnemy()
    {
        var me = _unit[0];
        int type = _battle.TroopType(me);
        bool led = Leader(_battle, _unit) != null;
        bool skipsPeaceful = (_bits & IgnoresNonAttackers) != 0 && _battle.Fixes[Fixes.NonAttackerBit];
        _battle.Cells.Follow();
        var steps = new Steps(_battle.Ground.Width, _battle.Ground.Height) { [Of(me)] = 255 };
        var queue = new Queue<Cell>([Of(me)]);
        while (queue.TryDequeue(out var c))
        {
            foreach (var next in Movement.Around(c))
            {
                if (!Movement.Playable(_battle, next))
                    continue;
                int cost = _battle.Tables.MoveCost(type, _battle.Ground.TerrainAt(next));
                if (cost < 0 || steps[c] - cost <= steps[next])
                    continue;
                steps[next] = steps[c] - cost;
                queue.Enqueue(next);
            }
            if (!led && _battle.Cells.Stops(c, _unit.Side)
                && !(skipsPeaceful && _battle.Cells.Found(c) is { } found && (found.Unit.AiBits & NoAttack) != 0))
                return c;
        }
        return null;
    }

    /// <summary>
    /// 0x06019D0C and 0x0602ADCC: the cell in reach that is farthest along a shortest way to the goal. Leaves the way in
    /// <see cref="Marks"/>.
    /// </summary>
    Cell Towards(Member m, Cell goal, Approaching how)
    {
        var (cells, steps, arrived) = Way(m, goal, how);
        if (arrived is { } there)
            return there;
        var me = Of(m);
        Cell? best = null;
        (int, bool, int) bestKey = default;
        foreach (var c in InReadingOrder(cells))
        {
            var key = (steps[c], !Marks.Contains(c), -Cover(m, c));
            // the command range shown on the screen is marked in the same table, which this comparison notices
            bool bestIsUnmarked = bestKey.Item2 && best != me && best is { } b && !_battle.Cells.LeftMarks.Contains(b)
                && !(_showsCommandRange && _battle.Cursor.Range.Contains(b));
            if (best == null || bestIsUnmarked || key.CompareTo(bestKey) <= 0)
                (best, bestKey) = (c, key);
        }
        return best ?? me;
    }


    HashSet<Cell> WayCells(Member m, Cell goal, Approaching how)
    {
        var (cells, _, arrived) = Way(m, goal, how);
        return arrived is { } there ? [there] : cells;
    }

    (HashSet<Cell> Cells, Steps Steps, Cell? Arrived) Way(Member m, Cell goal, Approaching how)
    {
        var me = Of(m);
        int distance = how.Distance;
        while (distance < _battle.Ground.Width + _battle.Ground.Height && !Ring(goal, distance).Any(c => CanStand(m, c)))
            distance++;
        var all = Movement.Spread(_battle, m, 255, ghost: true, how.ShortestOnly ? (goal, distance) : null);
        var end = First(goal, distance, c => all.Contains(c)
            && (!how.FreeGoal || c == me || !_battle.Cells.Taken(c))) ?? goal;
        Marks = TraceBack(m, all, end);

        var range = Movement.Spread(_battle, m, m.IsCommander ? CommanderPoints() : Movement.StartValue(_battle, m));
        if (First(goal, distance, range.Contains) is { } there && !_battle.Cells.Taken(there))
            return ([], range, there);
        var cells = Stops(m, range);
        cells.RemoveWhere(c => !Marks.Contains(c) && !(how.BesideTheWay && Movement.Around(c).Any(Marks.Contains)));
        cells.Add(me);
        return (cells, range, null);
    }

    bool CanStand(Member m, Cell c) => c.X > 0 && c.Y > 0 && c.X < _battle.Ground.Width && c.Y < _battle.Ground.Height
        && _battle.Tables.MoveCost(_battle.TroopType(m), _battle.Ground.TerrainAt(c)) >= 0;

    /// <summary>The cell nearest to the wanted distance from the goal, from outside in, that fits.</summary>
    Cell? First(Cell goal, int distance, Func<Cell, bool> fits)
    {
        for (int r = distance; r >= 0; r--)
            foreach (var c in Ring(goal, r))
                if (Movement.Playable(_battle, c) && fits(c))
                    return c;
        return null;
    }

    static IEnumerable<Cell> Ring(Cell center, int distance)
    {
        for (int dy = -distance; dy <= distance; dy++)
        {
            int dx = distance - Math.Abs(dy);
            if (dx > 0)
                yield return new Cell(center.X - dx, center.Y + dy);
            yield return new Cell(center.X + dx, center.Y + dy);
        }
    }

    /// <summary>All cells on any of the shortest ways to `end`.</summary>
    HashSet<Cell> TraceBack(Member m, Steps steps, Cell end)
    {
        int type = _battle.TroopType(m);
        var way = new HashSet<Cell> { end };
        var queue = new Queue<Cell>([end]);
        while (queue.TryDequeue(out var c))
        {
            int before = steps[c] + _battle.Tables.MoveCost(type, _battle.Ground.TerrainAt(c));
            foreach (var next in Movement.Around(c))
                if (steps.Contains(next) && steps[next] == before && way.Add(next))
                    queue.Enqueue(next);
        }
        return way;
    }
}
