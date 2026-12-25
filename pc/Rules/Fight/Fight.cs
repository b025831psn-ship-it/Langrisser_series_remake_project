namespace Langrisser.Rules;

/// <summary>The effects of fights, by the original's numbers. A scream belongs to the side of who falls.</summary>
public enum FightSound
{
    Windup = 7, FireAtFighter = 8, FireAtPoint = 9, Clash = 12, Shot = 13, FastHooves = 14, Hooves = 15, Wings = 16, Cry = 17,
    GroundBlast = 18, AirBlast = 20, Thunder = 23, Laser = 24, Swarm = 25, Scream = 100,
}

/// <param name="By">Who falls, for a scream.</param>
public readonly record struct Noise(FightSound Sound, Soldier? By = null);

/// <summary>A blow that fell in this step, only for pictures the original does not have.</summary>
/// <param name="Shot">The weapon from the air that brought it.</param>
public readonly record struct Blow(Soldier? By, Soldier Enemy, bool Hit, Effect? Shot = null);

/// <summary>
/// One fight (0x060381D0), step for step as the original plays it. Checked against tools/fight_model.py, which has been
/// compared with the original program itself; docs/program/06.md and 07.md describe the rules.
/// <para>
/// Each side has up to ten soldiers on a stage 320 pixels wide. In a step (0x0603819C) first the soldiers move and strike,
/// number 0 to 19, then the effects (arrows, magic, explosions: 80 slots) are updated, slot 0 to 79. The fight is over when
/// no effect is left and every living soldier has finished. Nothing is decided in advance: who gets to strike follows from
/// who reaches whom first.
/// </para>
/// <para>
/// Pictures are part of the calculation in two ways: they use random numbers of the one generator the rules use, and they
/// take effect slots (a new effect in a lower slot than its maker starts one step later). Do not leave them out.
/// </para>
/// <code>
/// rules:   var result = new Fight(tables, attacker, defender, distance, (terrainA, terrainD), rng, animation, fixes).Play();
/// screen:  while (fight.MarchIn()) draw();   while (!fight.Over) { fight.Step(); draw(); }   one step = 1/60 second
/// </code>
/// </summary>
public sealed partial class Fight
{
    public const int EffectSlots = 80, DefaultStepLimit = 20000;
    const int SoldiersPerSide = 10;
    /// <summary>Place of the defending commander among the <see cref="Soldiers"/>.</summary>
    public const int FirstOfDefender = SoldiersPerSide;

    readonly Effect?[] _effects = new Effect?[EffectSlots];
    readonly Rng _rng;
    readonly Fixes _fixes;
    bool _sceneReady;
    /// <summary>Somebody moved since this was cleared (0x060A0100).</summary>
    bool _moved;

    /// <param name="distance">Cells between the two; anything but 1 is a fight at a distance on a split screen.</param>
    /// <param name="terrains">Terrain under the attacker and the defender.</param>
    /// <param name="animation">False = the game's option "no fight scene" (0x0609C970 = 0). The same steps, but nobody
    /// marches in, waiting uses no random numbers and nothing is drawn, which matters to the rays of kinds 43, 44, 54.</param>
    public Fight(GameTables tables, FightSide attacker, FightSide defender, int distance, (int Attacker, int Defender) terrains,
        Rng rng, bool animation = true, Fixes? fixes = null)
    {
        _rng = rng;
        _fixes = fixes ?? Fixes.None;
        Data = new FightData(tables);
        Animation = animation;
        Attacker = new FightParty(attacker, tables, Data);
        Defender = new FightParty(defender, tables, Data);
        Stage = new Stage(Data, distance != 1, terrains.Attacker, terrains.Defender);
        Soldiers = [.. Enumerable.Range(0, 2 * SoldiersPerSide).Select(i => new Soldier(i, i < SoldiersPerSide ? Attacker : Defender))];
        var (attackerFar, defenderFar) = ChooseStances();
        Place(0, attackerFar);
        Place(1, defenderFar);
    }

