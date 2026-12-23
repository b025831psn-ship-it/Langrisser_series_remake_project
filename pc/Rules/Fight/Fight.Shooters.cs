namespace Langrisser.Rules;

// Shooters and casters. Of a spell this is only the start: its blows come from the effects and go on if the caster falls.
public sealed partial class Fight
{
    static void StartShooting(Soldier m)
    {
        if (m.JustEntered)
            m.Enter(SoldierState.Attack2, Motion.Attack);
    }

    void StandAtHome(Soldier m)
    {
        m.FaceHome();
        WalkHome(m);
    }

    void WalkHome(Soldier m)
    {
        m.HeadHome();
        m.Speed = 2;
        Move(m);
    }

    /// <summary>0x06030588: shoots at step 8 of 24</summary>
    void TroopArcher(Soldier m)
    {
        StartShooting(m);
        m.Step++;
        if (m.Step < 8)
            StandAtHome(m);
        else if (m.Step > 8)
        {
            WalkHome(m);
            if (m.Step >= 24)
                m.State = SoldierState.Waiting;
        }
        else if (m.Strikes == 0)
            m.SetState(SoldierState.Done);
        else
        {
            if (Choose(m, shooting: true) is { } enemy)
                ShootArrow(m, enemy, AimAndRoll(m, enemy));
            else
            {
                m.FaceHome();
                if (FirstEnemyOf(m) != null)
                    ShootArrow(m, null, false);
            }
            m.Strikes--;
        }
    }

    /// <summary>0x06030724: shoots at step 3 of 16; stops when nobody is left to aim at</summary>
    void CommanderArcher(Soldier m)
    {
        WalkHome(m);
        if (m.JustEntered)
            m.StartMotion(Motion.Attack);
        if (m.Strikes == 0)
        {
            m.SetState(SoldierState.Done);
            return;
        }
        m.Step++;
        if (m.Step != 3)
        {
            if (m.Step >= 16)
                m.State = SoldierState.Waiting;
        }
        else if (Choose(m, shooting: true) is { } enemy)
        {
            m.TurnTo(enemy);
            ShootArrow(m, enemy, AimAndRoll(m, enemy));
            m.Strikes--;
        }
        else
            m.SetState(SoldierState.Done);
    }

    /// <summary>0x06030A38: troops at step 8 of 24, commanders and summoned creatures at step 3 of 15</summary>
    void BoltThrower(Soldier m)
    {
        var (shoot, end) = m.Party.Side.Troop && !m.Party.Summoned ? (8, 24) : (3, 15);
        if (!GetsReady(m, shoot))
            return;
        if (m.Step == shoot)
        {
            if (ShootAtChosen(m, ShootBolt))
                m.Motion = Motion.Stand;
        }
        else if (m.Step >= end)
            m.State = SoldierState.Waiting;
    }

    /// <summary>0x0603167C: every second step until the strikes are used up</summary>
    void HomingCaster(Soldier m)
    {
        if (!GetsReady(m, 2))
            return;
        m.Step = 0;
        ShootAtChosen(m, (m, enemy, hit) =>
        {
            Add(new HomingBolt(this, m, enemy, hit));
            Hear(enemy != null ? FightSound.FireAtPoint : FightSound.FireAtFighter);    // the other way round than fireballs
        });
    }

    /// <summary>0x0603149C: every ninth step</summary>
    void FireballCaster(Soldier m)
    {
        if (!GetsReady(m, 8))
            return;
        if (m.Step > 8)
            m.State = SoldierState.Waiting;
        else
            ShootAtChosen(m, ShootFireballs);
    }

    /// <summary>One more step towards the shot; true from the step of the shot on.</summary>
    bool GetsReady(Soldier m, int shoot)
    {
        StartShooting(m);
        if (m.Strikes == 0)
        {
            m.SetState(SoldierState.Done);
            return false;
        }
        m.Step++;
        if (m.Step >= shoot)
            return true;
        StandAtHome(m);
        return false;
    }

    /// <summary>Uses up a strike in any case; without a target he shoots to the edge. True if there was a target.</summary>
    bool ShootAtChosen(Soldier m, Action<Soldier, Soldier?, bool> shoot)
    {
        var enemy = Choose(m, shooting: true);
        if (enemy != null)
        {
            m.TurnTo(enemy);
            shoot(m, enemy, AimAndRoll(m, enemy));
        }
        else
        {
            if (FirstEnemyOf(m) != null)
                shoot(m, null, false);
            m.FaceHome();
        }
        m.Strikes--;
        return enemy != null;
    }

    void ShootArrow(Soldier m, Soldier? enemy, bool hit)
    {
        Add(new Projectile(this, EffectKind.Arrow, m, enemy, hit));
        Hear(FightSound.Shot);
    }

