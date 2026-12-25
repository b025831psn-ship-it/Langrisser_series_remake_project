namespace Langrisser.Rules;

public static partial class Spells
{
    // --- what the player's menu offers

    /// <summary>0x06039C28: the spells a commander or his monster knows.</summary>
    /// <remarks>
    /// Bug of Langrisser I, put right by <see cref="Fixes.StoneInMenu"/>: the menu asks for the 26 spells of Langrisser II, so
    /// who knows only "Stone" is not offered any magic.
    /// </remarks>
    public static List<int> Known(Battle battle, Member caster) => !caster.IsCommander ? OfMonster(battle, caster)
        : battle.IsFirst && !battle.Fixes[Fixes.StoneInMenu] && (caster.Unit.Spells & (1u << Stone) - 1) == 0 ? []
        : [.. Enumerable.Range(0, battle.Edition.SpellCount).Where(n => (caster.Unit.Spells >> n & 1) != 0)];

    static List<int> OfMonster(Battle battle, Member caster) =>
        Enumerable.Range(24, 4).Select(column => battle.Tables.Class(caster.Class, column)).Where(n => n < battle.Edition.SpellCount).Distinct().Order().ToList();

    /// <summary>A muted commander also keeps his monster from casting.</summary>
    public static bool CanPay(Battle battle, Member caster, int spell) =>
        !caster.Unit[0].Has(MemberState.Mute) && battle.Tables.Spell(spell).Mp <= Mp(caster);

    // --- what the computer chooses

    const int MostDefiance = 69;

    /// <summary>
    /// 0x060294C8: the spell and place with the greatest sum of effects; the first one if several are equal. Spells that change
    /// a state are only tried on somebody who will probably not withstand.
    /// </summary>
    public static Casting? Choose(Battle battle, Unit u)
    {
        var search = new SpellSearch(battle, u);
        for (int spell = 0; spell <= battle.Edition.SpellCount; spell++)
            if (spell != Teleport && (u.Spells >> spell & 1) != 0 && u.Mp >= battle.Tables.Spell(spell).Mp)
                search.Try(spell);
        return search.Best;
    }

    sealed class SpellSearch(Battle battle, Unit u)
    {
        int _best;
        public Casting? Best { get; private set; }
        readonly Member _caster = u[0];
        bool IgnoresPeaceful => (u.AiBits & Ai.IgnoresNonAttackers) != 0;
        static bool IsPeaceful(Unit v) => (v.AiBits & Ai.NoAttack) != 0;

        public void Try(int spell)
        {
            var row = battle.Tables.Spell(spell);
            int range = row.Range == 0 ? 0 : battle.Tables.WithItems(u, RangeItems, row.Range);
            if (HasRadius(row.Area))
                TryArea(spell, row.For, range);
            else
                TryUnits(spell, row.Area, row.For, range);
        }

        void Offer(int spell, int sum, int defiance, Cell at)
        {
            if (defiance > MostDefiance || sum == 0 || Best != null && (sum & 255) <= _best)
                return;
            (Best, _best) = (new Casting(spell, at), sum & 255);
        }

        void TryArea(int spell, int meantFor, int range)
        {
            var here = Combat.Of(_caster);
            int radius = Radius(battle, spell, _caster);
            var cells = new List<Cell>();
            for (int y = 1; y < battle.Ground.Height - 1; y++)
                for (int x = 1; x < battle.Ground.Width - 1; x++)
                    if (new Cell(x, y).Distance(here) <= range)
                        cells.Add(new Cell(x, y));
            var targets = battle.Units.Where(v => v.OnMap && v.AlliedWith(u) == (meantFor != 1)
                    && !(IgnoresPeaceful && IsPeaceful(v) && !v.AlliedWith(u)))
                .SelectMany(v => v.All).Where(m => m.Alive).ToList();
            battle.Cells.Follow();
            var occupied = cells.Where(c => battle.Cells.Found(c) != null && battle.Cells.Stops(c, u.Side) == (meantFor != 0));
            foreach (var c in occupied.Concat(cells).ToList())
            {
                int sum = 0, defiance = 0;
                foreach (var m in targets)
                    if (Combat.Of(m).Distance(c) <= radius)
                        Score(spell, m, ref sum, ref defiance);
                Offer(spell, sum, defiance, c);
            }
        }

        /// <summary>
        /// Original: the first enemy within range who does not attack ends the search for this spell, whoever comes after him.
        /// </summary>
        void TryUnits(int spell, int kind, int meantFor, int range)
        {
            foreach (var v in battle.Units)
            {
                if (!v.OnMap || Combat.Of(v[0]).Distance(Combat.Of(_caster)) > range)
                    continue;
                if (meantFor == 1 && IsPeaceful(v))
                    break;
                bool friend = v.AlliedWith(u);
                if (friend != kind is OwnCommander or OwnUnit || !friend && IgnoresPeaceful && IsPeaceful(v))
                    continue;
                int sum = 0, defiance = 0;
                if (kind is OwnCommander or EnemyCommander or 0x84)
                    Score(spell, v[0], ref sum, ref defiance);
                else
                    foreach (var m in v.All)
                        if (m.Alive && !(m.Has(MemberState.Acted) && spell is Protection1 or Protection2 or Attack1 or Resist or Quick or Decline))
                            Score(spell, m, ref sum, ref defiance);
                int far = spell is >= Protection1 and <= Attack2 ? 5 : spell == Resist ? 8 : 0;
                if (far == 0 || !EnemyWithin(v, far))
                    Offer(spell, sum, defiance, Combat.Of(v[0]));
            }
        }

