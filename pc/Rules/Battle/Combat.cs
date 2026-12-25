namespace Langrisser.Rules;

/// <summary>One side of a fight before it starts, and what is likely to come of it.</summary>
/// <param name="Hit">Power against the other side, less his terrain; a blow lands with Hit / Base.</param>
public readonly record struct Odds(int Strikes, int Hit, int Base, bool CanStrike)
{
    /// <summary>HP the other side is expected to lose.</summary>
    public int Expected => !CanStrike || Base == 0 ? 0 : Hit >= Base ? Strikes : Strikes * Hit / Base;
}

/// <summary>HP that are left on average, and how often in a hundred nothing is left.</summary>
public readonly record struct Foreseen(int Hp, int Falls);
/// <summary>How an attack is likely to end for both.</summary>
public readonly record struct Outlook(Foreseen Attacker, Foreseen Defender);

/// <summary>Who can attack whom, and with what strength (0x06023460, 0x06021670).</summary>
public static class Combat
{
    const int Civilian = 0xBE, Archers = 15, Ballistas = 16, Longbow = 16, Arbalest = 17;

    /// <summary>How far a figure can strike: troops by their type, commanders by their bow.</summary>
    public static int Reach(Battle battle, Member m) => battle.TroopType(m) switch
    {
        _ when m.IsCommander && m.Unit.Item1 == Longbow => 3,
        _ when m.IsCommander && m.Unit.Item1 == Arbalest => 6,
        Archers => 3,
        Ballistas => 6,
        _ => 1,
    };

    /// <summary>Command range as the cells nearer than this; 0 in a Zone or without any range.</summary>
    public static int CommandRange(Battle battle, Unit u)
    {
        int range = battle.Tables.WithItems(u, 3, u.CommandRange != 0 ? u.CommandRange + 1 : 0);
        return (u.Status & UnitStatus.Zone) != 0 ? 0 : range;
    }

    /// <summary>What a commander adds to A and D of the troops within his range, spells included.</summary>
    public static (int A, int D) Bonus(Battle battle, Unit u)
    {
        var (attack, defence) = SpellBonus(u);
        return (AsByte(battle, battle.Tables.WithItems(u, 4, u.ABonus) + attack),
            AsByte(battle, battle.Tables.WithItems(u, 5, u.DBonus) + defence));
    }

    static (int Attack, int Defence) SpellBonus(Unit u) => (
        (u.Status & UnitStatus.Attack2) != 0 ? 5 : (u.Status & UnitStatus.Attack1) != 0 ? 3 : 0,
        (u.Status & UnitStatus.Protection2) != 0 ? 5 : (u.Status & UnitStatus.Protection1) != 0 ? 3 : 0);

    /// <summary>Original bug, put right by <see cref="Fixes.NegativeValues"/>: a value below 0 becomes one near 255.</summary>
    internal static int AsByte(Battle battle, int value) =>
        battle.Fixes[Fixes.NegativeValues] ? Math.Max(0, value) : value & 255;

    /// <summary>AT, DF, A and D of a figure on a cell.</summary>
    public static (int At, int Df, int A, int D) Values(Battle battle, Member m, Cell stands)
    {
        var (t, u) = (battle.Tables, m.Unit);
        if (m.IsCommander)
        {
            var (attack, defence) = SpellBonus(u);
            return (AsByte(battle, t.WithItems(u, 0, u.At) + attack), AsByte(battle, t.WithItems(u, 1, u.Df) + defence), 0, 0);
        }
        bool led = stands.Distance(new Cell(u[0].X, u[0].Y)) < CommandRange(battle, u);
        var (a, d) = led ? Bonus(battle, u) : (0, 0);
        return (t.ClassAt(m.Class), t.ClassDf(m.Class), a, d);
    }

    /// <summary>
    /// AT and DF of a commander as the windows on the map show them (0x0601DED0, 0x06038D04). In a fight what spells add
    /// comes on top of the 99 of the equipment, here it is below it.
    /// </summary>
    public static (int At, int Df) Shown(Battle battle, Unit u)
    {
        var (attack, defence) = SpellBonus(u);
        return (AsByte(battle, battle.Tables.WithItems(u, 0, u.At + attack)), AsByte(battle, battle.Tables.WithItems(u, 1, u.Df + defence)));
    }

    /// <summary>What `own` standing on a cell does to `other` on another cell, if he may strike.</summary>
    public static Odds OddsOf(Battle battle, Member own, Cell stands, Member other, Cell otherStands, bool canStrike)
    {
        var t = battle.Tables;
        int type = battle.TroopType(own), otherType = battle.TroopType(other);
        var (me, he) = (Values(battle, own, stands), Values(battle, other, otherStands));
        int attack = me.At + me.A + (me.At + me.A) * t.Affinity(type, otherType).At / 100;
        int defence = he.Df + he.D + (he.Df + he.D) * t.Affinity(otherType, type).Df / 100;
        int cover = t.TerrainDefence(otherType, battle.Ground.TerrainAt(otherStands));
        return new Odds(own.IsCommander ? own.Hp / 2 + 5 : own.Hp, Math.Max(1, attack - defence) * (100 - cover) / 10,
            100 - 2 * (own.Unit.Level - other.Unit.Level), canStrike);
    }

    /// <summary>Whether the attacked figure can answer from this distance.</summary>
    public static bool CanAnswer(Battle battle, Member attacked, int distance) =>
        attacked.Class != Civilian && !attacked.Has(MemberState.Sleep | MemberState.Petrified) && (distance == 1 || distance <= Reach(battle, attacked));

