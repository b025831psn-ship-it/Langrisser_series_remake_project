namespace Langrisser.Rules;

// Commands that give or take things, experience and money, and those that fight.
public sealed partial class ScenarioEvents
{
    const int Langrisser = 9, SealedLangrisser = 8, HolyRod = 14;

    /// <summary>03: nothing is shown, the script itself tells what was found.</summary>
    IEnumerable<Show> GiveItem(int item) => Bag.Add(Battle, item);

    /// <summary>31: every sealed Langrisser in the bag awakes, also at its owner's side.</summary>
    IEnumerable<Show> UnsealLangrisser()
    {
        var bag = Battle.Save.Bag;
        for (int i = 0; i < Bag.Size; i++)
        {
            var (item, owner) = bag[i];
            if (item != SealedLangrisser)
                continue;
            bag[i] = (Langrisser, owner);
            if (owner == Bag.Nobody || Battle.Find(owner) is not { } u)
                break;
            u.Item1 = Langrisser;
        }
        return [];
    }

    /// <summary>
    /// 2D: the Holy Rod goes from its bearer to the one he has just fought, or to the hero if that one fell. If the player
    /// has it now, all enemies hunt the new bearer; an enemy runs for the cell (23, 1) with it.
    /// </summary>
    IEnumerable<Show> HandOverHolyRod()
    {
        const int hero = 1, huntSoldiersFirst = 0x22, goToCell = 1;
        if (Array.Find(Battle.Units, u => u.Item1 == HolyRod) is not { } bearer)
            yield break;
        var next = State.Acting?.Unit != bearer ? State.Acting?.Unit : State.Target?.Unit;
        if (next == null || next[0].Hp == 0)
            next = Battle.Find(hero);
        if (next == null)
            yield break;
        var bag = Battle.Save.Bag;
        if (bearer.Side == 1 && bag.Find(HolyRod) is >= 0 and int old)
            bag[old] = (0, bag[old].Owner);
        bearer.Item1 = 0;
        if (next.Side == 1)
        {
            if (next.Item1 != 0 && bag.Find(next.Item1) is >= 0 and int worn)
            {
                bag[worn] = (next.Item1, Bag.Nobody);
                next.Item1 = 0;
            }
            foreach (var show in Bag.Add(Battle, HolyRod))
                yield return show;
            int place = bag.Find(HolyRod);
            if (place < 0)
                yield break;
            bag[place] = (HolyRod, next.Id);
            foreach (var enemy in Battle.Units.Where(u => (u.Side & 12) != 0))
                (enemy.AiBits, enemy.AiTarget) = (huntSoldiersFirst, next.Id);
        }
        else
            (next.AiBits, next.AiGoalX, next.AiGoalY) = (goToCell, 23, 1);
        next.Item1 = HolyRod;
        yield return new ItemEquipped(next, HolyRod);
    }

    /// <summary>
    /// 24 (0x06025C4C): experience in portions of up to 255, each followed by the level-ups.
    /// Original bug, put right by <see cref="Fixes.LostExperience"/>: every portion overwrites what the level-ups left over
    /// from the one before.
    /// </summary>
    IEnumerable<Show> GiveExperience(int id, int amount)
    {
        if (Battle.Find(id) is not { } u)
            yield break;
        State.Acting = u[0];
        Battle.CommanderTakesOver = true;
        for (int left = amount + u.Exp; left > 0;)
        {
            u.Exp = Math.Min(left, 255);
            left -= u.Exp;
            int portion = u.Exp;
            foreach (var show in Growth.LevelUps(Battle))
                yield return show;
            if (!Battle.Fixes[Fixes.LostExperience])
                continue;
            if (left == 0 || u.Exp == portion)
                break;      // all is given, or no level can take more
            left += u.Exp;
        }
    }

    /// <summary>4E: in units of 10P.</summary>
    IEnumerable<Show> GiveMoney(int amount)
    {
        ScenarioEnd.AddMoney(Battle, amount);
        return [new MoneyGained(amount)];
    }

    /// <summary>49, 4A: the hero's own record, the one of unit 1.</summary>
    IEnumerable<Show> SetHeroByte(int field, Func<int, int> change)
    {
        const int records = 0x90;
        ref byte b = ref Battle.Save.Bytes[records + field];
        b = (byte)change(b);
        return [];
    }

    IEnumerable<Show> OfferTroops(int cls)
    {
        if (cls < HeroRecord.FirstTroopClass)
            return [];
        return SetFlag(Battle.Save.Hero(1).Troops, cls - HeroRecord.FirstTroopClass, true);
    }

    IEnumerable<Show> TeachHero(int spell)
    {
        var h = Battle.Save.Hero(1);
        if (spell < 32)
            h.Spells |= 1u << spell;
        return [];
    }

