using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>What shines on a background and what lies on its ground. Places in the original's dots.</summary>
/// <param name="Horizon">The row where the ground begins.</param>
/// <param name="Far">How far away the things behind it are: 1 mountains, 0 a wall.</param>
/// <param name="Shadow">Where the head of a shadow falls for every dot of height.</param>
public sealed record Mood(float Horizon, float Far, Color Haze, float HazeStrength, Color Light, Color Shade, Vector2 Sun, Color SunColour, Vector2 Shadow, Color Dust)
{
    public float Clouds { get; init; }
    public float Mist { get; init; }
    public Color Shafts { get; init; } = Colors.Black;
    public (float From, float To, Color Glint) Water { get; init; }
    public (Vector2 At, float Reach, float Strength)[] Lamps { get; init; } = [];
    public Color Lamp { get; init; } = new(1, .62f, .28f);
    /// <summary>Specks in the air: how many, their colour, and how they move in dots a second.</summary>
    public (int Count, Color Colour, Vector2 Way) Specks { get; init; } = (34, new Color(1, .97f, .82f, .8f), new Vector2(5, -1.5f));
    /// <summary>Feet throw up drops instead of dust.</summary>
    public bool Wet { get; init; }
    public float ShadowStrength { get; init; } = .42f;
    /// <summary>Below this nothing bright is sky, for streets that lead up to it.</summary>
    public float SkyEnd { get; init; } = 200;
    /// <summary>The weather of the map, if it lies over the picture.</summary>
    public FightSky? Sky { get; init; }

    static readonly Color Air = new(.72f, .82f, .92f), Warm = new(1.22f, 1.17f, 1.05f), Cool = new(.68f, .73f, .84f), Sunny = new(1, .86f, .6f),
        Earth = new(.78f, .66f, .50f), Grass = new(.80f, .82f, .62f, .7f), Stone = new(.86f, .83f, .77f);

    static Mood Outside(float horizon, float far, Color dust, float sunX = 236) =>
        new(horizon, far, Air, .20f, Warm, Cool, new(sunX, 14), Sunny * .34f, new(sunX > 160 ? -.55f : .55f, .30f), dust) { Clouds = .8f, Shafts = new Color(.10f, .09f, .06f) };

    static Mood Inside(float horizon, Color light, Color shade, Color dust, params (Vector2, float, float)[] lamps) =>
        new(horizon, 0, new(.5f, .42f, .34f), .10f, light, shade, new(160, 30), Colors.Black, new(.10f, .26f), dust)
        { Lamps = lamps, Specks = (28, new Color(1, .9f, .7f, .65f), new Vector2(2, -1)) };

    static Mood Wall(Color dust) => Outside(14, .8f, dust) with { Clouds = .55f };

