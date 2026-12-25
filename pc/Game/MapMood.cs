using System.Text.Json;
using Godot;

namespace Langrisser.Game;

/// <summary>What the light and the air of a map are like. Not in the original. Places are given as they are drawn, in cells.</summary>
public sealed record Weather
{
    public Color Sun { get; init; } = new("ffe2b0");
    public float SunStrength { get; init; } = 1.55f;
    public Vector3 SunFrom { get; init; } = new(-12, 16, 9);
    public float Shadows { get; init; } = 1;
    public Color Shade { get; init; } = new("93a9e0");
    public float ShadeStrength { get; init; } = .56f;
    /// <summary>Figures take no light; so much their colours change. Never far from 1: they have to be seen.</summary>
    public Vector3 Figures { get; init; } = Vector3.One;
    public Vector3 WaterLight { get; init; } = Vector3.One;
    public Vector3 WaterGlow { get; init; }
    /// <summary>How much pale cells and ranges shine by themselves, so that the dark does not swallow them.</summary>
    public float Marks { get; init; }

    /// <summary>How bright the cells are that cannot be chosen, as they are seen.</summary>
    public float Pale { get; init; } = .925f;

    public float Breeze { get; init; }
    public int Leaves { get; init; }
    public int Fireflies { get; init; }
    public bool Rain { get; init; }
    public float Mist { get; init; }
    /// <summary>White by day, dark against the evening; none if null.</summary>
    public Vector3? Birds { get; init; }

    /// <summary>Baskets of fire on walls and beside gates.</summary>
    public Vector2[] Fires { get; init; } = [];
    /// <summary>Light in rooms, without a flame.</summary>
    public Vector2[] Rooms { get; init; } = [];
    /// <summary>Middles of windows whose dark panes shine, and half their size.</summary>
    public Vector2[] Panes { get; init; } = [];
    public static readonly Vector2 PaneSize = new(.13f, .21f);
}

/// <summary>Time of day, weather, wind, birds and lamps over the map. All of it lies apart from the stage, which only lends its light and its materials.</summary>
public partial class MapMood(Weather mood, StageInfo info, string folder, Texture2D layers, Func<Vector2> middle) : Node3D
{
    static readonly Vector3 World = new(1, Mathf.Sqrt2, Mathf.Sqrt2);
    const float LampReach = 5.6f, LampStrength = 7;

    public MapMood() : this(null!, null!, null!, null!, null!) { }

    /// <summary>A sample so far: off unless asked for.</summary>
    public static bool On { get; set; } = OS.GetCmdlineUserArgs().Contains("--mood");

    public static Weather? Of(int scenario) => On ? Moods.GetValueOrDefault(scenario) : null;

    static readonly Dictionary<int, Weather> Moods = new()
    {
        // the evening before the night in Loren's house
        [1] = new()
        {
            Sun = new("ffa956"), SunStrength = 2.1f, SunFrom = new(-16, 9.5f, 6), Shade = new("9490d0"), ShadeStrength = .70f,
            Figures = new(1.05f, .97f, .9f), WaterLight = new(.95f, .72f, .78f), WaterGlow = new(.17f, .07f, .02f), Marks = .15f,
            Breeze = .6f, Leaves = 36, Birds = new(.16f, .12f, .16f),
            Rooms = [new(4.6f, 17.4f), new(18.6f, 16.4f), new(19.6f, 26.4f), new(2.6f, 28.4f)],
            Panes = [new(3.185f, 19.66f), new(4.185f, 19.66f), new(7.185f, 19.66f), new(17.19f, 18.66f), new(18.19f, 18.66f), new(21.19f, 18.66f), new(17.86f, 28.66f),
                new(18.86f, 28.66f), new(21.86f, 28.66f), new(22.86f, 28.66f), new(1.185f, 30.66f), new(2.185f, 30.66f), new(5.185f, 30.66f), new(6.185f, 30.66f)],
        },
        // a fair morning: they set out
        [2] = new() { Breeze = 1, Leaves = 44, Birds = new(1, 1, 1) },
        // the castle that shows faintly in the middle of the lake
        [11] = new()
        {
            Sun = new("e8edf0"), SunStrength = 1.05f, Shadows = .55f, Shade = new("a9bad4"), ShadeStrength = .68f, Marks = .2f,
            Figures = new(.97f, .99f, 1), WaterLight = new(.62f, .82f, .86f), WaterGlow = new(.02f, .04f, .045f),
            Mist = .46f, Breeze = .3f, Birds = new(.92f, .95f, 1),
        },
        // Sonia's revenge
        [18] = new()
        {
            Sun = new("b4c6dc"), SunStrength = .72f, Shadows = .5f, Shade = new("8ba2c8"), ShadeStrength = .62f, Marks = .4f,
            Figures = new(.93f, .97f, 1.02f), WaterLight = new(.5f, .62f, .68f), WaterGlow = new(.01f, .02f, .03f),
            Rain = true, Mist = .08f, Breeze = 1.4f, Leaves = 26,
        },
        // the night in the small fort by the lake
        [86] = new()
        {
            Sun = new("86a8ff"), SunStrength = .62f, SunFrom = new(11, 16, 8), Shade = new("5a76dc"), ShadeStrength = .56f, Marks = 1, Pale = .56f,
            Figures = new(.88f, .93f, 1.05f), WaterLight = new(.30f, .38f, .5f), WaterGlow = new(.015f, .03f, .055f),
            Breeze = .4f, Fireflies = 90,
            Fires = [new(19.5f, 1.6f), new(25.5f, 1.6f), new(19.5f, 7.6f), new(25.4f, 8.5f), new(19.5f, 14.6f), new(22.5f, 15.6f), new(28.5f, 8.9f), new(31.5f, 8.9f), new(25.5f, 12.6f),
                new(33.6f, 4.6f), new(33.5f, 14.7f)],
        },
    };

