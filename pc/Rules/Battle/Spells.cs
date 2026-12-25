namespace Langrisser.Rules;

/// <summary>A place for a spell.</summary>
public readonly record struct Casting(int Spell, Cell At);

/// <summary>What a spell did to one figure.</summary>
/// <param name="State">The two states before the spell.</param>
public readonly record struct SpellHit(Member Target, int HpBefore, int HpAfter, bool Worked, MemberState State, UnitStatus Status, bool Withstood);

/// <summary>The spells 0 to 25 (0x0601911C and around it), and calling monsters.</summary>
public static partial class Spells
{
    public const int MagicArrow = 0, Blast = 1, Thunder = 2, Fireball = 3, Meteor = 4, Blizzard = 5, Tornado = 6, TurnUndead = 7,
        Earthquake = 8, Heal1 = 9, Heal2 = 10, ForceHeal1 = 11, ForceHeal2 = 12, Sleep = 13, Mute = 14, Protection1 = 15,
        Protection2 = 16, Attack1 = 17, Attack2 = 18, Zone = 19, Teleport = 20, Resist = 21, Charm = 22, Quick = 23, Again = 24,
        Decline = 25, Count = 26;
    /// <summary>Only in Langrisser I, where the monsters begin one bit later (<see cref="Edition.SpellCount"/>).</summary>
    public const int Stone = 26;
    const int SoldierGuard = 29;                // second thing of the commander: 15 more resistance for his troops
    const int RangeItems = 6, DamageItems = 7, ResistanceItems = 8, SummonItems = 9;
    const int Water = 6, ThunderTile = 20;      // terrain, picture
    const int FlyerType = 5, UndeadType = 13, GhostType = 14;       // troop types
    /// <summary>Column 1 of the spell table from here on is a kind of target instead of a radius.</summary>
    const int OwnCommander = 0x80, EnemyCommander = 0x81, OwnUnit = 0x82, EnemyUnit = 0x83, EnemyCaster = 0x85;

    static bool DoesDamage(int spell) => spell <= Earthquake && spell != TurnUndead;

    // ------------------------------------------------------------ strength

    /// <summary>0x060182A8, 0x06018E90: HP a figure loses to a spell that does damage.</summary>
    public static int Damage(Battle battle, int spell, Member caster, Member target)
    {
        int resistance = Resistance(battle, target);
        if (resistance >= 100)
            return 0;
        int damage = Power(battle, spell, caster.Unit) * (100 - resistance) / 100
            + PlaceBonus(battle, spell, target) + DamageItemBonus(battle, caster, target);
        return Math.Min(target.Hp, Math.Max(1, damage));
    }

    /// <summary>
    /// Original bug, put right by <see cref="Fixes.SpellDamageItem"/>: things that should make the wearer's spells stronger
    /// make spells against the wearer stronger instead.
    /// </summary>
    static int DamageItemBonus(Battle battle, Member caster, Member target)
    {
        var wearer = battle.Fixes[Fixes.SpellDamageItem] ? caster : target;
        return wearer.IsCommander ? battle.Tables.WithItems(wearer.Unit, DamageItems, 0) : 0;
    }

    /// <summary>It is always the commander's class that counts, also when his monster casts.</summary>
    static int Power(Battle battle, int spell, Unit caster)
    {
        int half = (sbyte)caster.Level >> 1, talent = battle.Tables.Class(caster[0].Class, 3);
        return spell switch
        {
            MagicArrow => (half << 1) + talent,
            Blast => half + talent + 18,
            Thunder => half + talent + 1,
            Fireball => half + talent,
            Meteor => half + talent + 6,
            _ => 2 * (half + talent),
        };
    }

    static int PlaceBonus(Battle battle, int spell, Member target)
    {
        if (spell == Tornado)
            return battle.TroopType(target) == FlyerType ? 1 : 0;
        if (spell != Thunder || !battle.Ground.Inside(Combat.Of(target)))
            return 0;
        // original: the second comparison was meant for the terrain "river" (20) but looks at the picture
        return battle.TerrainOf(target) == Water || battle.Ground.TileAt(Combat.Of(target)) == ThunderTile ? 1 : 0;
    }

