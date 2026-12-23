namespace Langrisser.Rules;

/// <summary>
/// Kind 49 (0x06033388): arrives 13 updates after its delay. Always shot in pairs of which only the first can hurt.
/// </summary>
public sealed class Fireball : Effect
{
    const int FlightSteps = 13;
    readonly bool _hits, _high, _left;
    readonly int _goalX;
    int _delay, _count;

    internal Fireball(Fight fight, Soldier by, Soldier? target, bool hits, int delay, bool high)
        : base(fight, EffectKind.Fireball, by, by.X + (by.HomeFacesLeft ? -by.Width : by.Width), by.Y - (by.Height * 7 >> 3) + 8, by.Z)
    {
        (Target, _hits, _delay, _high) = (target, hits, delay, high);
        _left = target != null ? target.X < by.X : by.Side == 1;
        if (target == null)
            _goalX = X + (by.Side == 0 ? 128 : -128) + fight.Random(100) - 50;
        Sequence = 0x1B;
    }

    private protected override void Update()
    {
        if (_delay > 0)
        {
            _delay--;
            return;
        }
        _count++;
        int stepsLeft = FlightSteps - _count;
        int distance = X - (Target?.X ?? _goalX);
        bool there = _left ? distance <= 0 : distance >= 0;
        X -= stepsLeft != 0 ? distance / stepsLeft : _left ? 7 : -7;
        Y += DropOf(stepsLeft, there);
        if (!there && stepsLeft != 0)
            Draw();
        else
            Burst();
    }

    int DropOf(int stepsLeft, bool there)
    {
        int height = Target?.Height ?? 0;
        int dy = (Target?.Y ?? Fight.Stage.GroundAt(_goalX)) - ((_high ? 3 * height : height) >> 2) - Y;
        if (there || dy == 0)
            return dy;
        int steps = dy < 0 ? stepsLeft - 5 : stepsLeft;
        return dy / (steps != 0 ? steps : 1);
    }

    void Burst()
    {
        Fight.Blast(true, Target ?? By, X, Y + 16, Z);
        if (_hits)
        {
            Target!.Incoming--;
            Fight.LoseHp(Target);
        }
        Remove();
    }
}

/// <summary>Kinds 50, 62, 69 (0x06033888): curves in and arrives after 26 updates at the latest.</summary>
public sealed class HomingBolt : Effect
{
    const int FlightSteps = 26;
    readonly bool _hits;
    readonly int _goalX;
    int _driftX, _driftY;

    /// <summary>0x06033A80, 0x06033B64</summary>
    internal HomingBolt(Fight fight, Soldier by, Soldier? target, bool hits)
        : base(fight, EffectKind.HomingBolt, by, by.X, by.Y - 2 * by.Height, by.Z)
    {
        (Target, _hits) = (target, hits);
        _goalX = target?.X ?? by.X + (by.Side == 0 ? 256 : -256) + fight.Random(100) - 50;
        _driftX = 3 - ((_goalX - by.X) / 13 + fight.Random(6));
        _driftY = -(fight.Random(6) + 4);
        Sequence = 0x1C;
    }

    private protected override void Update()
    {
        int stepsLeft = FlightSteps - Age;
        if (Age % 2 == 0)
        {
            _driftX -= Math.Sign(_driftX);
            _driftY -= Math.Sign(_driftY);
        }
        int dx = X - (Target?.X ?? _goalX);
        int dy = Y - (Target != null ? Target.Y - (Target.Height >> 1) : Fight.Stage.GroundAt(_goalX));
        bool farX = stepsLeft != 0 && Math.Abs(dx) > 5, farY = stepsLeft != 0 && Math.Abs(dy) > 3;
        X -= farX ? dx / stepsLeft : dx;
        Y -= farY ? dy / stepsLeft : dy;
        if (!farX && !farY)
        {
            Burst();
            return;
        }
        X += _driftX;
        Y += _driftY;
        for (int i = 0; i < 3; i++)                         // the bolt and its tail
            Draw();
    }

    void Burst()
    {
        Fight.Blast(true, Target ?? By, X, Y + 16, Z);
        if (_hits)
        {
            Target!.Incoming--;
            Fight.LoseHp(Target);
        }
        Remove();
    }
}
