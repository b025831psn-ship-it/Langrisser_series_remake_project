namespace Langrisser.Rules;

// Spells of commanders and monsters: the blows fall at fixed steps. They go on if the caster falls, except for the swarm.

/// <summary>
/// An explosion on the ground, kinds 38 and 73 (0x06033CA4) or below the ray of kinds 43, 44, 54 (0x06035218). Each step one
/// blow on every enemy up to 8 pixels in front of it; sets off the next one 16 pixels further on.
/// </summary>
public sealed class Wave : Effect
{
    readonly bool _ofBeam;
    readonly FilmStrip _strip;
    int _nextIn;

    /// <summary>0x06033E74, 0x06035404</summary>
    internal Wave(Fight fight, Soldier by, int x, bool ofBeam)
        : base(fight, EffectKind.Wave, by, x, fight.Stage.GroundAt(x), by.Z)
    {
        _ofBeam = ofBeam;
        _nextIn = ofBeam ? 1 : 3;
        Sequence = 0x1D;
        _strip = new FilmStrip(fight.Data.PictureTimes(Sequence), -1);
        fight.Hear(FightSound.AirBlast);
    }

    private protected override void Update()
    {
        Burn(By!);
        if (!_strip.Next())
        {
            Remove();
            return;
        }
        Frame = _strip.Frame;
        Draw();
        if (_nextIn > 0)
            _nextIn--;
        else if (_nextIn == 0)
            SpreadFrom(By!);
    }

    void Burn(Soldier m)
    {
        var (low, high) = m.Side == 0 ? (-0x50, X + 8) : (X - 8, 0x150);
        foreach (var e in Fight.EnemiesOf(m))
        {
            if (m.Strikes == 0)
                break;
            if (e.Hp > 0 && e.X - e.Width <= high && e.X + e.Width >= low)
                Fight.SpellBlow(m, e);
        }
    }

    void SpreadFrom(Soldier m)
    {
        int x = X + (m.Side == 0 ? 16 : -16);
        if (x < (_ofBeam ? -32 : -31) || x >= 352)
            return;
        if (!_ofBeam)
            m.HasCast = true;
        Fight.Add(new Wave(Fight, m, x, _ofBeam));
        _nextIn = -1;
    }
}

/// <summary>Kinds 43, 44, 54 (0x06035138): slanting ray; where it meets the ground a row of explosions starts.</summary>
public sealed class Beam : Effect
{
    readonly FilmStrip _strip;
    readonly List<(int X, int Y)> _pieces = [];
    bool _blasted;

    internal Beam(Fight fight, Soldier by) : base(fight, EffectKind.Beam, by, by.X, by.Y, by.Z)
    {
        Sequence = 0x1F;
        _strip = new FilmStrip(fight.Data.PictureTimes(Sequence), 0);
    }

    /// <summary>Where the pieces of the ray lie on the screen in this step.</summary>
    public IReadOnlyList<(int X, int Y)> Pieces => _pieces;

    private protected override void Update()
    {
        _pieces.Clear();
        if (Age < 12)
            return;
        if (!_strip.Next())
        {
            Remove();
            return;
        }
        Frame = _strip.Frame;
        X = LayPieces(By!);
        if (_blasted)
            return;
        _blasted = true;
        Fight.Hear(FightSound.Thunder);                     // the original starts it anew in every step
        Fight.Add(new Wave(Fight, By!, X, ofBeam: true));
    }

    /// <summary>
    /// 0x06034F60: pieces are laid end to end until the ground or the edge. ORIGINAL QUIRK: the end is found by drawing;
    /// without animation, or when the 40 pictures are used up, the ray "ends" at the caster or on the way.
    /// </summary>
    int LayPieces(Soldier m)
    {
        var (dx, dy, startX, startY) = Fight.Data.RayPiece(Sequence, Frame);
        int x = m.ScreenX + (m.Side == 0 ? m.Width >> 1 : -m.Width / 2) + 1;
        int y = m.ScreenY - (m.Height >> 1) - startY;
        if (m.Side == 1)
        {
            x -= startX;
            dx = -dx;
        }
        while (Draw())
        {
            int next = x + dx;
            if (next is < 0 && m.Side == 1 || next >= Stage.Width && m.Side == 0
                || Fight.Stage.GroundAt(next) - dy - m.Z < y)
            {
                Fight.GiveSpriteBack();
                break;
            }
            x = next;
            y += dy;
            _pieces.Add((x, y));
        }
        return x;
    }
}

