namespace Langrisser.Rules;

/// <summary>The start of a side's phase and resting.</summary>
public static class Turns
{
    const int HealedPerTurn = 3, FullHp = 10, MpPerRest = 2;
    /// <summary>Everything that lasts one turn is cleared; Zone, marks and flags stay (0xE1F8).</summary>
    const UnitStatus Lasting = (UnitStatus)0xE1F8;

    /// <summary>0x06022C24: soldiers beside their commander recover and spells wear off. `sides`: 3 or 12.</summary>
    public static List<Member> Start(Battle battle, int sides)
    {
        var healed = new List<Member>();
        battle.Cells.Follow();
        foreach (var u in battle.Units)
        {
            if (!u.OnMap || (u.HomeSide & sides) == 0)
                continue;
            foreach (var cell in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                if (battle.Cells.Found(new Cell(u[0].X + cell.Item1, u[0].Y + cell.Item2)) is { } m && m.Unit == u && m.Hp != FullHp)
                {
                    Heal(m);
                    healed.Add(m);
                }
            WearOff(battle, u);
        }
        battle.Cells.Renew();
        return healed;
    }

    static void Heal(Member m) => m.Hp = Math.Min(FullHp, m.Hp + HealedPerTurn);

    static void WearOff(Battle battle, Unit u)
    {
        int chance = Math.Min(100, battle.Tables.WithItems(u, 8, 0) + ((u.Status & UnitStatus.Resist) != 0 ? 50 : 0) + u.Resistance);
        bool Ends(int resistance) => battle.Rng.Next(100) <= resistance;
        bool forGood = (u.Status & UnitStatus.Vampire) != 0 || u[0].Has(MemberState.Charmed);
        if (u.CharmedFrom != 0 && !forGood && Ends(chance))
            (u.Side, u.CharmedFrom) = (u.CharmedFrom, 0);
        if ((u.Status & UnitStatus.Zone) != 0 && Ends(chance))
            u.Status &= ~UnitStatus.Zone;
        u.Status &= Lasting;
        foreach (var m in u.All)
        {
            if (!m.Exists)
                continue;
            int resistance = chance + (m.IsCommander ? 0 : battle.Tables.Class(m.Class, 11));
            foreach (var state in new[] { MemberState.Sleep, MemberState.Mute })
                if (m.Has(state) && Ends(resistance))
                    m.Set(state, false);
        }
    }

    /// <summary>0x060229BC: 3 HP and 2 MP; the commander's action is used up.</summary>
    public static void Rest(Unit u)
    {
        Heal(u[0]);
        u.Mp = Math.Min(u.Mp + MpPerRest, u.MaxMp);
        u[0].Set(MemberState.Acted);
    }

    /// <summary>When a side is done all units of all sides are ready again.</summary>
    public static void MakeReady(Battle battle)
    {
        foreach (var m in battle.Units.SelectMany(u => u.All))
            if (!m.Has(MemberState.Petrified))
                m.Set(MemberState.Acted, false);
    }
}
