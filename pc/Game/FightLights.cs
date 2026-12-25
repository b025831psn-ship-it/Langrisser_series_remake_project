using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Sparks, gleams, embers and light for the blows of a fight (a SAMPLE for the user, 2026-12-25; not in the original). The
/// figures, their places and times stay the original's: this only reads the fight, with chances of its own. Who strikes
/// decides the shape of a blow, who is struck what flies off. All places are dots of the stage, down is more.
/// </summary>
/// <param name="dot">Pixels of the window per dot.</param>
public partial class FightLights(Func<float> dot) : Node2D
{
    public FightLights() : this(null!) { }

    const float StepsPerSecond = 60;
    const int GroundShift = FightPanel.GroundShift, MostGrains = 700;

    /// <summary>How a blow looks, by the weapon.</summary>
    enum Way { Blade, Thrust, Charge, Claw, Blunt, Heavy, Spirit }
    /// <summary>What flies off, by the body.</summary>
    enum Body { Metal, Cloth, Stone, Bone, Ghost, Water, Feather }

    enum Shape { Spark, Chip, Drop, Feather, Smoke, Ring, Mote, Star, Arc, Line }

    sealed class Grain
    {
        public Shape Shape;
        public Vector2 At, Speed, To;
        public float Fall, Drag = 1, Size = 1, Floor = float.MaxValue, Strength = 1, Turn;
        public int Age, Life, Look, Z;
        public Color[] Colours = [];
        public float Old => Mathf.Clamp(Age / (float)Life, 0, 1);
        public Color Colour => Colours[Math.Min((int)(Old * Colours.Length), Colours.Length - 1)];
    }

    sealed class Lamp
    {
        /// <summary>On the picture, and the row of the ground below.</summary>
        public Vector2 At;
        public float Ground, Reach, Strength;
        public Color Colour;
        public int Age, Life;
        public float Now => Strength * Mathf.Pow(1 - Mathf.Clamp(Age / (float)Life, 0, 1), 1.5f);
    }

    static readonly Color[]
        Steel = [new(1, 1, .94f), new(1, .93f, .62f), new(1, .76f, .32f), new(.92f, .46f, .13f), new(.50f, .16f, .06f)],
        Fire = [new(1, .98f, .82f), new(1, .86f, .38f), new(1, .62f, .16f), new(.93f, .36f, .08f), new(.62f, .16f, .06f), new(.30f, .07f, .05f)],
        Spirit = [new(.95f, 1, 1), new(.70f, .90f, 1), new(.48f, .66f, 1), new(.30f, .34f, .80f), new(.14f, .10f, .38f)],
        Gold = [new(1, 1, .90f), new(1, .92f, .60f), new(.96f, .74f, .32f), new(.62f, .42f, .14f), new(.30f, .20f, .07f)],
        Gleam = [new(1, 1, 1), new(.86f, .93f, 1), new(.60f, .74f, .95f)],
        Rock = [new(.62f, .58f, .54f), new(.48f, .44f, .42f), new(.36f, .33f, .32f)],
        Bones = [new(.96f, .93f, .82f), new(.84f, .80f, .68f), new(.62f, .58f, .48f)],
        Threads = [new(.84f, .76f, .62f), new(.66f, .56f, .44f), new(.46f, .38f, .30f)],
        Water = [new(.90f, .98f, 1), new(.62f, .84f, .96f), new(.36f, .62f, .86f)],
        Down = [new(1, 1, 1), new(.93f, .93f, .90f), new(.80f, .78f, .74f)],
        Soot = [new(.62f, .40f, .24f), new(.36f, .28f, .24f), new(.27f, .24f, .23f), new(.22f, .21f, .21f)];
    static readonly Color SteelLight = new(1, .80f, .48f), FireLight = new(1, .56f, .22f), SpiritLight = new(.50f, .68f, 1), GoldLight = new(1, .86f, .52f);

    static readonly Shader Bloom = GD.Load<Shader>("res://look/bloom.gdshader");
    static CanvasGroup NewShining(float core, float glow)
    {
        var group = new CanvasGroup { UseMipmaps = true, FitMargin = 200, ClearMargin = 200, Material = new ShaderMaterial { Shader = Bloom } };
        SetShine(group, core, glow);
        return group;
    }

    static void SetShine(CanvasGroup group, float core, float glow)
    {
        ((ShaderMaterial)group.Material).SetShaderParameter("core", core);
        ((ShaderMaterial)group.Material).SetShaderParameter("glow", glow);
    }

    sealed partial class Painter : Node2D
    {
        public Action<Painter>? Paint;
        public override void _Draw() => Paint?.Invoke(this);
    }