/// <summary>Kinds 39, 55, 63 (0x0603405C): two lights gather at the hand of the caster, one of them turns into the laser.</summary>
public sealed class LaserGlow : Effect
{
    readonly int _last;
    readonly bool _becomesLaser;

    internal LaserGlow(Fight fight, Soldier by, int last, bool becomesLaser)
        : base(fight, EffectKind.LaserGlow, by, by.X, by.Y - (by.Height >> 1), by.Z)
        => (_last, _becomesLaser) = (last, becomesLaser);

    private protected override void Update()
    {
        Draw();
        if (Age < _last)
            return;
        if (_becomesLaser)
        {
            By!.HasCast = true;
            Fight.Put(new Laser(Fight, By), Slot);
        }
        else
            Remove();
    }
}

/// <summary>
/// 0x06033FDC: 31 steps, each with as many blows on every enemy as he has HP. ORIGINAL BUG: the length is one variable
/// (0x060A11A0) for both sides; if both fire at once one laser misses the end mark and the fight never ends. With fix 2 each
/// laser has a length of its own.
/// </summary>
public sealed class Laser : Effect
{
    const int FullLength = 0x100;

    internal Laser(Fight fight, Soldier by) : base(fight, EffectKind.Laser, by, by.X, by.Y - (by.Height >> 1), by.Z)
        => fight.SharedLaserLength = 0;

    /// <summary>Grows by 8 a step to 248. The picture; every enemy is hit whatever the length.</summary>
    public int Length { get; private set; }

    private protected override void Update()
    {
        Fight.SharedLaserLength += 8;
        Length = Fight.Fixed(Fixes.LaserAgainstLaser) ? Length + 8 : Fight.SharedLaserLength;
        if (Length == FullLength)
            Remove();
        else
            Fight.StrikeAll(By!);
    }
}

/// <summary>Kinds 47 and 48 (0x06031B70): after ten steps everybody is hit at once.</summary>
public sealed class Flash : Effect
{
    internal Flash(Fight fight, Soldier by) : base(fight, EffectKind.Flash, by, by.X, by.Y, by.Z) { }

    private protected override void Update()
    {
        if (Age <= 10)
            return;
        Fight.StrikeAll(By!);
        Remove();
    }
}

/// <summary>
/// Kind 40 (0x06034464): climbs, bursts at step 28, scatters burning pieces at 33, from 44 on a blow every second step.
/// </summary>
public sealed class SkyBlast : Effect
{
    readonly int _goalX;

    internal SkyBlast(Fight fight, Soldier by) : base(fight, EffectKind.SkyBlast, by, z: by.Z)
    {
        _goalX = by.Side == 0 ? 0x70 : 0x90;
        StayWith(by);
    }

    private protected override void Update()
    {
        if (Age >= 43)
        {
            if (Age % 2 == 0 && !Fight.SpellBlowOnFirst(By!))
                Remove();
        }
        else if (Age == 33)
        {
            Scatter(power: 1, angle: 65, step: 10);
            Scatter(power: 3, angle: 260, step: 6);
        }
        else if (Age == 28)
            Fight.Blast(true, By, X + 4, Y + 24, Z);
        else if (Age < 28)
        {
            if (Age < 10)
                StayWith(By!);
            else
                Climb();
            Draw();
        }
    }

    void StayWith(Soldier m)
    {
        X = m.X + (m.Side == 0 ? m.Width : -m.Width);
        Y = m.Y - (m.Height >> 1) - 8;
    }

    void Climb()
    {
        int steps = Age == 20 ? 1 : 20 - Age;
        X += (_goalX - X) / steps;
        Y += (0x18 - Y) / steps;
    }

    /// <summary>Six pieces. Angles are steps of 2 degrees; beyond 180 means downwards.</summary>
    void Scatter(int power, int angle, int step)
    {
        for (int i = 0; i < 6; i++)
        {
            int a = angle + step * i - 3 + Fight.Random(6), p = power + Fight.Random(2);
            var (vx, vy) = Fight.Data.Throw(p, a > 180 ? a - 180 : a);
            Fight.Add(new Fragment(Fight, By!, X - 8, Y, Z, (4 * vx, a > 180 ? -vy : vy)));
        }
    }
}

/// <summary>Kinds 41 and 59 (0x060349AC): seen for 14 steps, then every second bolt strikes.</summary>
public sealed class Lightning : Effect
{
    readonly bool _strikes;
    int _delay, _count;

    internal Lightning(Fight fight, Soldier by, int x, int z, int delay, bool strikes)
        : base(fight, EffectKind.Lightning, by, x, fight.Stage.GroundAt(x), z)
        => (_delay, _strikes) = (delay, strikes);

