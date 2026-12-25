namespace Langrisser.Rules;

// Single blows: who hits whom, and moving about to get there.
public sealed partial class Fight
{
    const int PushingSteps = 21;

    /// <summary>
    /// 0x0602E4AC: does this blow hit? 1/36 surely, 1/36 surely not. Once the expected number of hits has been used up a
    /// blow must pass the test twice.
    /// </summary>
    bool Roll(Soldier m)
    {
        var party = m.Party;
        if (Random(36) != 0)
        {
            if (!PassesTest(party.Side))
                return false;
            if (party.Expected != 0)
                party.Expected--;
            else if (!PassesTest(party.Side))
                return false;
        }
        return Random(36) != 1;
    }

    bool PassesTest(FightSide side) => Random(side.Base) <= side.Hit;

    internal void LoseHp(Soldier m)
    {
        m.Hp = m.Hp - 1 & 255;
        m.Party.Damage++;
        if (m.Hp == 0)
        {
            m.SetState(SoldierState.Falling);
            _noises.Add(new(FightSound.Scream, m));         // 0x06038A14
        }
        else if (!m.Charging)
            m.SetState(SoldierState.Struck);
    }

    /// <summary>0x0602E78C: in body contact. Does not ask whether m himself still stands.</summary>
    void Strike(Soldier m, Soldier enemy)
    {
        if (m.Strikes == 0 || !AttackKinds.StrikesInContact(m.Kind))
            return;
        bool hit = Roll(m);
        m.Strikes--;
        if (hit)
            LoseHp(enemy);
        Note(new(m, enemy, hit));
        if (!hit || enemy.Hp != 0)
            Hear(FightSound.Clash);
    }

    /// <summary>
    /// 0x0602E838: m has reached enemy. Unless one of them is charging they push for a while; then m strikes once and
    /// enemy strikes back once, even if m's blow has just felled him.
    /// </summary>
    void Exchange(Soldier m, Soldier enemy)
    {
        if (enemy.Hp == 0)
            return;
        if (!m.Charging)
            m.Stop();
        if (!enemy.Charging)
            enemy.Stop();
        if (!m.Charging && !enemy.Charging)
        {
            if (m.Clash == 0)
                StartPushing(m, enemy);
            if (m.Clash < PushingSteps)
            {
                PushAbout(m, enemy);
                return;
            }
        }
        StopPushing(m);
        StopPushing(enemy);
        Strike(m, enemy);
        Strike(enemy, m);
    }

    static void StartPushing(Soldier m, Soldier enemy)
    {
        foreach (var a in (ReadOnlySpan<Soldier>)[m, enemy])
        {
            if (a.Motion != Motion.Push)
                a.SavedMotion = a.Motion;
            a.StartMotion(Motion.Push);
        }
        enemy.Target = m;
    }

    /// <summary>Both sway together, eight steps to one side, eight to the other.</summary>
    void PushAbout(Soldier m, Soldier enemy)
    {
        int dx = Random(2) + 1;
        if ((m.Clash & 8) != 0)
            dx = -dx;
        if (m.Y != enemy.Y)
            dx /= 2;
        foreach (var a in (ReadOnlySpan<Soldier>)[m, enemy])
        {
            Shove(a, dx);
            a.Clash++;
            if (!a.Flies)
                a.Y = Stage.GroundAt(a.X);
        }
    }

    static void StopPushing(Soldier m)
    {
        if (m.Motion == Motion.Push)
            m.StartMotion(m.SavedMotion);
        m.Clash = 0;
    }

    /// <summary>0x0602EA44: one blow of an area spell; m may already have fallen.</summary>
    internal void SpellBlow(Soldier m, Soldier enemy)
    {
        if (enemy.Hp == 0 || m.Strikes == 0)
            return;
        bool hit = Roll(m);
        m.Strikes--;
        if (!enemy.Charging)
            enemy.Stop();
        if (hit)
        {
            LoseHp(enemy);
            Note(new(null, enemy, true));
        }
    }

    /// <summary>One blow on the living enemy with the lowest number; false if there is nothing to do.</summary>
    internal bool SpellBlowOnFirst(Soldier m)
    {
        if (m.Strikes == 0 || FirstEnemyOf(m) is not { } enemy)
            return false;
        SpellBlow(m, enemy);
        return true;
    }

