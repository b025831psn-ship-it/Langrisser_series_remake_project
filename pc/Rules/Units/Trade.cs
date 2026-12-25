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

    public const int FirstArmour = 20, LastItem = 35;

    /// <summary>What the shop has before this scenario, in its order (0x06074E5C).</summary>
    public static List<int> Goods(Battle battle)
    {
        int at = battle.Tables.Pointer(battle.Tables.At(0x06074E5C) + 4 * battle.Save.Scenario);
        return [.. Enumerable.Range(0, LastItem).Select(i => battle.Tables.U8(at + i)).TakeWhile(item => item != 0)];
    }

    public static int ItemPrice(Battle battle, int item) => battle.Tables.U16(battle.Tables.At(0x06075034) + 2 * item);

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

    /// <summary>Three quarters of the price, rounded down.</summary>
    public static int Worth(Battle battle, int item) => ItemPrice(battle, item) * 3 / 4;

    /// <summary>Nobody wears it and it has a price.</summary>
    public static bool CanSell(Battle battle, int place) =>
        battle.Save.Bag[place] is (> 0 and <= LastItem, Bag.Nobody) thing && ItemPrice(battle, thing.Item) != 0;

    /// <summary>0x06040ED4</summary>
    public static bool Sell(Battle battle, int item)
    {
        int place = battle.Save.Bag.Find(item, Bag.Nobody);
        if (place < 0 || !CanSell(battle, place))
            return false;
        battle.Save.Bag[place] = (0, Bag.Nobody);
        ScenarioEnd.AddMoney(battle, Worth(battle, item));
        return true;
    }

    /// <summary>
    /// 0x060408D4: puts on something nobody wears, or with item 0 only takes off what is worn there. The first kind of
    /// things are weapons, the second the rest. False if the unit may not wear it or it is not in the bag.
    /// </summary>
    public static bool Wear(Battle battle, Unit u, bool weapon, int item)
    {
        var bag = battle.Save.Bag;
        int old = weapon ? u.Item1 : u.Item2;
        if (item == old)
            return true;
        int place = item == 0 ? -1 : bag.Find(item, Bag.Nobody);
        if (item != 0 && (place < 0 || weapon != item < FirstArmour || !CanWear(battle, u, item)))
            return false;
        var h = battle.Save.Hero(u.Id);
        if (old == UnitLoader.Orb)
            u.Mp = u.MaxMp = h.MaxMp;
        if (old != 0 && bag.Find(old, u.Id) is >= 0 and int worn)
            bag[worn] = (old, Bag.Nobody);
        if (weapon)
            u.Item1 = item;
        else
            u.Item2 = item;
        if (place >= 0)
            bag[place] = (item, u.Id);
        if (item == UnitLoader.Orb)
            u.Mp = u.MaxMp = UnitLoader.DoubledMp(h.MaxMp);
        return true;
    }

    /// <summary>0x0603FEAC, 0x0603FF50: may this unit wear it?</summary>
    public static bool CanWear(Battle battle, Unit u, int item)
    {
        int[] langrisserBearers = [1, 2, 3, 4, 10, 13];
        const int jessica = 10;
        if (battle.IsFirst && item == Growth.RuneStone && u.Id == jessica)
            return false;
        if (!battle.IsFirst && (item is 8 or 9 && langrisserBearers.Contains(u.Id) || item is 18 or 19 && u.Id == 1))
            return true;
        return (battle.Tables.U16(battle.Tables.At(0x06074FEE) + 2 * item) & battle.Tables.U16(battle.Tables.At(0x06074D28) + 2 * battle.TroopType(u[0]))) != 0;
    }
}