    void ShootBolt(Soldier m, Soldier? enemy, bool hit)
    {
        Add(new MuzzleLight(this, m));
        Add(new Projectile(this, EffectKind.Bolt, m, enemy, hit));
        Hear(FightSound.Shot);
    }

    /// <summary>0x06033570, 0x06033658: two at a time, only the first counts</summary>
    void ShootFireballs(Soldier m, Soldier? enemy, bool hit)
    {
        var first = new Fireball(this, m, enemy, hit, delay: 12, high: false);
        var second = new Fireball(this, m, enemy, false, delay: enemy != null ? 0 : 15, high: enemy != null);
        Add(first);
        Add(second);
        Hear(enemy != null ? FightSound.FireAtFighter : FightSound.FireAtPoint);
    }

    // ------------------------------------------------------------ casters

    void CastSpell(Soldier m)
    {
        if (m.JustEntered)
        {
            m.StartMotion(Motion.Stand);
            if (m.Style is AttackStyle.Wave or AttackStyle.Laser or AttackStyle.Column)
                Hear(FightSound.Windup);
        }
        if (m.Strikes == 0)
        {
            m.SetState(SoldierState.Done);
            return;
        }
        if (m.HasCast)                                      // knocked back in between
        {
            if (m.Style == AttackStyle.Wave)
                WaveCaster(m);
            else
                Rest(m, m.Style == AttackStyle.Lightning ? 28 : 16);
            return;
        }
        switch (m.Style)
        {
            case AttackStyle.Lightning: CastLightning(m); break;
            case AttackStyle.Laser: CastLaser(m); break;
            case AttackStyle.Column: CastColumn(m); break;
            case AttackStyle.Wave: Prepare(m, 4); break;    // the wave itself starts in Attack2
            case AttackStyle.SkyBlast:
                if (Prepare(m, 5))
                {
                    Add(new SkyBlast(this, m));
                    Hear(FightSound.Windup);
                    m.HasCast = true;
                }
                break;
            case AttackStyle.Flash:
                if (Prepare(m, 7))
                {
                    m.Charging = true;
                    Add(new Flash(this, m));
                }
                break;
            default: Prepare(m, 7); break;
        }
    }

    /// <summary>One more step of getting ready; true when that is done and the second state begins.</summary>
    static bool Prepare(Soldier m, int steps)
    {
        if (++m.Step < steps)
            return false;
        m.Enter(SoldierState.Attack2, Motion.Attack);
        return true;
    }

    /// <summary>0x06030F8C: twenty bolts at once, every second one strikes</summary>
    void CastLightning(Soldier m)
    {
        for (int i = 0; i < 20; i++)
        {
            int x = Random(48) * 4 + 32, z = Random(47) + 1;
            Add(new Lightning(this, m, x, z, delay: 6 + 5 * i, strikes: i % 2 == 1));
        }
        Hear(FightSound.Thunder);
        m.HasCast = true;
        m.Enter(SoldierState.Attack2, Motion.Attack);
    }

    void CastLaser(Soldier m)
    {
        if (m.Step == 0)
        {
            Add(new LaserGlow(this, m, last: 24, becomesLaser: false));
            Add(new LaserGlow(this, m, last: 16, becomesLaser: true));
            Hear(FightSound.Laser);
        }
        Prepare(m, 3);
    }

    void CastColumn(Soldier m)
    {
        if (m.Step == 0)
            Add(new LightColumn(this, m));
        Prepare(m, 9);
    }

    void WaveCaster(Soldier m)
    {
        m.Step++;
        if (m.Step == 8 && m.Strikes != 0)
        {
            m.HasCast = true;
            Add(new Wave(this, m, m.X + (m.Side == 0 ? m.Width + 12 : -m.Width - 12), ofBeam: false));
        }
        else if (m.Step > 16)
            m.SetState(SoldierState.Done);
    }

    void CastBeam(Soldier m)
    {
        if (m.JustEntered)
            m.Enter(SoldierState.Attack, Motion.Walk);
        if (m.Strikes != 0 && !m.HasCast)
        {
            m.HasCast = true;
            Add(new Beam(this, m));
        }
        m.SetState(SoldierState.Done);
    }

    void SwarmCaster(Soldier m)
    {
        StartShooting(m);
        if (m.Strikes != 0 && !m.HasCast)
        {
            Add(new Swarm(this, m));
            Hear(FightSound.Swarm);
            m.HasCast = true;
            m.SetState(SoldierState.Attack2);
        }
        else if (m.Strikes == 0 || ++m.Step >= 17)
            m.SetState(SoldierState.Done);
    }
}