    /// <summary>0x06031A7C: as many blows on every enemy as he has HP</summary>
    internal void StrikeAll(Soldier m)
    {
        m.Charging = false;
        foreach (var e in EnemiesOf(m))
        {
            if (e.Hp == 0)
                continue;
            Blast(e.Flies, e, e.X, e.Y, e.Z);
            for (int blows = e.Hp; blows > 0; blows--)
                SpellBlow(m, e);
        }
    }

    // ------------------------------------------------------------ moving and aiming

    /// <summary>0x0602E2D0: sideways, unless that would leave the screen</summary>
    static void Shove(Soldier m, int dx)
    {
        int x = m.X + dx;
        int edge = x + (dx < 0 ? -m.Width : m.Width) + (m.Mirrored ? m.Z : -m.Z) - 8;
        if (edge is >= 0 and <= 304)
            m.X = x;
    }

    /// <summary>0x0602EC24: as many pixels towards the goal as the speed says</summary>
    void Move(Soldier m)
    {
        for (int i = 0; i < m.Speed; i++)
        {
            MoveSideways(m);
            int dz = m.GoalZ - m.Z;
            if (dz == 0)
                continue;
            _moved = true;
            if (Math.Abs(m.GoalX - m.X) >> 3 < Math.Abs(dz))
                m.Z += Math.Sign(dz);
        }
        if (m.Flies && m.Speed != 0 && m.Y != m.GoalY)
            Climb(m);
        if (m.AtGoal)
            m.FaceHome();
    }

    void MoveSideways(Soldier m)
    {
        if (m.X == m.GoalX)
            return;
        _moved = true;
        int ground = Stage.GroundAt(m.X);
        if (!m.Flies && m.Y != ground)                      // a step up or down costs a pixel
            m.Y += Math.Sign(ground - m.Y);
        else
        {
            m.FacesLeft = m.X > m.GoalX;
            m.X += m.FacesLeft ? -1 : 1;
        }
    }

    void Climb(Soldier m)
    {
        _moved = true;
        int dy = m.GoalY - m.Y, v = dy >= 0 ? m.Speed : -m.Speed;
        if (Math.Abs(dy) <= Math.Abs(m.GoalX - m.X))
            v /= 2;
        if (Math.Abs(dy) < v)                               // sic: never true on the way up, which may overshoot
            v = dy;
        m.Y = Math.Min(m.Y + v, Stage.GroundAt(m.X));
    }

    Soldier? TouchedEnemy(Soldier m) => Array.Find(EnemiesOf(m), e => e.Hp > 0 && m.Touches(e));

    /// <summary>
    /// 0x0602E6A8, shooting 0x0602E5B8: the first enemy in the same row, else a near one. A shooter passes over enemies
    /// who will fall anyway from what is already in the air.
    /// </summary>
    Soldier? Choose(Soldier m, bool shooting = false)
    {
        Soldier? best = null;
        int bestDistance = 0;
        foreach (var e in EnemiesOf(m))
        {
            if (e.Hp == 0 || shooting && e.Incoming >= e.Hp)
                continue;
            int distance = m.DistanceTo(e);
            if (best != null && !IsBetterThan(best))
                continue;
            (best, bestDistance) = (e, distance);

            bool IsBetterThan(Soldier old) => !(old.Z == e.Z && distance > bestDistance)
                && old.Z != m.Z && (e.Z == m.Z || distance <= bestDistance);
        }
        return m.Target = best;
    }

    /// <summary>The enemy to go for: the old one until he falls.</summary>
    Soldier? CurrentTarget(Soldier m) => m.Target is { Hp: > 0 } ? m.Target : Choose(m);

    /// <summary>0x0602E9F8: a shot is decided when it leaves; the HP are lost when it arrives.</summary>
    bool AimAndRoll(Soldier m, Soldier enemy)
    {
        bool hit = enemy.Hp != 0 && m.Strikes != 0 && Roll(m);
        if (hit)
            enemy.Incoming++;
        return hit;
    }
}