    /// <summary>By the number of the background (the pictures are listed in docs/FORMATS.md).</summary>
    public static Mood Of(int background) => background switch
    {
        0 => Outside(48, 1, Grass),
        1 => Outside(46, .5f, Earth) with { Haze = new(.52f, .46f, .62f), SunColour = new Color(.9f, .6f, .7f) * .4f },
        2 => Outside(62, .9f, Earth),
        3 => Outside(56, .15f, Stone, 160) with { Shadow = new(.35f, .30f), SkyEnd = 29 },
        4 => new(62, .55f, new(.66f, .78f, .74f), .36f, new(1.08f, 1.12f, 1.0f), new(.48f, .58f, .58f), new(158, 24), new Color(.75f, .95f, .85f) * .5f, new(.12f, .32f), Grass)
            { Clouds = .5f, Mist = .4f, Shafts = new Color(.15f, .19f, .14f), Specks = (34, new Color(.85f, 1, .75f, .6f), new Vector2(3, -2)) },
        5 => Outside(16, .4f, Grass),
        6 => Outside(58, 1, Stone) with { Water = (40, 57, new Color(.8f, .9f, 1)) },
        7 => Outside(55, 1, new(.86f, .94f, 1)) with { Water = (55, 136, new Color(.85f, .93f, 1)), Wet = true, Clouds = .5f, ShadowStrength = .25f },
        8 => Wall(Stone),
        9 => Inside(14, new(1.12f, 1.05f, .95f), new(.55f, .52f, .56f), Stone, (new(28, 20), 90, .35f)),
        10 or 11 => Wall(Stone),
        12 => Inside(56, new(1.02f, .96f, .88f), new(.50f, .45f, .48f), Stone, (new(79, 20), 62, .75f), (new(255, 20), 62, .75f)),
        13 => Inside(52, new(1.05f, .98f, .90f), new(.52f, .48f, .52f), Stone, (new(141, 28), 60, .7f)) with
            { Sun = new(212, 16), SunColour = new Color(.6f, .8f, .8f) * .35f, Shafts = new Color(.09f, .11f, .11f) },
        14 => Inside(58, new(1.10f, 1.02f, .98f), new(.50f, .44f, .52f), new(.72f, .42f, .40f)) with { Far = .3f, Shafts = new Color(.12f, .10f, .08f), Sun = new(200, 10) },
        15 => Inside(48, new(1.08f, 1.0f, .95f), new(.55f, .48f, .50f), new(.60f, .50f, .46f), (new(122, 24), 40, .7f), (new(198, 24), 40, .7f), (new(60, 20), 80, .4f), (new(260, 20), 80, .4f)),
        16 => Outside(57, 1, Stone) with { Water = (34, 43, new Color(.8f, 1, .95f)) },
        17 => Outside(54, 1, Earth) with { Water = (34, 43, new Color(.9f, 1, 1)) },
        18 => Inside(52, new(1.0f, .92f, .90f), new(.52f, .44f, .52f), new(.45f, .40f, .42f), (new(50, 42), 90, .8f), (new(190, 44), 90, .8f), (new(80, 138), 80, .6f), (new(250, 138), 80, .6f)) with
            { Lamp = new(1, .36f, .12f), Water = (18, 48, new Color(1, .5f, .1f)), Specks = (60, new Color(1, .62f, .22f, 1), new Vector2(3, -14)), Shadow = new(.05f, .32f) },
        19 => new(66, .6f, new(.62f, .62f, .74f), .38f, new(1.0f, 1.02f, 1.12f), new(.46f, .46f, .62f), new(160, 26), new Color(.6f, .62f, .85f) * .4f, new(.15f, .30f), Stone)
            { Mist = .75f, Specks = (20, new Color(.8f, .85f, 1, .5f), new Vector2(4, -1)) },
        20 => Outside(56, .8f, Stone, 214) with { Clouds = .35f },
        21 => Outside(34, .5f, Earth),
        22 => new(0, 0, Colors.Black, 0, new(1.05f, 1, 1.08f), new(.8f, .72f, .9f), new(160, 68), new Color(.6f, .5f, .9f) * .35f, new(0, .25f), new(.7f, .55f, .95f))
            { Specks = (50, new Color(.9f, .7f, 1, .9f), new Vector2(0, -9)) },
        _ => Outside(48, 1, Earth),
    };
}

/// <summary>Something that throws a shadow: the place on the ground below it, in dots, and how to draw it in black.</summary>
public sealed record Shade(Vector2 Ground, Action<CanvasItem> Draw);

/// <summary>
/// Depth and light for the stage of a fight (the user's wish, 2026-12-24; not in the original): the painted background with
/// air, sun, lamps and passing clouds, the figures' shadows, dust under their feet, specks in the air. Only pictures: it
/// reads the fight and changes nothing, and takes its chances from numbers of its own.
/// </summary>
public partial class Scenery : Control
{
    const int StageHeight = 136, GroundShift = 10, Lamps = 4, Flashes = 8;
    /// <summary>So many dots the eye goes to each side, and the seconds for the way there and back.</summary>
    const float Sway = 2.2f, SwayTime = 11;
    /// <summary>Nothing of it is hidden.</summary>
    public const float WholeHole = 10;

    /// <summary>A small cloud or a drop thrown up by feet.</summary>
    sealed class Puff
    {
        public Vector2 At, Speed;
        public float Size;
        public int Z, Age, Life, Shape;
        public Mood Mood = null!;
    }