    public static int Resistance(Battle battle, Member target)
    {
        var u = target.Unit;
        int r = (u.Status & UnitStatus.Resist) != 0 ? 50 : 0;
        r = target.IsCommander ? battle.Tables.WithItems(u, ResistanceItems, r) + u.Resistance
            : r + battle.Tables.Class(target.Class, 11) + (u.Item2 == SoldierGuard ? 15 : 0);
        if ((u.Status & UnitStatus.Decline) != 0)
            r = Math.Max(0, r - 15);
        return Math.Min(100, r);
    }

    /// <summary>A spell that changes a state fails if a number from 0 to 100 is below this; 100 resistance always holds.</summary>
    static int Defiance(Battle battle, Unit caster, Member target) =>
        Resistance(battle, target) - 4 * (caster.Level - target.Unit.Level);

    static bool Lands(Battle battle, Unit caster, Member target) =>
        Resistance(battle, target) < 100 && battle.Rng.Next(101) >= Defiance(battle, caster, target);

    // ------------------------------------------------------------ one figure

    /// <summary>0x0601911C: the effect on one figure. Returns the experience it is worth; `fell` if it has no HP left.</summary>
    static int Apply(Battle battle, int spell, Member caster, Member target, out bool fell, out bool withstood)
    {
        withstood = false;
        int before = target.Hp;
        fell = false;
        if (target.Has(MemberState.Petrified))
            return 0;
        if (DoesDamage(spell))
        {
            if (spell != Earthquake || battle.TroopType(target) != FlyerType)
                target.Hp -= Damage(battle, spell, caster, target);
        }
        else if (spell == TurnUndead)
        {
            if (!target.IsCommander && battle.TroopType(target) is UndeadType or GhostType)
                target.Hp = 0;
        }
        else if (spell is >= Heal1 and <= ForceHeal2)
            target.Hp = spell is Heal1 or ForceHeal1 ? Math.Min(10, before + 3) : 10;
        else
            withstood = !ChangeState(battle, spell, caster.Unit, target);
        // 0x060182A8 looks only whether he has no HP now: one who fell long ago and is still in the tables counts once more
        bool again = before == 0 && DoesDamage(spell) && Resistance(battle, target) < 100
            && !(spell == Earthquake && battle.TroopType(target) == FlyerType);
        fell = target.Hp == 0 && (before > 0 || again);
        if (fell)
            return battle.Tables.Class(target.Class, 15);
        return spell is >= Heal1 and <= ForceHeal2 && before != 10 ? 1 : 0;
    }

    /// <summary>False if the target could have been affected but withstood it.</summary>
    static bool ChangeState(Battle battle, int spell, Unit caster, Member target)
    {
        var u = target.Unit;
        bool ghost = battle.TroopType(target) == GhostType;
        bool isTried = spell switch
        {
            Sleep => !ghost && !target.Has(MemberState.Sleep),
            Mute => CanCast(target) && !target.Has(MemberState.Mute),
            Zone => (u.Status & UnitStatus.Zone) == 0,
            Charm => !ghost,
            Stone => true,
            _ => false,
        };
        if (isTried && !Lands(battle, caster, target))
            return false;
        switch (spell)
        {
            case Sleep when isTried:
                target.Set(MemberState.Sleep);
                break;
            case Mute when isTried:
                target.Set(MemberState.Mute);
                break;
            case Protection1 or Protection2 when (u.Status & (UnitStatus.Protection1 | UnitStatus.Protection2)) == 0:
                u.Status |= spell == Protection1 ? UnitStatus.Protection1 : UnitStatus.Protection2;
                break;
            case Attack1 or Attack2 when (u.Status & (UnitStatus.Attack1 | UnitStatus.Attack2)) == 0:
                u.Status |= spell == Attack1 ? UnitStatus.Attack1 : UnitStatus.Attack2;
                break;
            case Zone when isTried:
                u.Status |= UnitStatus.Zone;
                break;
            case Resist:
                u.Status |= UnitStatus.Resist;
                break;
            case Quick:
                u.Status |= UnitStatus.Quick;
                break;
            case Decline:
                u.Status |= UnitStatus.Decline;
                break;
            case Again:
                target.Set(MemberState.Acted, false);
                break;
            case Stone:
                target.Set(MemberState.Petrified | MemberState.Acted);
                break;
            case Charm when isTried:
                Enchant(caster, u);
                break;
        }
        return true;
    }

