namespace Langrisser.Rules;

/// <summary>One of those of whom the epilogue tells (0x0607546C).</summary>
/// <param name="Number">Place in the list, also that of his script.</param>
/// <param name="Terrains">Ground to the left and to the right of the picture he stands before.</param>
public readonly record struct EpilogueRole(int Number, int UnitId, int Face, (int Left, int Right) Terrains);

/// <summary>0x06043BC8: what became of everybody, by the ending, by deeds and by some flags of the story.</summary>
public static class Epilogue
{
    /// <summary>Those of Langrisser II; the first game has only number 80.</summary>
    public const int FirstEnding = 80, LastEnding = 94;

    const int Lists = 0x060752F0, Roles = 0x0607546C, RoleSize = 9, PoseSteps = 0x06075510, End = 0xFF, Scripts = 0x10;
    /// <summary>The scripts know five flags of the story by a bit of their own.</summary>
    static readonly (int Flag, int Bit)[] KnownFlags = [(97, 1), (80, 2), (62, 4), (68, 8), (118, 0x20)];

    public static IEnumerable<EpilogueRole> RolesOf(GameTables t, int ending)
    {
        for (int at = t.Pointer(t.At(Lists) + 4 * ending); t.U8(at) != End; at++)
        {
            int number = t.U8(at), role = t.At(Roles) + RoleSize * number;
            yield return new(number, t.U8(role), t.U8(role + 1), (t.U8(role + 7), t.U8(role + 8)));
        }
    }

    /// <summary>So many steps he shows his way of fighting (0x06043920); nobody is there to be hit.</summary>
    public static int StepsOf(GameTables t, Fight fight) => t.U8(t.At(PoseSteps) + fight.Soldiers[Fight.FirstOfDefender].Kind) + 1;

    public static Fight FightOf(GameTables t, SaveData save, EpilogueRole role)
    {
        const int strikes = 10, elwin = 1;                  // only Elwin's sword changes a figure
        var hero = save.Hero(role.UnitId);
        var side = new FightSide(hero.Class, Troop: false, Hp: 1, Hit: 0, Base: 1, Strikes: strikes, Expected: 0,
            Item1: role.UnitId == elwin ? hero.Item1 : 0, UnitId: role.UnitId);
        return new Fight(t, side with { Hp = 0, Strikes = 0 }, side, distance: 1, (role.Terrains.Left, role.Terrains.Right), new Rng(1));
    }

    /// <summary>0x06043524: the lines told of him, counted from 1.</summary>
    public static IEnumerable<int> Lines(GameTables t, SaveData save, int ending, EpilogueRole role)
    {
        var hero = save.Hero(role.UnitId);
        const int naam = 2, neverFell = 0x10;
        int flags = !t.IsFirst ? KnownFlags.Where(f => save.Story[f.Flag]).Sum(f => f.Bit) : save.Hero(naam).Defeats == 0 ? neverFell : 0;
        int U16(int at) => t.Fight[at] | t.Fight[at + 1] << 8;
        int pc = U16(U16(Scripts) + 2 * (t.Edition.EpilogueScripts + role.Number));
        while (true)
        {
            int command = t.Fight[pc], first = command == End ? 0 : t.Fight[pc + 1];        // the end may be the last byte of the file
            switch (command)
            {
                case 0xF5: yield return first; pc += 2; break;
                case 0xF6: pc = U16(pc + 1); break;
                case 0xF7 or 0xF8:                          // a list of endings
                    int end = Array.IndexOf(t.Fight, (byte)End, pc + 1);
                    bool listed = t.Fight.AsSpan(pc + 1, end - pc - 1).Contains((byte)ending);
                    if (command == 0xF8)
                        yield return t.Fight[end + (listed ? 1 : 2)];
                    pc = command == 0xF7 && !listed ? U16(end + 1) : end + 3;
                    break;
                case >= 0xF9 and <= 0xFE:                   // by kills, defeats or a flag: one of two lines, or somewhere else
                    bool holds = command switch
                    {
                        0xF9 or 0xFA => hero.Kills >= first,
                        0xFB or 0xFC => hero.Defeats == first,
                        _ => (flags & first) != 0,
                    };
                    bool line = command % 2 == 1;
                    if (line)
                        yield return t.Fight[pc + (holds ? 2 : 3)];
                    pc = line || holds ? pc + 4 : U16(pc + 2);
                    break;
                default: yield break;
            }
        }
    }
}