    public Vector3 Figures => mood.Figures;

    readonly List<(OmniLight3D Light, float Seed)> _lamps = [];
    readonly List<ShaderMaterial> _following = [];
    double _time;

    static Shader Look(string name) => GD.Load<Shader>($"res://look/{name}.gdshader");

    // ------------------------------------------------------------ what the stage lends

    public void Shine(DirectionalLight3D sun, Godot.Environment air, IEnumerable<ShaderMaterial> surfaces)
    {
        (sun.LightColor, sun.LightEnergy, sun.ShadowOpacity) = (mood.Sun, mood.SunStrength, mood.Shadows);
        sun.LookAtFromPosition(mood.SunFrom, Vector3.Zero);
        (air.AmbientLightColor, air.AmbientLightEnergy) = (mood.Shade, mood.ShadeStrength);
        var fires = mood.Fires.Select(f => PlaceOf(f, 1.1f)).ToList();
        foreach (var m in surfaces)
        {
            m.SetShaderParameter("breeze", mood.Breeze);
            m.SetShaderParameter("water_light", mood.WaterLight);
            m.SetShaderParameter("water_glow", mood.WaterGlow);
            m.SetShaderParameter("marks_glow", mood.Marks);
            m.SetShaderParameter("pale_tone", mood.Pale);
            m.SetShaderParameter("panes", mood.Panes.Select(p => new Vector4(p.X, p.Y, Weather.PaneSize.X, Weather.PaneSize.Y)).ToArray());
            m.SetShaderParameter("pane_count", mood.Panes.Length);
            m.SetShaderParameter("lamps", fires.Select(f => new Vector4(f.X, f.Y, f.Z, 1)).ToArray());
            m.SetShaderParameter("lamp_count", fires.Count);
        }
    }

    // ------------------------------------------------------------ what is added

    public override void _Ready()
    {
        for (int i = 0; i < mood.Fires.Length; i++)
        {
            AddLamp(PlaceOf(mood.Fires[i], 1.6f) + new Vector3(0, 0, .5f), i, 1);
            AddFire(PlaceOf(mood.Fires[i], 0), i);
        }
        for (int i = 0; i < mood.Rooms.Length; i++)
            AddLamp(PlaceOf(mood.Rooms[i], 1.5f), 50 + i, .75f);
        if (mood.Leaves > 0)
            AddSwarm("drift", mood.Leaves, new QuadMesh { Size = Vector2.One * .26f }).SetShaderParameter("bright", mood.Figures);
        if (mood.Fireflies > 0)
            AddSwarm("drift", mood.Fireflies, new QuadMesh { Size = Vector2.One * .24f }).SetShaderParameter("kind", 1);
        if (mood.Rain)
        {
            AddSwarm("rain", 900, new QuadMesh { Size = new Vector2(.028f, 1) });
            AddSplashes();
        }
        if (mood.Mist > 0)
            foreach (float height in new[] { .35f, .9f, 1.6f })
                AddMist(height);
        if (mood.Birds != null)
            AddBirds();
    }

    void AddLamp(Vector3 at, float seed, float strength)
    {
        var light = new OmniLight3D
        {
            Position = at, LightColor = new Color("ffa045"), LightEnergy = LampStrength * strength, OmniRange = LampReach, OmniAttenuation = 1.35f, LightSpecular = 0,
        };
        light.SetMeta("strength", strength);
        _lamps.Add((light, seed));
        AddChild(light);
    }

