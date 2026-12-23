namespace Langrisser.Rules;

/// <summary>
/// The stage of a fight, 320 pixels wide, the attacker on the left. Neighbours share one background; at a distance the
/// screen is split and each half shows its own.
/// </summary>
public sealed class Stage
{
    public const int Width = 320, Middle = Width / 2, Bottom = 112;
    readonly int[] _height;

    internal Stage(FightData data, bool split, int attackerTerrain, int defenderTerrain)
    {
        Split = split;
        if (split)                                          // 0x06037174: the left half is always mirrored
        {
            (LeftBackground, LeftMirrored) = (data.BackgroundOf(attackerTerrain), true);
            (RightBackground, RightMirrored) = (data.BackgroundOf(defenderTerrain), false);
            _height = [.. HeightsOf(LeftBackground)[..Middle].Reverse(), .. HeightsOf(RightBackground)[Middle..]];
        }
        else                                                // 0x060372E4
        {
            (LeftBackground, LeftMirrored) = (RightBackground, RightMirrored) = data.BackgroundOf(attackerTerrain, defenderTerrain);
            _height = HeightsOf(LeftBackground);
            if (LeftMirrored)
                Array.Reverse(_height);
        }
    }

    public bool Split { get; }
    /// <summary>Number of the background; the picture is number + 204 of IMG.DAT. Both are the same unless split.</summary>
    public int LeftBackground { get; }
    public int RightBackground { get; }
    public bool LeftMirrored { get; }
    public bool RightMirrored { get; }
    internal bool Mirrored(int side) => side == 0 ? LeftMirrored : RightMirrored;

    /// <summary>The y of the ground in a column; y grows downwards. Columns outside count as the nearest edge.</summary>
    public int GroundAt(int x) => _height[Math.Clamp(x, 0, Width - 1)];

    /// <summary>Things further back are drawn half their depth to the side (and their whole depth higher up).</summary>
    public static int Slant(int z, bool mirrored) => mirrored ? z / 2 : -(z / 2);

    /// <summary>0x06037158: 5 is a hill, 8 to 11 are castle walls, everything else is flat.</summary>
    static int[] HeightsOf(int background)
    {
        var h = new int[Width];
        for (int x = 0; x < Width; x++)
            h[x] = background switch
            {
                5 => x < Middle ? 104 : 104 - (x - Middle) * 70 / 160,
                >= 8 and <= 11 => x < 155 ? Bottom : x < 175 ? Bottom - 3 * ((x - 155) * 4 / 5) : 64,
                _ => Bottom,
            };
        return h;
    }
}
