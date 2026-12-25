namespace Langrisser.Rules;

/// <summary>
/// What the preparation of a fight (0x06023460, 0x06021670) hands over for one side: 0x0609F1A0 attacker, 0x0609F1E0 defender.
/// </summary>
/// <param name="Troop">Soldiers of a commander (up to ten figures); false = a commander, one figure.</param>
/// <param name="Hit">A blow hits when a random number below <paramref name="Base"/> is not greater than this.</param>
/// <param name="CanStrike">False for a defender who may not strike back (asleep, or out of reach).</param>
/// <param name="Strikes">Blows of the whole side; null = the usual number: HP for troops, HP / 2 + 5 for commanders.</param>
/// <param name="Expected">Hits after which a blow has to pass the test twice; null = the usual strikes x Hit / Base.</param>
/// <param name="Item1">First piece of equipment; 16 and 17 are bows.</param>
/// <param name="UnitId">Who it is; heroes 1 to 21 (also + 200) have figures of their own, but not in Langrisser I.</param>
/// <param name="Petrified">Only in Langrisser I: he is seen as a stone.</param>
public sealed record FightSide(int Class, bool Troop, int Hp, int Hit, int Base, bool CanStrike = true,
    int? Strikes = null, int? Expected = null, int Item1 = 0, int UnitId = 30, bool Petrified = false)
{
    public int StrikesOrUsual => Strikes ?? (!CanStrike ? 0 : Troop ? Hp : Hp / 2 + 5);
    public int ExpectedOrUsual => Expected ??
        (!CanStrike ? 0 : Hit < Base ? Math.Min(StrikesOrUsual * Hit / Base, StrikesOrUsual) : StrikesOrUsual);
    public bool HasBow => !Troop && Item1 is (16 or 17);
}

/// <summary>What a fight ended with.</summary>
/// <param name="Ended">False when the step limit was reached: with the original's bugs some fights never end.</param>
public readonly record struct FightResult(int AttackerLost, int DefenderLost, bool Ended);

/// <summary>One side while the fight runs.</summary>
public sealed class FightParty
{
    internal FightParty(FightSide side, GameTables tables, FightData data)
    {
        Side = side;
        Expected = side.ExpectedOrUsual;
        Flies = !side.Petrified && tables.Class(side.Class, 1) != 0;
        Men = tables.Class(side.Class, 16);
        Figure = data.FigureOf(side.UnitId, side.Petrified ? FightData.StoneClass : side.Class, !side.Troop);
    }

    public FightSide Side { get; }
    public bool Flies { get; }
    /// <summary>How many figures the HP of a troop are dealt out to.</summary>
    public int Men { get; }
    /// <summary>Expected hits not yet used up (+0x22).</summary>
    public int Expected { get; internal set; }
    /// <summary>HP lost so far (+0x24).</summary>
    public int Damage { get; internal set; }
    /// <summary>HP lost as the map takes them off: never more than there were.</summary>
    public int Lost => Math.Min(Side.Hp, Damage);
    /// <summary>Classes 191 to 200.</summary>
    public bool Summoned => Side.Class is >= 191 and <= 200;
    internal Figure Figure { get; }
}
