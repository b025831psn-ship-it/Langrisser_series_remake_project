namespace Langrisser.Rules;

/// <summary>
/// An arrow (0x06032260, without a target 0x06032664) or a bolt (0x06032AF4, 0x06032E74). Whether it hurts was decided
/// when it was shot; the HP are lost when it arrives.
/// </summary>
public sealed class Projectile : Effect
{
    enum Phase { Flying, Stuck, Deflected }

    /// <summary>On a split screen a shot is out of sight for this many updates between the two halves.</summary>
    const int Gap = 75, LeftHalfEnd = 0x98, RightHalfStart = 0xA7;

    readonly bool _bolt, _hits;
    readonly int _goalX, _width, _steps;
    Phase _phase;
    int _delay, _count;
    /// <summary>0 before the middle of a split screen, then counts to <see cref="Gap"/> and stays.</summary>
    int _gap;

    internal Projectile(Fight fight, EffectKind kind, Soldier by, Soldier? target, bool hits)
        : base(fight, kind, by, by.X + (by.HomeFacesLeft ? -(by.Width >> 1) : by.Width >> 1), by.Y - (by.Height >> 1), by.Z)
    {
        _bolt = kind == EffectKind.Bolt;
        _hits = hits;
        _goalX = by.Side == 0 ? Stage.Width : 0;
        Target = target;
        Weapon = AttackKinds.WeaponOf(by.Kind);
        _width = _bolt ? AttackKinds.BoltWidth(Weapon) : AttackKinds.ArrowWidth(Weapon);
        _steps = _bolt ? AttackKinds.BoltSteps(Weapon) : AttackKinds.ArrowSteps;
        _delay = _bolt ? 4 : 0;
        FliesLeft = (target?.X ?? _goalX) < X;
    }

    /// <summary>Arrows 0 to 12, bolts 0 to 10 (13 to 23 in docs/program/07.md, which lists their pictures).</summary>
    public int Weapon { get; }
    public bool FliesLeft { get; }
    /// <summary>In the body of the target; an arrow stays there for a while.</summary>
    public bool IsStuck => _phase == Phase.Stuck;
    /// <summary>Missed and tumbling away.</summary>
    public bool IsDeflected => _phase == Phase.Deflected;

    private protected override void Update()
    {
        if (_delay > 0)
            _delay--;
        else if (_phase == Phase.Stuck)
            Stick(Target!);
        else if (_phase == Phase.Deflected)
            Tumble();
        else if (_gap is > 0 and < Gap)
            _gap++;
        else
            Fly();
    }

    void Stick(Soldier e)
    {
        _count++;
        if (_bolt || _count > 15)
        {
            Remove();
            return;
        }
        X = e.X + (FliesLeft ? 4 + _width : -4 - _width);
        Y = e.Y - (e.Height >> 1);
        Z = e.Z;
        Show();
    }

    void Tumble()
    {
        _count++;
        if (_count <= 39)
        {
            Y += _count < (_bolt ? 10 : 11) ? -((10 - _count) / 2) : 1 + (_count - 10) / 8;
            X += FliesLeft ? 1 : -1;
            if (Y <= Fight.Stage.GroundAt(X) - 8)
            {
                Show();
                return;
            }
        }
        Remove();
    }

    void Fly()
    {
        _count++;
        if (_count == 1)
        {
            Show();
            return;
        }
        int stepsLeft = _steps - _count, distance = Distance();
        if (FliesLeft ? distance <= 0 : distance >= 0)
        {
            if (Target != null)
                Arrive(Target);
            else
                Remove();
            return;
        }
        if (Target == null && stepsLeft == 0)
        {
            Remove();
            return;
        }
        X -= Pace(distance, stepsLeft);
        if (!Fight.Stage.Split || _gap > 0)
            Y += DropOf(stepsLeft);
        if (!_bolt)
            Rise();
        if (Target != null)
        {
            int dz = Target.Z - Z;
            Z += stepsLeft != 0 ? dz / 4 : dz;
            if (stepsLeft == 0)
            {
                Arrive(Target);
                return;
            }
        }
        Show();
    }

    /// <summary>From the goal to the tip; positive while flying left, negative while flying right.</summary>
    int Distance()
    {
        int tip = _bolt && Target != null ? _width : _width - 8;
        if (Target == null)
            return FliesLeft ? X - _goalX : X + tip - _goalX;
        int half = Target.Width >> 1;
        return FliesLeft ? X - tip - (half + Target.X + (_bolt ? 1 : 0)) : X + tip - (Target.X - half);
    }

    /// <summary>What is left, spread over the steps left, at least 5 pixels.</summary>
    int Pace(int distance, int stepsLeft)
    {
        if (stepsLeft == 0)
            return distance;
        int v = distance / stepsLeft;
        return Math.Abs(v) >= 5 ? v : v > 0 || v == 0 && FliesLeft ? 5 : -5;
    }

    int DropOf(int stepsLeft)
    {
        int dy = (Target != null ? Target.Y - (Target.Height >> 1) : Fight.Stage.GroundAt(_goalX)) - Y;
        if (stepsLeft == 0)
            return dy;
        int early = dy >= 0 ? 0 : Target != null ? (_bolt ? 3 : 2) : _bolt ? 5 : 3;
        int steps = stepsLeft - early;
        return dy / (steps != 0 ? steps : 1);
    }

    /// <summary>Arrows rise at first.</summary>
    void Rise()
    {
        int rise = (Target != null ? 12 : 22) - _count;
        if (rise <= 0 || Math.Abs(X - (Target?.X ?? 0)) <= 63)
            return;
        Y -= Target == null ? rise * 3 >> 3 : (rise >> 2) + (Target.Flies ? 0 : rise >> 3);
    }

    void Arrive(Soldier target)
    {
        Show();
        _gap = 30;                                          // anything but 0: no more vanishing behind the middle
        _count = 0;
        Fight.Note(new(By, target, _hits, this));
        _phase = _hits ? Phase.Stuck : Phase.Deflected;
        if (!_hits)
        {
            Fight.Hear(FightSound.Clash);
            return;
        }
        target.Incoming--;
        Fight.LoseHp(target);
    }

    /// <summary>
    /// 0x060320D0, 0x06032554, 0x0603294C, 0x06032D44: on a split screen a weapon that passes the middle disappears for
    /// 74 steps and then comes in on the other half.
    /// </summary>
    void Show()
    {
        int left = ScreenX - (FliesLeft ? _width : 0);
        if (Fight.Stage.Split)
        {
            if (_gap > 0)
            {
                bool rightHalf = Target != null ? Target.Side == 1 : _goalX != 0;
                if (rightHalf ? left < LeftHalfEnd : left + _width > RightHalfStart)
                    return;
            }
            else if (FliesLeft ? left < LeftHalfEnd : left + _width > RightHalfStart)
            {
                ChangeHalf(left);
                _gap = 1;
                return;
            }
        }
        Draw();
    }

    void ChangeHalf(int left)
    {
        if (Target == null)
        {
            if (Fight.Stage.GroundAt(_goalX) <= Y)
                Y = Fight.Stage.GroundAt(_bolt ? _goalX : left);
            Mirrored = Fight.Stage.Mirrored(_goalX != 0 ? 1 : 0);
        }
        else if (_bolt && _count == 1)
            // ORIGINAL BUG (0x06032B2A): the first update of a bolt hands over its width as if it were the target and reads
            // the boot ROM there. Matters only if the shooter's target has flown over into his half.
            Mirrored = false;
        else
        {
            Y = Math.Min(Y, Target.Y - (Target.Height >> 1));
            Mirrored = Target.Mirrored;
        }
    }
}