    static readonly Shader Look = GD.Load<Shader>("res://look/scenery.gdshader"), ShaftLook = GD.Load<Shader>("res://look/shafts.gdshader");
    static Texture2D[]? _clouds;

    readonly ColorRect[] _halves = [NewHalf(), NewHalf()];
    readonly CanvasGroup _dark = new();
    readonly Painter _shadows = new(), _specks = new();
    readonly ColorRect[] _shafts = [NewShaft(), NewShaft()];
    readonly Control _front = new() { MouseFilter = MouseFilterEnum.Ignore };
    readonly List<Puff> _puffs = [];
    readonly Dictionary<Soldier, (int X, int Y)> _before = [];
    Random _dice = new(1);
    Stage? _stage;
    Fight? _fight;
    Mood[] _moods = [];
    float _time;

    sealed partial class Painter : Node2D
    {
        public Action? Paint;
        public override void _Draw() => Paint?.Invoke();
    }

    static ColorRect NewHalf() => new() { Material = new ShaderMaterial { Shader = Look }, MouseFilter = MouseFilterEnum.Ignore };
    static ColorRect NewShaft() => new() { Material = new ShaderMaterial { Shader = ShaftLook }, MouseFilter = MouseFilterEnum.Ignore };

    /// <summary>Fights in the time of day and the weather of the map (the user's choice, 2026-12-25); goes with Settings.MapMood.</summary>
    public static bool FollowsMap { get; set; } = true;
    /// <summary>What the figures' colours are multiplied with.</summary>
    public Color Figures => Visible && _moods.Select(m => m.Sky?.Figures).FirstOrDefault(f => f != null) is { } f ? f : Colors.White;