    /// <summary>Only commanders and summoned monsters know spells.</summary>
    static bool CanCast(Member m) => m.Index is Unit.Commander or Unit.Monster;

    /// <summary>0x06018C48. A unit that was not born on side 1 never becomes side 1 but 3, a friend led by the computer.</summary>
    static void Enchant(Unit caster, Unit target)
    {
        int home = target.HomeSide, side = caster.Side;
        if (home != 1 && side == 1)
            side = 3;
        target.Side = side;
        target.CharmedFrom = home == side ? 0 : home;
    }

    // ------------------------------------------------------------ whom it hits

    static bool HasRadius(int area) => area < 0x80;

    /// <summary>The radius is worked out with the class of the figure that casts.</summary>
    public static int Radius(Battle battle, int spell, Member caster) =>
        battle.Tables.Spell(spell).Area + (sbyte)caster.Unit.Level / 4 + battle.Tables.Class(caster.Class, 3);

    /// <summary>From how far a spell can be cast.</summary>
    public static int Range(Battle battle, int spell, Member caster)
    {
        int range = battle.Tables.Spell(spell).Range;
        return range == 0 || !caster.IsCommander ? range : battle.Tables.WithItems(caster.Unit, RangeItems, range);
    }

    /// <summary>True for spells with an area that is laid anywhere, false for those that need a figure to aim at.</summary>
    public static bool IsAreaSpell(Battle battle, int spell) => HasRadius(battle.Tables.Spell(spell).Area);

    /// <summary>
    /// 0x06017D04, 0x06019214: everybody a spell reaches, in the order they are dealt with: from the last cell of the map to
    /// the first. Empty if it cannot be cast there.
    /// </summary>
    public static List<Member> Reached(Battle battle, int spell, Member caster, Cell at)
    {
        var row = battle.Tables.Spell(spell);
        battle.Cells.Follow();
        var marked = HasRadius(row.Area) ? WithinRadius(battle, at, Radius(battle, spell, caster)) : Aimed(battle, row.Area, caster, at);
        bool forFriends = row.For == 0;
        // 0x06019214 goes over the marked cells and asks the tables who is there: a mark left behind counts like the figure
        return marked.OrderByDescending(c => c.Y).ThenByDescending(c => c.X).Select(battle.Cells.Found).OfType<Member>()
            .Where(m => m.Unit.AlliedWith(caster.Unit) == forFriends && !(row.For == 1 && Ai.Leader(battle, m.Unit) != null)).ToList();
    }

    static IEnumerable<Cell> WithinRadius(Battle battle, Cell at, int radius)
    {
        for (int y = Math.Max(1, at.Y - radius); y <= Math.Min(battle.Ground.Height - 2, at.Y + radius); y++)
            for (int x = Math.Max(1, at.X - radius); x <= Math.Min(battle.Ground.Width - 2, at.X + radius); x++)
                if (new Cell(x, y).Distance(at) <= radius)
                    yield return new Cell(x, y);
    }

    /// <summary>0x06017D04: the cells of whoever is aimed at.</summary>
    static IEnumerable<Cell> Aimed(Battle battle, int kind, Member caster, Cell at)
    {
        if (battle.Cells.Found(at) is not { } m || m.Unit.AlliedWith(caster.Unit) != kind is OwnCommander or OwnUnit)
            return [];
        if (kind is OwnCommander or EnemyCommander && !m.IsCommander || kind == EnemyCaster && !CanCast(m))
            return [];
        return (kind is OwnUnit or EnemyUnit ? m.Unit.All.Where(x => x.Alive) : [m]).Select(Combat.Of).Distinct();
    }

    // ------------------------------------------------------------ the whole cast

    public static int Mp(Member caster) => caster.IsCommander ? caster.Unit.Mp : caster.Unit.MonsterMp;
    static void Pay(Member caster, int mp)
    {
        if (caster.IsCommander)
            caster.Unit.Mp = Math.Max(0, caster.Unit.Mp - mp);
        else
            caster.Unit.MonsterMp = Math.Max(0, caster.Unit.MonsterMp - mp);
    }