    private protected override void Update()
    {
        if (_delay > 0)
        {
            _delay--;
            return;
        }
        _count++;
        if (_count < 15)
        {
            for (int height = ScreenY; Draw() && height >= 0; height -= 16) { }
            if (_count == 5)
                Fight.Blast(false, By, X + 8, Y, Z - 1);
            return;
        }
        if (_strikes)
            Fight.SpellBlowOnFirst(By!);
        Remove();
    }
}

/// <summary>Kinds 42 and 57 (0x06034B88): a ray of light coming down; from the 17th step on a blow every step.</summary>
public sealed class LightColumn : Effect
{
    readonly List<(int X, int Y)> _pieces = [];
    int _left;

    internal LightColumn(Fight fight, Soldier by) : base(fight, EffectKind.LightColumn, by, by.X, by.Y, by.Z) => Sequence = 0x1E;

    /// <summary>Where the pieces of the ray lie on the screen in this step.</summary>
    public IReadOnlyList<(int X, int Y)> Pieces => _pieces;

    private protected override void Update()
    {
        var m = By!;
        _pieces.Clear();
        Draw();
        if (Age < 9)
        {
            LayPieces(m);
            return;
        }
        if (Age == 9)
            Fight.Hear(FightSound.Thunder);                 // the original starts it anew in every step
        int enemyGround = Fight.Stage.GroundAt(m.Side == 0 ? Stage.Width - 1 : 0);
        int last = 9 + Math.Sign(enemyGround - m.Y);        // longer the further down the enemy stands
        if (_left == 0)
        {
            Frame++;
            if (Frame < last)
                _left = Fight.Data.PictureTimes(Sequence)[Frame];
        }
        if (_left != 0)
        {
            _left--;
            LayPieces(m);
            if (Frame < 5)
                return;
        }
        if (!Fight.SpellBlowOnFirst(m) && Frame > last)
            Remove();
    }

    void LayPieces(Soldier m)
    {
        var (dx, dy, _, startY) = Fight.Data.RayPiece(Sequence, Frame);
        int x = m.ScreenX + (m.Side == 0 ? m.Width >> 1 : -m.Width / 2 - 4);
        if (m.Side == 1)
            dx = -dx;
        int y = m.ScreenY - (m.Height >> 1) - (startY >> 1) + dy / 2;
        x += dx / 2 - 6;
        while (dy < y && Draw())
        {
            if (m.Side == 0 ? x + dx >= Stage.Width : x + dx < 0)
                break;
            x += dx;
            y += dy;
            _pieces.Add((x, y));
        }
    }
}

/// <summary>
/// Kinds 45, 46 (0x0603570C) and 70 (0x06035AC8): first blow at step 17, then every ninth, while the caster stands.
/// </summary>
public sealed class Swarm : Effect
{
    readonly bool _near;
    int _count, _pause;

    internal Swarm(Fight fight, Soldier by) : base(fight, EffectKind.Swarm, by, by.X, by.Y, by.Z)
        => _near = by.Style == AttackStyle.Volley;

    private protected override void Update()
    {
        var m = By!;
        if (m.Hp == 0 || m.Strikes == 0)
        {
            Remove();
            return;
        }
        _count++;
        if (!_near && Fight.Random(15) == 0)
            RaiseDust(m);
        if (_pause == 0)
        {
            _pause = 3;
            SendPiece(m);
        }
        _pause--;
        if (_count <= 16)
            return;
        if (Fight.SpellBlowOnFirst(m))
            _count = 8;
        else
            Remove();
    }

    /// <summary>0x06035A2C</summary>
    void RaiseDust(Soldier m)
    {
        int x = Fight.Random(80) + 0x98, z = Fight.Random(48);
        Fight.Add(new Film(Fight, EffectKind.SwarmDust, m, x, Fight.Stage.GroundAt(x), z));
    }

    void SendPiece(Soldier m)
    {
        int fall = Fight.Random(3) + 2, x = m.Side == 0 ? 0 : Stage.Width - 1;
        if (_near)
        {
            x = m.X + (m.Side == 0 ? 16 : -32);
            if (Fight.EnemiesOf(m)[0].Flies)
                fall = 2 - fall;
        }
        int goal = m.Side == 0 ? Stage.Width - 1 : 0, speed = 8 + Fight.Random(3);
        Fight.Add(new SwarmPiece(Fight, m, x, goal, fall, speed, sequence: _near ? 4 : 3));
    }
}