    /// <summary>4F: experience and levels for the victory, except in the last chapter (Langrisser I gives them also there), and everybody may act again.</summary>
    IEnumerable<Show> CelebrateVictory()
    {
        yield return new ClearBanner();
        if (!Battle.IsFirst && Battle.Tables.IsLastChapter(Battle.Save.Scenario))
            yield break;
        ScenarioEnd.ClearExperience(Battle);
        foreach (var show in Growth.LevelUps(Battle))
            yield return show;
        foreach (var u in Battle.Units)
            foreach (var m in u.All)
                m.Set(MemberState.Acted, false);
    }

    /// <summary>51: two commanders really fight. Nobody has acted because of it.</summary>
    IEnumerable<Show> FightNow(int attacker, int defender)
    {
        if (Battle.Find(attacker) is not { } a || Battle.Find(defender) is not { } d)
            yield break;            // the original would crash
        SetActing(a[0], d[0]);
        (State.SceneFrom, State.SceneTo) = (Combat.Of(a[0]), Combat.Of(d[0]));
        Battle.CommanderTakesOver = true;
        var fight = new EventFight(a[0], d[0]);
        yield return fight;
        (a[0].Hp, d[0].Hp) = fight.HpAfter;
        Aftermath.AfterFight(Battle, a[0], d[0]);
        yield return new RedrawUnits();
    }

    // --- spells

    IEnumerable<Show> CastOnUnit(int spell, int caster, int target) =>
        Battle.Find(target) is { } u && SignedCell(u[0]) is var (x, y) ? CastAt(spell, caster, new Cell(x, y)) : [];

    /// <summary>
    /// 25, 44, 53, 54 (0x06025CDC): Blast (1), Thunder (2), Fireball (3) or Meteor (4) with their real damage. The caster
    /// need not know the spell nor have the MP, and nobody gains experience.
    /// </summary>
    IEnumerable<Show> CastAt(int spell, int by, Cell target)
    {
        var caster = Battle.Find(by);
        State.Acting = caster?[0];
        if (caster == null)
            return [];
        if (!Battle.IsFirst)
            State.Target = State.Target?.Unit[0];
        State.SceneFrom = State.SceneTo = Combat.Of(caster[0]);
        Battle.CommanderTakesOver = true;
        var hit = MembersHit(spell, caster, target).Where(m => !m.Has(MemberState.Petrified)).ToList();
        foreach (var m in hit)
            m.Hp -= Spells.Damage(Battle, spell, caster[0], m);
        if (!State.InOpening)
            PayForSpell(caster, spell);
        return [new EventSpell(caster, spell, target, hit)];
    }

    /// <summary>In the opening nobody has acted; Teleport costs MP even there, the other spells do not.</summary>
    void PayForSpell(Unit caster, int spell)
    {
        caster.Mp = Math.Max(0, (sbyte)caster.Mp - (sbyte)Battle.Tables.Spell(spell).Mp);
        if (!State.InOpening)
            caster[0].Set(MemberState.Acted);
    }

    /// <summary>Everybody hostile in the area, or the unit or figure that was aimed at. Goes by the tables of the cells.</summary>
    IEnumerable<Member> MembersHit(int spell, Unit caster, Cell target)
    {
        const int singleTarget = 0x80, enemyUnit = 0x83;
        int area = Battle.Tables.Spell(spell).Area;
        var cells = Battle.Cells;
        if (area < singleTarget)
        {
            int reach = Battle.Tables.Class(caster[0].Class, 3) + (sbyte)caster.Level / 4 + area;
            for (int x = 1; x < Battle.Ground.Width - 1; x++)
                for (int y = 1; y < Battle.Ground.Height - 1; y++)
                    if (Math.Abs(x - target.X) + Math.Abs(y - target.Y) <= reach && EnemyOn(cells.Index(x, y), caster) is { } m)
                        yield return m;
        }
        else if (EnemyOn(cells.Index(target.X, target.Y), caster) is { } aimed)
        {
            foreach (int c in aimed.Unit.All.Where(m => m.Alive && (area == enemyUnit || m == aimed)).Select(cells.Index).Distinct())
                if (EnemyOn(c, caster) is { } m)
                    yield return m;
        }
    }

    Member? EnemyOn(int cell, Unit caster)
    {
        var cells = Battle.Cells;
        if (cells.Owner[cell] >= Battle.UnitCount || cells.Slot[cell] >= Unit.Members)
            return null;
        var u = Battle.Units[cells.Owner[cell]];
        return u.AlliedWith(caster) || IsLedAlong(u) ? null : u[cells.Slot[cell]];
    }

    /// <summary>A unit that follows somebody (AI bit 8) cannot be hurt while that one is on the map.</summary>
    bool IsLedAlong(Unit u) =>
        (u.AiBits & 8) != 0 && u.AiPartner < 128 && Battle.Find(u.AiPartner) is { OnMap: true } leader && leader != u;
}
