using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Light, sparks and smoke for a spell (the user's wish, 2026-12-25; not in the original). The original's pictures, places
/// and times stay as they are: this only reads <see cref="SpellPicture"/> and adds to it, all in dots of the figures' size.
/// What still smokes when the spell is over fades out by itself.
/// </summary>
/// <param name="pointOf">Where the middle of a cell's figure is seen; on the stage where its upper left corner is.</param>
/// <param name="dot">Pixels of the window per dot.</param>
public partial class SpellLights(Func<Vector2, Vector2> pointOf, Func<float> dot) : Node2D
{
    public SpellLights() : this(null!, null!) { }

    const float PicturesPerSecond = 60;
    const int CellSize = 24;
    /// <summary>The ground lies this far below the middle of a figure's cell.</summary>
    const float Ground = 10;

    enum Shape { Ember, Chip, Smoke, Ring, Mote, Beam, Branch }

    /// <summary>Something small that flies. Places are dots from the middle of its cell, down is more.</summary>
    sealed class Grain
    {
        public Shape Shape;
        public Vector2 Cell, At, Speed;
        public float Fall, Drag = 1, Size = 1, Floor = float.MaxValue;
        public int Age, Life, Look;
        public Color[] Colours = [];
        public Vector2[] Path = [];
        public float Old => Mathf.Clamp(Age / (float)Life, 0, 1);
        public Color Colour => Colours[Math.Min((int)(Old * Colours.Length), Colours.Length - 1)];
    }

    sealed class Lamp
    {
        public Vector2 Cell;
        public float Height, Strength, Reach, Flicker;
        public Color Colour;
        public int Age, Life;
        public float Now => Age < 0 ? 0 : Strength * Mathf.Pow(1 - Mathf.Clamp(Age / (float)Life, 0, 1), 1.6f);
    }

    static readonly Color[]
        Fire = [new(1, .98f, .82f), new(1, .86f, .38f), new(1, .62f, .16f), new(.93f, .36f, .08f), new(.62f, .16f, .06f), new(.30f, .07f, .05f)],
        Spark = [new(1, 1, 1), new(.80f, .93f, 1), new(.50f, .76f, 1), new(.26f, .48f, 1), new(.13f, .22f, .72f)],
        Life_ = [new(1, 1, .88f), new(.88f, 1, .62f), new(.55f, .95f, .48f), new(.24f, .66f, .34f), new(.08f, .30f, .16f)],
        Earth = [new(.40f, .29f, .20f), new(.30f, .21f, .15f), new(.22f, .16f, .12f)],
        Soot = [new(.62f, .40f, .24f), new(.36f, .28f, .24f), new(.27f, .24f, .23f), new(.22f, .21f, .21f)],
        Haze = [new(.80f, .86f, 1), new(.62f, .68f, .82f), new(.50f, .54f, .66f)],
        Sand = [new(.72f, .60f, .44f), new(.60f, .50f, .38f), new(.52f, .44f, .35f)];
    static readonly Color[]
        Ice = [new(1, 1, 1), new(.84f, .97f, 1), new(.54f, .84f, 1), new(.28f, .58f, .95f), new(.12f, .26f, .60f)],
        Gold = [new(1, 1, .90f), new(1, .92f, .60f), new(.96f, .74f, .32f), new(.62f, .42f, .14f), new(.30f, .20f, .07f)],
        Rose = [new(1, .94f, 1), new(1, .74f, .94f), new(.95f, .48f, .82f), new(.62f, .26f, .58f), new(.26f, .09f, .28f)];

    /// <summary>What a spell shines like.</summary>
    /// <param name="Gloom">How much darker the map becomes; on the stage much less.</param>
    /// <param name="Core">How much brighter the original's own dots become, and <paramref name="Glow"/> the light around them.</param>
    /// <param name="Trails">Its small lights leave sparks behind them.</param>
    sealed record Look(Color[] Colours, Color Light, float Gloom, float Core = .07f, float Glow = .22f, bool Trails = true);

    static Look LookOf(int spell, bool onStage = false) => spell switch
    {
        SpellShow.Petrify when onStage => LookOf(Spells.Blast),
        Spells.MagicArrow or SpellShow.Petrify => new(Fire, FireLight, .34f, .16f, .40f),
        Spells.Blast => new(Spark, BoltLight, .42f, .30f, .45f),
        Spells.Thunder => new(Spark, BoltLight, .62f, .38f, .42f, false),
        Spells.Fireball => new(Fire, FireLight, .46f, .22f, .50f),
        Spells.Meteor => new(Fire, FireLight, .56f, .14f, .50f, false),
        Spells.Blizzard => new(Ice, IceLight, .22f, .16f, .32f, false),
        Spells.Tornado => new(Sand, new(.86f, .80f, .66f), .34f, .06f, .12f, false),
        Spells.Earthquake => new(Spark, BoltLight, .42f, .38f, .42f, false),
        Spells.TurnUndead => new(Gold, GoldLight, .44f, .20f, .40f),
        Spells.Heal1 or Spells.Heal2 or Spells.ForceHeal1 or Spells.ForceHeal2 => new(Life_, HealLight, .34f, .30f, .34f),
        Spells.Again or Spells.Attack1 or Spells.Attack2 => new(Gold, GoldLight, .30f),
        Spells.Resist or Spells.Quick => new(Life_, HealLight, .30f),
        Spells.Charm => new(Rose, new(1, .50f, .84f), .30f),
        Spells.Sleep => new(Life_, HealLight, .30f, .02f, .10f),
        Spells.Decline => new(Ice, IceLight, .40f, .14f, .30f),
        SpellShow.Summon => new(Ice, IceLight, .46f, .16f, .34f),
        Spells.Zone or Spells.Teleport or SpellShow.Vanish or SpellShow.Appear => new(Ice, IceLight, .34f, 0, .13f),
        _ => new(Ice, IceLight, .30f),                      // protection, mute
    };

    static readonly Color IceLight = new(.52f, .80f, 1), GoldLight = new(1, .82f, .44f);
    static readonly Color FireLight = new(1, .52f, .18f), BoltLight = new(.55f, .74f, 1), HealLight = new(.62f, 1, .50f);

    readonly CanvasGroup _shining = NewShining(), _sparkling = NewShining();
    static CanvasGroup NewShining() => new() { UseMipmaps = true, FitMargin = 260, ClearMargin = 260, Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://look/bloom.gdshader") } };
    readonly Painter _smoke = new(), _pieces = new(), _sparks = new();
    readonly List<Grain> _grains = [];
    readonly List<Lamp> _lamps = [];
    readonly List<Vector2> _struck = [];
    Random _dice = new(1);
    double _time;
    float _gloom, _gloomGoal;
    int _spell, _step;
    Look _look = LookOf(0);
    bool _running, _onStage;

    sealed partial class Painter : Node2D
    {
        public Action<Painter>? Paint;
        public override void _Draw() => Paint?.Invoke(this);
    }

    /// <summary>Draws the spell's own pieces once more, for their light.</summary>
    public Action<CanvasItem>? DrawPieces { get; set; }
    public bool Any => _running || _grains.Count > 0 || _lamps.Count > 0 || _gloom > .005f;
    public float Gloom => _gloom;
    /// <summary>Called for every picture in which something shines, and once more when nothing does.</summary>
    public Action? Changed { get; set; }

    public IReadOnlyList<SpellShine> Shines =>
        [.. _lamps.Where(l => l.Now > .02f).Select(l => new SpellShine(l.Cell, l.Height, l.Colour, l.Now * (1 - l.Flicker * _dice.NextSingle()), l.Reach)).OrderByDescending(s => s.Strength)];

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        SetShine(_sparkling, .95f, .5f);
        AddChild(_smoke);
        AddChild(_shining);
        AddChild(_sparkling);
        _shining.AddChild(_pieces);
        _sparkling.AddChild(_sparks);
        _pieces.Paint = p => { if (_running) DrawPieces?.Invoke(p); };
        _smoke.Paint = p => PaintGrains(p, shining: false);
        _sparks.Paint = p => PaintGrains(p, shining: true);
        Visible = false;
    }

    // ------------------------------------------------------------ the spell

    public void Begin(int spell, bool onStage)
    {
        (_spell, _onStage, _running, _step, _gloomGoal) = (spell, onStage, true, 0, 0);
        _dice = new Random(spell * 31 + (onStage ? 1 : 0));
        _struck.Clear();
        _look = LookOf(spell, onStage);
        var (core, glow) = spell == Spells.Meteor && onStage ? (.5f, .7f) : (_look.Core, _look.Glow);
        SetShine(_shining, core, glow);
        SetShine(_sparkling, .95f, .5f);
        _pieces.SelfModulate = Heal(spell) ? new Color(.80f, 1, .42f, .5f) : Colors.White;       // the white sparks would drown everything
        Visible = true;
    }

    static void SetShine(CanvasGroup group, float core, float glow)
    {
        ((ShaderMaterial)group.Material).SetShaderParameter("core", core);
        ((ShaderMaterial)group.Material).SetShaderParameter("glow", glow);
    }

    static bool Heal(int spell) => spell is Spells.Heal1 or Spells.Heal2 or Spells.ForceHeal1 or Spells.ForceHeal2;

    public void End()
    {
        (_running, _gloomGoal) = (false, 0);
        _pieces.QueueRedraw();
    }

    /// <summary>Nothing stays, as when the stage is left.</summary>
    public void Clear()
    {
        _grains.Clear();
        _lamps.Clear();
        (_running, _gloom, _gloomGoal, Visible) = (false, 0, 0, false);
    }

    /// <summary>One sixtieth of a second of the spell; none may be left out, or a hit would be missed.</summary>
    public void Step(SpellPicture picture)
    {
        _step++;
        _gloomGoal = _spell switch
        {
            Spells.Thunder when !_onStage && picture.White <= 200 && _struck.Count == 0 => 0,       // with the flash
            Spells.TurnUndead when !_onStage && picture.White <= 200 && _gloomGoal == 0 => 0,
            _ when _onStage && _spell is Spells.Meteor => .25f,
            _ when _onStage && _spell is Spells.Thunder => .2f,
            _ => _look.Gloom * (_onStage ? .36f : 1),
        };
        foreach (var h in picture.Hints)
        {
            var (cell, at) = Placed(h.X, h.Y, h.At);
            switch (h.Kind)
            {
                case HintKind.StoneFalls: Falls(cell, at); break;
                case HintKind.StoneHits: Hits(cell); break;
                case HintKind.BoltStrikes: Strikes(cell, at); break;
                case HintKind.BoltStands: Stands(cell, at); break;
                case HintKind.Heals: Heals(cell, .27f, 22); break;
                case HintKind.Banished: Heals(cell, .34f, 26); break;
                case HintKind.Travels: Heals(cell, .24f, 16); break;
                case HintKind.TakesHold: Heals(cell, 0, 12); break;
                case HintKind.Bursts: Bursts(cell, at); break;
                case HintKind.IceBreaks: Breaks(cell, at); break;
                case HintKind.WhirlTurns: Whirls(cell, at); break;
                case HintKind.GroundShakes: Shakes(cell); break;
                case HintKind.CircleTurns: Rises(cell); break;
            }
        }
        if (_look.Trails || _onStage && _spell is not Spells.Tornado)
            Glimmer(picture, _look.Colours, _look.Light);
    }

    /// <summary>A place in the spell's dots as a cell and dots from its middle.</summary>
    (Vector2 Cell, Vector2 At) Placed(float x, float y, Cell? of)
    {
        if (_onStage)
            return (Vector2.Zero, new(x, y));
        var middle = new Vector2(x - CellSize / 2, y - CellSize / 2);
        var cell = of is { } c ? new Vector2(c.X, c.Y) : middle / CellSize;
        return (cell, middle - cell * CellSize);
    }

    float Between(float a, float b) => a + (b - a) * _dice.NextSingle();
    Vector2 Around(float r) => new(Between(-r, r), Between(-r, r));
    static Vector2 Toward(float angle, float length) => new(Mathf.Cos(angle) * length, Mathf.Sin(angle) * length);

    void Falls(Vector2 cell, Vector2 at)
    {
        for (int i = 0; i < 2; i++)
            _grains.Add(new() { Shape = Shape.Ember, Cell = cell, At = at + Around(9), Speed = new(Between(-.3f, .3f), Between(-1.6f, -.2f)), Drag = .96f,
                Life = _dice.Next(12, 28), Size = _dice.Next(3) == 0 ? 2 : 1, Colours = Fire });
        if (_step % 2 == 0)
            _grains.Add(new() { Shape = Shape.Smoke, Cell = cell, At = at + Around(5) - new Vector2(0, 8), Speed = new(Between(-.15f, .15f), -.25f), Drag = .97f,
                Life = _dice.Next(26, 44), Size = 1, Look = _dice.Next(4), Colours = Soot });
        float height = Mathf.Max(0, -at.Y / CellSize);
        _lamps.Add(new() { Cell = cell, Height = height + .6f, Colour = FireLight, Strength = Mathf.Lerp(2.6f, .5f, Mathf.Min(height / 8, 1)), Reach = 3.4f + height * .6f, Life = 3 });
    }

    void Hits(Vector2 cell)
    {
        var ground = new Vector2(0, Ground);
        _lamps.Add(new() { Cell = cell, Height = .9f, Colour = new(1, .72f, .38f), Strength = 7, Reach = 6, Life = 26 });
        _lamps.Add(new() { Cell = cell, Height = .4f, Colour = new(1, .36f, .10f), Strength = 2.2f, Reach = 3, Life = 80, Flicker = .25f });
        Ring(cell, 52, 20, Fire);
        for (int i = 0; i < 46; i++)
            _grains.Add(new() { Shape = Shape.Ember, Cell = cell, At = ground + new Vector2(Between(-10, 10), Between(-5, 1)), Speed = Toward(Between(-2.75f, -.4f), Between(1, 4.2f)),
                Fall = .10f, Drag = .985f, Floor = Ground + Between(-6, 10), Life = _dice.Next(34, 90), Size = _dice.Next(3) == 0 ? 2 : 1, Colours = Fire });
        for (int i = 0; i < 9; i++)
            _grains.Add(new() { Shape = Shape.Chip, Cell = cell, At = ground + Around(8), Speed = Toward(Between(-2.6f, -.55f), Between(1.4f, 3.2f)),
                Fall = .13f, Floor = Ground + Between(-4, 10), Life = _dice.Next(45, 80), Size = _dice.Next(2) + 1, Colours = Earth });
        for (int i = 0; i < 9; i++)
        {
            float side = Between(-1, 1);
            _grains.Add(new() { Shape = Shape.Smoke, Cell = cell, At = ground + new Vector2(side * 16, Between(-8, 5)), Speed = new(side * .9f, Between(-.55f, -.12f)), Drag = .95f,
                Life = _dice.Next(50, 95), Size = Between(1.3f, 2.4f), Look = _dice.Next(4), Colours = i % 3 == 0 ? Sand : Soot });
        }
    }

    void Ring(Vector2 cell, float reach, int life, Color[] colours) =>
        _grains.Add(new() { Shape = Shape.Ring, Cell = cell, At = new(0, Ground), Life = life, Size = reach, Colours = colours });

    /// <summary>A bolt as high as the original's, whose foot is here.</summary>
    const float BoltHeight = 150;

    void Strikes(Vector2 cell, Vector2 at)
    {
        _struck.Add(cell);
        var foot = at + new Vector2(0, _onStage ? 8 : Ground);
        _lamps.Add(new() { Cell = _onStage ? foot : cell, Height = 1.6f, Colour = BoltLight, Strength = _onStage ? 4 : 2.4f, Reach = 6, Life = 30, Flicker = .45f });
        if (!_onStage)
            Ring(cell, 40, 16, Spark);
        for (int i = 0; i < 26; i++)
            _grains.Add(new() { Shape = Shape.Ember, Cell = cell, At = foot + Around(4), Speed = Toward(Between(-3, -.15f), Between(1.2f, 4.4f)),
                Fall = .14f, Drag = .97f, Floor = foot.Y + Between(-4, 8), Life = _dice.Next(14, 44), Colours = Spark });
        for (int i = 0; i < 4; i++)
            _grains.Add(new() { Shape = Shape.Smoke, Cell = cell, At = foot + new Vector2(Between(-8, 8), -2), Speed = new(Between(-.3f, .3f), Between(-.45f, -.2f)), Drag = .97f,
                Life = _dice.Next(45, 80), Size = Between(.9f, 1.5f), Look = _dice.Next(4), Colours = Haze });
    }

    void Stands(Vector2 cell, Vector2 at)
    {
        if (_step % 3 != 0)
            return;
        var foot = at + new Vector2(0, _onStage ? 8 : Ground);
        for (int i = 0; i < 2; i++)                         // twigs in the air
        {
            var from = foot + new Vector2(Between(-6, 6), -Between(25, BoltHeight));
            Branch(cell, from, from + new Vector2((_dice.Next(2) * 2 - 1) * Between(18, 46), Between(14, 48)), 5);
        }
        for (int i = 0; i < 2; i++)                         // and along the ground
            Branch(cell, foot, foot + new Vector2((_dice.Next(2) * 2 - 1) * Between(14, 40), Between(-9, 12)), 4);
    }

    void Branch(Vector2 cell, Vector2 from, Vector2 to, int life)
    {
        const float piece = 6;
        int count = Math.Max(2, (int)(from.DistanceTo(to) / piece));
        var across = (to - from).Orthogonal().Normalized();
        _grains.Add(new() { Shape = Shape.Branch, Cell = cell, Life = life, Colours = Spark,
            Path = [.. Enumerable.Range(0, count + 1).Select(i => from.Lerp(to, i / (float)count) + (i == 0 ? Vector2.Zero : across * Between(-4.5f, 4.5f)))] });
    }

    /// <param name="beam">How bright the column of light is, if there is one.</param>
    void Heals(Vector2 cell, float beam, int motes)
    {
        _lamps.Add(new() { Cell = cell, Height = .9f, Colour = _look.Light, Strength = beam > 0 ? .85f : .6f, Reach = 2.8f, Life = 75 });
        if (beam > 0)
            _grains.Add(new() { Shape = Shape.Beam, Cell = cell, At = new(0, Ground + 2), Life = 62, Size = beam, Colours = _look.Colours });
        Ring(cell, 17, 34, _look.Colours);
        for (int i = 0; i < motes; i++)
            _grains.Add(new() { Shape = Shape.Mote, Cell = cell, At = new(Between(-11, 11), Ground + Between(-8, 3)), Speed = new(0, -Between(.25f, .85f)), Age = -_dice.Next(34),
                Life = _dice.Next(34, 62), Size = i % 2 == 0 ? 2 : 1, Look = _dice.Next(60), Colours = _look.Colours });
    }

    void Bursts(Vector2 cell, Vector2 at)
    {
        _lamps.Add(new() { Cell = cell + at / CellSize, Height = .9f, Colour = new(1, .68f, .34f), Strength = 2.6f, Reach = 4, Life = 26 });
        for (int i = 0; i < 13; i++)
            _grains.Add(new() { Shape = Shape.Ember, Cell = cell, At = at + Around(5), Speed = Toward(Between(-3, -.15f), Between(.8f, 3)),
                Fall = .09f, Drag = .98f, Floor = at.Y + Between(2, 14), Life = _dice.Next(26, 64), Size = _dice.Next(4) == 0 ? 2 : 1, Colours = Fire });
        for (int i = 0; i < 2; i++)
            _grains.Add(new() { Shape = Shape.Smoke, Cell = cell, At = at + Around(6), Speed = new(Between(-.3f, .3f), Between(-.45f, -.15f)), Drag = .97f,
                Age = -14, Life = _dice.Next(45, 80), Size = Between(1, 1.7f), Look = _dice.Next(4), Colours = Soot });
    }

    void Breaks(Vector2 cell, Vector2 at)
    {
        _lamps.Add(new() { Cell = cell + at / CellSize, Height = .6f, Colour = IceLight, Strength = .9f, Reach = 2.6f, Life = 26 });
        _grains.Add(new() { Shape = Shape.Ring, Cell = cell, At = at, Life = 18, Size = 17, Colours = Ice });
        for (int i = 0; i < 14; i++)
            _grains.Add(new() { Shape = Shape.Ember, Cell = cell, At = at + Around(4), Speed = Toward(Between(-2.9f, -.25f), Between(.8f, 2.6f)),
                Fall = .11f, Drag = .985f, Floor = at.Y + Between(-3, 7), Life = _dice.Next(26, 60), Size = _dice.Next(4) == 0 ? 2 : 1, Colours = Ice });
        for (int i = 0; i < 2; i++)
            _grains.Add(new() { Shape = Shape.Smoke, Cell = cell, At = at + Around(5), Speed = new(Between(-.35f, .35f), -.08f), Drag = .97f,
                Life = _dice.Next(45, 80), Size = Between(.9f, 1.5f), Look = _dice.Next(4), Colours = Haze });
    }

    /// <summary>Dust and earth that the whirl tears off the ground and carries round and up.</summary>
    void Whirls(Vector2 cell, Vector2 at)
    {
        int side = _dice.Next(2) * 2 - 1;
        for (int i = 0; i < 1 + _step % 2; i++)
            _grains.Add(new() { Shape = Shape.Chip, Cell = cell, At = at + new Vector2(Between(-20, 20), Between(-4, 6)), Speed = new(side * Between(.6f, 2.2f), -Between(.9f, 2.6f)), Drag = .985f,
                Life = _dice.Next(30, 64), Size = _dice.Next(3) == 0 ? 2 : 1, Colours = _dice.Next(2) == 0 ? Earth : Sand });
        if (_step % 3 == 0)
            _grains.Add(new() { Shape = Shape.Smoke, Cell = cell, At = at + new Vector2(Between(-22, 22), Between(-2, 6)), Speed = new(side * Between(.3f, .9f), -Between(.08f, .3f)), Drag = .97f,
                Life = _dice.Next(40, 72), Size = Between(1, 1.8f), Look = _dice.Next(4), Colours = Sand });
    }

    void Shakes(Vector2 cell)
    {
        const float across = 5, down = 3.4f;
        var place = _onStage ? cell : cell + new Vector2(Between(-across, across), Between(-down, down));
        var at = _onStage ? new Vector2(Between(-130, 130), Between(16, 34)) : new(0, Ground);
        _grains.Add(new() { Shape = Shape.Smoke, Cell = place, At = at, Speed = new(Between(-.25f, .25f), -Between(.1f, .35f)), Drag = .97f,
                Life = _dice.Next(36, 70), Size = Between(.9f, 1.6f), Look = _dice.Next(4), Colours = Sand });
        for (int i = 0; i < 2; i++)
            _grains.Add(new() { Shape = Shape.Chip, Cell = place, At = at + Around(6), Speed = new(Between(-.8f, .8f), -Between(1, 2.8f)),
                Fall = .13f, Floor = at.Y + Between(-3, 5), Life = _dice.Next(28, 54), Size = _dice.Next(2) + 1, Colours = Earth });
    }

    /// <summary>Light that climbs out of the magic circle.</summary>
    void Rises(Vector2 cell)
    {
        if (_step % 3 != 0)
            return;
        _lamps.Add(new() { Cell = cell, Height = .7f, Colour = _look.Light, Strength = .55f, Reach = 3.4f, Life = 16 });
        var at = Toward(Between(0, Mathf.Tau), Between(8, 17)) * new Vector2(1, .7f) + new Vector2(0, Ground - 4);
        _grains.Add(new() { Shape = Shape.Mote, Cell = cell, At = at, Speed = new(0, -Between(.3f, .8f)), Life = _dice.Next(34, 60), Size = _dice.Next(2) + 1, Look = _dice.Next(60), Colours = _look.Colours });
    }

    /// <summary>The spell's own small lights leave a trail and shine on what is around them.</summary>
    void Glimmer(SpellPicture picture, Color[] colours, Color light)
    {
        var pieces = picture.Pieces.Where(p => p.Tile < SpellShow.Explosion).ToList();
        if (pieces.Count == 0)
            return;
        const int each = 5, few = 6;
        var sum = Vector2.Zero;
        for (int i = 0; i < pieces.Count; i++)
        {
            var p = pieces[i];
            var (cell, at) = Placed(p.X + p.Width / 2f, p.Y + p.Height / 2f, p.At);
            var place = _onStage ? at : cell + at / CellSize;
            sum += place;
            if (pieces.Count <= few)
                _lamps.Add(new() { Cell = place, Height = .9f, Colour = light, Strength = .8f, Reach = 3.2f, Life = 2 });
            if (p.Width > 32 && _step % 2 == 0)             // the cloud of sleep
                _grains.Add(new() { Shape = Shape.Mote, Cell = cell, At = at + Toward(Between(0, Mathf.Tau), Between(.1f, .5f) * (p.Width + 2 * p.Grow)), Speed = new(Between(-.1f, .1f), -Between(.05f, .3f)),
                    Life = _dice.Next(30, 60), Size = _dice.Next(2) + 1, Look = _dice.Next(60), Colours = colours });
            if (p.Width <= 32 && (_step + i) % each == 0)
                _grains.Add(new() { Shape = Shape.Ember, Cell = cell, At = at + Around(p.Width / 5f), Speed = new(0, Between(-.15f, .1f)), Life = _dice.Next(14, 30), Colours = colours });
        }
        if (pieces.Count > few && _step % 3 == 0)
            _lamps.Add(new() { Cell = sum / pieces.Count, Height = 1.1f, Colour = light, Strength = .7f, Reach = 4, Life = 16 });
    }

    // ------------------------------------------------------------ time

    public override void _Process(double delta)
    {
        if (!Visible)
            return;
        _time += delta * PicturesPerSecond;
        for (; _time >= 1; _time--)
        {
            _gloom += Mathf.Clamp(_gloomGoal - _gloom, -.022f, .03f);
            foreach (var g in _grains)
                Move(g);
            _grains.RemoveAll(g => g.Age >= g.Life);
            _lamps.ForEach(l => l.Age++);
            _lamps.RemoveAll(l => l.Age >= l.Life);
        }
        foreach (var p in new[] { _smoke, _pieces, _sparks })
            p.QueueRedraw();
        Changed?.Invoke();
        if (!Any)
            Clear();
    }

    static void Move(Grain g)
    {
        if (g.Age++ < 0)
            return;
        g.Speed = g.Speed * g.Drag + new Vector2(0, g.Fall);
        g.At += g.Speed;
        if (g.At.Y > g.Floor && g.Speed.Y > 0)
        {
            g.At.Y = g.Floor;
            g.Speed = g.Speed.Y > 1 ? new(g.Speed.X * .5f, -g.Speed.Y * .35f) : Vector2.Zero;
        }
    }

    // ------------------------------------------------------------ drawing

    void PaintGrains(Painter on, bool shining)
    {
        float size = dot();
        foreach (var g in _grains)
        {
            if (g.Age < 0 || g.Shape is Shape.Smoke or Shape.Chip == shining)
                continue;
            var origin = pointOf(g.Cell);
            Vector2 Pixel(Vector2 p) => origin + (p * 2).Round() / 2 * size;
            var middle = Pixel(g.At);
            switch (g.Shape)
            {
                case Shape.Ember or Shape.Chip:
                    float side = size * g.Size * (g.Old > .6f && g.Size > 1 ? .5f : 1);
                    on.DrawRect(new Rect2(middle - Vector2.One * side / 2, side, side), g.Colour);
                    break;
                case Shape.Mote:
                    float shine = Mathf.Min(1, 5 * g.Old) * (.65f + .35f * Mathf.Sin((g.Age + g.Look) * .35f));
                    var bright = g.Colour with { A = shine };
                    on.DrawRect(new Rect2(middle - Vector2.One * size / 2, size, size), bright);
                    if (g.Size > 1)
                        foreach (var way in new[] { Vector2.Left, Vector2.Right, Vector2.Up, Vector2.Down })
                            on.DrawRect(new Rect2(middle + way * size - Vector2.One * size / 2, size, size), bright with { A = shine * .55f });
                    break;
                case Shape.Smoke:
                    var cloud = Scenery.Cloud(g.Look, g.Old);
                    var box = cloud.GetSize() * g.Size * size * .75f;
                    on.DrawTextureRect(cloud, new Rect2(middle - box / 2, box), false, g.Colour with { A = .72f * Mathf.Min(1, 8 * g.Old + .25f) * (1 - g.Old) });
                    break;
                case Shape.Ring:
                    PaintRing(on, g, origin, size);
                    break;
                case Shape.Beam:
                    PaintBeam(on, g, middle, size);
                    break;
                case Shape.Branch:
                    var line = g.Path.Select(Pixel).ToArray();
                    float fade = 1 - g.Old * .6f;
                    on.DrawPolyline(line, new Color(.28f, .46f, 1, fade), size * 1.6f);
                    on.DrawPolyline(line, new Color(.92f, .97f, 1, fade), size * .7f);
                    break;
            }
        }
    }

    /// <summary>A wave that runs over the ground, in single dots.</summary>
    static void PaintRing(Painter on, Grain g, Vector2 origin, float size)
    {
        const float flat = .62f;
        float r = g.Size * (1 - Mathf.Pow(1 - g.Old, 2.2f));
        int count = Math.Max(12, (int)(r * 5));
        for (int i = 0; i < count; i++)
        {
            var at = g.At + Toward(Mathf.Tau * i / count, r) * new Vector2(1, flat);
            on.DrawRect(new Rect2(origin + at.Round() * size, size, size), g.Colour with { A = .55f * (1 - g.Old) });
        }
    }

    /// <summary>A soft column of light that grows out of the ground and thins out again.</summary>
    static void PaintBeam(Painter on, Grain g, Vector2 foot, float size)
    {
        const int half = 11;
        float high = 58;
        float strength = Mathf.Sin(Mathf.Pow(g.Old, .55f) * Mathf.Pi), wide = half * (.55f + .45f * strength);
        for (int x = -half; x < half; x++)
        {
            float side = Mathf.Abs(x + .5f) / wide;
            if (side >= 1)
                continue;
            float stripe = .75f + .25f * Mathf.Sin(x * 1.9f + g.Age * .07f), a = g.Size * strength * (1 - side * side) * stripe;
            const int steps = 8;
            for (int k = 0; k < steps; k++)
                on.DrawRect(new Rect2(foot + new Vector2(x, -(k + 1) * high / steps) * size, size, high / steps * size),
                    g.Colours[1] with { A = a * (1 - k / (float)steps) });
        }
    }
}
