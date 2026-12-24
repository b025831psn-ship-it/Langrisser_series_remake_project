namespace Langrisser.Rules;

/// <summary>Monsters in the eighth place of a unit (0x06022354).</summary>
public static class Summoning
{
    const int MostMonsters = 4, FirstBit = 26, Learnable = 6, SummonItems = 9;

    /// <summary>Class and MP of monster 0 to 9 (0x06070F44).</summary>
    public static (int Class, int Mp) Monster(GameTables tables, int number) =>
        (tables.U16(0x06070F44 + 4 * number), tables.U8(0x06070F46 + 4 * number));

    /// <summary>
    /// The monsters a commander can call: six that are learned and four that belong to a thing he wears. Original bug, put
    /// right by <see cref="Fixes.SummonByItem"/>: the menu shows "summon" only to those who learned one.
    /// </summary>
    public static List<int> Choices(Battle battle, Unit u)
    {
        var list = Enumerable.Range(0, Learnable).Where(n => (u.Spells >> FirstBit + n & 1) != 0).ToList();
        if (list.Count == 0 && !battle.Fixes[Fixes.SummonByItem])
            return list;
        foreach (int item in new[] { u.Item1, u.Item2 })
            if (Enumerable.Range(0, 4).Any(i => item is > 0 and < 48 && battle.Tables.U16(0x06070FDC + 16 * (item - 1) + 4 * i) == SummonItems))
                list.Add(battle.Tables.ItemEffect(item, SummonItems));
        return list;
    }

    /// <summary>
    /// Four monsters are the most, the caster's own included. Original bug, put right by
    /// <see cref="Fixes.FallenMonstersCount"/>: fallen ones go on counting.
    /// </summary>
    public static bool HasRoom(Battle battle) => battle.Units.Count(u => battle.Fixes[Fixes.FallenMonstersCount]
        ? u.OnMap && u[Unit.Monster].Alive : u[Unit.Monster].Exists) < MostMonsters;

    public static bool CanCall(Battle battle, Unit u, int number) =>
        !u[0].Has(MemberState.Mute) && Monster(battle.Tables, number).Mp <= u.Mp;

    /// <summary>The new monster takes the place of the old one, can act at once and stands next to its master.</summary>
    public static Member Call(Battle battle, Unit u, int number)
    {
        var (cls, mp) = Monster(battle.Tables, number);
        var m = u[Unit.Monster];
        battle.Cells.Follow();
        if (!m.Has(MemberState.Fallen))         // also if he never had one
        {
            m.State |= MemberState.Fallen;      // 0x06021CF4: the tables are made anew without the old one, or if he had none
            battle.Cells.Rebuild();
            battle.Cursor.ClearRange();
        }
        (m.Class, m.State, m.Hp) = (cls, MemberState.Shown, 10);
        u.MonsterMp = battle.Tables.Class(cls, 10);
        Placement.SetDown(battle, m, u[0].X, u[0].Y);
        battle.Cells.Refresh();
        battle.Cells.Remember();
        u.Mp -= mp;
        u[0].Set(MemberState.Acted);
        return m;
    }
}
