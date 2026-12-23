namespace Langrisser.Rules;

public enum EffectKind
{
    // pictures only
    GroundBlast, AirBlast, Dust, SwarmDust, Debris, Fragment, MuzzleLight, SwarmPiece, LaserGlow,
    // these hurt
    Arrow, Bolt, Fireball, HomingBolt, Wave, Beam, Laser, Flash, SkyBlast, Lightning, LightColumn, Swarm,
}

/// <summary>
/// Something in one of the 80 effect slots (52 bytes at 0x060A0130): a weapon in the air, a spell at work, an explosion.
/// Updated once a step.
/// </summary>
public abstract class Effect
{
    private protected Effect(Fight fight, EffectKind kind, Soldier? by, int x = 0, int y = 0, int z = 0)
    {
        (Fight, Kind, By) = (fight, kind, by);
        (X, Y, Z) = (x, y, z);
        Mirrored = by?.Mirrored ?? false;
    }

    private protected Fight Fight { get; }
    public EffectKind Kind { get; }
    /// <summary>Slot 0 to 79; the order of updating.</summary>
    public int Slot { get; internal set; }
    /// <summary>Whose it is: the shooter or caster, for explosions and dust the soldier they belong to.</summary>
    public Soldier? By { get; }
    /// <summary>The soldier it flies at; null for shots at nobody and for spells that hit whoever is there.</summary>
    public Soldier? Target { get; private protected set; }

    public int X { get; private protected set; }
    public int Y { get; private protected set; }
    public int Z { get; private protected set; }
    /// <summary>Depth slants the other way, as with <see cref="Soldier.Mirrored"/>.</summary>
    public bool Mirrored { get; private protected set; }
    public int ScreenX => X + Stage.Slant(Z, Mirrored);
    public int ScreenY => Y - Z;

    /// <summary>Updates so far, 1 after the first.</summary>
    public int Age { get; private set; }
    /// <summary>
    /// A picture was drawn in the last update: false while it waits, while a shot is behind the middle of a split screen,
    /// when the original's 40 pictures are used up, and always without animation.
    /// </summary>
    public bool Drawn { get; private set; }
    /// <summary>Number of the picture sequence in table 6 of FIGHT.DAT, or -1 (weapons: see docs/program/07.md).</summary>
    public int Sequence { get; private protected init; } = -1;
    /// <summary>Which picture of the sequence.</summary>
    public int Frame { get; private protected set; }

    internal void Advance()
    {
        Age++;
        Drawn = false;
        Update();
    }

    private protected abstract void Update();
    private protected void Remove() => Fight.Remove(this);
    /// <summary>Takes a place in the picture; the count of places matters to <see cref="Beam"/>.</summary>
    private protected bool Draw()
    {
        bool room = Fight.TakeSprite();
        Drawn |= room;
        return room;
    }
}

/// <summary>Plays the pictures of a sequence, each for its own number of steps, once.</summary>
sealed class FilmStrip(int[] times, int frame)
{
    int _left;
    public int Frame { get; private set; } = frame;

    /// <summary>One step on; false when the sequence is over.</summary>
    public bool Next()
    {
        if (_left == 0)
        {
            Frame++;
            if (Frame >= times.Length)
                return false;
            _left = times[Frame];
        }
        _left--;
        return true;
    }
}
