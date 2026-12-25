using System.Buffers.Binary;

namespace Langrisser.Rules;

/// <summary>
/// The 44 byte record that says who takes part in a scenario and how (docs/FORMATS.md, "유닛 배치 레코드").
/// Heroes (numbers below 20) take only their side, place, orders and troops from here, the rest from their own record.
/// </summary>
public sealed class UnitRecord(byte[] bytes)
{
    public const int Size = 44;
    public byte[] Bytes => bytes;

    public uint Spells => BinaryPrimitives.ReadUInt32BigEndian(bytes);
    public UnitStatus Status => (UnitStatus)(bytes[4] << 8 | bytes[5]);
    public int Item1 => bytes[6];
    public int Item2 => bytes[7];
    public int SpellChance => bytes[8];
    public int Order => bytes[9];
    public int AiBits => bytes[10];
    public int Side => bytes[11];
    /// <summary>Target, goal x and y, partner and distance: the same five bytes as in the unit from +78 on.</summary>
    public ReadOnlySpan<byte> AiValues => bytes.AsSpan(12, 5);
    public int Level => bytes[17];
    public int Exp => bytes[18];
    public int Mp => bytes[19];
    public int MaxMp => bytes[20];
    public int At => bytes[21];
    public int Df => bytes[22];
    public int X => bytes[23];
    public int Y => bytes[24];
    /// <summary>x = 255: the unit has no cell and comes only if a script brings it.</summary>
    public bool HasCell => X != 255;
    public int Id => bytes[25];
    public int Class => bytes[26] << 8 | bytes[27];
    public int Face => bytes[28];
    public int TroopClass(int k) => bytes[28 + 2 * k] << 8 | bytes[29 + 2 * k];
}

/// <summary>Makes the twenty units of a scenario (0x0601C8D8).</summary>
public static class UnitLoader
{
    /// <summary>Item 12, the Orb, doubles the MP up to 99.</summary>
    public const int Orb = 12;
    const int SoldierSlots = 6;

    public static Unit[] Load(GameTables tables, SaveData save, ScenarioFile scenario)
    {
        var units = new Unit[Battle.UnitCount];
        for (int i = 0; i < units.Length; i++)
            units[i] = new Unit { Slot = i };
        if (tables.IsFirst)
            foreach (var m in units.SelectMany(u => u.All))
                m.X = 255;
        int n = 0;
        foreach (int id in scenario.Party.Take(units.Length))
        {
            FillPlayer(tables, units[n], save, id);
            if (scenario.CellsAreFixed && n < scenario.StartCells.Count)
                (units[n][0].X, units[n][0].Y) = (scenario.StartCells[n].X, scenario.StartCells[n].Y);
            n++;
        }
        foreach (var r in scenario.Placed.Take(units.Length - n))
        {
            var u = units[n++];
            Fill(tables, u, r, save);
            if (!r.HasCell)
            {
                u[0].State = MemberState.Fallen;
                (u[0].X, u[0].Y) = (r.X, tables.IsHero(r.Id) ? r.Y : 255);
            }
        }
        return units;
    }

    /// <summary>0x0601B64C: a unit of the player's, without troops.</summary>
    static void FillPlayer(GameTables tables, Unit u, SaveData save, int id)
    {
        var h = save.Hero(id);
        (u.Id, u.Side, u.Order, u.Status) = (id, 1, h.Order, h.Status);
        (u.Face, u.SmallFace, u.Facing) = (h.Face, h.SmallFace, Facing.Left);
        TakeHeroValues(tables, u, h, id);
    }

    /// <summary>
    /// Fills a unit from its record (0x0601BAC0) or, for a hero, from the hero's own (0x0601B884). What the original leaves
    /// alone stays as it was: states and HP of the members, the kills, the side before a charm.
    /// </summary>
    public static void Fill(GameTables tables, Unit u, UnitRecord r, SaveData save)
    {
        bool hero = tables.IsHero(r.Id);
        (u.Id, u.Side, u.SpellChance, u.Order, u.AiBits) = (r.Id, r.Side, r.SpellChance, r.Order, r.AiBits);
        r.AiValues.CopyTo(u.Bytes.AsSpan(78));
        (u.Face, u.SmallFace, u.Status) = (0, r.Face, r.Status);
        if (r.HasCell || hero)
            (u[0].X, u[0].Y) = (r.X, r.Y);
        if (hero)
        {
            u.Status |= save.Hero(r.Id).Status;
            TakeHeroValues(tables, u, save.Hero(r.Id), r.Id);
        }
        else
        {
            u[0].Class = r.Class;
            (u.Level, u.Exp, u.At, u.Df, u.Spells) = (r.Level, r.Exp, r.At, r.Df, r.Spells);
            (u.Item1, u.Item2, u.Mp, u.MaxMp) = (r.Item1, r.Item2, r.Mp, r.MaxMp);
            if (r.Item1 == Orb)
                u.Mp = u.MaxMp = DoubledMp(r.MaxMp);
            TakeClassValues(tables, u, r.Class);
        }
        for (int k = 1; k <= SoldierSlots; k++)
            u[k].Class = r.TroopClass(k);
        u.Facing = (u.Side & 1) != 0 ? Facing.Left : Facing.Right;
        u.Bytes[101] = 0;
    }

    static void TakeHeroValues(GameTables tables, Unit u, HeroRecord h, int id)
    {
        u[0].Class = h.Class;
        (u.Level, u.Exp, u.At, u.Df, u.Spells) = (h.Level, h.Exp, h.At, h.Df, h.Spells);
        (u.Item1, u.Item2) = (h.Item1, h.Item2);
        u.Mp = u.MaxMp = h.Item1 == Orb ? DoubledMp(h.MaxMp) : h.MaxMp;
        TakeClassValues(tables, u, h.Class);
        AddHeroBonus(tables, u, h, id);
        u.Move += h.ExtraMove;
    }

    internal static int DoubledMp(int mp) => Math.Min(99, 2 * (sbyte)mp);

    /// <summary>Movement, command range, A, D and resistance come from the class alone.</summary>
    internal static void TakeClassValues(GameTables tables, Unit u, int cls)
    {
        u.Move = tables.Class(cls, 6);
        u.CommandRange = tables.Class(cls, 7);
        u.ABonus = tables.Class(cls, 8);
        u.DBonus = tables.Class(cls, 9);
        u.Resistance = tables.Class(cls, 11);
    }

    internal static void AddHeroBonus(GameTables tables, Unit u, HeroRecord h, int id)
    {
        var (a, d, move) = tables.HeroBonus(id);
        u.ABonus += h.ExtraA + a;
        u.DBonus += h.ExtraD + d;
        u.Move += move;
    }
}