    /// <summary>
    /// 0x06021CF4 (player) and 0x060288A0 (computer): breaks the ground, does the effect, takes the MP. Events, loot and the
    /// fallen are left to <see cref="TurnFlow"/>. The computer's spells bring no experience and no kills. This is number 8
    /// in the list of the original's bugs, and it stays.
    /// </summary>
    public static SpellCast Cast(Battle battle, int spell, Member caster, Cell at, bool byPlayer)
    {
        var broken = BreakGround(battle, spell, caster, at);
        battle.Cells.Renew();
        var targets = Reached(battle, spell, caster, at);       // by the tables as they are now: of two on one cell only one is hit
        int exp = 0, kills = 0;
        var hits = new List<SpellHit>();
        foreach (var m in targets)
        {
            int before = m.Hp;
            var states = (m.State, m.Unit.Status, m.Unit.Side);
            int worth = Apply(battle, spell, caster, m, out bool fell, out bool withstood);
            if (spell == TurnUndead && fell)
                battle.Cells.Leave(m);                      // 0x060185CC writes the same mark as a teleport
            exp = fell ? Math.Min(255, exp + worth) : exp + worth & 255;
            kills += fell ? 1 : 0;
            hits.Add(new SpellHit(m, before, m.Hp, before != m.Hp || states != (m.State, m.Unit.Status, m.Unit.Side), states.State, states.Status, withstood));
        }
        if (spell == TurnUndead && !byPlayer)
        {
            foreach (var m in battle.Units.SelectMany(u => u.All).Where(m => m.Hp == 0))
                m.Set(MemberState.Fallen);
            battle.Cells.Rebuild();
            battle.Cursor.ClearRange();
        }
        if (byPlayer || spell != Stone)
            battle.Cells.Renew();
        Pay(caster, battle.Tables.Spell(spell).Mp);
        caster.Set(MemberState.Acted);
        if (byPlayer || battle.Fixes[Fixes.FriendSpellReward] && (caster.Unit.HomeSide & 1) != 0)
            Aftermath.AfterSpell(battle, caster.Unit, exp, kills);
        return new SpellCast(caster, spell, at, hits, broken);
    }

    static List<Cell> BreakGround(Battle battle, int spell, Member caster, Cell at)
    {
        var broken = new List<Cell>();
        if (spell == Meteor)
            broken.Add(at);
        if (spell == Earthquake)
        {
            int radius = Radius(battle, spell, caster);
            var cells = new List<Cell>();
            for (int y = 1; y < battle.Ground.Height - 1; y++)
                for (int x = 1; x < battle.Ground.Width - 1; x++)
                    if (new Cell(x, y).Distance(at) <= radius)
                        cells.Add(new Cell(x, y));
            for (int n = cells.Count == 0 ? 0 : cells.Count / 16 + 1; n > 0; n--)
                broken.Add(cells[battle.Rng.Next(cells.Count)]);
        }
        foreach (var c in broken)
            battle.Ground.Break(c);
        return broken;
    }

    /// <summary>0x060193AC: cells to which a commander can send one of his side.</summary>
    public static IEnumerable<Cell> TeleportCells(Battle battle, Member caster, Unit sent)
    {
        int range = battle.Tables.WithItems(caster.Unit, RangeItems, battle.Tables.Spell(Teleport).Range);
        int type = battle.TroopType(sent[0]);
        for (int y = 1; y < battle.Ground.Height - 1; y++)
            for (int x = 1; x < battle.Ground.Width - 1; x++)
            {
                var c = new Cell(x, y);
                if (c.Distance(Combat.Of(caster)) <= range && battle.At(c) == null
                    && battle.Tables.MoveCost(type, battle.Ground.TerrainAt(c)) >= 0)
                    yield return c;
            }
    }
}

/// <summary>What the screen needs to show a spell; everything has already happened.</summary>
public sealed record SpellCast(Member Caster, int Spell, Cell At, IReadOnlyList<SpellHit> Hits, IReadOnlyList<Cell> Broken) : Show;
