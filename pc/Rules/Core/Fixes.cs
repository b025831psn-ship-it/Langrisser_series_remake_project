namespace Langrisser.Rules;

/// <summary>
/// Bugs of the original that can be put right one by one. Off = exactly as on the Saturn (the tests compare with that).
/// The numbers are those of the list the user decides on; docs/program says where each one is.
/// </summary>
public sealed class Fixes
{
    readonly HashSet<int> _on = [];

    public bool this[int number]
    {
        get => _on.Contains(number);
        set { if (value) _on.Add(number); else _on.Remove(number); }
    }

    public static readonly Fixes None = new();
    public static Fixes Of(params int[] numbers)
    {
        var f = new Fixes();
        foreach (int n in numbers)
            f[n] = true;
        return f;
    }

    /// <summary>As the user decided: everything is put right except number 8.</summary>
    public static Fixes Decided => Of([.. Enumerable.Range(1, Count).Where(n => n != FriendSpellReward)]);

    public const int SleepingFlyer = 1, LaserAgainstLaser = 2, ImpossibleScenarios = 3, FullBag = 4, SaveErrors = 5,
        SpellDamageItem = 6, NegativeValues = 7, FriendSpellReward = 8, AttackerOnWall = 9, FallenMonstersCount = 10,
        SummonByItem = 11, MpGiftMaximum = 12, LostExperience = 13, MoneyLimit = 14, PlacingSoldiers = 15,
        LootFromLiving = 16, VampireDeathCount = 17, UnlearnedHeals = 18, SureStatusSpells = 19, RangedForecast = 20,
        PartnerNumbers = 21, AttackWithoutWalking = 22, NonAttackerBit = 23, SaveDate = 24, OrbMessage = 25,
        PlacingCursor = 26, AttackButton = 27, VoiceErrors = 28, FightForecast = 29, FallenSpeakers = 30, LostWalkers = 31, CommanderTakesTurn = 32,
        CounterAfterScene = 33, LeaversFight = 34, WrongFaces = 35, Count = 35;
}
