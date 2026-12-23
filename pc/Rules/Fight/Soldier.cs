namespace Langrisser.Rules;

/// <summary>What a soldier is about (+6 of the original's record). Attack2 is shooting, or the rest after a spell.</summary>
public enum SoldierState { Waiting, Attack, Attack2, Done, Struck, Falling, WalkingHome, Gone }

/// <summary>Which of the figure's motions to show (+43).</summary>
public enum Motion { Stand, Walk, Attack, Struck, Fall, Push }

/// <summary>
/// One of the 20 figures of a fight (56 bytes at 0x060A4C70): 0 to 9 the attacker's on the left, 10 to 19 the defender's.
/// </summary>
public sealed class Soldier
{
    internal Soldier(int index, FightParty party)
    {
        (Index, Party) = (index, party);
        FacesLeft = HomeFacesLeft = Side == 1;
    }

    public int Index { get; }
    /// <summary>0 the attacker's side, 1 the defender's.</summary>
    public int Side => Index / 10;
    /// <summary>0 to 9 within the side.</summary>
    public int Number => Index % 10;
    public FightParty Party { get; }
    public int Class => Party.Side.Class;

    public int Hp { get; internal set; }
    /// <summary>Blows left.</summary>
    public int Strikes { get; internal set; }
    /// <summary>Kind of attack, 0 to 75.</summary>
    public int Kind { get; internal set; }
    public AttackStyle Style { get; private set; }
    public SoldierState State { get; internal set; }

    /// <summary>Middle of the feet. Y grows downwards, Z is the depth.</summary>
    public int X { get; internal set; }
    public int Y { get; internal set; }
    public int Z { get; internal set; }
    public int GoalX { get; internal set; }
    public int GoalY { get; internal set; }
    public int GoalZ { get; internal set; }
    public int HomeX { get; internal set; }
    public int HomeY { get; internal set; }
    public int HomeZ { get; internal set; }
    public int Width { get; internal set; }
    public int Height { get; internal set; }
    public bool Flies { get; internal set; }
    /// <summary>Stands on a mirrored background, where depth slants the other way.</summary>
    public bool Mirrored { get; internal set; }

    /// <summary>Where the feet are on the picture.</summary>
    public int ScreenX => X + Stage.Slant(Z, Mirrored);
    public int ScreenY => Y - Z;

    public bool FacesLeft { get; internal set; }
    public bool HomeFacesLeft { get; internal set; }
    /// <summary>The original draws a figure turned to its enemy's side except while it charges (0x06035FF0).</summary>
    public bool DrawnFacingLeft => Charging ? FacesLeft : HomeFacesLeft;

    public Motion Motion { get; internal set; }
    /// <summary>Steps within the state.</summary>
    public int Step { get; internal set; }
    /// <summary>The state was just set, its beginning is still to be done.</summary>
    public bool JustEntered { get; internal set; }
    /// <summary>The spell has begun.</summary>
    public bool HasCast { get; internal set; }
    /// <summary>Pixels a step.</summary>
    public int Speed { get; internal set; } = 8;
    /// <summary>Steps of pushing against an enemy; the blows fall after 21.</summary>
    public int Clash { get; internal set; }
    /// <summary>Cannot be knocked back and strikes without pushing first.</summary>
    public bool Charging { get; internal set; }
    /// <summary>Hits already decided but still in the air.</summary>
    public int Incoming { get; internal set; }
    public Soldier? Target { get; internal set; }

    /// <summary>The mount this figure is only the rider of (soldier 1 of some classes, 0 HP). It goes where the mount goes.</summary>
    public Soldier? Mount { get; internal set; }

    /// <summary>There is something to draw. The after-images of ghost styles (numbers 1 to 9) are left to the screen.</summary>
    public bool OnStage => (Hp > 0 || State == SoldierState.Falling) && !Blinking;
    /// <summary>Some figures flicker while they fall, away every other step from step 60 on (0x0602F290).</summary>
    bool Blinking => State == SoldierState.Falling && AttackKinds.FallOf(Kind) == FallStyle.Blinks && Step >= 60 && (Step & 2) == 0;

    internal int SpeedCount { get; set; }
    /// <summary>The motion to return to after pushing.</summary>
    internal Motion SavedMotion { get; set; }
    /// <summary>Flight of a fallen soldier, position and speed in 1/16 pixels.</summary>
    internal int FallY { get; set; }
    internal int FallSpeedX { get; set; }
    internal int FallSpeedY { get; set; }
    internal int StepsOnGround { get; set; }

    internal bool AtGoal => (X, Y, Z) == (GoalX, GoalY, GoalZ);
    internal bool AtHome => X == HomeX;

    internal void SetKind(int kind) => (Kind, Style) = (kind, AttackKinds.StyleOf(kind));

    /// <summary>The state's own function does the rest the next time it is called.</summary>
    internal void SetState(SoldierState state) => (State, JustEntered) = (state, true);

    /// <summary>0x0602E0DC</summary>
    internal void StartMotion(Motion motion)
    {
        Motion = motion;
        JustEntered = false;
        Step = Speed = SpeedCount = 0;
    }

    internal void Enter(SoldierState state, Motion motion)
    {
        State = state;
        StartMotion(motion);
    }

    internal void Stop() => Speed = SpeedCount = 0;
    internal void HeadHome() => (GoalX, GoalY, GoalZ) = (HomeX, HomeY, HomeZ);
    internal void FaceHome() => FacesLeft = HomeFacesLeft;
    internal void TurnTo(Soldier enemy) => FacesLeft = X >= enemy.X;

    internal int DistanceTo(Soldier o) => Math.Abs(X - o.X) + Math.Abs(Y - o.Y) + Math.Abs(Z - o.Z);
    /// <summary>0x0602E3D4. Depth does not matter.</summary>
    internal bool Touches(Soldier enemy) =>
        Math.Abs(Y - enemy.Y) <= enemy.Height && 2 * Math.Abs(X - enemy.X) - Width - enemy.Width < 1;
}