    internal FightData Data { get; }
    public FightParty Attacker { get; }
    public FightParty Defender { get; }
    public Stage Stage { get; }
    public bool Animation { get; }
    /// <summary>Always 20: 0 to 9 the attacker's, 10 to 19 the defender's. Draw those with <see cref="Soldier.OnStage"/>.</summary>
    public IReadOnlyList<Soldier> Soldiers { get; }
    /// <summary>The live effects, by slot.</summary>
    public IEnumerable<Effect> Effects => _effects.OfType<Effect>();
    /// <summary>Steps fought so far (0x060A50D4).</summary>
    public int Time { get; private set; }

    /// <summary>
    /// The whole fight, or what is left of it. The original has fights that never end (see <see cref="Fixes"/> 1 and 2, and
    /// class 210, which cannot attack): those stop at the limit, with the HP lost up to then and Ended = false.
    /// </summary>
    public FightResult Play(int stepLimit = DefaultStepLimit)
    {
        while (MarchIn()) { }
        while (!Over && Time < stepLimit)
            Step();
        return new(Attacker.Lost, Defender.Lost, Over);
    }

    /// <summary>
    /// 0x06037838: one step of the attacker's walk to his places before the fight; true while it is not finished. Only a
    /// picture, but every step uses a random number. Nothing to do without animation.
    /// </summary>
    public bool MarchIn()
    {
        _noises.Clear();
        _blows.Clear();
        if (!Animation || HasMarchedIn)
            return false;
        if (!_sceneReady)
            WaitForScreen();                                // while the scene is being set up
        _sceneReady = true;
        _moved = false;
        foreach (var m in Soldiers)
            if (m.Hp > 0)
                Move(m);
        FollowMounts();
        WaitForScreen();
        HasMarchedIn = !_moved;
        return _moved;
    }

    public bool HasMarchedIn { get; private set; }

    /// <summary>0x0603819C. Whatever is left of the walk to the places is done first.</summary>
    public void Step()
    {
        while (MarchIn()) { }
        _noises.Clear();
        _blows.Clear();
        foreach (var m in Soldiers)
            if (m.Hp > 0 || m.State == SoldierState.Falling)
                Act(m);
        _sprites = 0;
        for (int i = 0; i < EffectSlots; i++)
            _effects[i]?.Advance();
        FollowMounts();
        if (Animation)
            WaitForScreen();
        Time++;
    }

    bool _leaving;

    /// <summary>
    /// 0x060381D0 after the fight: one step of everybody's way back to his place; true while somebody walks or falls. Only a
    /// picture. The fallen have to be gone before it ends.
    /// </summary>
    public bool WalkHome()
    {
        _noises.Clear();
        _blows.Clear();
        if (!_leaving)
            foreach (var m in Soldiers.Where(m => m.Hp > 0))
            {
                m.HeadHome();
                m.State = SoldierState.WalkingHome;
                m.StartMotion(Motion.Walk);
            }
        _leaving = true;
        foreach (var m in Soldiers)
            if (m.State == SoldierState.Falling)
                Act(m);
            else if (m.State == SoldierState.WalkingHome)
                WalkHomeForGood(m);
        _sprites = 0;
        for (int i = 0; i < EffectSlots; i++)
            _effects[i]?.Advance();
        FollowMounts();
        Time++;
        return Soldiers.Any(m => m.Hp > 0 ? m.State != SoldierState.Gone : m.State == SoldierState.Falling && m.Mount == null);
    }

    /// <summary>0x0602F380, 0x0602F428</summary>
    void WalkHomeForGood(Soldier m)
    {
        if (m.Flies)
            Flap();
        m.Speed = 3;
        m.Charging = true;                                  // turned the way he goes
        if (MoveOn(m))
            return;
        m.Charging = false;
        m.FaceHome();
        m.Enter(SoldierState.Gone, Motion.Stand);
    }

    /// <summary>0x060375C4</summary>
    public bool Over => _leaving || Time > 0 && Array.TrueForAll(_effects, e => e == null) && Soldiers.All(m => m.Hp == 0 ||
        m.State is SoldierState.Done or SoldierState.Falling or SoldierState.Gone);

