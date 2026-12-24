namespace Langrisser.Rules;

/// <summary>A bolt of the magic arrow on the stage: where part 0, 1 or 2 (the bolt and its tail) has its place.</summary>
public readonly record struct SceneBolt(int X, int Y, int Part);

/// <summary>One sixtieth of a second on the stage.</summary>
/// <param name="X">The feet of the caster on the picture, as <see cref="Soldier.ScreenX"/>.</param>
/// <param name="Motion">Set in the picture in which a motion begins, otherwise null.</param>
public sealed record ScenePicture(int X, int Y, Motion? Motion, SpellPicture Spell, IReadOnlyList<SceneBolt> Bolts);

/// <summary>
/// The scene the original shows before a spell while scenes of fights are switched on (0x060381D0 with 0x060A7154 set): the
/// caster alone comes in from the left, lifts the weapon in the middle, and the spell gathers around him. Recorded from the
/// original's own code by tools/golden_spells.py. Growing dark and light again is left to the screen.
/// </summary>
public sealed class SpellScene
{
    const int StreaksTo = 0x120;
    const int Goal = 0x94, WayIn = 0xB8, Speed = 8, Rest = 30, HighestOfFlyers = 72;
    /// <summary>The bolts of the magic arrow fly out of the picture at this height.</summary>
    const int BoltGoalX = 320, BoltGoalY = 60;

    readonly SpellShow _show;
    readonly Rng _rng;
    readonly bool _flies, _arrow;
    readonly int _goal, _strikes, _z, _height;
    int _x, _y;

    /// <param name="target">Only for the teleport: whoever is sent stands at the right, unless it is the caster.</param>
    public SpellScene(Battle battle, int spell, Member caster, Member? target, Rng rng)
    {
        var data = new FightData(battle.Tables);
        int terrain = battle.Ground.TerrainAt(new Cell(caster.X, caster.Y));
        Stage = new Stage(data, split: false, terrain, terrain);
        var figure = data.FigureOf(caster.Unit.Id, caster.Class, caster.IsCommander);
        _flies = battle.Tables.Class(caster.Class, 1) != 0;
        _rng = rng;
        _arrow = spell == Spells.MagicArrow;
        _strikes = caster.Hp / 2 + 5;
        var place = data.Place(Fight.FirstPlaceOf(caster.Class, 0, Stage));
        (_goal, _z) = (Goal, place.Z);
        if (spell == Spells.Teleport)
        {
            _goal = place.X - (Stage.LeftMirrored ? 16 : 0);
            if (target != null && target != caster)
                Other = PlaceOf(battle, data, target);
        }
        _height = figure.Height;
        (_x, _y) = (_goal - WayIn, GoalY);
        var goal = Other is { } o ? (StreaksTo, o.Y) : ((int, int)?)null;
        _show = new SpellShow(battle, spell, caster, _goal - _z / 2, GoalY - _z, data.MountOf(caster.Class) != null, goal, rng);
    }

    public Stage Stage { get; }

    /// <summary>Where the feet of the one who is teleported are on the picture.</summary>
    public (int X, int Y)? Other { get; }
    /// <summary>The ground below the caster's place and below the other one, for shadows of those who fly.</summary>
    public int Ground => Stage.GroundAt(_goal) - _z;
    public int OtherGround { get; private set; }

    (int, int) PlaceOf(Battle battle, FightData data, Member m)
    {
        var (x, z) = data.Place(Fight.FirstPlaceOf(m.Class, 1, Stage));
        x = (Stage.RightMirrored ? 0x158 : 0x160) - x;
        int ground = Stage.GroundAt(x);
        OtherGround = ground - z;
        return (x + Stage.Slant(z, Stage.RightMirrored), (battle.Tables.Class(m.Class, 1) != 0 ? Math.Min(ground, HighestOfFlyers) : ground) - z);
    }

    int GoalY => _flies ? Math.Min(Stage.GroundAt(_goal), HighestOfFlyers) : Stage.GroundAt(_goal);

    public IEnumerable<ScenePicture> Play()
    {
        while (Walk())
            yield return Now();
        yield return Now();
        yield return Now(Motion.Attack);
        if (_arrow)
        {
            foreach (var p in ShootArrows())
                yield return p;
        }
        else
        {
            yield return Now();
            yield return Now();
            foreach (var p in _show.Play())
                yield return Now(null, p);
        }
        for (int i = 0; i < Rest; i++)
            yield return Now();
    }

    static readonly SpellPicture Nothing = new(0, [], []);

    ScenePicture Now(Motion? motion = null, SpellPicture? spell = null, IReadOnlyList<SceneBolt>? bolts = null) =>
        new(_x + Stage.Slant(_z, Stage.LeftMirrored), _y - _z, motion, spell ?? Nothing, bolts ?? []);

    /// <summary>0x0602EC24 with the speed of 8: on the ground a dot up or down takes the place of one forward.</summary>
    bool Walk()
    {
        bool moved = false;
        for (int i = 0; i < Speed && _x != _goal; i++)
        {
            moved = true;
            int ground = Stage.GroundAt(_x);
            if (!_flies && _y != ground)
                _y += Math.Sign(ground - _y);
            else
                _x++;
        }
        return moved;
    }

    // ------------------------------------------------------------ the magic arrow

    /// <summary>0x06033888 without a target.</summary>
    sealed class Bolt(int x, int y, int driftX, int driftY)
    {
        const int Flight = 26;
        int _age, _x = x, _y = y, _driftX = driftX, _driftY = driftY;

        public bool Step(Func<int, int, int> toX, int z, List<SceneBolt> drawn)
        {
            int left = Flight - ++_age;
            if (_age % 2 == 0)
                (_driftX, _driftY) = (_driftX - Math.Sign(_driftX), _driftY - Math.Sign(_driftY));
            int dx = _x - BoltGoalX, dy = _y - BoltGoalY;
            bool farX = left != 0 && Math.Abs(dx) > 5, farY = left != 0 && Math.Abs(dy) > 3;
            (dx, dy) = (farX ? dx / left : dx, farY ? dy / left : dy);
            if (!farX && !farY)
                return false;
            (_x, _y) = (_x - dx + _driftX, _y - dy + _driftY);
            for (int part = 0; part < 3; part++)            // the tail lies where it came from
                drawn.Add(new(toX(_x, z) + part * dx, _y - z + part * dy, part));
            return true;
        }
    }

    IEnumerable<ScenePicture> ShootArrows()
    {
        var bolts = new List<Bolt>();
        int strikes = _strikes, afterLast = 0;
        for (int step = 1; ; step++)
        {
            bool shoots = step % 2 == 1 && strikes > 0;
            if (shoots)
            {
                strikes--;
                _rng.Next();                                // 0x06033B64 throws for a place and then does not use it
                int driftX = 3 - ((BoltGoalX - _x) / 13 + _rng.Next(6)), driftY = -(_rng.Next(6) + 4);
                bolts.Add(new Bolt(_x, _y - 2 * _height, driftX, driftY));
            }
            else if (strikes == 0)
                afterLast++;
            var drawn = new List<SceneBolt>();
            bolts.RemoveAll(b => !b.Step((x, z) => x + Stage.Slant(z, Stage.LeftMirrored), _z, drawn));
            yield return Now(afterLast == 2 ? Motion.Stand : null, new SpellPicture(0, [], shoots ? [(int)FightSound.FireAtFighter] : []), drawn);
            if (bolts.Count == 0 && strikes == 0)
                break;
        }
        yield return Now();                                 // everybody is at home already
    }
}
