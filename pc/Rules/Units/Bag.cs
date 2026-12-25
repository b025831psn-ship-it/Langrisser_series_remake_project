namespace Langrisser.Rules;

/// <summary>The 40 places for items (0x0609CCE8), each an item and the hero who wears it. Item 0 is an empty place.</summary>
public sealed class Bag(byte[] bytes, int at)
{
    public const int Size = SaveData.BagSize, Nobody = 255;
    /// <summary>The swords and jewels of the story cannot be thrown away (0x0603FB1C).</summary>
    static readonly int[] Treasures = [8, 9, 13, 14, 15, 18, 19], TreasuresOfFirst = [7, .. Treasures];

    public (int Item, int Owner) this[int place]
    {
        get => (bytes[at + 4 * place], bytes[at + 4 * place + 1]);
        set => (bytes[at + 4 * place], bytes[at + 4 * place + 1]) = ((byte)value.Item, (byte)value.Owner);
    }

    /// <summary>The first place with this item, and with this owner if one is given; -1 if there is none.</summary>
    public int Find(int item, int? owner = null)
    {
        for (int i = 0; i < Size; i++)
            if (this[i].Item == item && (owner == null || this[i].Owner == owner))
                return i;
        return -1;
    }

    /// <summary>
    /// 0x0603F568: up to 40 rounds of swapping neighbours. Places whose owner is `keep` stay where they are: 255 sorts only
    /// what is worn and closes gaps, 0 sorts everything.
    /// </summary>
    public void Sort(int keep)
    {
        for (int round = 0; round < Size; round++)
        {
            bool same = true;
            for (int i = 0; i < Size - 1; i++)
            {
                var (first, second) = (this[i], this[i + 1]);
                if (!OutOfOrder(first, second, keep))
                    continue;
                same &= first == second;
                (this[i], this[i + 1]) = (second, first);
            }
            if (same)
                return;
        }
    }

    /// <summary>0x06041524, before a scenario: heroes who are not in it lay down everything they wear.</summary>
    public static void ReturnFromAbsent(SaveData save, IReadOnlyCollection<int> party)
    {
        for (int i = 0; i < Size; i++)
            if (save.Bag[i] is var (item, owner) && owner != Nobody && !party.Contains(owner))
            {
                (save.Hero(owner).Item1, save.Hero(owner).Item2) = (0, 0);
                save.Bag[i] = (item, Nobody);
            }
    }

    static bool OutOfOrder((int Item, int Owner) a, (int Item, int Owner) b, int keep)
    {
        if (a.Owner == keep)
            return false;
        if (a.Item == 0)
            return true;
        return b.Item != 0 && (b.Owner == keep || a.Item > b.Item || a.Item == b.Item && b.Owner != Nobody && a.Owner <= b.Owner);
    }

    /// <summary>
    /// 0x06028078: puts an item into the bag. If all 40 places are taken the player chooses what to throw away, the new item
    /// or something nobody wears.
    /// Original bug, put right by <see cref="Fixes.FullBag"/>: when the new item is a treasure it is not in the list, but
    /// the first row is still taken for it. The thing in that row stays and the treasure is gone. And with an empty list the
    /// original cannot leave the window; here the new item is lost, or with the fix worn things are offered as well.
    /// </summary>
    public static IEnumerable<Show> Add(Battle battle, int item)
    {
        var bag = battle.Save.Bag;
        int free = bag.Find(0);
        if (free >= 0)
        {
            bag[free] = (item, Nobody);
            bag.Sort(Nobody);
            yield break;
        }
        bool repaired = battle.Fixes[Fixes.FullBag];
        var treasures = battle.IsFirst ? TreasuresOfFirst : Treasures;
        var rows = bag.DiscardRows(treasures, item, worn: false);
        if (rows.Count == 0 && repaired)
            rows = bag.DiscardRows(treasures, item, worn: true);
        if (rows.Count > 0)
        {
            var ask = new AskDiscard(item, rows);
            yield return ask;
            int place = ask.Answer == 0 && !repaired ? NewItem : rows[ask.Answer];
            if (place != NewItem)
            {
                TakeOff(battle, bag[place]);
                bag[place] = (item, Nobody);
            }
        }
        bag.Sort(0);
    }

    const int NewItem = -1;

    List<int> DiscardRows(int[] treasures, int item, bool worn)
    {
        var rows = new List<int>();
        if (!treasures.Contains(item))
            rows.Add(NewItem);
        for (int i = 0; i < Size; i++)
            if (!treasures.Contains(this[i].Item) && (worn || this[i].Owner == Nobody))
                rows.Add(i);
        return rows;
    }

    /// <summary>Only for the repaired list: whoever wears the thing has to put it down.</summary>
    static void TakeOff(Battle battle, (int Item, int Owner) thing)
    {
        if (thing.Owner == Nobody)
            return;
        if (battle.Find(thing.Owner) is { } u)
        {
            if (u.Item1 == thing.Item)
                u.Item1 = 0;
            else if (u.Item2 == thing.Item)
                u.Item2 = 0;
        }
        else if (battle.IsHero(thing.Owner))
        {
            var h = battle.Save.Hero(thing.Owner);
            if (h.Item1 == thing.Item)
                h.Item1 = 0;
            else if (h.Item2 == thing.Item)
                h.Item2 = 0;
        }
    }
}
