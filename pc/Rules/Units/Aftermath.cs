namespace Langrisser.Rules;

/// <summary>What follows a fight: experience, vampires, loot, and taking the defeated off the map.</summary>
public static class Aftermath
{
    public const int VampireLord = 0x5D, Vampire = 5;
    /// <summary>Things an enemy keeps although he is defeated, first and second place.</summary>
    static readonly int[] KeptFirst = [13, 14, 15, 18, 19], KeptSecond = [25];
    const int MostFadingFigures = 32;

    /// <summary>
    /// 0x06021338: call it when the HP after a fight are in the units. Gives experience, counts the kills of the friends, marks
    /// defeated enemy commanders for <see cref="Loot"/> and does what vampire lords do. Shows nothing.
    /// </summary>
    public static void AfterFight(Battle battle, Member attacker, Member defender)
    {
        Reward(battle, attacker, defender.Unit);
        Reward(battle, defender, attacker.Unit);
        foreach (var (lord, other) in new[] { (attacker, defender), (defender, attacker) })
        {
            if (!lord.IsCommander || lord.Class != VampireLord)
                continue;
            if (lord.Hp == 0)
            {
                VampireLordFalls(battle);
                return;
            }
            if (other.IsCommander && other.Hp == 0)
                Bite(battle, other.Unit, lord.Unit);
        }
    }

    /// <summary>0x06021B74: the same after a spell of the player's: `exp` from all it hit, `kills` figures without HP left.</summary>
    public static void AfterSpell(Battle battle, Unit caster, int exp, int kills)
    {
        caster.Exp = Math.Min(255, caster.Exp + exp * (caster.Item1 == Growth.DoubleExpItem ? 2 : 1));
        if ((caster.HomeSide & 1) != 0)
        {
            caster.Kills = Math.Min(255, caster.Kills + kills);
            foreach (var u in battle.Units)
                if (u.OnMap && u[0].Hp == 0 && (u.HomeSide & 1) == 0)
                    u.Kills = caster.Id + 1;
        }
        foreach (var u in battle.Units)
        {
            if (!u.OnMap)
                continue;
            if (caster[0].Class == VampireLord && caster[0].Hp != 0 && u[0].Hp == 0 && (u.Status & UnitStatus.Vampire) == 0)
                Bite(battle, u, caster);
            if (u[0].Class == VampireLord && u[0].Hp == 0)
                VampireLordFalls(battle);
        }
    }

    /// <summary>The experience for who defeats him.</summary>
    public static int WorthOf(GameTables tables, Member fallen) => tables.Class(fallen.Class, 15);

    static void Reward(Battle battle, Member fallen, Unit winner)
    {
        if (fallen.Hp != 0)
            return;
        Growth.Gain(winner, WorthOf(battle.Tables, fallen));
        var loser = fallen.Unit;
        if ((loser.Status & UnitStatus.Vampire) != 0 || (loser.HomeSide & 1) != 0)
            return;
        if ((winner.Side & 1) != 0 && winner.Kills != 255)
            winner.Kills++;
        if (fallen.IsCommander)
            loser.Kills = winner.Id + 1;
    }

    /// <summary>
    /// 0x06021268: a hero (2 to 19) who falls to a vampire lord is written into his record as he was, so that he is himself
    /// again in the next scenario, and marked: <see cref="ClearFallen"/> makes him a vampire on the lord's side.
    /// Original bug, put right by <see cref="Fixes.VampireDeathCount"/>: a defeat is counted only if there are exactly 255.
    /// </summary>
    public static void Bite(Battle battle, Unit hero, Unit lord)
    {
        if (hero.Id != 1 && SaveData.IsHero(hero.Id))
        {
            var h = battle.Save.Hero(hero.Id);
            ScenarioEnd.StoreValues(hero, h);
            h.Kills += hero.Kills;
            if (battle.Fixes[Fixes.VampireDeathCount] ? h.Defeats != 0xFFFF : h.Defeats == 255)
                h.Defeats++;
            hero.Status |= UnitStatus.VampireMark;
        }
        hero.Kills = lord.CharmedFrom != 0 ? (sbyte)lord.CharmedFrom : lord.Side;
    }

