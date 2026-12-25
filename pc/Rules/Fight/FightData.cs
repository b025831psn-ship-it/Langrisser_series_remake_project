namespace Langrisser.Rules;

/// <summary>Size and ways of fighting of a class (the 8 byte rows of FIGHT.DAT, picked by 0x06037E80).</summary>
/// <param name="WallRow">Row of the wall table 0x06074812; 1 = cannot climb walls.</param>
readonly record struct Figure(int Width, int Height, int CloseKind, int FarKind, int WallRow)
{
    public int Kind(bool far) => far ? FarKind : CloseKind;
}

/// <summary>Reads FIGHT.DAT (its offsets are little endian) and the tables of the program that only fights use.</summary>
sealed class FightData(GameTables tables)
{
    readonly int Places = tables.At(0x0607447C), CellBackground = tables.At(0x060744AC), PairBackground = tables.At(0x060744C9),
        Wall = tables.At(0x06074812), Sine = tables.At(0x0607488A), Cosine = tables.At(0x0607493E), KnockBackSteps = tables.At(0x06073910),
        SerpentRiders = tables.At(0x06071DCC), DragonRiders = tables.At(0x06071DD4);
    /// <summary>The row of whoever is petrified (Langrisser I).</summary>
    public const int StoneClass = 255;
    const int HeroFigures = 0, ClassFigures = 1, SerpentFigure = 4, DragonFigure = 5, PictureSequences = 6;

    readonly byte[] _file = tables.Fight;
    readonly Dictionary<int, int[]> _times = [];

    int U16(int at) => _file[at] | _file[at + 1] << 8;
    int Table(int n) => U16(2 * n);
    Figure FigureAt(int at) => new(_file[at + 2], _file[at + 3], _file[at + 4], _file[at + 5], _file[at + 6]);

    /// <summary>Heroes 1 to 21 have rows of their own for some classes, everyone else uses the row of the class.</summary>
    public Figure FigureOf(int unitId, int cls, bool commander)
    {
        if (unitId > 199)
            unitId -= 200;
        if (!tables.IsFirst && commander && unitId is >= 1 and < 22)
            for (int at = U16(Table(HeroFigures) + 2 * (unitId - 1)); _file[at] != 255; at += 8)
                if (_file[at] == cls)
                    return FigureAt(at + 1);
        return FigureAt(Table(ClassFigures) + 8 * cls);
    }

    /// <summary>The figure that fights for classes drawn as mount and rider, or null for all others.</summary>
    public Figure? MountOf(int cls) =>
        tables.Bytes(SerpentRiders, tables.Edition.SerpentRiders).Contains((byte)cls) ? FigureAt(Table(SerpentFigure))
        : tables.Bytes(DragonRiders, tables.Edition.DragonRiders).Contains((byte)cls) ? FigureAt(Table(DragonFigure)) : null;

    int Sequence(int n) => U16(Table(PictureSequences) + 2 * n);
    int PictureAt(int sequence, int n) => U16(Sequence(sequence) + 1 + 2 * n);
    public int PictureCount(int sequence) => _file[Sequence(sequence)];

    /// <summary>How many steps each picture of a sequence is shown.</summary>
    public int[] PictureTimes(int sequence)
    {
        if (!_times.TryGetValue(sequence, out var times))
            _times[sequence] = times = [.. Enumerable.Range(0, PictureCount(sequence)).Select(i => (int)_file[PictureAt(sequence, i)])];
        return times;
    }

    /// <summary>A picture of a ray (sequences 0x1E, 0x1F): how far the pieces lie apart and where the first one goes.</summary>
    public (int Dx, int Dy, int StartX, int StartY) RayPiece(int sequence, int n)
    {
        int at = PictureAt(sequence, n);
        return ((sbyte)_file[at + 1], (sbyte)_file[at + 2], _file[at + 6], _file[at + 7]);
    }

    /// <summary>Where soldier n stands at first, seen from the left; rows 10 and 11 are for huge ones.</summary>
    public (int X, int Z) Place(int row) => (tables.U8(Places + 4 * row), tables.U8(Places + 4 * row + 1));

    public int BackgroundOf(int terrain) => tables.U8(CellBackground + terrain) & 127;
    /// <summary>The common background of two neighbouring cells.</summary>
    public (int Background, bool Mirrored) BackgroundOf(int attackerTerrain, int defenderTerrain)
    {
        int v = tables.U8(PairBackground + 29 * attackerTerrain + defenderTerrain);
        return v >= 50 ? (v - 50, true) : (v, false);
    }

    /// <summary>A wall this figure cannot get over: its side and the enemy keep away from each other.</summary>
    public bool WallStops(Figure figure, int background) => tables.U8(Wall + 23 * figure.WallRow + background) != 0;

    /// <summary>Pixels pushed back in step 0 to 3 after a hit; kind 49 starts three further on.</summary>
    public int KnockBack(int step, bool light) => tables.U8(KnockBackSteps + step + (light ? 3 : 0));

    /// <summary>0x0602E238: speed (in 1/16 pixels) of something thrown up at an angle given in steps of 2 degrees.</summary>
    public (int X, int Y) Throw(int power, int angle) =>
        ((short)(power * tables.S16(Cosine + 2 * angle) / 16), (short)(-power * tables.S16(Sine + 2 * angle) / 16));
}
