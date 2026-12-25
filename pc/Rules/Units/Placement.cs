namespace Langrisser.Rules;

/// <summary>Where figures are set down when their cell is taken (0x0601BDB4) and whole units with their troops.</summary>
public static class Placement
{
    /// <summary>The nine cells around a place in the original's order (first the place itself).</summary>
    static readonly (int X, int Y)[] Near =
        [(0, 0), (-1, 0), (1, 0), (0, -1), (0, 1), (-1, 1), (1, -1), (-1, -1), (1, 1)];

    /// <summary>All cells in the order in which they are tried. The original never stops; here it ends far outside every map.</summary>
    public static IEnumerable<(int X, int Y)> Around(int x, int y)
    {
        foreach (var (dx, dy) in Near)
            yield return (x + dx, y + dy);
        for (int r = 2; r < 320; r++)
            for (int a = r; a > 0; a--)
            {
                int b = r - a;
                yield return (x - a, y - b);
                yield return (x + a, y + b);
                yield return (x + a, y - b);
                yield return (x - a, y + b);
            }
    }

    /// <summary>
    /// 0x0601BDB4: puts a figure on the nearest cell without a side and reserves it. The original always asks whether the
    /// COMMANDER could stand there, also for his troops (put right by <see cref="Fixes.PlacingSoldiers"/>), and it allows the last
    /// row and column of the map.
    /// </summary>
    public static bool SetDown(Battle battle, Member member, int x, int y)
    {
        if (!member.Unit[Unit.Commander].Exists)
            return false;
        int type = battle.TroopType(battle.Fixes[Fixes.PlacingSoldiers] ? member : member.Unit[Unit.Commander]);
        var (ground, cells) = (battle.Ground, battle.Cells);
        foreach (var (a, b) in Around(x, y))
        {
            if (a <= 0 || b <= 0 || a >= ground.Width || b >= ground.Height)
                continue;
            int c = cells.Index(a, b);
            if (battle.Tables.MoveCost(type, ground.Terrain[b * ground.Width + a]) == -1 || cells.Side[c] != 0)
                continue;
            cells.Side[c] = Occupancy.Reserved;
            (member.X, member.Y) = (a, b);
            return true;
        }
        return false;       // no cell on the whole map: stays where he is (the original hangs)
    }

    /// <summary>
    /// 0x0601BEF4, 0x0601BF8C: sets the commander (unless `troopsOnly`) and all living troops down around one place, then
    /// gives the reserved cells free again. <see cref="Enter"/> is what puts them onto the map.
    /// </summary>
    public static void SetDownUnit(Battle battle, Unit unit, int x, int y, bool troopsOnly = false)
    {
        for (int k = troopsOnly ? 1 : 0; k < Unit.Members; k++)
            if (k == Unit.Commander || unit[k].Alive)
                SetDown(battle, unit[k], x, y);
        foreach (var m in unit.All)
            if (m.Alive)
                battle.Cells.Side[battle.Cells.Index(m)] = 0;
    }

    /// <summary>
    /// 0x0601CB8C: the unit is on the map from now on. By a teleport (0x060481C8) the marks the computer left on its cells stay.
    /// </summary>
    public static void Enter(Battle battle, Unit unit, bool byTeleport = false)
    {
        unit.Status &= ~UnitStatus.OffMap;
        foreach (var m in unit.All)
            if (m.Alive && battle.Cells.Counts(m))
            {
                battle.Cells.Put(m);
                if (byTeleport)
                    continue;
                battle.Cells.WayMarks.Remove(new Cell(m.X, m.Y));
                battle.Cells.LeftMarks.Remove(new Cell(m.X, m.Y));
            }
    }

    /// <summary>
    /// 0x0601C040, when a scenario starts: everybody but the player's units keeps his cell if it is free and gets his troops
    /// around him, one unit after the other.
    /// </summary>
    public static void SetDownAll(Battle battle)
    {
        var cells = battle.Cells;
        cells.Clear();
        foreach (var u in battle.Units)
        {
            var leader = u[Unit.Commander];
            if (!u.OnMap || u.Side == 1 || leader.X == 0 || leader.Y == 0)
                continue;
            int c = cells.Index(leader);
            if (cells.Side[c] == 0)
                cells.Side[c] = Occupancy.Reserved;
            else
                SetDown(battle, leader, (sbyte)leader.X, (sbyte)leader.Y);
            for (int k = 1; k < Unit.Members; k++)
                if (u[k].Alive)
                    SetDown(battle, u[k], (sbyte)leader.X, (sbyte)leader.Y);
        }
        cells.Rebuild();
    }
}
