namespace Langrisser.Rules;

/// <summary>A piece of a spell's picture. Places are dots of the flat map, whose cells are 24 wide and high.</summary>
/// <param name="Tile">8x8 tile inside the spell's own picture; from <see cref="SpellShow.Explosion"/> on inside the explosion's.</param>
/// <param name="Grow">Dots by which it is stretched on every side.</param>
/// <param name="At">Whom or what it belongs to, if it does not fly about.</param>
public readonly record struct SpellPiece(int X, int Y, int Width, int Height, int Tile, bool FlipX, bool FlipY, int Grow, Cell? At);

/// <summary>One sixtieth of a second of a spell.</summary>
/// <param name="White">0 to 255: how much white is added to the whole screen.</param>
/// <param name="Pieces">Later ones lie in front.</param>
/// <param name="Tint">Added to red, green and blue of what lies behind the figures.</param>
/// <param name="ShakeX">So many dots the screen has moved to the right over the map; the pieces' places are those without it.</param>
/// <param name="Turn">By how many places the 14 colours of the picture are turned round (sleep).</param>
public sealed record SpellPicture(int White, IReadOnlyList<SpellPiece> Pieces, IReadOnlyList<int> Sounds, (int R, int G, int B) Tint = default,
    int ShakeX = 0, int ShakeY = 0, int Turn = 0)
{
    /// <summary>What happens in this moment, for whoever adds light and sparks to the original's pictures.</summary>
    public IReadOnlyList<SpellHint> Hints { get; init; } = [];
}

/// <param name="X">In the dots of the pieces.</param>
/// <param name="At">Whose cell it happens to; none on the stage.</param>
public readonly record struct SpellHint(HintKind Kind, int X, int Y, Cell? At);

public enum HintKind
{
    /// <summary>A burning stone is there now.</summary>
    StoneFalls,
    StoneHits,
    /// <summary>A bolt begins; the place is its foot.</summary>
    BoltStrikes,
    /// <summary>The bolt is still seen.</summary>
    BoltStands,
    /// <summary>Somebody is healed.</summary>
    Heals,
    /// <summary>A part of an explosion begins.</summary>
    Bursts,
    IceBreaks,
    /// <summary>The whirl is there now; the place is its foot.</summary>
    WhirlTurns,
    /// <summary>The ground shakes; the place is the caster's.</summary>
    GroundShakes,
    /// <summary>One of the undead goes up in light.</summary>
    Banished,
    /// <summary>The spell takes hold of somebody.</summary>
    TakesHold,
    /// <summary>Somebody goes away in a light or comes in it.</summary>
    Travels,
    /// <summary>The magic circle under a monster is seen now.</summary>
    CircleTurns,
}

/// <summary>
/// What a spell looks like on the map, with the original's movements, times and sounds (0x06046CB0 and the functions of the
/// table at 0x06075714). tools/verify/spell_show.py records the same from the original's own code, and the tests compare picture by picture.
/// </summary>
public sealed partial class SpellShow
{
    public const int Explosion = 256;
    /// <summary>The two halves of a teleport (0x060465E4), also used by events: the unit of the target goes and comes.</summary>
    public const int Vanish = 27, Appear = 29;
    /// <summary>What a commander calls; the target is the cell where the monster stands.</summary>
    public const int Summon = 26;
    /// <summary>Langrisser I's spell 26, whose number is taken here.</summary>
    public const int Petrify = 40;
    /// <summary>What shows this spell of the game that is played.</summary>
    public static int Of(Battle battle, int spell) => battle.IsFirst && spell == Spells.Stone ? Petrify : spell;
    const int Slots = 80, CellSize = 24;
    const int ChangeOfBolt = 0x060486A0, ArrowPoints = 0x06075658, Sines = 0x06075548, Tangents = 0x060755A4, PiecesTable = 7;

    readonly GameTables _t;
    readonly Rng _rng;
    readonly Member _caster;
    readonly Cell _at;
    readonly Battle _battle;