    float Dot => Size.X / Stage.Width;
    /// <summary>What goes over the figures; it has to be added after them.</summary>
    public Control Front => _front;
    /// <summary>What else lights up the ground of a fight.</summary>
    public Func<IEnumerable<(Vector2 At, float Reach, float Strength, Color Colour)>>? Shines { get; set; }
    public Func<IEnumerable<Shade>> Shades { get; set; } = () => [];

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
        foreach (var half in _halves)
            AddChild(half);
        AddChild(_dark);
        _dark.AddChild(_shadows);
        foreach (var shaft in _shafts)
            _front.AddChild(shaft);
        _front.AddChild(_specks);
        _shadows.Paint = PaintShadows;
        _specks.Paint = PaintSpecks;
        Visible = _front.Visible = false;
    }

    /// <param name="fight">Without one nobody raises dust (the scenes of spells).</param>
    public void Show(Stage stage, Texture2D left, Texture2D right, Vector2 screen, Fight? fight = null)
    {
        (_stage, _fight, _time, _dice) = (stage, fight, 0, new Random(stage.LeftBackground + 1));
        _puffs.Clear();
        _before.Clear();
        Size = _front.Size = new Vector2(screen.X, StageHeight * screen.X / Stage.Width);
        var sky = FollowsMap ? Weather.Now?.Fights : null;
        _moods = [.. new[] { stage.LeftBackground, stage.RightBackground }.Select(Mood.Of).Select(m => sky?.Over(m) ?? m)];
        Set(0, left, 0, stage.Split ? Stage.Middle : Stage.Width, 0, stage.LeftMirrored);
        if (stage.Split)
            Set(1, right, Stage.Middle, Stage.Middle, Stage.Middle, stage.RightMirrored);
        _halves[1].Visible = _shafts[1].Visible = stage.Split;
        _dark.SelfModulate = Colors.White with { A = _moods.Min(m => m.ShadowStrength) };
        Open(false, Vector2.Zero, WholeHole);
        Visible = _front.Visible = true;
        Tint(Vector3.Zero, 0);
        Shine([]);
        if (fight != null)
            Follow();
    }

    public new void Hide() => (_stage, _fight, Visible, _front.Visible) = (null, null, false, false);

    /// <summary>What a spell does to the picture: a colour more or less, and shaking, in dots.</summary>
    public void Tint(Vector3 colour, float shake)
    {
        foreach (var half in _halves)
        {
            ((ShaderMaterial)half.Material).SetShaderParameter("tint", colour);
            ((ShaderMaterial)half.Material).SetShaderParameter("shake", shake);
        }
    }

    void Set(int n, Texture2D picture, int from, int width, int to, bool mirrored)
    {
        var (mood, half, look) = (_moods[n], _halves[n], (ShaderMaterial)_halves[n].Material);
        Vector2 OnStage(Vector2 p) => new(mirrored ? to + width - (p.X - from) : to + p.X - from, p.Y);
        static Vector3 Rgb(Color c) => new(c.R, c.G, c.B);
        var sun = OnStage(mood.Sun);
        var lamps = new Vector4[Lamps];
        foreach (var (lamp, i) in mood.Lamps.Select((l, i) => (l, i)))
            lamps[i] = new(OnStage(lamp.At).X, lamp.At.Y, lamp.Reach, lamp.Strength);
        foreach (var (name, value) in new (string, Variant)[]
        {
            ("picture", picture), ("from", from), ("width", width), ("to", to), ("mirrored", mirrored), ("horizon", mood.Horizon), ("far", mood.Far),
            ("haze", Rgb(mood.Haze)), ("haze_strength", mood.HazeStrength), ("light", Rgb(mood.Light)), ("shade", Rgb(mood.Shade)), ("sun", sun),
            ("sun_colour", Rgb(mood.SunColour)), ("clouds", mood.Clouds), ("mist", mood.Mist), ("water_from", mood.Water.From), ("water_to", mood.Water.To),
            ("glint", Rgb(mood.Water.Glint)), ("lamps", lamps), ("lamp_colour", Rgb(mood.Lamp)),
            ("sky_mix", mood.Sky?.Mix ?? 0), ("sky_high", Rgb(mood.Sky?.High ?? default)), ("sky_low", Rgb(mood.Sky?.Low ?? default)), ("sky_end", mood.SkyEnd), ("veil", mood.Sky?.Veil ?? 0), ("stars", mood.Sky is { Stars: true } ? 1 : 0),
        })
            look.SetShaderParameter(name, value);
        var shaft = (ShaderMaterial)_shafts[n].Material;
        (_shafts[n].Position, _shafts[n].Size) = (new Vector2(to * Dot, 0), new Vector2(width * Dot, StageHeight * Dot));
        shaft.SetShaderParameter("colour", Rgb(mood.Shafts));
        shaft.SetShaderParameter("sun", new Vector2((sun.X - to) * Stage.Width / width, sun.Y));
    }

    /// <summary>On the way into a fight it is seen from farther away, so it goes on beyond the stage, and through a growing hole.</summary>
    public void Open(bool wide, Vector2 middle, float hole)
    {
        for (int n = 0; n < _halves.Length; n++)
        {
            bool split = _stage!.Split;
            float first = n == 1 ? Stage.Middle : wide ? -Stage.Width : 0, last = n == 0 && split ? Stage.Middle : wide ? 2 * Stage.Width : Stage.Width;
            var place = wide ? new Rect2(first, -StageHeight, last - first, 3 * StageHeight) : new Rect2(first, 0, last - first, StageHeight);
            (_halves[n].Position, _halves[n].Size) = (place.Position * Dot, place.Size * Dot);
            ((ShaderMaterial)_halves[n].Material).SetShaderParameter("place", new Vector4(place.Position.X, place.Position.Y, place.Size.X, place.Size.Y));
            foreach (var look in new[] { _halves[n], _shafts[n] }.Select(part => (ShaderMaterial)part.Material))
            {
                look.SetShaderParameter("hole_middle", middle);
                look.SetShaderParameter("hole", hole);
            }
        }
        _dark.Modulate = _specks.Modulate = Colors.White with { A = Mathf.Clamp(2 * hole - 1, 0, 1) };
    }

    public Color DustAt(Vector2 at) => _stage == null ? Colors.White : MoodAt(at.X).Dust;
    Mood MoodAt(float x) => _moods[_stage!.Split && x >= Stage.Middle ? 1 : 0];
    bool MirroredAt(float x) => _stage!.Split && x < Stage.Middle ? _stage.LeftMirrored : _stage.RightMirrored;

    public override void _Process(double delta)
    {
        if (_stage == null)
            return;
        _time += (float)delta;
        foreach (var half in _halves)
        {
            var look = (ShaderMaterial)half.Material;
            look.SetShaderParameter("time", _time);
            look.SetShaderParameter("sway", Sway * Mathf.Cos(_time * Mathf.Tau / SwayTime));
        }
        foreach (var shaft in _shafts)
            ((ShaderMaterial)shaft.Material).SetShaderParameter("time", _time);
        _specks.QueueRedraw();
        _shadows.QueueRedraw();
    }

    // ------------------------------------------------------------ one step of the fight

    /// <summary>After every step: shadows go along, feet raise dust, explosions light up the ground.</summary>
    public void Follow()
    {
        LightUp();
        foreach (var p in _puffs)
        {
            p.Age++;
            p.At += p.Speed;
            p.Speed = p.Mood.Wet ? p.Speed + new Vector2(0, .13f) : p.Speed * .93f;
        }
        _puffs.RemoveAll(p => p.Age >= p.Life);
        foreach (var s in _fight!.Soldiers)
        {
            if (!s.OnStage || s.Mount != null)
                continue;
            int ground = _fight.Stage.GroundAt(s.X);
            bool known = _before.TryGetValue(s, out var was), stands = s.Y >= ground - 1;
            _before[s] = (s.X, s.Y);
            if (!known || s.Flies || !stands)
                continue;
            int way = s.X - was.X;
            if (was.Y < ground - 3)                         // came down again
                Raise(s, 4, 0, 1.3f);
            else if (way != 0 && (_fight.Time + s.Number * 3 + _before.Count) % 5 == 0 && _dice.Next(9) < 3 + 2 * Math.Min(Math.Abs(way), 3))
                Raise(s, 1, -Math.Sign(way), Math.Abs(way) > 2 ? 1.2f : .85f);
            else if (way == 0 && s.Motion == Motion.Push && _dice.Next(9) == 0)
                Raise(s, 1, s.DrawnFacingLeft ? 1 : -1, .9f);
        }
    }

    void Raise(Soldier s, int count, int side, float size)
    {
        var mood = MoodAt(s.X);
        for (int i = 0; i < count; i++)
        {
            float to = side != 0 ? side * (.15f + .35f * _dice.NextSingle()) : (_dice.NextSingle() - .5f) * 1.8f;
            _puffs.Add(new Puff
            {
                At = new(s.ScreenX + side * s.Width * .3f + _dice.Next(-3, 4), s.ScreenY + GroundShift - 1), Z = s.Z - 1, Mood = mood,
                Speed = mood.Wet ? new(to * 1.6f, -.9f - .9f * _dice.NextSingle()) : new(to, -.10f - .16f * _dice.NextSingle()),
                Size = size * (.75f + .5f * _dice.NextSingle()), Life = mood.Wet ? 18 : 26 + _dice.Next(18), Shape = _dice.Next(4),
            });
        }
    }

    /// <summary>What else shines: places in dots, how far, how strong, and the colour.</summary>
    public void Shine(IEnumerable<(Vector2 At, float Reach, float Strength, Color Colour)> lights)
    {
        var at = new Vector4[Flashes];
        var colours = new Vector3[Flashes];
        foreach (var (l, i) in lights.Take(Flashes).Select((l, i) => (l, i)))
            (at[i], colours[i]) = (new(l.At.X, l.At.Y, l.Reach, l.Strength), new(l.Colour.R, l.Colour.G, l.Colour.B));
        Flash(at, colours);
    }

    void LightUp()
    {
        var at = new Vector4[Flashes];
        var colours = new Vector3[Flashes];
        int n = 0;
        Vector3 fire = new(1, .58f, .22f), blue = new(.45f, .65f, 1), white = new(1, .97f, .8f);
        foreach (var e in _fight!.Effects.Where(e => e.Drawn))
        {
            (float Reach, float Strength, Vector3 Colour)? shine = e.Kind switch
            {
                EffectKind.GroundBlast or EffectKind.AirBlast => (52, .85f, fire),
                EffectKind.Fireball or EffectKind.HomingBolt or EffectKind.SkyBlast => (46, .7f, fire),
                EffectKind.MuzzleLight or EffectKind.LaserGlow => (36, .6f, fire),
                EffectKind.Lightning or EffectKind.Laser or EffectKind.Beam => (70, .9f, blue),
                EffectKind.LightColumn => (74, .9f, white),
                _ => null,
            };
            if (shine is not { } l || n == Flashes)
                continue;
            at[n] = new(e.ScreenX, _fight.Stage.GroundAt(e.X) - e.Z + GroundShift, l.Reach, l.Strength);
            colours[n++] = l.Colour;
        }
        foreach (var l in (Shines?.Invoke() ?? []).Take(Flashes - n))
            (at[n], colours[n++]) = (new(l.At.X, l.At.Y, l.Reach, l.Strength), new(l.Colour.R, l.Colour.G, l.Colour.B));
        Flash(at, colours);
    }

    void Flash(Vector4[] at, Vector3[] colours)
    {
        foreach (var half in _halves)
        {
            ((ShaderMaterial)half.Material).SetShaderParameter("flashes", at);
            ((ShaderMaterial)half.Material).SetShaderParameter("flash_colours", colours);
        }
    }

    // ------------------------------------------------------------ pictures

    /// <summary>The figure itself lies dark on the ground, away from the light; who flies has it further off.</summary>
    void PaintShadows()
    {
        if (_stage == null)
            return;
        foreach (var (ground, draw) in Shades())
        {
            var lean = MoodAt(ground.X).Shadow;
            if (MirroredAt(ground.X))
                lean.X = -lean.X;
            var foot = (ground + new Vector2(0, GroundShift)) * Dot;
            // (x, y) from the foot becomes (x - lean.X * y, -lean.Y * y)
            var fall = new Transform2D(new Vector2(1, 0), new Vector2(-lean.X, -lean.Y), Vector2.Zero);
            _shadows.DrawSetTransformMatrix(new Transform2D(0, foot) * fall * new Transform2D(0, -foot));
            draw(_shadows);
        }
        _shadows.DrawSetTransformMatrix(Transform2D.Identity);
    }

    /// <summary>Clouds of dust with the depth where they belong among the figures.</summary>
    public IEnumerable<(int Z, Action Draw)> Dust(Control on) => _puffs.Select(p => (p.Z, (Action)(() => DrawPuff(on, p))));

    void DrawPuff(Control on, Puff p)
    {
        float old = p.Age / (float)p.Life;
        if (p.Mood.Wet)
        {
            float drop = Dot * (p.Shape < 2 ? 1 : .5f);
            on.DrawRect(new Rect2((p.At * 2).Round() / 2 * Dot, new Vector2(drop, drop)), p.Mood.Dust with { A = .85f * (1 - old) });
            return;
        }
        var picture = Clouds[p.Shape * Ages + Math.Min((int)(old * Ages), Ages - 1)];
        // as fine as the dots of the background, half the original's
        var size = picture.GetSize() * (p.Size > 1.25f ? 1.5f : 1);
        var at = (p.At * 2 - new Vector2(size.X / 2, size.Y * .78f)).Round() / 2;
        on.DrawTextureRect(picture, new Rect2(at * Dot, size * Dot / 2), false, p.Mood.Dust with { A = p.Mood.Dust.A * .7f * Mathf.Min(1, 6 * old + .3f) * (1 - old) });
    }

    const int Ages = 5;
    /// <summary>A puff of smoke or dust in white; old from 0 to 1.</summary>
    public static Texture2D Cloud(int shape, float old) => Clouds[(shape & 3) * Ages + Math.Clamp((int)(old * Ages), 0, Ages - 1)];

    static Texture2D[] Clouds => _clouds ??= [.. Enumerable.Range(0, 4 * Ages).Select(n => NewCloud(n / Ages, n % Ages))];

    /// <summary>A puff in dots: round lumps, lit from above, that drift apart with age.</summary>
    static ImageTexture NewCloud(int shape, int age)
    {
        const int across = 26, down = 18;
        var dice = new Random(shape + 1);
        var lumps = Enumerable.Range(0, 5).Select(_ => (X: (dice.NextSingle() - .5f) * 13, Y: (dice.NextSingle() - .5f) * 5, R: 2.2f + 1.7f * dice.NextSingle())).ToArray();
        float spread = .5f + .17f * age, grow = .7f + .16f * age;
        var image = Image.CreateEmpty(across, down, false, Image.Format.Rgba8);
        for (int y = 0; y < down; y++)
            for (int x = 0; x < across; x++)
                foreach (var l in lumps)
                {
                    float dx = x - (13 + l.X * spread), dy = y - (12 + l.Y * spread - age * .8f), r = l.R * grow;
                    if (dx * dx + dy * dy <= r * r)
                    {
                        float bright = dy < -r * .1f ? 1 : .9f;
                        if (image.GetPixel(x, y) is var there && (there.A == 0 || there.R < bright))
                            image.SetPixel(x, y, new Color(bright, bright, bright));
                    }
                }
        return ImageTexture.CreateFromImage(image);
    }

    void PaintSpecks()
    {
        if (_stage == null)
            return;
        int sides = _stage.Split ? 2 : 1;
        for (int n = 0; n < sides; n++)
        {
            if (_moods[n].Sky is { Rain: true })
                PaintRain(n * Stage.Middle, Stage.Width / sides, _moods[n].Horizon);
            var (count, colour, way) = _moods[n].Specks;
            float left = n * Stage.Middle, width = Stage.Width / sides;
            var dice = new Random(n + 5);
            for (int i = 0; i < count / sides; i++)
            {
                float near = .4f + dice.NextSingle(), phase = dice.NextSingle() * Mathf.Tau;
                float x = Mathf.PosMod(dice.NextSingle() * width + way.X * near * _time + 4 * Mathf.Sin(_time * .7f + phase), width) + left;
                float y = Mathf.PosMod(dice.NextSingle() * 126 + way.Y * near * _time + 2 * Mathf.Sin(_time * 1.1f + phase * 2), 126);
                float glow = .6f + .4f * Mathf.Sin(_time * (.9f + near) + phase), edge = Mathf.Clamp(Mathf.Min(y, 126 - y) / 12, 0, 1);
                float size = near > .95f ? Dot : Dot / 2;
                _specks.DrawRect(new Rect2((new Vector2(x, y) * 2).Round() / 2 * Dot, new Vector2(size, size)), colour with { A = colour.A * glow * edge });
            }
        }
    }

    /// <summary>Thin streaks over everything and small rings where drops meet the ground; faint, so that nobody is lost behind them.</summary>
    void PaintRain(float left, float width, float horizon)
    {
        const float slant = .22f, fall = 300, high = StageHeight + 24;
        var dice = new Random(11);
        for (int i = 0; i < width / 3; i++)
        {
            float near = .55f + .6f * dice.NextSingle(), y = Mathf.PosMod(dice.NextSingle() * high + fall * near * _time, high) - 12, length = 9 * near;
            // another place each time it begins again
            float x = left + Mathf.PosMod(dice.NextSingle() * width + 37 * Mathf.Floor((dice.NextSingle() * high + fall * near * _time) / high) - slant * y, width);
            var foot = (new Vector2(x, y) * 2).Round() / 2;
            _specks.DrawLine(foot * Dot, (foot + new Vector2(slant * length, -length)) * Dot, new Color(.82f, .90f, 1, .20f + .18f * near), Dot * (near > .9f ? .5f : .34f));
        }
        for (int i = 0; i < width / 9; i++)
        {
            float age = _time * 2.6f + dice.NextSingle(), turn = Mathf.Floor(age);
            age -= turn;
            var place = new Random(i * 977 + (int)turn);
            float y = Mathf.Lerp(Mathf.Max(horizon, 30) + 3, 128, place.NextSingle()), r = (1 + 2.2f * age) * (.5f + .5f * y / 128);
            var at = new Vector2(left + place.NextSingle() * width, y);
            foreach (float side in new[] { -1f, 1f })
                _specks.DrawRect(new Rect2(((at + new Vector2(side * r, -1.4f * Mathf.Sin(age * Mathf.Pi))) * 2).Round() / 2 * Dot, Vector2.One * Dot * .5f), new Color(.85f, .93f, 1, .55f * (1 - age)));
        }
    }
}
