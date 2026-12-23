namespace Langrisser.Rules;

/// <summary>Hiring, buying and equipping on the preparation screen. Money and prices are in units of 10P.</summary>
public static class Trade
{
    const int LeastHired = 3, MostHired = 6;

    /// <summary>Original bug, put right by <see cref="Fixes.MoneyLimit"/>: more than 32767 counts as less than nothing.</summary>
    static int Purse(Battle battle) => battle.Fixes[Fixes.MoneyLimit] ? battle.Save.Money : (short)battle.Save.Money;

    // --- soldiers

    public static int HireLimit(Battle battle, Unit u) =>
        Math.Clamp((int)(sbyte)battle.Save.Hero(u.Id).HireLimit, LeastHired, MostHired);
    /// <summary>Classes of soldiers the commander may hire.</summary>
    public static List<int> Hirable(Battle battle, Unit u)
    {
        var troops = battle.Save.Hero(u.Id).Troops;
        return Enumerable.Range(0, 69).Where(i => troops[i]).Select(i => HeroRecord.FirstTroopClass + i).ToList();
    }
    public static int Price(Battle battle, int troopClass) => battle.Tables.Class(troopClass, 13);
    public static int Hired(Unit u) => Enumerable.Range(1, MostHired).TakeWhile(k => u[k].Exists).Count();

    /// <summary>0x0603B944. All soldiers of a commander are of one class; false if there is no place or money.</summary>
    public static bool Hire(Battle battle, Unit u, int troopClass)
    {
        int n = Hired(u), price = Price(battle, troopClass);
        if (n >= HireLimit(battle, u) || Purse(battle) < price)
            return false;
        (u[n + 1].Class, u[n + 1].Hp) = (troopClass, 10);
        battle.Save.Money -= price;
        return true;
    }

    /// <summary>0x0603BA6C: the last one goes and the whole price comes back.</summary>
    public static bool Dismiss(Battle battle, Unit u)
    {
        int n = Hired(u);
        if (n == 0)
            return false;
        battle.Save.Money += Price(battle, u[n].Class);
        u[n].Class = Unit.NoClass;
        u[n].Set(MemberState.Shown, false);
        return true;
    }

    // --- things

    public static int ItemPrice(Battle battle, int item) => battle.Tables.U16(0x06075034 + 2 * item);

    /// <summary>0x06040C24</summary>
    public static bool Buy(Battle battle, int item)
    {
        int place = battle.Save.Bag.Find(0);
        if (place < 0 || Purse(battle) < ItemPrice(battle, item))
            return false;
        battle.Save.Bag[place] = (item, Bag.Nobody);
        battle.Save.Money -= ItemPrice(battle, item);
        return true;
    }

    /// <summary>0x0603FEAC, 0x0603FF50: may this unit wear it?</summary>
    public static bool CanWear(Battle battle, Unit u, int item)
    {
        int[] langrisserBearers = [1, 2, 3, 4, 10, 13];
        if (item is 8 or 9 && langrisserBearers.Contains(u.Id) || item is 18 or 19 && u.Id == 1)
            return true;
        return (battle.Tables.U16(0x06074FEE + 2 * item) & battle.Tables.U16(0x06074D28 + 2 * battle.TroopType(u[0]))) != 0;
    }
}
