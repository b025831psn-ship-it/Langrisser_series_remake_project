namespace Langrisser.Rules;

// What a soldier does in one step, by state and kind of attack (0x06031870, table 0x06074288).
public sealed partial class Fight
{
    void Act(Soldier m)
    {
        switch (m.State)
        {
            case SoldierState.Waiting: WaitForTurn(m); break;
            case SoldierState.Struck: KnockedBack(m); break;
            case SoldierState.Falling: Fall(m); break;
            case SoldierState.WalkingHome or SoldierState.Gone: break;
            default:
                if (IsIdle(m))
                {
                    m.HasCast = true;
                    m.StartMotion(Motion.Walk);
                }
                else if (m.State == SoldierState.Done || m.State == SoldierState.Attack && AttackKinds.IsShooter(m.Style))
                    ReturnHome(m);
                else
                    Attack(m);
                break;
        }
    }

    static bool IsIdle(Soldier m) => m.Style == AttackStyle.None
        || m.Style == AttackStyle.Flash && m.State == SoldierState.Done
        || m.Style == AttackStyle.Vanish && m.State != SoldierState.Attack;

    void Attack(Soldier m)
    {
        bool first = m.State == SoldierState.Attack;        // otherwise Attack2
        switch (m.Style)
        {
            case AttackStyle.Infantry when first: Infantry(m); break;
            case AttackStyle.Cavalry when first: Cavalry(m); break;
            case AttackStyle.Beam when first: CastBeam(m); break;
            case AttackStyle.Infantry or AttackStyle.Cavalry or AttackStyle.Beam: ReturnHome(m); break;
            case AttackStyle.Flyer: Flyer(m); break;
            case AttackStyle.GhostFlyer when first: GhostFlyer(m); break;
            case AttackStyle.GhostCharge when first: GhostCharge(m); break;
            case AttackStyle.GhostFlyer or AttackStyle.GhostCharge: GhostRest(m); break;
            case AttackStyle.Vanish: Vanish(m); break;
            case AttackStyle.Arrow when m.Party.Side.Troop || m.Kind < 15: TroopArcher(m); break;
            case AttackStyle.Arrow: CommanderArcher(m); break;
            case AttackStyle.Bolt: BoltThrower(m); break;
            case AttackStyle.HomingBolt: HomingCaster(m); break;
            case AttackStyle.Fireball when !first: FireballCaster(m); break;
            case AttackStyle.Fireball: Rest(m); break;
            case AttackStyle.Swarm or AttackStyle.Volley: SwarmCaster(m); break;
            case var _ when first: CastSpell(m); break;
            case AttackStyle.Wave: WaveCaster(m); break;
            case AttackStyle.Lightning: Rest(m, 28); break;
            default:
                if (m.Kind == 48)
                    m.Charging = true;
                Rest(m);
                break;
        }
    }

    /// <summary>State 0: soldiers start one after the other, by number.</summary>
    void WaitForTurn(Soldier m)
    {
        bool shooter = AttackKinds.IsShooter(m.Style), fireball = m.Style == AttackStyle.Fireball;
        if (m.Kind == 3)
        {
            m.SetState(SoldierState.Attack);
            Act(m);
            return;
        }
        if (m.Kind is 48 or 49)
            m.Charging = true;
        if (m.Strikes == 0)
        {
            m.SetState(fireball ? SoldierState.Attack : SoldierState.Done);
            return;
        }
        if (Time < m.Number * (fireball ? 4 : shooter ? 8 : 2))
            return;
        m.SetState(fireball || shooter ? SoldierState.Attack2 : SoldierState.Attack);
        Act(m);
    }

    /// <summary>State 4: pushed back for four steps, then in turn again.</summary>
    void KnockedBack(Soldier m)
    {
        bool keepsMotion = m.Kind is 47 or 49;
        if (m.JustEntered && keepsMotion)
            (m.JustEntered, m.Step) = (false, 0);
        else if (m.JustEntered)
            m.Enter(SoldierState.Struck, Motion.Struck);
        if (m.Step < 4)
        {
            int dx = Data.KnockBack(m.Step, light: m.Kind == 49);
            Shove(m, m.FacesLeft ? dx : -dx);
            m.Step++;
            int ground = Stage.GroundAt(m.X);
            if (!m.Flies || ground < m.Y)
                m.Y = ground;
        }
        else if (keepsMotion)
            m.SetState(SoldierState.Waiting);
        else if (m.Kind == 10)
            m.SetState(SoldierState.Attack);
        else
            m.Enter(SoldierState.Waiting, Motion.Stand);
    }

    void ReturnHome(Soldier m)
    {
        if (m.JustEntered)
        {
            m.Enter(SoldierState.Done, Motion.Stand);
            m.HasCast = true;
            m.HeadHome();
        }
        int speed = AttackKinds.ReturnSpeed(m.Style);
        if (speed != 0 && m.X == m.GoalX)
            m.FaceHome();
        if (m.Clash != 0)
            return;
        m.StartMotion(m.X != m.GoalX || m.Z != m.GoalZ ? Motion.Walk : Motion.Stand);
        m.Speed = speed;
        Move(m);
        if (speed == 0)
            m.FaceHome();
    }

    static void Rest(Soldier m, int steps = 16)
    {
        if (++m.Step > steps)
            m.SetState(SoldierState.Done);
    }

    // ------------------------------------------------------------ close quarters

