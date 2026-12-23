namespace Langrisser.Rules;

/// <summary>The damage of the four spells scripts can cast (0x060182A8, 0x06018E90).</summary>
static class EventSpells
{
    const int Blast = 1, Thunder = 2, Fireball = 3, Meteor = 4;
    const int SoldierGuard = 29;        // second thing of the commander: 15 more resistance for his troops
    const int DamageItems = 7, ResistanceItems = 8, Water = 6, ThunderTile = 20;

    public static int Damage(Battle battle, int spell, Unit caster, Member target)
    {
        int resistance = Resistance(battle, target);
        if (resistance >= 100)
            return 0;
        int extra = target.IsCommander ? battle.Tables.ItemEffect(target.Unit, DamageItems) : 0;
        int ground = 0;
        int cell = battle.Cells.Index(target);
        // original bug: the second comparison was meant for the terrain "river" (20) but looks at the picture
        if (spell == Thunder && cell < battle.Ground.Tile.Length
            && (battle.Ground.Terrain[cell] == Water || battle.Ground.Tile[cell] == ThunderTile))
            ground = 1;
        int damage = Power(battle, spell, caster) * (100 - resistance) / 100 + ground + extra;
        return Math.Min(target.Hp, Math.Max(1, damage));
    }

    static int Power(Battle battle, int spell, Unit caster) =>
        ((sbyte)caster.Level >> 1) + battle.Tables.Class(caster[0].Class, 3) + spell switch
        {
            Blast => 18,
            Thunder => 1,
            Fireball => 0,
            _ => 6,
        };

    static int Resistance(Battle battle, Member target)
    {
        var u = target.Unit;
        int r = (u.Status & UnitStatus.Resist) != 0 ? 50 : 0;
        r += target.IsCommander ? battle.Tables.ItemEffect(u, ResistanceItems) + u.Resistance
            : battle.Tables.Class(target.Class, 11) + (u.Item2 == SoldierGuard ? 15 : 0);
        if ((u.Status & UnitStatus.Decline) != 0)
            r = Math.Max(0, r - 15);
        return Math.Min(100, r);
    }
}