    /// <summary>0x0601E874 turns the generator once each call.</summary>
    void WaitForScreen() => _rng.Next();
    internal int Random(int n) => _rng.Next(n);
    internal bool Fixed(int fix) => _fixes[fix];

    // ------------------------------------------------------------ sounds

    readonly List<Noise> _noises = [];
    bool _flapped;

    /// <summary>What is to be heard in this step.</summary>
    public IReadOnlyList<Noise> Noises => _noises;

    readonly List<Blow> _blows = [];
    /// <summary>Who was struck in this step, or warded a blow off.</summary>
    public IReadOnlyList<Blow> Blows => _blows;
    internal void Note(Blow blow) => _blows.Add(blow);

    internal void Hear(FightSound sound) => _noises.Add(new(sound));

    /// <summary>0x0602F3DC: all wings of both sides beat together, once in 32 steps.</summary>
    void Flap()
    {
        bool beat = (Time & 16) == 0;
        if (beat && !_flapped)
            Hear(FightSound.Wings);
        _flapped = beat;
    }

    // ------------------------------------------------------------ preparation

    /// <summary>0x060376A4: does each side use its attack from afar (true) or for close quarters?</summary>
    (bool Attacker, bool Defender) ChooseStances()
    {
        if (Stage.Split)
            return (true, true);
        FightParty a = Attacker, d = Defender;
        // ORIGINAL BUG: the attacker's wall is looked up with the right background of the last fight at a distance
        // (0x060A5374), which is never a wall, instead of the background of this fight. So it never counts.
        bool wallA = Fixed(Fixes.AttackerOnWall) && Data.WallStops(a.Figure, Stage.LeftBackground);
        bool wallD = Data.WallStops(d.Figure, Stage.LeftBackground);
        if (d.Side.CanStrike)
            return (wallA || a.Side.HasBow || d.Flies || wallD, wallD || d.Side.HasBow || a.Flies || wallA);
        // ORIGINAL BUG: against a target that cannot strike the attacker looks whether HE flies, not the target. Infantry
        // then runs under a sleeping flyer without ever touching it, and the fight never ends.
        return (wallA || a.Side.HasBow || (Fixed(Fixes.SleepingFlyer) ? d : a).Flies, false);
    }

    /// <summary>0x060378A4: the soldiers of one side</summary>
    void Place(int side, bool far)
    {
        var party = side == 0 ? Attacker : Defender;
        var men = Soldiers.Skip(SoldiersPerSide * side).Take(SoldiersPerSide).ToArray();
        DealHp(party, men);
        int row = FirstPlaceOf(party.Side.Class, side, Stage);
        foreach (var m in men.TakeWhile(m => m.Hp > 0))
        {
            var (x, z) = Data.Place(row + m.Number);
            m.Mirrored = Stage.Mirrored(side);
            if (side == 1)
                x = (m.Mirrored ? 0x158 : 0x160) - x;
            else if (m.Mirrored)
                x -= 16;
            int y = Stage.GroundAt(x);
            if (party.Flies)
                y = Math.Min(y, 72);
            (m.X, m.Y, m.Z) = (m.HomeX, m.HomeY, m.HomeZ) = (x, y, z);
            m.HeadHome();
            m.Flies = party.Flies;
            SetFigure(m, party.Figure, far);
            if (side == 0 && !Stage.Split && Animation)
                m.X -= 0xB8;                                // comes marching in
        }
        if (!party.Side.Petrified && Data.MountOf(party.Side.Class) is { } mount)
            MakeRider(men[0], men[1], mount, far);
    }

    /// <summary>A troop's HP are dealt round one by one, one strike with each; a commander has all himself.</summary>
    static void DealHp(FightParty party, Soldier[] men)
    {
        var side = party.Side;
        if (!side.Troop)
        {
            (men[0].Hp, men[0].Strikes) = (side.Hp, side.StrikesOrUsual);
            return;
        }
        for (int i = 0; i < side.Hp; i++)
        {
            men[i % party.Men].Hp++;
            if (side.CanStrike)
                men[i % party.Men].Strikes++;
        }
    }