    /// <param name="rng">The original draws from the game's own numbers; which ones makes no difference to the chances.</param>
    public SpellShow(Battle battle, int spell, Member caster, Cell at, Rng rng)
    {
        (_battle, _t, _caster, _at, _rng) = (battle, battle.Tables, caster, at, rng);
        _script = ScriptOf(spell);
    }

    /// <summary>What happens around the caster on the stage of a fight; see <see cref="SpellScene"/>.</summary>
    /// <param name="x">The middle of the caster, in dots of the Saturn's screen, and so are the places of the pieces.</param>
    /// <param name="rides">He and his mount are two figures.</param>
    /// <param name="goal">Where the other one stands who is teleported.</param>
    internal SpellShow(Battle battle, int spell, Member caster, int x, int y, bool rides, (int X, int Y)? goal, Rng rng) : this(battle, spell, caster, default, rng) =>
        (_onStage, _stage, _rides, _goal, _script) = (true, new(x - Left, y), rides, goal is { } g ? new(g.X - Left, g.Y) : null, StageScriptOf(spell));

    /// <summary>The original draws everything on the stage a dot further left.</summary>
    const int Left = 1;

    /// <summary>The cells of the area are lit.</summary>
    public bool AreaShown { get; private set; }
    /// <summary>Not drawn at the moment: the undead that are banished, and who is teleported.</summary>
    public HashSet<Member> Gone { get; } = [];

    /// <summary>So many rows of dots of the monster that is called are seen; it rises out of the ground.</summary>
    public int Risen { get; private set; }

    // ------------------------------------------------------------ running

    readonly IEnumerable<Wait> _script;
    readonly bool _onStage, _rides;
    readonly Spot _stage;
    readonly Spot? _goal;
    Spot _shake;
    int _turn, _pictures;
    (int, int, int) _tint;
    readonly Particle?[] _particles = new Particle?[Slots];
    readonly List<SpellPiece> _pieces = [];
    readonly List<int> _sounds = [];
    readonly List<SpellHint> _hints = [];
    int _started, _done, _white;
    bool _soundPlayed;

    /// <summary>What the script waits for: some pictures, or that all particles are gone.</summary>
    readonly record struct Wait(int Pictures, bool ForAll = false);

    /// <summary>0x0601E874: wait_frames(n) takes n - 1 pictures.</summary>
    static Wait Frames(int n) => new(n - 1);
    static readonly Wait AllGone = new(0, true);

    /// <summary>In every picture the script goes first, then the particles in the order of their slots.</summary>
    public IEnumerable<SpellPicture> Play()
    {
        foreach (var wait in _script)
            for (int n = 0; wait.ForAll ? _done != _started : n < wait.Pictures; n++)
            {
                _soundPlayed = false;
                for (int i = 0; i < Slots; i++)
                    if (_particles[i] is { } p && !p.Step(this))
                        Release(p);
                yield return new SpellPicture(_white, [.. _pieces], [.. _sounds], _tint, _shake.X, _shake.Y, _turn) { Hints = [.. _hints] };
                _pictures++;
                _pieces.Clear();
                _sounds.Clear();
                _hints.Clear();
            }
    }

    void Release(Particle p)
    {
        _particles[Array.IndexOf(_particles, p)] = null;
        _done++;
    }

    void Begin() => (_started, _done) = (0, 0);

    T Add<T>(T particle) where T : Particle
    {
        int free = Array.IndexOf(_particles, null);
        if (free >= 0)
        {
            _particles[free] = particle;
            _started++;
        }
        return particle;
    }

    void Hint(HintKind kind, Spot p, Cell? at) => _hints.Add(new(kind, p.X, p.Y, at));

    void Sound(int number) => _sounds.Add(number);

    /// <summary>0x06047BA8: particles that begin together make one sound.</summary>
    void SoundOnce(int number)
    {
        if (!_soundPlayed)
            Sound(number);
        _soundPlayed = true;
    }

    // ------------------------------------------------------------ drawing

    void Draw(Spot p, int width, int height, int tile, Cell? at = null, bool flipX = false, bool flipY = false) =>
        _pieces.Add(new(p.X, p.Y, width, height, tile, flipX, flipY, 0, at));