    /// <summary>The original's own fire once more for its light, and the sparks.</summary>
    readonly CanvasGroup _burning = NewShining(.03f, .24f), _sparkling = NewShining(.85f, .42f);
    readonly Painter _fires = new(), _sparks = new();
    readonly List<Grain> _grains = [];
    readonly List<Lamp> _lamps = [];
    readonly Dictionary<Soldier, int> _struck = [];
    readonly Dictionary<Effect, Vector2> _before = [];
    Random _dice = new(1);
    Fight? _fight;
    double _time;

    /// <summary>The second, stronger sample: more and larger sparks, and light that is seen at full speed.</summary>
    bool _strong;
    float Stronger(float by) => _strong ? by : 1;

    /// <summary>Draws the fight's burning effects.</summary>
    public Action<CanvasItem>? DrawFires { get; set; }
    public Func<Vector2, Color> DustAt { get; set; } = _ => Colors.White;

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        AddChild(_burning);
        AddChild(_sparkling);
        _burning.AddChild(_fires);
        _sparkling.AddChild(_sparks);
        _fires.Paint = p => DrawFires?.Invoke(p);
        _sparks.Paint = PaintSparks;
        Visible = false;
    }

    public void Begin(Fight fight)
    {
        End();
        (_fight, _dice, Visible) = (fight, new Random(7), true);
        _strong = Settings.Now.StrongFightLights;
        SetShine(_burning, _strong ? .06f : .03f, _strong ? .34f : .24f);
        SetShine(_sparkling, _strong ? 1 : .85f, _strong ? .7f : .42f);
    }

    public void End()
    {
        _grains.Clear();
        _lamps.Clear();
        _struck.Clear();
        _before.Clear();
        (_fight, Visible) = (null, false);
    }

    float Between(float a, float b) => a + (b - a) * _dice.NextSingle();
    static Vector2 Toward(float angle, float length) => new(Mathf.Cos(angle) * length, Mathf.Sin(angle) * length);

    void Add(Grain g)
    {
        if (_grains.Count < MostGrains)
            _grains.Add(g);
    }

    // ------------------------------------------------------------ who strikes how

    static Way WayOf(Soldier s) => s.Class switch
    {
        17 or 40 or 156 or 157 or 170 or 189 => Way.Spirit,
        39 or 132 or 158 or 159 or 168 or 169 or 171 or 172 or 173 or 175 or 186 => Way.Claw,
        136 or 16 or 42 or 64 or 67 or 91 or 92 or 95 or 143 or 166 or 167 or 187 or 193 or 194 or 195 => Way.Heavy,
        119 or 176 or 184 or 188 => Way.Blunt,
        >= 137 and <= 142 or >= 160 and <= 165 => Way.Thrust,
        _ => s.Style is AttackStyle.Cavalry or AttackStyle.GhostCharge ? Way.Charge : Way.Blade,
    };

    static Body BodyOf(Soldier s) => s.Class switch
    {
        5 or 17 or 93 or 156 or 157 or 170 or 189 => Body.Ghost,
        92 or 143 or 175 or 195 => Body.Stone,
        33 or 41 or 136 or 185 => Body.Bone,
        18 or 42 or 67 or 94 or >= 160 and <= 167 or 188 => Body.Water,
        168 or 169 or >= 171 and <= 174 => Body.Feather,
        11 or 12 or 13 or 14 or 15 or >= 32 and <= 36 or >= 56 and <= 62 or >= 81 and <= 90 or 101 or >= 108 and <= 120 or 124
            or >= 144 and <= 151 or 158 or 159 or 176 or 177 or >= 180 and <= 184 or 186 or 187 or 190 => Body.Cloth,
        _ => Body.Metal,
    };

    Vector2 MiddleOf(Soldier s, float high = .5f) => new(s.ScreenX, s.ScreenY + GroundShift - s.Height * high);
    static float FloorOf(Soldier s, Stage stage) => stage.GroundAt(s.X) - s.Z + GroundShift;

    // ------------------------------------------------------------ one step of the fight

    public void Follow()
    {
        if (_fight is not { } fight)
            return;
        foreach (var b in fight.Blows)
            if (b.Shot is { } shot)
                Arrives(shot, b);
            else if (b.By is { } by)
                Strikes(by, b);
            else if (b.Hit)
                _struck[b.Enemy] = 9;
        foreach (var s in fight.Soldiers)
            if (s.OnStage && s.Mount == null)
                Moves(s, fight);
        foreach (var e in fight.Effects)
            if (e.Drawn)
                Burns(e, fight);
        foreach (var gone in _before.Keys.Where(e => !fight.Effects.Contains(e)).ToList())
            _before.Remove(gone);
    }

    void Moves(Soldier s, Fight fight)
    {
        // two who push against each other: steel grates on steel
        if (s.Motion == Motion.Push && s.Side == 0 && s.Target is { Hp: > 0 } enemy && s.Clash % 7 == 3)
        {
            var at = (MiddleOf(s, .55f) + MiddleOf(enemy, .55f)) / 2;
            if (BodyOf(s) == Body.Metal && BodyOf(enemy) == Body.Metal)
            {
                Star(at, 2.6f, 6, Steel, .6f);
                Spray(at, -Mathf.Pi / 2, 1.1f, 3, .5f, 1.5f, Steel, FloorOf(s, fight.Stage), 18);
                Shine(at, FloorOf(s, fight.Stage), 24, .16f, SteelLight, 8);
            }
        }
        // hooves tear up the ground
        bool runs = s.Style is AttackStyle.Cavalry or AttackStyle.GhostCharge && !s.Flies && s.Speed > 2 && s.Motion is Motion.Walk or Motion.Attack && s.Charging;
        if (!runs || _dice.Next(4) != 0)
            return;
        float way = s.DrawnFacingLeft ? 1 : -1, floor = FloorOf(s, fight.Stage);
        var dust = DustAt(new(s.ScreenX, floor));
        Add(new() { Shape = Shape.Chip, At = new(s.ScreenX + way * s.Width * .4f, floor - 1), Speed = new(way * Between(.3f, 1.5f), Between(-1.7f, -.6f)), Fall = .11f, Floor = floor + Between(-1, 3),
            Life = _dice.Next(20, 38), Size = _dice.Next(3) == 0 ? 1 : .5f, Colours = Earth(dust), Z = s.Z - 1 });
        if (_dice.Next(3) == 0)
            Puff(new(s.ScreenX + way * s.Width * .5f, floor - 2), new(way * Between(.2f, .6f), -Between(.06f, .2f)), Between(.55f, .85f), [dust], s.Z - 1, .34f, 36);
    }

    static Color[] Earth(Color dust) => [dust.Darkened(.35f) with { A = 1 }, dust.Darkened(.5f) with { A = 1 }];

    // ------------------------------------------------------------ blows

    void Strikes(Soldier by, Blow b)
    {
        var (enemy, stage) = (b.Enemy, _fight!.Stage);
        float side = by.DrawnFacingLeft ? -1 : 1;           // riders strike in passing, so not who is on which side
        float floor = FloorOf(enemy, stage), high = Mathf.Min(enemy.Height, by.Height) * .55f;
        var at = new Vector2(enemy.ScreenX - side * enemy.Width * .28f, enemy.ScreenY + GroundShift - high + Between(-2, 2));
        if (!b.Hit)
        {
            Guards(at, side, floor, BodyOf(enemy));
            return;
        }
        _struck[enemy] = 9;
        bool felled = enemy.Hp == 0, one = !by.Party.Side.Troop;
        float more = (felled ? 1.25f : 1) * (one ? 1.35f : 1);
        switch (WayOf(by))
        {
            case Way.Blade:
                Arc(at + new Vector2(-side * 2, 0), side, (one ? 13 : 8.5f), one ? 11 : 8, Gleam, one ? .75f : .5f);
                Star(at, 4.2f * more, 8, Steel, .9f);
                Fly(at, side, floor, enemy, .75f, (int)(8 * more), 1.0f, 2.5f);
                Shine(at, floor, 34 * more, .34f, SteelLight, 14);
                break;
            case Way.Thrust:
                Line(at - new Vector2(side * 13, 0), at + new Vector2(side * 9, 0), 7, Gleam, .7f);
                Star(at, 3.4f * more, 7, Steel, .9f);
                Fly(at, side, floor, enemy, .32f, (int)(8 * more), 1.6f, 3.4f);         // narrow, out at the back
                Shine(at, floor, 30 * more, .30f, SteelLight, 12);
                break;
            case Way.Charge:
                Line(at - new Vector2(side * 24, 0), at + new Vector2(side * 16, 0), 9, Gleam, .8f);
                Star(at, 5.6f * more, 10, Steel, 1);
                Fly(at, side, floor, enemy, .9f, (int)(14 * more), 1.6f, 3.8f);
                Dust(new(at.X, floor), side, enemy.Z, 3, .9f);
                Shine(at, floor, 44 * more, .45f, SteelLight, 17);
                break;
            case Way.Claw:
                for (int i = -1; i <= 1; i++)
                    Arc(at + new Vector2(-side * 2 + i * 1.5f, i * 3.2f), side, 7, 8 + i, Gleam, .55f);
                Fly(at, side, floor, enemy, .8f, (int)(8 * more), 1.0f, 2.6f);
                Shine(at, floor, 28, .22f, SteelLight, 10);
                break;
            case Way.Blunt:
                Ring(at, 9 * more, 11, Threads, .55f);
                Fly(at, side, floor, enemy, .9f, (int)(5 * more), .7f, 1.8f);
                Dust(new(at.X, floor), side, enemy.Z, 1, .7f);
                break;
            case Way.Heavy:
                Star(at, 6 * more, 9, Steel, .8f);
                Roll(new(at.X, floor - 1), DustAt(at), enemy.Z, 1.1f * more);
                Fly(at, side, floor, enemy, 1.1f, (int)(12 * more), 1.2f, 3.2f);
                Chips(new(at.X, floor - 1), floor, 7, Earth(DustAt(at)), enemy.Z);
                Dust(new(at.X, floor), side, enemy.Z, 5, 1.15f);
                Shine(at, floor, 44, .34f, SteelLight, 16);
                break;
            case Way.Spirit:
                Ring(at, 10 * more, 14, Spirit, .7f);
                Motes(at, 9, Spirit);
                Fly(at, side, floor, enemy, 1.1f, (int)(4 * more), .7f, 1.8f);
                Shine(at, floor, 36, .34f, SpiritLight, 20);
                break;
        }
        if (felled)
            Dust(new(enemy.ScreenX, floor), side, enemy.Z, 2, .8f);
    }

    /// <summary>The blow was turned aside: a short gleam, and only a few sparks upwards.</summary>
    void Guards(Vector2 at, float side, float floor, Body body)
    {
        bool rings = body is Body.Metal or Body.Stone;
        Star(at, rings ? 3.4f : 2.2f, 7, Gleam, rings ? .8f : .5f);
        if (rings)
            Spray(at, -Mathf.Pi / 2 - side * .5f, .55f, 4, .9f, 2.2f, Steel, floor, 20);
        Shine(at, floor, 24, .16f, new(.85f, .92f, 1), 8);
    }

    /// <summary>What comes off the one who is struck.</summary>
    void Fly(Vector2 at, float side, float floor, Soldier enemy, float spread, int count, float slow, float fast)
    {
        float away = side > 0 ? -.45f : Mathf.Pi + .45f;
        switch (BodyOf(enemy))
        {
            case Body.Metal:
                Spray(at, away, spread, count, slow, fast, Steel, floor, 30);
                break;
            case Body.Cloth:
                Spray(at, away, spread, count / 3, slow, fast * .8f, Steel, floor, 18);
                Scatter(Shape.Chip, at, away, spread, count / 2, slow * .7f, fast * .7f, Threads, floor, enemy.Z);
                break;
            case Body.Stone:
                Spray(at, away, spread, count / 2, slow, fast, Steel, floor, 24);
                Scatter(Shape.Chip, at, away, spread, count, slow, fast * .9f, Rock, floor, enemy.Z);
                Puff(at, new(side * .3f, -.1f), .7f, [Rock[0]], enemy.Z - 1, .4f, 34);
                break;
            case Body.Bone:
                Spray(at, away, spread, count / 4, slow, fast, Steel, floor, 18);
                Scatter(Shape.Chip, at, away, spread, count, slow, fast * .9f, Bones, floor, enemy.Z);
                break;
            case Body.Water:
                Scatter(Shape.Drop, at, away, spread * 1.3f, count + 4, slow * .8f, fast * .9f, Water, floor, enemy.Z);
                break;
            case Body.Ghost:
                Motes(at, count, Spirit);
                break;
            case Body.Feather:
                Spray(at, away, spread, count / 4, slow, fast, Steel, floor, 16);
                for (int i = 0; i < 5; i++)
                    Add(new() { Shape = Shape.Feather, At = at + new Vector2(Between(-4, 4), Between(-4, 4)), Speed = new(side * Between(-.2f, .9f), Between(-1.1f, -.2f)), Fall = .028f, Drag = .95f, Floor = floor + Between(-2, 3),
                        Life = _dice.Next(46, 84), Look = _dice.Next(60), Colours = Down, Z = enemy.Z - 1 });
                break;
        }
    }

    void Arrives(Effect shot, Blow b)
    {
        var enemy = b.Enemy;
        bool left = shot is Projectile { FliesLeft: true };
        float side = left ? -1 : 1, floor = FloorOf(enemy, _fight!.Stage);
        var at = new Vector2(enemy.ScreenX - side * enemy.Width * .3f, shot.ScreenY + GroundShift);
        var (colours, light) = ColoursOf(shot);
        bool magic = colours != Gleam, heavy = Heavy(shot);
        if (_strong && !magic)                              // so quick that a small gleam goes unseen
        {
            Spray(at, left ? 0 : Mathf.Pi, 1.2f, heavy ? 9 : 4, 1, heavy ? 3 : 2.2f, Steel, floor, 24);
            Shine(at, floor, heavy ? 46 : 32, heavy ? .3f : .2f, SteelLight, heavy ? 18 : 13);
            if (heavy)
                Roll(new(at.X, floor - 1), DustAt(at), enemy.Z, .9f);
        }
        if (!b.Hit)
        {
            Star(at, heavy ? 4.6f : 3.4f, 8, Gleam, .85f);
            Shine(at, floor, 28, heavy ? .26f : .15f, light, 9);
            Spray(at, left ? -.7f : Mathf.Pi + .7f, .6f, heavy ? 9 : 5, .9f, heavy ? 2.8f : 2.1f, BodyOf(enemy) is Body.Metal or Body.Stone ? Steel : Threads, floor, 18);
            return;
        }
        _struck[enemy] = 8;
        Star(at, magic || heavy ? 5 : 3.6f, magic ? 10 : 7, magic ? colours : Steel, .8f);
        Fly(at, side, floor, enemy, .6f, heavy ? 12 : magic ? 4 : 6, .8f, heavy ? 3.2f : 2.2f);
        if (heavy)
            Dust(new(at.X, floor), side, enemy.Z, 3, .9f);
        if (magic)
        {
            Spray(at, left ? 0 : Mathf.Pi, 1.4f, 9, .6f, 2.2f, colours, floor, 30);
            Ring(at, 10, 13, colours, .6f);
        }
        Shine(at, floor, magic || heavy ? 40 : 26, magic ? .5f : heavy ? .36f : .22f, light, magic ? 20 : 11);
    }

    // ------------------------------------------------------------ weapons in the air and fire

    static (Color[] Colours, Color Light) ColoursOf(Effect e) => e switch
    {
        { Kind: EffectKind.Fireball or EffectKind.HomingBolt or EffectKind.Fragment } => (Fire, FireLight),
        Projectile { Kind: EffectKind.Bolt } p => p.By!.Class switch
        {
            11 or 32 or 56 or 81 or 108 or 115 => (Gold, GoldLight),
            39 or 42 or 132 or 136 => (Fire, FireLight),
            _ => (Spirit, SpiritLight),
        },
        _ => (Gleam, new(1, .92f, .78f)),
    };

    /// <summary>The bolts of siege engines.</summary>
    static bool Heavy(Effect e) => e is { Kind: EffectKind.Arrow, By.Class: >= 152 and <= 155 };

    void Burns(Effect e, Fight fight)
    {
        var at = new Vector2(e.ScreenX, e.ScreenY + GroundShift);
        float floor = fight.Stage.GroundAt(e.X) - e.Z + GroundShift;
        bool known = _before.TryGetValue(e, out var was);
        _before[e] = at;
        var (colours, light) = ColoursOf(e);
        switch (e.Kind)
        {
            case EffectKind.GroundBlast or EffectKind.AirBlast when !known:
                bool low = e.Kind == EffectKind.GroundBlast;
                var middle = at - new Vector2(0, low ? 6 : 14);
                Spray(middle, -Mathf.Pi / 2, low ? 1.3f : 3.1f, 13, .8f, 3.1f, Fire, floor, 46);
                for (int i = 0; i < 3; i++)
                    Puff(middle + new Vector2(Between(-7, 7), Between(-4, 2)), new(Between(-.35f, .35f), -Between(.15f, .5f)), Between(.9f, 1.5f), Soot, e.Z - 1, .55f, _dice.Next(44, 74), wait: 7 + 3 * i);
                if (low)
                {
                    Roll(new(at.X, floor - 1), DustAt(at), e.Z, 1.3f);
                    Chips(new(at.X, floor - 1), floor, 5, Earth(DustAt(at)), e.Z);
                }
                Shine(at, floor, 62, .55f, FireLight, 26);
                break;
            case EffectKind.Fireball or EffectKind.HomingBolt or EffectKind.Fragment:
                if (_dice.Next(2) == 0)
                    Add(new() { Shape = Shape.Spark, At = at + new Vector2(Between(-3, 3), Between(-3, 3)), Speed = new(Between(-.3f, .3f), Between(-.4f, .2f)), Life = _dice.Next(12, 26), Colours = Fire });
                if (_dice.Next(5) == 0)
                    Puff(at, new(0, -.15f), .6f, Soot, e.Z + 1, .35f, 34);
                Shine(at, floor, 34, .10f, light, 3);
                break;
            case EffectKind.Arrow when known && e is Projectile { IsStuck: false, IsDeflected: false } a && at.DistanceTo(was) < 40:
                // the air it cuts through: from its last place to this one, at its end
                Add(new() { Shape = Shape.Line, At = was, To = at, Life = 10, Strength = .42f, Colours = Gleam });
                if (_strong)
                    for (int i = 0; i < 2; i++)
                        Add(new() { Shape = Shape.Line, At = was + new Vector2(0, i / 2f), To = at + new Vector2(0, i / 2f), Life = 10, Strength = .42f, Colours = Gleam });
                if (Heavy(e))
                    Add(new() { Shape = Shape.Line, At = was + new Vector2(0, .5f), To = at + new Vector2(0, .5f), Life = 15, Strength = .42f, Colours = Gleam });
                break;
            case EffectKind.Bolt when known && at.DistanceTo(was) < 40 && e is Projectile { IsStuck: false, IsDeflected: false }:
                Add(new() { Shape = Shape.Line, At = was, To = at, Life = 13, Strength = .5f, Colours = colours });
                if (_dice.Next(2) == 0)
                    Add(new() { Shape = Shape.Mote, At = at + new Vector2(0, Between(-3, 3)), Speed = new(Between(-.1f, .1f), Between(-.2f, .15f)), Life = _dice.Next(14, 30), Size = 1, Look = _dice.Next(60), Colours = colours });
                Shine(at, floor, 32, .10f, light, 3);
                break;
            case EffectKind.Lightning or EffectKind.Wave or EffectKind.LightColumn when e.Age % 3 == 0:
                bool golden = e.Kind != EffectKind.Lightning;
                Spray(new(at.X, floor - 1), -Mathf.Pi / 2, 1.2f, 3, .8f, 2.4f, golden ? Gold : Spirit, floor, 24);
                Shine(at, floor, 44, .2f, golden ? GoldLight : SpiritLight, 8);
                break;
        }
    }

    // ------------------------------------------------------------ what it is made of

    void Shine(Vector2 at, float ground, float reach, float strength, Color colour, int life) =>
        _lamps.Add(new() { At = at, Ground = ground, Reach = reach * Stronger(1.25f), Strength = strength * Stronger(1.5f), Colour = colour, Life = (int)(life * Stronger(1.3f)) });

    void Spray(Vector2 at, float angle, float spread, int count, float slow, float fast, Color[] colours, float floor, int life)
    {
        count = (int)(count * Stronger(1.8f));
        for (int i = 0; i < count; i++)
            Add(new() { Shape = Shape.Spark, At = at, Speed = Toward(angle + Between(-spread, spread), Between(slow, fast) * Stronger(1.2f)), Fall = .085f, Drag = .965f, Floor = floor + Between(-2, 4),
                Life = (int)(life * Stronger(1.3f) * Between(.5f, 1.15f)), Size = _dice.Next(_strong ? 2 : 5) == 0 ? 1 : .5f, Colours = colours });
    }

    void Scatter(Shape shape, Vector2 at, float angle, float spread, int count, float slow, float fast, Color[] colours, float floor, int z)
    {
        count = (int)(count * Stronger(1.6f));
        for (int i = 0; i < count; i++)
            Add(new() { Shape = shape, At = at, Speed = Toward(angle + Between(-spread, spread), Between(slow, fast)), Fall = .12f, Drag = .985f, Floor = floor + Between(-2, 4),
                Life = _dice.Next(26, 52), Size = _dice.Next(_strong ? 2 : 3) == 0 ? 1 : .5f, Colours = colours, Z = z - 1 });
    }

    void Chips(Vector2 at, float floor, int count, Color[] colours, int z) => Scatter(Shape.Chip, at, -Mathf.Pi / 2, 1.1f, count, .9f, 2.5f, colours, floor, z);

    void Dust(Vector2 at, float side, int z, int count, float size)
    {
        for (int i = 0; i < count; i++)
            Puff(at + new Vector2(Between(-6, 6), -1), new(side * Between(-.15f, .6f), -Between(.05f, .22f)), size * Between(.7f, 1.1f), [DustAt(at)], z - 1, .5f, _dice.Next(28, 50));
    }

    /// <summary>Dust that runs along the ground to all sides, as after something heavy.</summary>
    void Roll(Vector2 at, Color dust, int z, float speed)
    {
        const int count = 8;
        for (int i = 0; i < count; i++)
        {
            var way = Toward(Mathf.Tau * (i + Between(-.3f, .3f)) / count, 1);
            Puff(at + way * new Vector2(5, 1.6f), way * new Vector2(speed, speed * .3f) * Between(.8f, 1.2f), Between(.55f, .85f), [dust], z - 1 - (int)(way.Y * 6), .5f, _dice.Next(20, 34));
        }
    }

    void Puff(Vector2 at, Vector2 speed, float size, Color[] colours, int z, float strength, int life, int wait = 0) =>
        Add(new() { Shape = Shape.Smoke, At = at, Speed = speed, Drag = .96f, Size = size, Colours = colours, Z = z, Strength = strength, Life = life, Look = _dice.Next(4), Age = -wait });

    void Motes(Vector2 at, int count, Color[] colours)
    {
        for (int i = 0; i < count; i++)
            Add(new() { Shape = Shape.Mote, At = at + new Vector2(Between(-6, 6), Between(-7, 7)), Speed = new(Between(-.35f, .35f), -Between(.12f, .6f)), Drag = .985f,
                Life = _dice.Next(26, 52), Size = _dice.Next(3) == 0 ? 2 : 1, Look = _dice.Next(60), Colours = colours });
    }

    void Star(Vector2 at, float size, int life, Color[] colours, float strength)
    {
        const int many = 4;                                 // where everybody strikes at once the figures have to stay visible
        if (_strong && _grains.Count(g => g.Shape is Shape.Star or Shape.Arc && g.At.DistanceSquaredTo(at) < 30 * 30) >= many)
            (size, strength) = (size * .5f, strength * .5f);
        Add(new() { Shape = Shape.Star, At = at, Size = size * Stronger(1.7f), Life = (int)(life * Stronger(1.4f)), Colours = colours, Strength = strength });
    }

    void Ring(Vector2 at, float reach, int life, Color[] colours, float strength) =>
        Add(new() { Shape = Shape.Ring, At = at, Size = reach * Stronger(1.3f), Life = (int)(life * Stronger(1.2f)), Colours = colours, Strength = strength });

    void Line(Vector2 from, Vector2 to, int life, Color[] colours, float strength) =>
        Add(new() { Shape = Shape.Line, At = from, To = to, Life = (int)(life * Stronger(1.4f)), Colours = colours, Strength = Mathf.Min(1, strength * Stronger(1.4f)), Size = 2 });

    void Arc(Vector2 at, float side, float reach, int life, Color[] colours, float strength) =>
        Add(new() { Shape = Shape.Arc, At = at, Turn = side, Size = reach * Stronger(1.35f), Life = (int)(life * Stronger(1.4f)), Colours = colours, Strength = Mathf.Min(1, strength * Stronger(1.6f)) });

    // ------------------------------------------------------------ light on the others

    /// <summary>What lights up the ground, for <see cref="Scenery"/>.</summary>
    public IEnumerable<(Vector2 At, float Reach, float Strength, Color Colour)> Shines =>
        _lamps.Where(l => l.Now > .02f).OrderByDescending(l => l.Now).Select(l => (new Vector2(l.At.X, l.Ground), l.Reach, l.Now, l.Colour));

    /// <summary>What a figure looks like in all this light; null where there is none.</summary>
    public Color? On(Soldier s)
    {
        if (_fight == null)
            return null;
        var sum = Vector3.Zero;
        var middle = MiddleOf(s);
        foreach (var l in _lamps)
        {
            float near = (middle - l.At).LengthSquared() / (l.Reach * l.Reach);
            if (near < 2)
                sum += new Vector3(l.Colour.R, l.Colour.G, l.Colour.B) * l.Now * Mathf.Exp(-near * 2.4f);
        }
        if (_struck.TryGetValue(s, out int left))
            sum += Vector3.One * .45f * left / 9;
        // many blows at once must not bleach the dots
        const float most = .42f;
        static float Soft(float v) => 1 + most * v / (v + most);
        return sum.X > .01f ? new Color(Soft(sum.X), Soft(sum.Y), Soft(sum.Z)) : null;
    }

    // ------------------------------------------------------------ time

    public override void _Process(double delta)
    {
        if (_fight == null)
            return;
        _time = Math.Min(_time + delta * StepsPerSecond, 12);
        for (; _time >= 1; _time--)
        {
            foreach (var g in _grains)
                Move(g);
            _grains.RemoveAll(g => g.Age >= g.Life);
            _lamps.ForEach(l => l.Age++);
            _lamps.RemoveAll(l => l.Age >= l.Life);
            foreach (var s in _struck.Keys.ToList())
                if (--_struck[s] <= 0)
                    _struck.Remove(s);
        }
        _fires.QueueRedraw();
        _sparks.QueueRedraw();
    }

    static void Move(Grain g)
    {
        if (g.Age++ < 0)
            return;
        g.Speed = g.Speed * g.Drag + new Vector2(0, g.Fall);
        g.At += g.Speed;
        if (g.Shape == Shape.Feather)
            g.At.X += .25f * Mathf.Sin((g.Age + g.Look) * .13f);
        if (g.At.Y <= g.Floor || g.Speed.Y <= 0)
            return;
        g.At.Y = g.Floor;
        g.Speed = g.Shape is Shape.Spark or Shape.Chip && g.Speed.Y > .9f ? new(g.Speed.X * .5f, -g.Speed.Y * .35f) : Vector2.Zero;
    }

    // ------------------------------------------------------------ drawing

    /// <summary>What does not shine, with its depth among the figures.</summary>
    public IEnumerable<(int Z, Action Draw)> Among(CanvasItem on) =>
        _grains.Where(g => g.Age >= 0 && g.Shape is Shape.Smoke or Shape.Chip or Shape.Drop or Shape.Feather).Select(g => (g.Z, (Action)(() => PaintDull(on, g))));

    /// <summary>In half dots, as fine as the figures' own.</summary>
    static Vector2 Fine(Vector2 p) => (p * 2).Round() / 2;

    void PaintDull(CanvasItem on, Grain g)
    {
        float size = dot(), fade = Mathf.Min(1, 3 * (1 - g.Old));
        var at = Fine(g.At) * size;
        switch (g.Shape)
        {
            case Shape.Smoke:
                var cloud = Scenery.Cloud(g.Look, g.Old);
                var box = cloud.GetSize() * g.Size * size * .5f;
                on.DrawTextureRect(cloud, new Rect2(at - box * new Vector2(.5f, .7f), box), false, g.Colour with { A = g.Strength * Mathf.Min(1, 6 * g.Old + .3f) * (1 - g.Old) });
                break;
            case Shape.Feather:
                bool flat = Mathf.Sin((g.Age + g.Look) * .13f) > 0;
                on.DrawRect(new Rect2(at, flat ? new Vector2(size * 1.5f, size * .5f) : new Vector2(size, size)), g.Colour with { A = fade });
                break;
            default:
                on.DrawRect(new Rect2(at, Vector2.One * size * g.Size), g.Colour with { A = g.Shape == Shape.Drop ? .85f * fade : fade });
                break;
        }
    }

    void PaintSparks(Painter on)
    {
        float size = dot();
        void Dot(Vector2 at, float side, Color colour) => on.DrawRect(new Rect2(Fine(at) * size, Vector2.One * side * size), colour);
        foreach (var g in _grains)
        {
            if (g.Age < 0)
                continue;
            float left = 1 - g.Old;
            switch (g.Shape)
            {
                case Shape.Spark:
                    Dot(g.At, g.Size, g.Colour);
                    float speed = g.Speed.Length();
                    for (float back = .5f; back < speed * 1.1f; back += .5f)         // quick ones are drawn out
                        Dot(g.At - g.Speed / speed * back, .5f, g.Colour with { A = .65f * (1 - back / (speed * 1.1f)) });
                    break;
                case Shape.Mote:
                    float shine = Mathf.Min(1, 5 * g.Old) * (.65f + .35f * Mathf.Sin((g.Age + g.Look) * .35f)) * Mathf.Min(1, 2.5f * left);
                    Dot(g.At, .5f * g.Size, g.Colour with { A = shine });
                    break;
                case Shape.Star:
                    PaintStar(g, Dot);
                    break;
                case Shape.Line:
                    int count = Math.Max(1, (int)(g.At.DistanceTo(g.To) * 2));
                    for (int i = 0; i <= count; i++)
                    {
                        float along = i / (float)count, ends = g.Size > 1 ? Mathf.Sin(along * Mathf.Pi) : 1;
                        Dot(g.At.Lerp(g.To, along), .5f, g.Colour with { A = g.Strength * left * ends });
                    }
                    break;
                case Shape.Ring:
                    float r = g.Size * (1 - Mathf.Pow(left, 2.2f));
                    int points = Math.Max(12, (int)(r * 7));
                    for (int i = 0; i < points; i++)
                        Dot(g.At + Toward(Mathf.Tau * i / points, r), .5f, g.Colour with { A = g.Strength * left });
                    break;
                case Shape.Arc:
                    PaintArc(g, Dot);
                    break;
            }
        }
    }

    static void PaintStar(Grain g, Action<Vector2, float, Color> dot)
    {
        float grown = Mathf.Sin(Mathf.Pow(Mathf.Clamp((g.Age + 1) / (float)g.Life, 0, 1), .6f) * Mathf.Pi), arm = g.Size * grown;
        var colour = g.Colour with { A = g.Strength };
        dot(g.At - Vector2.One * .25f, 1, colour);
        for (float d = .5f; d <= arm; d += .5f)
        {
            var c = colour with { A = g.Strength * (1 - d / (arm + .5f)) };
            foreach (var way in new[] { Vector2.Left, Vector2.Right, Vector2.Up, Vector2.Down })
                dot(g.At + way * d, .5f, c);
            if (d < arm * .4f)
                foreach (var way in new[] { new Vector2(1, 1), new(1, -1), new(-1, 1), new(-1, -1) })
                    dot(g.At + way * d, .5f, c with { A = c.A * .7f });
        }
    }

    /// <summary>The way of a blade, from above to below; its head runs ahead, its tail fades.</summary>
    static void PaintArc(Grain g, Action<Vector2, float, Color> dot)
    {
        const float from = -1.25f, to = 1.0f;
        float head = Mathf.Min(1, (g.Age + 1) / (g.Life * .45f)), left = 1 - g.Old;
        int count = (int)(g.Size * 5);
        for (int i = 0; i <= count * head; i++)
        {
            float along = i / (float)count, angle = Mathf.Lerp(from, to, along), wide = Mathf.Sin(along * Mathf.Pi) * g.Size * .16f;
            for (float w = 0; w <= wide; w += .5f)
            {
                var p = Toward(angle, g.Size - w);
                dot(g.At + new Vector2((p.X - g.Size * .6f) * g.Turn, p.Y), .5f, g.Colour with { A = g.Strength * left * (.35f + .65f * along / head) });
            }
        }
    }
}