    /// <summary>Everybody he made a vampire falls with him.</summary>
    public static void VampireLordFalls(Battle battle)
    {
        foreach (var u in battle.Units)
            if ((u.Status & UnitStatus.Vampire) != 0)
                u[0].Hp = 0;
    }

    /// <summary>
    /// 0x060243F0: what defeated enemies wore goes into the bag. Who defeated them does not matter, only that their
    /// <see cref="Unit.Kills"/> is not 0. In the last chapter there is nothing to get.
    /// Original bug, put right by <see cref="Fixes.LootFromLiving"/>: nobody asks whether the enemy fell. A friend with
    /// kills whom a script turns into an enemy loses his things while he is still alive.
    /// </summary>
    public static IEnumerable<Show> Loot(Battle battle)
    {
        if (battle.Tables.Chapter(battle.Save.Scenario) == GameTables.LastChapter)
            yield break;
        foreach (var u in battle.Units)
        {
            if ((u.HomeSide & 1) != 0 || u.Kills == 0)
                continue;
            if (battle.Fixes[Fixes.LootFromLiving] && u[0].Hp != 0 && !u[0].Has(MemberState.Fallen))
                continue;
            if (u.Item1 != 0 && !KeptFirst.Contains(u.Item1))
            {
                int item = u.Item1;
                u.Item1 = 0;
                yield return new ItemGained(item, u);
                foreach (var show in Bag.Add(battle, item))
                    yield return show;
            }
            if (u.Item2 != 0 && !KeptSecond.Contains(u.Item2))
            {
                int item = u.Item2;
                u.Item2 = 0;
                yield return new ItemGained(item, u);
                foreach (var show in Bag.Add(battle, item))
                    yield return show;
            }
        }
    }

    /// <summary>
    /// 0x0601D328: takes everybody without HP off the map; with a commander goes his whole unit. A marked hero rises as a
    /// vampire instead. The game does this in the player's phase after every action, after each action of the computer, and
    /// when the phase changes. It does not look for events.
    /// </summary>
    public static IEnumerable<Show> ClearFallen(Battle battle)
    {
        int shown = 0;
        foreach (var u in battle.Units)
        {
            if (!u.OnMap)
                continue;
            bool wholeUnit = u[0].Hp == 0;
            if (wholeUnit && (u.Status & UnitStatus.VampireMark) != 0)
            {
                BecomeVampire(battle, u);
                wholeUnit = false;
                yield return new RiseAsVampire(u);
            }
            var gone = u.All.Skip(wholeUnit ? 0 : 1)
                .Where(m => !m.Has(MemberState.Fallen) && (wholeUnit ? m.Exists : m.Hp == 0)).ToList();
            foreach (var m in gone)
            {
                m.Set(MemberState.Fallen);
                // from the 33rd on the original has no room for a fading picture: they are gone at once
                if (++shown > MostFadingFigures)
                    m.Set(MemberState.Shown, false);
                else if (m.IsCommander)
                    battle.Cursor.ClearRange();
                battle.Cells.Empty(battle.Cells.Index(m));
            }
            if (gone.Count > 0)
                yield return new Fall(gone);
        }
    }

    /// <summary>He keeps level, experience, AT, DF, spells, things and living troops.</summary>
    static void BecomeVampire(Battle battle, Unit u)
    {
        u.Status = u.Status & ~UnitStatus.VampireMark | UnitStatus.Vampire;
        u.CharmedFrom = u.HomeSide;
        (u[0].Class, u[0].Hp, u.Order, u.AiBits) = (Vampire, 10, 1, 0);
        UnitLoader.TakeClassValues(battle.Tables, u, Vampire);
        u.Mp = u.MaxMp = battle.Tables.Class(Vampire, 10);
        u.Side = u.Bytes[97];       // the lord's side: see Bite
        battle.Cells.RefreshSides();
    }
}
