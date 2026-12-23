namespace Langrisser.Rules;

// Falling (state 5): pictures only, but a fallen soldier is still the goal of weapons in the air.
public sealed partial class Fight
{
    const int DebrisAngle = 60;

    void Fall(Soldier m)
    {
        if (m.Mount != null)
        {
            if (m.Mount.Hp == 0)                            // he sits on his mount until it falls
                ThrownBack(m);
            return;
        }
        if (m.Style is AttackStyle.GhostFlyer or AttackStyle.GhostCharge && m.Number != 0)
            return;
        switch (AttackKinds.FallOf(m.Kind))
        {
            case FallStyle.Explodes: Explode(m); break;
            case FallStyle.Crumbles: Crumble(m); break;
            case FallStyle.FourPieces: FallToPieces(m); break;
            case FallStyle.Blinks: Blink(m); break;
            default: ThrownBack(m); break;
        }
    }

    /// <summary>0x0602EF28, 0x0602EE00: in an arc, then lying on the ground for a while</summary>
    void ThrownBack(Soldier m, int up = 0)
    {
        if (m.JustEntered)
            m.Enter(SoldierState.Falling, Motion.Fall);
        if (m.Step == 0)
        {
            (m.FallSpeedX, m.FallSpeedY) = Data.Throw(5, 60);
            if (!m.HomeFacesLeft)
                m.FallSpeedX = -m.FallSpeedX;
            m.FallY = (m.Y - up) * 16;
            m.StepsOnGround = 0;
        }
        m.Step = m.Step + 1 & 255;
        if (m.StepsOnGround > 0)
        {
            if (++m.StepsOnGround > 42)
                m.Enter(SoldierState.Gone, Motion.Stand);
            return;
        }
        Shove(m, m.FallSpeedX / 16);
        m.FallY += m.FallSpeedY;
        m.FallSpeedY += 3;
        m.Y = m.FallY / 16;
        int ground = Stage.GroundAt(m.X);
        if (ground >= m.Y)
            return;
        m.Y = ground;
        if (m.FallSpeedY >= 0)
            m.StepsOnGround = 1;
    }

    void Explode(Soldier m)
    {
        if (!m.JustEntered)
        {
            ThrownBack(m, up: 8);
            return;
        }
        m.Enter(SoldierState.Falling, Motion.Fall);
        Blast(m.Flies, m, m.X, m.Y, m.Z);
    }

    /// <summary>0x0602F0B4: three rows of pieces, shorter towards the top</summary>
    void Crumble(Soldier m)
    {
        m.Enter(SoldierState.Falling, Motion.Fall);
        int half = m.Width >> 1;
        for (int row = 0; row < 3; row++)
        {
            int count = row == 0 ? half : Math.Max(1, half - 4 * row);
            for (int i = 0; i < count; i++)
                ScatterPiece(m, m.X - m.Width + 8 * row + 4 * i, m.Y - 6 * row);
        }
        m.Enter(SoldierState.Gone, Motion.Stand);
    }

    /// <summary>0x0602F1DC</summary>
    void FallToPieces(Soldier m)
    {
        m.Enter(SoldierState.Falling, Motion.Fall);
        int half = m.Width / 2;
        for (int i = 0; i < 2; i++)
            ScatterPiece(m, m.X - m.Width + m.Width / 4 + half * i, m.Y);
        for (int i = 0; i < 2; i++)
            ScatterPiece(m, m.X - half + half * i, m.Y - 8);
        m.Enter(SoldierState.Gone, Motion.Stand);
    }

    /// <summary>0x06035E5C. Without a free slot it uses no random numbers.</summary>
    void ScatterPiece(Soldier m, int x, int y)
    {
        if (!HasFreeSlot)
            return;
        int depth = Random(16) - 8, angle = DebrisAngle + Random(60), power = Random(3) + 2;
        Add(new Debris(this, m, x, y, m.Z + depth, Data.Throw(power, angle)));
    }

    /// <summary>0x0602F290: huge ones flicker while explosions go off all over the body</summary>
    void Blink(Soldier m)
    {
        if (m.JustEntered)
            m.Enter(SoldierState.Falling, Motion.Fall);
        m.Step += 2;
        if (m.Step >= 120)
            m.Enter(SoldierState.Gone, Motion.Stand);
        else if (m.Step < 90 && (m.Step & 31) == 0)
        {
            int x = m.X - m.Width + Random(Math.Max(1, 2 * m.Width)), y = m.Y - Random(Math.Max(1, m.Height));
            Blast(true, m, x, y, m.Z);
        }
    }
}