    /// <summary>0x06047E4C: a picture made of several pieces, from FIGHT.DAT.</summary>
    void DrawFilm(Spot p, int film, int frame, Cell? at, int tiles = 0, int grow = 0)
    {
        int U16(int a) => _t.Fight[a] | _t.Fight[a + 1] << 8;
        int a = U16(U16(U16(2 * PiecesTable) + 2 * film) + 2 * frame);
        for (int i = 0, b = a + 1; i < _t.Fight[a]; i++, b += 5)
        {
            int size = U16(b + 2);
            _pieces.Add(new(p.X + (sbyte)_t.Fight[b + 1], p.Y + (sbyte)_t.Fight[b], (size >> 8 & 15) * 8, size & 0xFF, tiles + _t.Fight[b + 4],
                (size & 0x4000) != 0, (size & 0x8000) != 0, grow, at));
        }
    }

    // ------------------------------------------------------------ places

    readonly record struct Spot(int X, int Y)
    {
        public static Spot operator +(Spot a, Spot b) => new(a.X + b.X, a.Y + b.Y);
        public static Spot operator -(Spot a, Spot b) => new(a.X - b.X, a.Y - b.Y);
    }

    static Spot MiddleOf(Cell c) => new(c.X * CellSize + CellSize / 2, c.Y * CellSize + CellSize / 2);
    static Cell CellOf(Member m) => new(m.X, m.Y);
    Cell From => CellOf(_caster);

    int Sine(int degrees) => _t.U8(_t.At(Sines) + degrees);
    static int Turn(int degrees) => (degrees % 360 + 360) % 360;

    /// <summary>0x060440E0: the way from a point into a direction. 0 is right, 90 up; cut to whole dots.</summary>
    Spot Way(int degrees, int length)
    {
        int Part(int a) => length * Sine(a) >> 7;
        return degrees switch
        {
            < 90 => new(Part(90 - degrees), -Part(degrees)),
            < 180 => new(-Part(degrees - 90), -Part(180 - degrees)),
            < 270 => new(-Part(270 - degrees), Part(degrees - 180)),
            _ => new(Part(degrees - 270), Part(360 - degrees)),
        };
    }

    int Direction(Spot from, Spot to)
    {
        int Steep(int x, int y)
        {
            if (x == 0 || y == 0)
                return x == 0 ? 90 : 0;
            int ratio = y * 100 / x;
            for (int i = 0; i < 90; i++)
                if (ratio <= _t.S16(_t.At(Tangents) + 2 * i))
                    return i + 1;
            return 90;
        }
        var (x, y) = to - from;
        return x < 0 ? y < 0 ? 180 - Steep(-x, -y) : Steep(-x, y) + 180 : y > 0 ? 360 - Steep(x, y) : Steep(x, -y);
    }

    int Distance(Spot a, Spot b)
    {
        int x = Math.Abs(a.X - b.X), y = Math.Abs(a.Y - b.Y);
        int angle = Direction(new(0, y), new(x, 0));
        return y * Sine(angle) + x * Sine(90 - angle) >> 7;
    }

    // ------------------------------------------------------------ who is hit

    Unit? TargetUnit => _battle.Units.FirstOrDefault(u => u.All.Any(m => IsOn(m, _at)));
    static bool IsOn(Member m, Cell c) => m.Unit.OnMap && m.Alive && CellOf(m) == c;
    IEnumerable<Member> TargetMembers => TargetUnit?.All.Where(m => m.Alive) ?? [];

    /// <summary>0x060443A4: row by row, those for whom the spell is meant.</summary>
    IEnumerable<Member> InArea(int size, bool friends)
    {
        int radius = _t.Class(_caster.Class, 3) + size + 1 + (sbyte)_caster.Unit.Level / 4;
        return _battle.Units.SelectMany(u => u.All)
            .Where(m => IsOn(m, CellOf(m)) && Math.Abs(m.X - _at.X) + Math.Abs(m.Y - _at.Y) < radius && m.Unit.AlliedWith(_caster.Unit) == friends)
            .OrderBy(m => m.Y).ThenBy(m => m.X);
    }
}
