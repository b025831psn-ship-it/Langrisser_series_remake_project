namespace Langrisser.Rules;

/// <summary>Experience, levels and classes.</summary>
public static class Growth
{
    /// <summary>Item 11, the Messiah's sword, doubles experience; item 35, the Rune Stone, starts the classes over.</summary>
    public const int DoubleExpItem = 11, RuneStone = 35;
    public const int MaxLevel = 10;
    const int NoChoice = 0xFF, MaxValue = 99;
    /// <summary>More steps at once are impossible with at most 255 experience; only broken data could go on forever.</summary>
    const int StepLimit = 20;

    /// <summary>Experience for a defeated figure (0x06021338). Levels follow later, in <see cref="LevelUps(Battle)"/>.</summary>
    public static void Gain(Unit u, int exp) => u.Exp = ExpWith(u, exp);

    /// <summary>What a unit has with this much more.</summary>
    public static int ExpWith(Unit u, int exp) =>
        Math.Min(255, u.Exp + (u.Item1 == DoubleExpItem ? Math.Min(255, 2 * exp) : exp));

    /// <summary>
    /// 0x0604256C: all level-ups and class changes that are due, for all units on the map. The game does this while the
    /// player is choosing, before each unit the computer moves, and after experience from events.
    /// </summary>
    public static IEnumerable<Show> LevelUps(Battle battle)
    {
        foreach (var u in battle.Units)
            if (u.OnMap)
                foreach (var show in LevelUps(battle, u))
                    yield return show;
    }

    /// <summary>0x06042304. At level 10 only a new class helps, and it comes at once, whatever the experience.</summary>
    public static IEnumerable<Show> LevelUps(Battle battle, Unit u)
    {
        for (int step = 0; step < StepLimit && u[0].Alive && u[0].Class < 0xFF00; step++)
        {
            if (u.Level == MaxLevel)
            {
                var classes = NextClasses(battle, u);
                if (classes.Count == 0)
                    yield break;
                var ask = new AskClass(u, classes);
                if (classes.Count == 1)
                    ask.Answer = 0;
                yield return ask;
                ChangeClass(battle, u, classes[ask.Answer]);
                yield return new ClassChanged(u, u[0].Class);
                continue;
            }
            int need = 8 * battle.Tables.Class(u[0].Class, 16);
            if (need > u.Exp)
                yield break;
            u.Exp -= need;
            yield return OneLevel(battle, u);
        }
    }

    static LevelUp OneLevel(Battle battle, Unit u)
    {
        int cls = u[0].Class, level = ++u.Level;
        int Step(int column) => battle.Tables.U8(battle.Tables.At(0x060752CB) + 10 * battle.Tables.Class(cls, column) + level);
        int at = (sbyte)u.At, df = (sbyte)u.Df;
        u.At = Math.Min(MaxValue, at + Step(4));
        u.Df = Math.Min(MaxValue, df + Step(5));
        int mp = RaiseMp(battle, u, Step(10));
        return new LevelUp(u, (sbyte)u.At - at, (sbyte)u.Df - df, mp, LearnSpells(battle.Tables, u, cls, level));
    }

    /// <summary>
    /// Raises the greatest MP, for a hero also in the record that outlasts the scenario, and the present ones by as much.
    /// The Orb doubles the step, and then the limit of 99 is no longer looked at.
    /// </summary>
    internal static int RaiseMp(Battle battle, Unit u, int step)
    {
        if (battle.IsHero(u.Id))
        {
            var h = battle.Save.Hero(u.Id);
            int before = (sbyte)h.MaxMp;
            h.MaxMp = Math.Min(MaxValue, before + step);
            step = (sbyte)h.MaxMp - before;
        }
        int old = (sbyte)u.MaxMp, top = Math.Min(MaxValue, old + step);
        if (!battle.IsHero(u.Id))
            step = top - old;
        if (u.Item1 == UnitLoader.Orb)
        {
            u.MaxMp = old + 2 * (top - old);
            step *= 2;
        }
        else
            u.MaxMp = top;
        u.Mp += step;
        return step;
    }

    static List<int> LearnSpells(GameTables tables, Unit u, int cls, int level)
    {
        var learned = new List<int>();
        for (int column = 24; column < 28; column++)
        {
            int spell = tables.Class(cls, column);
            if (spell == NoChoice || level < tables.U8(tables.At(0x06075378) + spell) || (u.Spells >> spell & 1) != 0)
                continue;
            u.Spells |= 1u << spell;
            learned.Add(spell);
        }
        return learned;
    }

    /// <summary>
    /// 0x06041E38: what a hero of side 1 or 3 can become, from the table at 0x0607527C: (class, first, second) until 0xFF.
    /// The Rune Stone is used up here and gives the choices of the table's first row.
    /// </summary>
    static List<int> NextClasses(Battle battle, Unit u)
    {
        if ((u.Status & UnitStatus.Vampire) != 0 || !battle.IsHero(u.Id) || (u.HomeSide & 1) == 0)
            return [];
        var t = battle.Tables;
        int row = t.Pointer(t.At(0x0607527C) + 4 * u.Id), cls = u[0].Class & 0xFF;
        if (row == 0)
            return [];
        if (u.Item2 == RuneStone)
        {
            u.Item2 = 0;
            cls = t.U8(row);
            int place = battle.Save.Bag.Find(RuneStone, u.Id);
            if (place >= 0)
                battle.Save.Bag[place] = (0, Bag.Nobody);
        }
        for (; t.U8(row) != 0xFF; row += 3)
            if (t.U8(row) == cls)
                return t.U8(row + 2) == NoChoice ? [t.U8(row + 1)] : [t.U8(row + 1), t.U8(row + 2)];
        return [];
    }

    static void ChangeClass(Battle battle, Unit u, int cls)
    {
        var (t, h) = (battle.Tables, battle.Save.Hero(u.Id));
        (u[0].Class, u.Level) = (cls, 1);
        UnitLoader.TakeClassValues(t, u, cls);
        UnitLoader.AddHeroBonus(t, u, h, u.Id);
        h.HireLimit = Math.Max(0, (sbyte)h.HireLimit + (sbyte)t.Class(cls, 12));
        var troops = h.Troops;
        for (int column = 18; column < 24; column += 2)
        {
            int troop = t.Class(cls, column) << 8 | t.Class(cls, column + 1);
            if (troop != 0)
                troops[troop - HeroRecord.FirstTroopClass] = true;
        }
    }
}
