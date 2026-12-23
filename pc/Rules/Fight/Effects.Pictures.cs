namespace Langrisser.Rules;

// Effects that hurt nobody. They still count: they use random numbers and slots, and the fight waits for them.

/// <summary>An explosion or a cloud of dust: a picture sequence shown once (0x06031BF8).</summary>
public sealed class Film : Effect
{
    readonly FilmStrip _strip;

    internal Film(Fight fight, EffectKind kind, Soldier? by, int x, int y, int z) : base(fight, kind, by, x, y, z)
    {
        Sequence = kind switch { EffectKind.GroundBlast => 0, EffectKind.AirBlast => 1, _ => 2 };
        _strip = new FilmStrip(fight.Data.PictureTimes(Sequence), -1);
    }

    private protected override void Update()
    {
        if (!_strip.Next())
        {
            Remove();
            return;
        }
        Frame = _strip.Frame;
        if (Kind == EffectKind.SwarmDust)
            X += By!.Side == 0 ? 3 : -3;
        Draw();
    }
}

/// <summary>0x06035DAC: a piece of a crumbling soldier. How long it lasts depends on its height only.</summary>
public sealed class Debris : Effect
{
    int _fineX, _fineY, _speedY;
    readonly int _speedX;

    internal Debris(Fight fight, Soldier by, int x, int y, int z, (int X, int Y) speed)
        : base(fight, EffectKind.Debris, by, x, y, z)
    {
        (_fineX, _fineY) = (x * 16, y * 16);
        (_speedX, _speedY) = speed;
    }

    private protected override void Update()
    {
        _fineX += _speedX;
        _fineY += _speedY;
        _speedY += 3;
        (X, Y) = (_fineX >> 4, _fineY >> 4);
        if (Y <= 0xB0)
            Draw();
        else
            Remove();
    }
}

/// <summary>0x060341F8: burning piece of the sky blast</summary>
public sealed class Fragment : Effect
{
    int _fineX, _fineY, _speedY;
    readonly int _speedX;

    internal Fragment(Fight fight, Soldier by, int x, int y, int z, (int X, int Y) speed)
        : base(fight, EffectKind.Fragment, by, x, y, z)
    {
        (_fineX, _fineY) = (x << 4, y << 4);
        (_speedX, _speedY) = speed;
        Sequence = 0x1C;
    }

    private protected override void Update()
    {
        if (Age == 31)
        {
            BurstInto(air: true);
            return;
        }
        int old = _fineX;
        _fineX = (short)(_fineX + _speedX);
        _fineY = (short)(_fineY + _speedY);
        _speedY += 3;
        X += _fineX - old >> 4;
        if (_fineY >> 4 > Fight.Stage.GroundAt(X))
        {
            BurstInto(air: false);
            return;
        }
        Y = _fineY >> 4;
        Draw();
    }

    void BurstInto(bool air)
    {
        Remove();
        Fight.Blast(air, By, X + 8, Y + 16, Z);
    }
}

/// <summary>0x06034D58: the light at the hand of someone who shot a bolt</summary>
public sealed class MuzzleLight : Effect
{
    internal MuzzleLight(Fight fight, Soldier by)
        : base(fight, EffectKind.MuzzleLight, by, by.X, by.Y - (by.Height >> 1), by.Z) { }

    private protected override void Update()
    {
        Draw();
        if (Age == 8)
            Remove();
    }
}

/// <summary>0x0603547C: one bird of a swarm. Glides, and now and then flaps its wings.</summary>
public sealed class SwarmPiece : Effect
{
    readonly int _goalX, _fall, _speed, _pictures;
    int _left;

    internal SwarmPiece(Fight fight, Soldier by, int x, int goalX, int fall, int speed, int sequence)
        : base(fight, EffectKind.SwarmPiece, by, x, by.Y - (by.Height >> 1), by.Z)
    {
        (_goalX, _fall, _speed) = (goalX, fall, speed);
        Sequence = sequence;
        _pictures = fight.Data.PictureCount(sequence);
    }

    private protected override void Update()
    {
        int d = _goalX - X;
        if (Math.Abs(d) <= _speed)
        {
            Remove();
            return;
        }
        int v = d >= 0 ? _speed : -_speed;
        X += Frame != 0 ? v / 2 : v;
        int y = _fall - Fight.Random(4) + Y;
        if (y > Fight.Stage.GroundAt(X))
        {
            Remove();
            return;
        }
        Y = y;
        Flap();
        Draw();
    }

    void Flap()
    {
        if (Frame == 0)
        {
            if (Fight.Random(15) == 0)
                (Frame, _left) = (1, 3);
        }
        else if (--_left == 0)
            (Frame, _left) = Frame + 1 == _pictures ? (0, 0) : (Frame + 1, 3);
    }
}
