namespace Langrisser.Rules;

/// <summary>
/// <see cref="Fixes.ImpossibleScenarios"/>: three scenarios could become impossible to win. Each repair changes one place of
/// the script in memory, in the scripts' own language; scripts that look different are left alone. The causes were found
/// with the Python model by defeating the enemies in many orders (docs/FORMATS.md, "클리어할 수 없게 되는 원작의 버그").
/// </summary>
static class ScriptRepairs
{
    public static EventScript Apply(int scenario, EventScript script) => scenario switch
    {
        7 => LeonFellFirst(script),
        30 => EgbertFellBeforeBernhardtCame(script),
        88 => LastToLeaveIsSoniaOrLouga(script),
        _ => script,
    };

    /// <summary>
    /// <see cref="Fixes.WrongFaces"/>: three lines show the portrait of somebody else. 11: Liana with Jessica's, 20: Leon with
    /// Bernhardt's (scenarios 24 and 36 have the same line with the right one), 21: Sonia with Elwin's.
    /// </summary>
    public static EventScript RightFaces(int scenario, EventScript script) => scenario switch
    {
        11 => Replace(script, 0xAC6, [Say, 2, 9, 0x19, 1, 0x81], [Say, 2, 9, 5, 1, 0x81]),
        20 => Replace(script, 0x501, [Say, 0xD5, 0x16, 0x29, 1, 0x50], [Say, 0xD5, 0x16, 0x30, 1, 0x50]),
        21 => Replace(script, 0x2C9, [Say, 0xD4, 1, 1, 1, 0x68], [Say, 0xD4, 1, 0xF4, 1, 0x68]),
        _ => script,
    };

    /// <summary>
    /// <see cref="Fixes.UnderTheSpell"/>, Langrisser I, 17: chance (flag 00) chooses Naam or Chris for the enemy's spell; if the
    /// chosen one is not on the map it hits the other. The script that ends the spell looked at flag 00 again and so found
    /// nobody. Flag 02 tells who it really was: Naam.
    /// </summary>
    public static EventScript UnderTheSpell(int scenario, EventScript script)
    {
        const int spellEnds = 0x42D, chris = 0x466, chosen = 0, isNaam = 2;
        return scenario != 17 ? script
            : Replace(script, spellEnds, [IfFlagOff, chosen, Low(chris), High(chris)], [IfFlagOff, isNaam, Low(chris), High(chris)], edition: Edition.First);
    }

    const byte Say = 0x02, End = 0xFF, IfOnMap = 0x05, IfFlagOff = 0x06, IfStoryOn = 0x0A, StoryFlag = 0x0B, Music = 0x0C, Jump = 0x16, Call = 0x17,
        IfNotOnMap = 0x04;

    static byte Low(int address) => (byte)address;
    static byte High(int address) => (byte)(address >> 8);

    /// <summary>
    /// 7: when all enemies are defeated the script goes on only if Leon (D5), who came to help, is on the map; otherwise it
    /// simply ends without a victory. Now it goes on where the talk with him ends in his farewell (0x93F): he, Laird and
    /// Louga leave, and the scene that follows leads to scenario 8.
    /// </summary>
    static EventScript LeonFellFirst(EventScript script)
    {
        const int question = 0x707, giveUp = 0x768, afterFarewell = 0x93F;
        return Replace(script, question, [IfNotOnMap, 0xD5, Low(giveUp), High(giveUp)],
            [IfNotOnMap, 0xD5, Low(afterFarewell), High(afterFarewell)]);
    }

    /// <summary>
    /// 30: Bernhardt comes (0x6BB) when Egbert acts or falls, but only once the player has entered the area of flag 08. If
    /// Egbert has already fallen (flag 20) nobody calls Bernhardt any more. Now the script of the area does it at its end.
    /// </summary>
    static EventScript EgbertFellBeforeBernhardtCame(EventScript script)
    {
        const int lastCommand = 0x51F, bernhardtComes = 0x6BB, egbertFell = 0x20;
        byte[] music = [Music, 1, 1];
        int added = script.Length, end = added + 10;
        return Replace(script, lastCommand, music, [Jump, Low(added), High(added)],
            [.. music, IfFlagOff, egbertFell, Low(end), High(end), Call, Low(bernhardtComes), High(bernhardtComes), End]);
    }

    /// <summary>
    /// 88: without a talk with Sonia victory is looked for only when the last of the nine commanders falls (flags 1E and 1F
    /// for the two groups), and then Sonia (D4) and Louga (D3) must be gone. If one of these two was the last to leave,
    /// nothing asked again. Now the scripts of their defeat ask the same question at their end.
    /// </summary>
    static EventScript LastToLeaveIsSoniaOrLouga(EventScript script)
    {
        const int soniaLeft = 0x47D, lougaLeft = 0x4BF, lougaTalked = 0x74, theyWereDefeated = 0x73;
        byte[] remember = [StoryFlag, 0, theyWereDefeated];

        int first = script.Length;
        byte[] afterSonia = [.. remember, .. WinIfAllAreGone(first + remember.Length)];
        script = Replace(script, soniaLeft, remember, [Jump, Low(first), High(first)], afterSonia);

        const int oldEnd = lougaLeft + 4 + 3;
        int second = script.Length, ask = second + 4 + remember.Length;
        byte[] afterLouga = [IfStoryOn, lougaTalked, Low(ask), High(ask), .. remember, .. WinIfAllAreGone(ask)];
        return Replace(script, lougaLeft, [IfStoryOn, lougaTalked, Low(oldEnd), High(oldEnd)], [Jump, Low(second), High(second), End], afterLouga);
    }

    static byte[] WinIfAllAreGone(int at)
    {
        const int victory = 0x529, sonia = 0xD4, louga = 0xD3, firstGroupFell = 0x1E, secondGroupFell = 0x1F;
        int end = at + 4 * 4 + 3;
        var (l, h) = (Low(end), High(end));
        return [IfOnMap, sonia, l, h, IfOnMap, louga, l, h, IfFlagOff, firstGroupFell, l, h, IfFlagOff, secondGroupFell, l, h,
            Call, Low(victory), High(victory), End];
    }

    /// <summary>Puts other commands in the place of `expected` and more behind the end of the section.</summary>
    static EventScript Replace(EventScript script, int at, byte[] expected, byte[] by, byte[]? added = null, Edition? edition = null)
    {
        for (int i = 0; i < expected.Length; i++)
            if (script[at + i] != expected[i])
                return script;
        byte[] bytes = [.. script.ToArray(), .. added ?? []];
        by.CopyTo(bytes, at);
        return new(bytes, edition);
    }
}
