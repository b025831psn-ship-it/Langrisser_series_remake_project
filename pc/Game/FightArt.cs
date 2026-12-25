using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>A piece of a figure or of an effect, placed in dots from its middle bottom.</summary>
/// <param name="FromFigure">Dots of the figure's own picture, otherwise of the weapons.</param>
public readonly record struct FightPiece(int X, int Y, int Width, int Height, int Tile, bool FromFigure, int Palette, bool FlipX, bool FlipY);

/// <summary>The movements of a fight's figures and weapons in FIGHT.DAT (docs/FORMATS.md; 0x06035F70, 0x06031BF8, 0x06031FD0).</summary>
public sealed class FightArt(GameTables tables)
{
    const int HeroFigures = 0, ClassFigures = 1, Sequences = 6;
    const int FirstMissile = 6, LastMissile = 0x1A;
    /// <summary>Sequence of every arrow and bolt (docs/program/07.md, 3).</summary>
    static readonly int[] Arrows = [6, 7, 9, 11, 12, 10, 13, 14, 15, 16, 17, 18, 8],
        Bolts = [20, 21, 22, 23, 24, 25, 26, 18, 19, 26, 20];

    readonly byte[] _file = tables.Fight;

    int U16(int at) => _file[at] | _file[at + 1] << 8;
    int S16(int at) => (short)U16(at);
    int S8(int at) => (sbyte)_file[at];
    int Table(int n) => U16(2 * n);

    /// <summary>0x06037E80: where the movements of a class begin.</summary>
    public int MovementsOf(int unitId, int cls, bool commander)
    {
        int id = unitId > 199 ? unitId - 200 : unitId;
        if (commander && !tables.IsFirst && id is >= 1 and < 22)      // Langrisser I has no figures of its heroes' own: both tables are one
            for (int at = U16(Table(HeroFigures) + 2 * (id - 1)); _file[at] != 255; at += 8)
                if (_file[at] == cls)
                    return U16(at + 1);
        return U16(Table(ClassFigures) + 8 * cls);
    }

    int MotionAt(int movements, int motion) => U16(movements + 2 * motion);
    public int FrameCount(int movements, int motion) => _file[MotionAt(movements, motion)];
    /// <summary>The motion that follows when this one is over.</summary>
    public int Next(int movements, int motion) => _file[MotionAt(movements, motion) + 1];
    public int FrameTime(int movements, int motion, int frame) => _file[MotionAt(movements, motion) + 4 + 3 * frame];

    public IEnumerable<FightPiece> Pieces(int movements, int motion, int frame)
    {
        int at = U16(MotionAt(movements, motion) + 2 + 3 * frame);
        for (int i = 0, p = at + 1; i < _file[at]; i++, p += 7)
        {
            bool weapon = (_file[p + 6] & 0x20) != 0;
            yield return new(S16(p + 2), S16(p), 8 * (_file[p + 6] & 15), _file[p + 5] & 0xF8, _file[p + 4], !weapon, 0,
                (_file[p + 6] & 0x40) != 0, (_file[p + 6] & 0x80) != 0);
        }
    }

    int Sequence(int n) => U16(Table(Sequences) + 2 * n);

    /// <summary>One picture of an explosion or a spell: a time and one piece.</summary>
    public FightPiece Film(int sequence, int frame)
    {
        int s = Sequence(sequence);
        return Piece(U16(s + 1 + 2 * Math.Clamp(frame, 0, _file[s] - 1)) + 1);
    }

    /// <summary>Birds have no times.</summary>
    public FightPiece Bird(int sequence, int frame)
    {
        int s = Sequence(sequence);
        return Piece(U16(s + 1 + 2 * Math.Clamp(frame, 0, _file[s] - 1)));
    }

    public FightPiece Missile(bool bolt, int weapon, int age)
    {
        int s = Sequence(bolt ? Bolts[weapon] : Arrows[weapon]), count = _file[s], time = Math.Max((byte)1, _file[s + 1]);
        return Piece(s + 2 + 5 * (age / time % count));
    }

    /// <summary>The curved bolt and its tail.</summary>
    public FightPiece Bolt(int n) => Piece(Sequence(0x1C) + 5 * n);

    /// <summary>y, x, picture, size and colours in five bytes.</summary>
    FightPiece Piece(int p)
    {
        int tile = _file[p + 2], size = _file[p + 3] | _file[p + 4] << 8;
        bool figure = (tile & 0x80) != 0;
        return new(S8(p + 1), S8(p), size >> 8 & 0x0F, size & 0xF8, figure ? tile & 0x7F : tile, figure && (size & 3) == 3, size & 3,
            (size & 0x4000) != 0, (size & 0x8000) != 0) { Width = 8 * (size >> 8 & 0x0F) };
    }
}
