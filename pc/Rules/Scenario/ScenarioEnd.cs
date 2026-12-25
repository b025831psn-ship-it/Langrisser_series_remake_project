namespace Langrisser.Rules;

/// <summary>What the player gets at the end of a scenario, for the screen that counts it up.</summary>
/// <param name="Bonus">Money for the scenario itself.</param>
/// <param name="Money">The money afterwards.</param>
public sealed record Settlement(int Bonus, IReadOnlyList<SavedTroops> Saved, IReadOnlyList<Prize> Prizes, int Money);

/// <summary>Soldiers a commander brought home, and by how much that raised his A for good (0 or 1).</summary>
public sealed record SavedTroops(Unit Unit, int Soldiers, int AGained);

/// <summary>Money for one defeated figure.</summary>
public sealed record Prize(Member Member, int Money);

/// <summary>From the end of a scenario to the hero records and the next scenario.</summary>
public static class ScenarioEnd
{
    const int SavedForOneStep = 16, MostSteps = 8, MostMoney = 0xFFFF;

    /// <summary>
    /// 0x06020194, after command 14: writes the heroes into the save and settles the money. Null after the last chapter,
    /// where the ending follows (<see cref="EndingScene"/>). Then load the scenario <see cref="Outcome.Next"/>.
    /// </summary>
    public static Settlement? Finish(ScenarioEvents events)
    {
        var battle = events.Battle;
        bool last = battle.Tables.IsLastChapter(battle.Save.Scenario);
        if (!last)
            events.State.RestoreHidden(battle);
        SaveHeroes(battle);
        return last ? null : Settle(battle);
    }

    /// <summary>The scene (102 to 106) for an ending (80 to 94, <see cref="Outcome.Next"/> of the last chapter); null: none.</summary>
    public static int? EndingScene(GameTables tables, int ending)
    {
        const int none = 7;
        if (tables.IsFirst)
            return null;
        int scene = tables.U8(0x06072FD4 + ending);
        return scene == none ? null : 100 + scene;
    }

    /// <summary>
    /// 0x0602036C, from command 4F: experience for every hero on the map, whatever his side, but not for vampires. The
    /// level-ups come after it.
    /// </summary>
    public static void ClearExperience(Battle battle)
    {
        int exp = battle.Tables.S8(battle.Tables.At(0x060730FB) + battle.Save.Scenario);
        foreach (var u in battle.Units)
            if ((u.Status & UnitStatus.Vampire) == 0 && u.Id <= battle.Edition.HeroCount && u.OnMap)
                u.Exp = Math.Min(255, u.Exp + exp);
    }

    /// <summary>
    /// 0x0601CE20: heroes of any side, fallen or not, keep what they are. Vampires were saved when they were bitten. The MP
    /// and what was added to A, D and movement are kept in the record all the time and not written here.
    /// </summary>
    public static void SaveHeroes(Battle battle)
    {
        foreach (var u in battle.Units)
        {
            if ((u.Status & UnitStatus.Vampire) != 0 || !u[0].Exists || !battle.IsHero(u.Id))
                continue;
            var h = battle.Save.Hero(u.Id);
            StoreValues(u, h);
            h.Kills = Math.Min(0xFFFF, (short)h.Kills + (short)u.Kills);
            // in Langrisser I who was not placed is marked as fallen, too
            if ((u[0].Has(MemberState.Fallen) || u[0].Hp == 0) && battle.Cells.Counts(u[0]) && h.Defeats != 0xFFFF)
                h.Defeats++;
        }
    }

    internal static void StoreValues(Unit u, HeroRecord h)
    {
        (h.Class, h.Level, h.Exp, h.At, h.Df) = (u[0].Class, u.Level, u.Exp, u.At, u.Df);
        (h.Spells, h.Item1, h.Item2, h.Order) = (u.Spells, u.Item1, u.Item2, u.Order);
    }

    /// <summary>0x0604AC8C: money for the scenario and for every defeated enemy, and a lasting reward for soldiers kept alive.</summary>
    public static Settlement Settle(Battle battle)
    {
        int bonus = ClearMoney(battle);
        AddMoney(battle, bonus);
        var saved = battle.Units.Where(u => u[0].Alive && u.HomeSide == 1 && battle.IsHero(u.Id) && battle.Cells.Counts(u[0]))
            .Select(u => CountSavedTroops(battle, u)).ToList();
        var prizes = battle.Units.SelectMany(u => Prizes(battle, u)).ToList();
        foreach (var p in prizes)
            AddMoney(battle, p.Money);
        return new(bonus, saved, prizes, battle.Save.Money);
    }

    /// <summary>
    /// Original bug of Langrisser I, put right by <see cref="Fixes.ClearMoney"/>: its amounts have two bytes, but the program
    /// still reads one. So an odd scenario brings nothing, and an even one n the amount of scenario n / 2.
    /// </summary>
    static int ClearMoney(Battle battle)
    {
        int table = battle.Tables.At(0x06073097), scenario = battle.Save.Scenario;
        return battle.IsFirst && battle.Fixes[Fixes.ClearMoney] ? battle.Tables.U16(table + 1 + 2 * (scenario - 1)) : battle.Tables.U8(table + scenario);
    }

    /// <summary>
    /// Money in units of 10P. Original bug, put right by <see cref="Fixes.MoneyLimit"/>: the limit of 65535 is there, but the
    /// money is read with a sign, so it never works and the sum starts again near 0.
    /// </summary>
    internal static void AddMoney(Battle battle, int amount)
    {
        int sum = battle.Save.Money + amount;
        battle.Save.Money = battle.Fixes[Fixes.MoneyLimit] ? Math.Min(MostMoney, sum) : sum;
    }

    /// <summary>0x0604A7DC: every 16 soldiers brought home raise the commander's A by 1, up to 8.</summary>
    static SavedTroops CountSavedTroops(Battle battle, Unit u)
    {
        var h = battle.Save.Hero(u.Id);
        int before = h.GuardSteps, soldiers = u.All.Count(m => m.Index is > 0 and < Unit.Monster && m.Alive);
        for (int i = 0; i < soldiers; i++)
        {
            if (++h.SavedSoldiers < SavedForOneStep)
                continue;
            h.SavedSoldiers -= SavedForOneStep;
            if (h.GuardSteps != MostSteps)
                h.GuardSteps++;
        }
        h.ExtraA += h.GuardSteps - before;
        return new(u, soldiers, h.GuardSteps - before);
    }

    /// <summary>
    /// 0x0604A540: with a commander all his troops count, living or not. A commander who left alive brings nothing, but the
    /// troops defeated before do. Summoned monsters bring nothing.
    /// </summary>
    static IEnumerable<Prize> Prizes(Battle battle, Unit u)
    {
        if (!u[0].Exists || (u.Status & UnitStatus.Vampire) != 0 || (u.HomeSide & 12) == 0)
            yield break;
        bool leaderFell = (u.Status & UnitStatus.OffMap) == 0 && (u[0].Hp == 0 || u[0].Has(MemberState.Fallen));
        foreach (var m in u.All.Take(Unit.Monster))
            if (m.Exists && (leaderFell || !m.IsCommander && m.Hp == 0 && m.Has(MemberState.Fallen)))
                yield return new(m, battle.Tables.Class(m.Class, 14));
    }
}