        /// <summary>0x06028284: strengthening spells are only cast while no enemy commander is near.</summary>
        bool EnemyWithin(Unit v, int distance) => Ai.Leader(battle, v) == null && battle.Units.Any(w => w.OnMap && !IsPeaceful(w)
            && !w.AlliedWith(v) && Ai.Leader(battle, w) == null && Combat.Of(w[0]).Distance(Combat.Of(v[0])) <= distance);

        void Score(int spell, Member m, ref int sum, ref int defiance)
        {
            if (m.Has(MemberState.Petrified))
                return;
            var v = m.Unit;
            int type = battle.TroopType(m);
            bool Lacks(UnitStatus s) => (v.Status & s) == 0;
            if (DoesDamage(spell))
            {
                if (Ai.Leader(battle, v) == null && !(spell == Earthquake && type == FlyerType))
                    sum += ExpectedDamage(spell, m);
                return;
            }
            switch (spell)
            {
                case TurnUndead:
                    sum += !m.IsCommander && type is UndeadType or GhostType ? m.Hp : 0;
                    break;
                case >= Heal1 and <= ForceHeal2:
                    sum += Math.Min(spell is Heal1 or ForceHeal1 ? 3 : 10, 10 - m.Hp);
                    break;
                case Sleep or Mute or Zone or Charm or Stone:
                    if (CanBeBewitched(spell, m, type))
                    {
                        sum++;
                        defiance = SeenDefiance(m);
                    }
                    break;
                case Protection1 or Protection2:
                    sum += Lacks(UnitStatus.Protection1 | UnitStatus.Protection2) ? 1 : 0;
                    break;
                case Attack1 or Attack2:
                    sum += Lacks(UnitStatus.Attack1 | UnitStatus.Attack2) ? 1 : 0;
                    break;
                case Resist:
                    sum += Lacks(UnitStatus.Resist) ? 1 : 0;
                    break;
                case Quick:
                    sum += Lacks(UnitStatus.Quick) ? 1 : 0;
                    break;
                case Again:
                    sum += m.Has(MemberState.Acted) ? 1 : 0;
                    break;
                case Decline:
                    sum += Lacks(UnitStatus.Decline) ? 1 : 0;
                    break;
            }
        }

        /// <summary>
        /// The original looks for "thunder on water" on the cell where the last spell stopped counting (0x06093DFC), which is
        /// just before the map: the computer never expects the bonus.
        /// </summary>
        int ExpectedDamage(int spell, Member m)
        {
            int resistance = Resistance(battle, m);
            if (resistance >= 100)
                return 0;
            int bonus = spell == Thunder ? 0 : PlaceBonus(battle, spell, m);
            return Math.Min(m.Hp, Math.Max(1, Power(battle, spell, u) * (100 - resistance) / 100 + bonus + DamageItemBonus(battle, _caster, m)));
        }

        bool CanBeBewitched(int spell, Member m, int type) => Ai.Leader(battle, m.Unit) == null && spell switch
        {
            Sleep => type != GhostType && !m.Has(MemberState.Sleep),
            Charm => type != GhostType,
            Stone => true,
            Mute => CanCast(m) && !m.Has(MemberState.Mute),
            _ => (m.Unit.Status & UnitStatus.Zone) == 0,
        };

        /// <summary>
        /// Original bug, put right by <see cref="Fixes.SureStatusSpells"/>: a value below 0 (sure success) turns into one near
        /// 255, so the computer thinks it hopeless.
        /// </summary>
        int SeenDefiance(Member m)
        {
            int d = Defiance(battle, u, m);
            return battle.Fixes[Fixes.SureStatusSpells] ? Math.Max(0, d) : d & 255;
        }
    }

    /// <summary>
    /// 0x06028E58: the healing spell of a wounded commander, or null if he had better rest. Original bug, put right by
    /// <see cref="Fixes.UnlearnedHeals"/>: whether he knows Heal 2 and the Force Heals is looked up in the wrong bits, so he
    /// may use some he never learned and miss others.
    /// </summary>
    public static Casting? ChooseHealing(Battle battle, Unit u)
    {
        const uint anyHeal = 0x1E00;
        if (u[0].Has(MemberState.Mute) || (u.Spells & anyHeal) == 0)
            return null;
        var here = Combat.Of(u[0]);
        Casting? best = null;
        int most = 0;
        for (int spell = Heal1; spell <= ForceHeal2; spell++)
        {
            bool known = spell == Heal1 || battle.Fixes[Fixes.UnlearnedHeals] ? (u.Spells >> spell & 1) != 0 : (u.Spells & spell) != 0;
            if (!known || battle.Tables.Spell(spell).Mp > u.Mp)
                continue;
            int limit = spell is Heal1 or ForceHeal1 ? 3 : 10;
            var places = spell >= ForceHeal1 ? [here] : Movement.Around(here).Prepend(here);
            foreach (var at in places)
            {
                int sum = Reached(battle, spell, u[0], at).Where(m => !m.Has(MemberState.Petrified)).Sum(m => Math.Min(limit, 10 - m.Hp)) & 255;
                if (sum > most)
                    (best, most) = (new Casting(spell, at), sum);
            }
        }
        return most > 3 ? best : null;
    }
}
