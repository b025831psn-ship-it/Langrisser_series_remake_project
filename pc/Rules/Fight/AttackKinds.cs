namespace Langrisser.Rules;

/// <summary>What the 76 kinds of attack (rows of 0x06074288) have in common, by the way they fight.</summary>
public enum AttackStyle
{
    /// <summary>Kinds 0 and 65: does nothing. 65 is the rider on a mount, who is only a picture.</summary>
    None,
    /// <summary>Runs after one enemy and pushes against him before they exchange blows.</summary>
    Infantry,
    /// <summary>Gallops to the far end of the stage and back.</summary>
    Cavalry,
    /// <summary>Flies out and back and stays on an enemy until he falls.</summary>
    Flyer,
    /// <summary>The same with after-images: figures 1 to 9 only repeat what figure 0 did.</summary>
    GhostFlyer, GhostCharge,
    /// <summary>Like infantry, but not to be seen on the way.</summary>
    Vanish,
    Arrow, Bolt, HomingBolt, Fireball,
    /// <summary>Kinds 45 and 46 fly across the whole stage, kind 70 falls on the enemy from near by.</summary>
    Swarm, Volley,
    Wave, Laser, SkyBlast, Lightning, Column, Beam, Flash,
    /// <summary>Kinds 74 and 75, only used to show a spell cast on the map; no blows.</summary>
    MapSpell,
}

/// <summary>How a figure disappears when it falls (state 5). Picture only.</summary>
public enum FallStyle { ThrownBack, Explodes, Crumbles, FourPieces, Blinks, Rider }

public static class AttackKinds
{
    public static AttackStyle StyleOf(int kind) => kind switch
    {
        0 or 65 => AttackStyle.None,
        >= 2 and <= 6 => AttackStyle.Infantry,
        1 or 7 or 53 => AttackStyle.Cavalry,
        8 or 9 or 51 or 58 => AttackStyle.Flyer,
        66 or 67 => AttackStyle.GhostFlyer,
        11 or 12 or 60 => AttackStyle.GhostCharge,
        10 => AttackStyle.Vanish,
        >= 13 and <= 29 or 61 => AttackStyle.Arrow,
        >= 30 and <= 37 or 52 or 56 or 64 or 68 or 71 or 72 => AttackStyle.Bolt,
        50 or 62 or 69 => AttackStyle.HomingBolt,
        49 => AttackStyle.Fireball,
        45 or 46 => AttackStyle.Swarm,
        70 => AttackStyle.Volley,
        38 or 73 => AttackStyle.Wave,
        39 or 55 or 63 => AttackStyle.Laser,
        40 => AttackStyle.SkyBlast,
        41 or 59 => AttackStyle.Lightning,
        42 or 57 => AttackStyle.Column,
        43 or 44 or 54 => AttackStyle.Beam,
        47 or 48 => AttackStyle.Flash,
        _ => AttackStyle.MapSpell,
    };

    /// <summary>0x06074840: only these strike in body contact. Kind 60 is missing there and can never hurt anybody.</summary>
    public static bool StrikesInContact(int kind) => kind is >= 0 and <= 12 or 51 or 53 or 58 or 66 or 67;

    /// <summary>Waits 8 steps per number for its turn and stays in its place.</summary>
    public static bool IsShooter(AttackStyle style) => style is AttackStyle.Arrow or AttackStyle.Bolt or AttackStyle.HomingBolt
        or AttackStyle.Swarm or AttackStyle.Volley;

    /// <summary>Pixels a step on the way home; 0 = stays where it is.</summary>
    internal static int ReturnSpeed(AttackStyle style) => style switch
    {
        AttackStyle.Infantry or AttackStyle.Wave or AttackStyle.Laser or AttackStyle.SkyBlast or AttackStyle.Lightning
            or AttackStyle.Column => 2,
        AttackStyle.Cavalry or AttackStyle.GhostCharge => 3,
        AttackStyle.Flyer or AttackStyle.GhostFlyer or AttackStyle.Beam => 4,
        _ => 0,
    };

    public static FallStyle FallOf(int kind) => kind switch
    {
        65 => FallStyle.Rider,
        1 or 8 or 11 or >= 14 and <= 18 or 37 or 44 or 46 => FallStyle.Explodes,
        6 or 10 or 28 or 39 or 56 or 57 or 59 or 60 or 62 or 63 or 71 => FallStyle.Crumbles,
        5 or 27 or 58 or 61 or 68 => FallStyle.FourPieces,
        4 or 29 or 35 or 36 or 48 or 49 or >= 52 and <= 55 or 69 or 70 or 72 or 73 => FallStyle.Blinks,
        _ => FallStyle.ThrownBack,
    };

    /// <summary>Number of the arrow (0 to 12) or bolt (0 to 10, in docs/program/07.md 13 to 23) a kind shoots.</summary>
    internal static int WeaponOf(int kind) => kind switch
    {
        13 or 14 => 0, 15 or 25 => 1, 16 or 19 => 2, 17 or 61 => 3, 18 or 26 => 4, 20 => 5, 21 => 6, 22 => 7, 23 => 8, 24 => 9,
        27 => 10, 28 => 11, 29 => 12,
        >= 30 and <= 35 => kind - 30, 37 or 52 or 56 or 68 => 6, 36 => 7, 64 => 8, 71 => 9, 72 => 10,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "shoots neither arrows nor bolts"),
    };

    static readonly int[] ArrowWidths = [2, 1, 1, 2, 2, 1, 2, 2, 2, 2, 1, 2, 1], BoltWidths = [2, 2, 1, 1, 2, 2, 2, 2, 1, 2, 2];
    /// <summary>In pixels.</summary>
    internal static int ArrowWidth(int weapon) => 8 * ArrowWidths[weapon];
    internal static int BoltWidth(int weapon) => 8 * BoltWidths[weapon];
    /// <summary>A shot arrives after this many updates at the latest.</summary>
    internal const int ArrowSteps = 34;
    internal static int BoltSteps(int weapon) => weapon < 9 ? 26 : 12;
}