    /// <summary>
    /// The same as the computer sees it when it looks for a target. Original bug, put right by
    /// <see cref="Fixes.RangedForecast"/>: it forgets that archers and ballistas answer from afar (0x06021670).
    /// </summary>
    internal static bool CanAnswerAsForecast(Battle battle, Member attacked, int distance) =>
        CanAnswer(battle, attacked, distance)
        && (distance == 1 || battle.Fixes[Fixes.RangedForecast] || attacked.IsCommander && attacked.Unit.Item1 is Longbow or Arbalest);

    public static (Odds Attacker, Odds Defender) Forecast(Battle battle, Member attacker, Cell from, Member defender)
    {
        var at = Of(defender);
        return (OddsOf(battle, attacker, from, defender, at, true),
            OddsOf(battle, defender, at, attacker, from, CanAnswer(battle, defender, from.Distance(at))));
    }

    /// <summary>The fight itself, ready to be played or stepped through. It does not change the units; see <see cref="Finish"/>.</summary>
    /// <param name="meantFrom">
    /// The cell the computer wanted to strike from. Whether the other can answer goes by it, even if the attacker is elsewhere.
    /// </param>
    /// <param name="meantAt">In the same way, a cell that a scene of an event left as that of the attacked.</param>
    public static Fight Begin(Battle battle, Member attacker, Member defender, bool animation, Cell? meantFrom = null, Rng? dice = null, Cell? meantAt = null)
    {
        var (from, to) = (Of(attacker), Of(defender));
        var a = OddsOf(battle, attacker, from, defender, to, true);
        var d = OddsOf(battle, defender, to, attacker, from, CanAnswer(battle, defender, (meantFrom ?? from).Distance(meantAt ?? to)));
        return new Fight(battle.Tables, Side(attacker, a), Side(defender, d), from.Distance(to),
            (battle.Ground.TerrainAt(from), battle.Ground.TerrainAt(to)), dice ?? battle.Rng, animation, battle.Fixes);
    }

    /// <summary>
    /// Not in the original: how an attack is likely to end. The fight is played many times with dice of its own, so looking
    /// changes nothing of what will happen.
    /// </summary>
    public static Outlook Foresee(Battle battle, Member attacker, Member defender, bool animation)
    {
        const int games = 60;
        var dice = new Rng(1);
        var (own, other) = (new List<int>(games), new List<int>(games));
        for (int i = 0; i < games; i++)
        {
            var result = Begin(battle, attacker, defender, animation, dice: dice).Play();
            own.Add(Math.Max(0, attacker.Hp - result.AttackerLost));
            other.Add(Math.Max(0, defender.Hp - result.DefenderLost));
        }
        return new(Of(own), Of(other));

        // whoever may survive is not shown with nothing left
        static Foreseen Of(List<int> left) =>
            new(Math.Max((int)Math.Round(left.Average()), left.Any(hp => hp > 0) ? 1 : 0), left.Count(hp => hp == 0) * 100 / left.Count);
    }

    /// <summary>
    /// Not in the original: every cell that these units could strike in their next phase if they walk as far as they can.
    /// Spells do not count.
    /// </summary>
    public static HashSet<Cell> Threatened(Battle battle, IEnumerable<Unit> by)
    {
        HashSet<Cell> struck = [];
        foreach (var m in by.Where(u => u.OnMap).SelectMany(u => u.All).Where(m => m.Alive && !m.Has(MemberState.Sleep | MemberState.Petrified) && m.Class != Civilian))
        {
            int reach = Reach(battle, m);
            foreach (var c in Movement.Range(battle, m).Cells.Append(Of(m)))
                for (int y = -reach; y <= reach; y++)
                    for (int x = Math.Abs(y) - reach; x <= reach - Math.Abs(y); x++)
                        if (new Cell(c.X + x, c.Y + y) is var cell && Movement.Playable(battle, cell))
                            struck.Add(cell);
        }
        return struck;
    }

    static FightSide Side(Member m, Odds o) => new(m.Class, !m.IsCommander, m.Hp, o.Hit, o.Base, o.CanStrike,
        o.CanStrike ? o.Strikes : 0, o.Expected, m.IsCommander ? m.Unit.Item1 : 0, m.Unit.Id, m.Has(MemberState.Petrified));

    /// <summary>Writes the HP after a fight into the units; experience and all else follow in <see cref="Aftermath"/>.</summary>
    public static void Finish(Member attacker, Member defender, FightResult result)
    {
        attacker.Hp = Math.Max(0, attacker.Hp - result.AttackerLost);
        defender.Hp = Math.Max(0, defender.Hp - result.DefenderLost);
    }

    /// <summary>
    /// Whom a figure of the player may attack from a cell (0x0601A170). A led unit (AI bit 0x08, with a living partner)
    /// cannot be attacked by anybody.
    /// </summary>
    public static IEnumerable<Member> Targets(Battle battle, Member attacker, Cell from)
    {
        int reach = Reach(battle, attacker);
        foreach (var u in battle.Units)
            if (u.OnMap && !u.AlliedWith(attacker.Unit) && Ai.Leader(battle, u) is null)
                foreach (var m in u.All)
                    if (m.Alive && !m.Has(MemberState.Petrified) && Of(m).Distance(from) <= reach)
                        yield return m;
    }

    internal static Cell Of(Member m) => new(m.X, m.Y);
}