    /// <summary>0x0602F9E0: run after one enemy until he falls</summary>
    void Infantry(Soldier m)
    {
        if (m.JustEntered)
            m.Enter(SoldierState.Attack, Motion.Walk);
        if (m.Strikes == 0)
        {
            if (++m.Step > 20)
            {
                m.SetState(SoldierState.Done);
                ReturnHome(m);
            }
            return;
        }
        if (m.Speed < 3 && ++m.SpeedCount == 4)
            (m.Speed, m.SpeedCount) = (m.Speed + 1, 0);
        if (CurrentTarget(m) is { } enemy)
            RunAt(m, enemy, enemy.Width >> 1);
        else
            m.SetState(SoldierState.Done);
    }

    /// <summary>0x06030100: like infantry, invisible and at speed 6</summary>
    void Vanish(Soldier m)
    {
        if (m.JustEntered)
            m.Enter(SoldierState.Attack, Motion.Walk);
        Soldier? enemy = null;
        if (m.Strikes != 0)
        {
            m.Speed = 6;
            enemy = CurrentTarget(m);
        }
        if (enemy != null)
            RunAt(m, enemy, enemy.Width);
        else
            m.Enter(SoldierState.Done, Motion.Walk);
    }

    void RunAt(Soldier m, Soldier enemy, int gap)
    {
        if (m.Touches(enemy))
        {
            Exchange(m, enemy);
            return;
        }
        (m.GoalX, m.GoalY, m.GoalZ) = (enemy.X + (m.X <= enemy.X ? -gap : gap), enemy.Y, enemy.Z);
        Move(m);
    }

    /// <summary>Off to the far end of the stage.</summary>
    void StartCharge(Soldier m)
    {
        m.Enter(SoldierState.Attack, Motion.Walk);
        m.Speed = 1;
        m.Charging = true;
        m.GoalX = m.Side == 0 ? 312 : 8;
        m.GoalY = Stage.GroundAt(m.GoalX);
        m.GoalZ = m.Z;
    }

    static void Accelerate(Soldier m)
    {
        if (m.Speed == 0)
            m.Speed = 1;
        else if (m.Speed < 4 && ++m.SpeedCount == 2)
            (m.Speed, m.SpeedCount) = (m.Speed + 1, 0);
    }

    /// <summary>False when he stood at his goal already.</summary>
    bool Gallop(Soldier m)
    {
        m.Step = m.Step + 1 & 255;
        Dust(m);
        return MoveOn(m);
    }

    bool MoveOn(Soldier m)
    {
        _moved = false;
        Move(m);
        return _moved;
    }

    void ExchangeWithTouched(Soldier m)
    {
        if (m.Strikes != 0 && TouchedEnemy(m) is { } enemy)
            Exchange(m, enemy);
    }

    /// <summary>0x0602F69C: through to the far end and back, one exchange a step with the first enemy touched</summary>
    void Cavalry(Soldier m)
    {
        if (m.JustEntered)
            StartCharge(m);
        Accelerate(m);
        bool walks = Gallop(m);
        if (m.Step % 12 == 0)
            Hear(FightSound.Hooves);
        if (!walks)
        {
            if (m.AtHome)
            {
                m.FaceHome();
                m.Charging = false;
                m.SetState(SoldierState.Done);
                return;
            }
            m.HeadHome();
        }
        ExchangeWithTouched(m);
    }

    /// <summary>0x06030264: a commander's charge leaving after-images; strikes only on the way out</summary>
    void GhostCharge(Soldier m)
    {
        if (m.Number != 0)
            return;
        if (m.JustEntered)
            StartCharge(m);
        if (m.Speed < 5)
            m.Speed++;
        bool walks = Gallop(m);
        if (m.Step % 4 == 0)
            Hear(FightSound.FastHooves);
        if (!walks)
        {
            if (m.AtHome)
            {
                m.SetState(SoldierState.Attack2);
                return;
            }
            m.HeadHome();
            m.Strikes = 0;
        }
        ExchangeWithTouched(m);
    }

    static void GhostRest(Soldier m)
    {
        if (m.Number != 0)
            return;
        if (m.JustEntered)
            m.StartMotion(Motion.Walk);
        else if (++m.Step > 10)
        {
            m.FaceHome();
            m.Charging = false;
            m.SetState(SoldierState.Done);
        }
    }

    void Flyer(Soldier m) => FlyOutAndBack(m, SoldierState.Done);

    void GhostFlyer(Soldier m)
    {
        if (m.Number != 0)
            return;
        m.Step = (m.Step + 1) % 3;
        FlyOutAndBack(m, SoldierState.Attack2);
    }

    /// <summary>0x0602FB08: out and back at the height of the lowest enemy; stays on an enemy until he falls</summary>
    void FlyOutAndBack(Soldier m, SoldierState then)
    {
        Flap();
        if (m.JustEntered)
        {
            StartCharge(m);
            m.GoalY = EnemiesOf(m).Where(e => e.Hp > 0).Select(e => e.Y).DefaultIfEmpty(m.Y).Max();
        }
        Accelerate(m);
        if (m.Clash == 0 || m.Target is not { Hp: > 0 })
        {
            if (!MoveOn(m))
            {
                if (m.AtHome)
                {
                    m.SetState(then);
                    return;
                }
                m.HeadHome();
            }
            if (m.Strikes == 0 || TouchedEnemy(m) is not { } enemy)
                return;
            m.Target = enemy;
        }
        Exchange(m, m.Target);
    }

    /// <summary>0x0602F5AC: under the hooves of commanders and summoned creatures, not on background 6</summary>
    void Dust(Soldier m)
    {
        if (!m.Party.Summoned && m.Party.Side.Troop || Stage.LeftBackground == 6 || (m.Step & 1) != 0 || Random(10) <= 5)
            return;
        int y = m.Y + Random(3) - 1;
        Add(new Film(this, EffectKind.Dust, m, m.FacesLeft ? m.X + m.Width - 8 : m.X, y, m.Z));
    }
}