    /// <summary>It stands upright, stretched as the figures are.</summary>
    void AddFire(Vector3 foot, float seed)
    {
        const float wide = .62f, tall = wide * 22 / 13 * 1.41421f;
        var look = new ShaderMaterial { Shader = Look("flame") };
        look.SetShaderParameter("seed", seed);
        AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(wide, tall) }, MaterialOverride = look, Position = foot + new Vector3(0, tall / 2, .02f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    /// <summary>Many small shapes that find their places by themselves; the shader only learns where the view is.</summary>
    ShaderMaterial AddSwarm(string look, int count, Mesh shape)
    {
        var m = new ShaderMaterial { Shader = Look(look) };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = Places(shape, Enumerable.Repeat(Vector3.Zero, count).ToList()), MaterialOverride = m,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(-Vector3.One * 500, Vector3.One * 1000),
        });
        _following.Add(m);
        return m;
    }

    static MultiMesh Places(Mesh shape, List<Vector3> at)
    {
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = shape, InstanceCount = at.Count };
        for (int i = 0; i < at.Count; i++)
            many.SetInstanceTransform(i, new Transform3D(Basis.Identity, at[i]));
        return many;
    }

    void AddSplashes()
    {
        const int perCell = 3;
        const float above = .04f;
        var at = (from y in Enumerable.Range(0, info.Height) from x in Enumerable.Range(0, info.Width) let h = info.HeightAt(new Vector2(x, y))
                  from _ in Enumerable.Range(0, perCell) select new Vector3(x + .5f, h, y + .5f + h) * World + Vector3.Up * above).ToList();
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = Places(new PlaneMesh { Size = new Vector2(.24f, .24f * 1.41421f) }, at), MaterialOverride = new ShaderMaterial { Shader = Look("splash") },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    void AddMist(float height)
    {
        const float beyond = 24;
        var m = new ShaderMaterial { Shader = Look("mist") };
        m.SetShaderParameter("strength", mood.Mist);
        m.SetShaderParameter("drift", 1 + height * .4f);
        m.SetShaderParameter("layers", layers);
        m.SetShaderParameter("layers_size", new Vector2(info.Width, info.Height));
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(info.Width + 2 * beyond, info.Height + 2 * beyond) }, MaterialOverride = m, SortingOffset = height,
            Position = new Vector3(info.Width / 2f, height, info.Height / 2f) * World, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        _mists.Add(m);
    }
    readonly List<ShaderMaterial> _mists = [];

    /// <summary>The ranges open the mist, so it has to know their strength; the map gets darker with it.</summary>
    public void Follow(Color range, Color threat, float dim)
    {
        foreach (var m in _mists)
        {
            m.SetShaderParameter("range_color", range);
            m.SetShaderParameter("threat_color", threat);
            m.SetShaderParameter("dim", dim);
        }
    }

    // ------------------------------------------------------------ places

    List<Vector3[]>? _faces;

    /// <summary>Where something stands in the world that is drawn at this place of the map: on top of what is seen there.</summary>
    Vector3 PlaceOf(Vector2 drawn, float above)
    {
        _faces ??= Faces();
        float height = 0;
        foreach (var t in _faces)
        {
            var (a, b, c) = (Drawn(t[0]), Drawn(t[1]), Drawn(t[2]));
            float whole = (b - a).Cross(c - a);
            if (Mathf.Abs(whole) < 1e-5f)
                continue;
            float u = (drawn - a).Cross(c - a) / whole, v = (b - a).Cross(drawn - a) / whole;
            if (u >= 0 && v >= 0 && u + v <= 1)
                height = Math.Max(height, t[0].Y + u * (t[1].Y - t[0].Y) + v * (t[2].Y - t[0].Y));
        }
        return new Vector3(drawn.X, height, drawn.Y + height) * World + Vector3.Up * above;
        static Vector2 Drawn(Vector3 v) => new(v.X, v.Z - v.Y);
    }

    List<Vector3[]> Faces()
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(Assets.File($"{folder}/scene.json")));
        var found = new List<Vector3[]>();
        foreach (var name in new[] { "cut", "rock" })
        {
            if (!json.RootElement.TryGetProperty(name, out var part))
                continue;
            var p = part.GetProperty("p").EnumerateArray().Select(x => x.GetSingle()).Chunk(3).Select(v => v.Length == 3 ? new Vector3(v[0], v[1], v[2]) : default).ToArray();
            found.AddRange(part.GetProperty("i").EnumerateArray().Select(x => x.GetInt32()).Chunk(3).Select(t => t.Select(i => p[i]).ToArray()));
        }
        return found;
    }

    // ------------------------------------------------------------ birds

    /// <summary>Four pictures of 13 x 9 dots, flying to the right: wings up, level, down, level.</summary>
    static readonly string[][] Wings =
    [
        ["...ww........", "....www......", "....wwww.....", ".gwwwwwwwwy..", "..ggwwwww....", ".............", ".............", ".............", "............."],
        [".............", ".............", "...wwwww.....", ".gwwwwwwwwy..", "..ggggwww....", "....ggg......", ".............", ".............", "............."],
        [".............", ".............", ".............", ".gwwwwwwwwy..", "..gwwwwww....", "....gggg.....", "...ggg.......", "..gg.........", "............."],
        [".............", ".............", "...wwwww.....", ".gwwwwwwwwy..", "..ggggwww....", "....ggg......", ".............", ".............", "............."],
    ];
    static ImageTexture? _wings;

    const int Flock = 6;
    const float Between = 13, First = 1.2f, FlightHeight = 4.5f, FlightSpeed = 5.2f;
    readonly List<(MeshInstance3D Bird, MeshInstance3D Shadow, Vector3 Place)> _birds = [];
    double _flight = -1;
    Vector3 _start;
    int _way = 1, _flights;

    static ImageTexture WingPictures()
    {
        var image = Image.CreateEmpty(4 * 13, 9, false, Image.Format.Rgba8);
        for (int f = 0; f < 4; f++)
            for (int y = 0; y < 9; y++)
                for (int x = 0; x < 13; x++)
                    image.SetPixel(13 * f + x, y, Wings[f][y][x] switch { 'w' => new("f6f4ee"), 'g' => new("a9b3c4"), 'y' => new("e0a030"), _ => Colors.Transparent });
        return ImageTexture.CreateFromImage(image);
    }

    void AddBirds()
    {
        _wings ??= WingPictures();
        const float wide = .9f, tall = wide * 9 / 13;
        for (int i = 0; i < Flock; i++)
        {
            MeshInstance3D Wing(string look, Mesh shape)
            {
                var m = new ShaderMaterial { Shader = Look(look) };
                m.SetShaderParameter("picture", _wings!);
                if (look == "bird")
                    m.SetShaderParameter("bright", mood.Birds!.Value);
                var wing = new MeshInstance3D { Mesh = shape, MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
                AddChild(wing);
                return wing;
            }
            var bird = Wing("bird", new QuadMesh { Size = new Vector2(wide, tall) });
            bird.RotationDegrees = new Vector3(-45, 0, 0);          // towards the camera
            float side = (i + 1) / 2 * (i % 2 == 0 ? 1 : -1);
            _birds.Add((bird, Wing("bird_shadow", new PlaneMesh { Size = new Vector2(wide, tall * 1.41421f) }),
                new Vector3(-Math.Abs(side) * 1.15f + .3f * Mathf.Sin(i * 5), .25f * Mathf.Cos(i * 3), side * 1.05f)));
        }
    }

    void MoveBirds()
    {
        const float wayOut = 17;
        double flight = Math.Floor((_time - First) / Between);
        if (_time < First)
            return;
        if (flight != _flight)
        {
            _flight = flight;
            _way = _flights++ % 2 == 0 ? 1 : -1;
            var m = middle();
            _start = new Vector3(m.X - _way * wayOut, FlightHeight, m.Y * 1.41421f + (_flights % 2 == 0 ? 1.5f : -.5f) + FlightHeight);
        }
        float since = (float)(_time - First - flight * Between);
        foreach (var ((bird, shadow, place), i) in _birds.Select((b, i) => (b, i)))
        {
            float along = since * FlightSpeed;
            var at = _start + new Vector3(_way * (along + place.X), place.Y + .25f * Mathf.Sin(since * 1.6f + i), place.Z - along * .13f);
            bool seen = along < 2 * wayOut + 6;
            (bird.Visible, shadow.Visible) = (seen, seen);
            bird.Position = at;
            shadow.Position = at - mood.SunFrom * ((at.Y - .06f) / mood.SunFrom.Y);
            bird.Scale = shadow.Scale = new Vector3(_way, 1, 1);
            float beat = since * 9 + i * 2.3f;
            float frame = Mathf.PosMod(since * .5f + i * .37f, 1) > .72f ? 1 : Mathf.PosMod(Mathf.Floor(beat), 4);      // now and then they glide
            ((ShaderMaterial)bird.MaterialOverride).SetShaderParameter("frame", frame);
            ((ShaderMaterial)shadow.MaterialOverride).SetShaderParameter("frame", frame);
        }
    }

    public override void _Process(double delta)
    {
        _time += delta;
        foreach (var (light, seed) in _lamps)
        {
            float t = (float)_time;
            light.LightEnergy = LampStrength * (float)light.GetMeta("strength") * (1 + .07f * Mathf.Sin(t * 9 + seed * 5) + .05f * Mathf.Sin(t * 23 + seed * 11));
        }
        var m = middle();
        foreach (var look in _following)
            look.SetShaderParameter("middle", new Vector3(m.X, 0, (m.Y + 1) * 1.41421f));
        if (_birds.Count > 0)
            MoveBirds();
    }
}