    /// <summary>Huge figures stand further back, on a wall somewhere else.</summary>
    internal static int FirstPlaceOf(int cls, int side, Stage stage) => cls switch
    {
        43 or 94 or 95 or 193 or 199 or 200 or 225 or 227 =>
            stage.GroundAt(side == 0 ? 0 : Stage.Width - 1) == Stage.Bottom ? 10 : 11,
        91 or 194 => 10,
        _ => 0,
    };

    static void SetFigure(Soldier m, Figure figure, bool far)
    {
        (m.Width, m.Height) = (figure.Width, figure.Height);
        m.SetKind(figure.Kind(far));
    }

    /// <summary>Of a mount and its rider soldier 0 is the one that fights, soldier 1 is only a second picture.</summary>
    static void MakeRider(Soldier fighter, Soldier rider, Figure mount, bool far)
    {
        rider.SetKind(fighter.Kind);
        rider.Hp = rider.Strikes = 0;
        rider.State = SoldierState.Falling;
        (rider.X, rider.Y, rider.Z) = (fighter.X, fighter.Y, fighter.Z);
        (rider.Width, rider.Height) = (fighter.Width, fighter.Height);
        (rider.Flies, rider.Mirrored) = (fighter.Flies, fighter.Mirrored);
        rider.Mount = fighter;
        SetFigure(fighter, mount, far);
    }

    /// <summary>0x06036418. Picture only.</summary>
    void FollowMounts()
    {
        foreach (var rider in Soldiers)
            if (rider.Mount is { Hp: > 0 } mount)
            {
                (rider.X, rider.Y) = (mount.X, mount.Y);
                (rider.FacesLeft, rider.HomeFacesLeft, rider.Charging) = (mount.FacesLeft, mount.HomeFacesLeft, mount.Charging);
            }
    }

    // ------------------------------------------------------------ effects

    /// <summary>Pictures drawn in this step; the original has room for 40.</summary>
    int _sprites;

    /// <summary>
    /// 0x06031A14: into the first free slot. The original does not check for "none free"; here the effect is dropped.
    /// </summary>
    internal void Add(Effect effect)
    {
        int slot = Array.IndexOf(_effects, null);
        if (slot >= 0)
            Put(effect, slot);
    }

    internal bool HasFreeSlot => Array.IndexOf(_effects, null) >= 0;
    internal void Put(Effect effect, int slot) => (_effects[slot], effect.Slot) = (effect, slot);
    internal void Remove(Effect effect) => _effects[effect.Slot] = null;

    /// <summary>0x060319D0: is there room for one more picture? None at all without animation.</summary>
    internal bool TakeSprite()
    {
        if (!Animation || _sprites >= 40)
            return false;
        _sprites++;
        return true;
    }
    internal void GiveSpriteBack() => _sprites--;

    /// <summary>An explosion that hurts nobody: 0x06031E04 in the air, 0x06031DA8 on the ground.</summary>
    internal void Blast(bool inAir, Soldier? by, int x, int y, int z)
    {
        Add(new Film(this, inAir ? EffectKind.AirBlast : EffectKind.GroundBlast, by, x, y, z));
        Hear(inAir ? FightSound.AirBlast : FightSound.GroundBlast);
    }

    internal Soldier[] EnemiesOf(Soldier m) => m.Side == 0 ? DefendersMen : AttackersMen;
    internal Soldier? FirstEnemyOf(Soldier m) => Array.Find(EnemiesOf(m), e => e.Hp > 0);
    Soldier[] AttackersMen => field ??= [.. Soldiers.Take(SoldiersPerSide)];
    Soldier[] DefendersMen => field ??= [.. Soldiers.Skip(SoldiersPerSide)];

    /// <summary>Length of the laser, for both sides together (0x060A11A0). See <see cref="Laser"/>.</summary>
    internal int SharedLaserLength { get; set; }
}
