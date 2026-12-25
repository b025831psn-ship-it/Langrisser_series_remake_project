using System.Text.Json;
using Godot;

namespace Langrisser.Game;

/// <summary>Time of day, weather, wind, birds and lamps over the map. All of it lies apart from the stage, which only lends its light and its materials.</summary>
/// <param name="middle">What the view looks at.</param>
/// <param name="figures">Where somebody stands: birds take another way.</param>
public partial class MapMood(Weather mood, StageInfo info, string folder, Texture2D layers, Func<Vector2> middle, Func<IEnumerable<Vector2>> figures) : Node3D
{
    static readonly Vector3 World = new(1, Mathf.Sqrt2, Mathf.Sqrt2);
    const float RainStrength = .34f;
    const float LampReach = 5.6f, LampStrength = 7;

    public MapMood() : this(null!, null!, null!, null!, null!, null!) { }

    public Vector3 Figures => mood.Figures;
    public Color Sky => mood.Sky;
    readonly StageLamps _places = mood is { Lit: true } ? StageLamps.Of(info.Map) : StageLamps.Of(0);

    readonly List<(OmniLight3D Light, float Seed)> _lamps = [];
    readonly List<ShaderMaterial> _following = [];
    double _time;

    static Shader Look(string name) => GD.Load<Shader>($"res://look/{name}.gdshader");

    // ------------------------------------------------------------ what the stage lends

    /// <summary>Without a mood everything is again as it was.</summary>
    public static void Shine(Weather? mood, MapMood? lamps, DirectionalLight3D sun, Godot.Environment air, IEnumerable<ShaderMaterial> surfaces)
    {
        mood ??= new Weather();
        (sun.LightColor, sun.LightEnergy, sun.ShadowOpacity) = (mood.Sun, mood.SunStrength, mood.Shadows);
        sun.LookAtFromPosition(mood.SunFrom, Vector3.Zero);
        (air.AmbientLightColor, air.AmbientLightEnergy) = (mood.Shade, mood.ShadeStrength);
        const float above = 1.1f;
        var fires = lamps?._places.Fires.Take(StageLamps.MostFires).Select(f => lamps.PlaceOf(f, above)).ToList() ?? [];
        var panes = lamps?._places.Panes.Take(StageLamps.MostPanes).ToArray() ?? [];
        foreach (var m in surfaces)
        {
            m.SetShaderParameter("breeze", mood.Breeze);
            m.SetShaderParameter("water_light", mood.WaterLight);
            m.SetShaderParameter("water_glow", mood.WaterGlow);
            m.SetShaderParameter("marks_glow", mood.Marks);
            m.SetShaderParameter("pale_tone", mood.Pale);
            m.SetShaderParameter("panes", panes);
            m.SetShaderParameter("pane_count", panes.Length);
            m.SetShaderParameter("lamps", fires.Select(f => new Vector4(f.X, f.Y, f.Z, 1)).ToArray());
            m.SetShaderParameter("lamp_count", fires.Count);
        }
    }

    // ------------------------------------------------------------ what is added

    public override void _Ready()
    {
        for (int i = 0; i < _places.Fires.Length; i++)
        {
            AddLamp(PlaceOf(_places.Fires[i], 1.6f) + new Vector3(0, 0, .5f), i, 1);
            AddFire(PlaceOf(_places.Fires[i], 0), i);
        }
        for (int i = 0; i < _places.Rooms.Length; i++)
            AddLamp(PlaceOf(_places.Rooms[i], 1.5f), 50 + i, .75f);
        if (mood.Leaves > 0)
            AddSwarm("drift", mood.Leaves, new QuadMesh { Size = Vector2.One * .26f }).SetShaderParameter("bright", mood.Figures);
        if (mood.Fireflies > 0)
            AddSwarm("drift", mood.Fireflies, new QuadMesh { Size = Vector2.One * .24f }).SetShaderParameter("kind", 1);
        if (mood.Rain)
        {
            _rain = AddSwarm("rain", 900, new QuadMesh { Size = new Vector2(.028f, 1) });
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
        StageView.SetEdge(m, info);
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
    ShaderMaterial? _rain;
    /// <summary>1 as a rule; while cells are being chosen mist and rain draw back.</summary>
    float _thickness = 1;
    bool _choosing;

    /// <summary>The ranges open the mist, so it has to know their strength; the map gets darker with it.</summary>
    public void Follow(Color range, Color threat, float dim, bool choosing)
    {
        _choosing = choosing;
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
        foreach (var name in new[] { "cut", "rock", "crag", "mountain" })
        {
            if (!json.RootElement.TryGetProperty(name, out var part))
                continue;
            var p = part.GetProperty("p").EnumerateArray().Select(x => x.GetSingle()).Chunk(3).Select(v => v.Length == 3 ? new Vector3(v[0], v[1], v[2]) : default).ToArray();
            found.AddRange(part.GetProperty("i").EnumerateArray().Select(x => x.GetInt32()).Chunk(3).Select(t => t.Select(i => p[i]).ToArray()));
        }
        return found;
    }

    // ------------------------------------------------------------ birds

    /// <summary>Four pictures of 13 x 9 dots with a dark rim as the figures have, flying to the right: wings up, level, down, level.</summary>
    static readonly string[][] Wings =
    [
        ["...ww........", "....www......", "....wwww.....", ".gwwwwwwwwy..", "..ggwwwww....", ".............", ".............", ".............", "............."],
        [".............", ".............", "...wwwww.....", ".gwwwwwwwwy..", "..ggggwww....", "....ggg......", ".............", ".............", "............."],
        [".............", ".............", ".............", ".gwwwwwwwwy..", "..gwwwwww....", "....gggg.....", "...ggg.......", "..gg.........", "............."],
        [".............", ".............", "...wwwww.....", ".gwwwwwwwwy..", "..ggggwww....", "....ggg......", ".............", ".............", "............."],
    ];
    static ImageTexture? _wings;

    const int Flock = 4;
    const float Between = 24, First = 3, FlightHeight = 4.5f, FlightSpeed = 5.2f;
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
{
                    bool Solid(int i, int j) => i is >= 0 and < 13 && j is >= 0 and < 9 && Wings[f][j][i] != '.';
                    bool rim = Solid(x - 1, y) || Solid(x + 1, y) || Solid(x, y - 1) || Solid(x, y + 1);
                    image.SetPixel(13 * f + x, y, Wings[f][y][x] switch { 'w' => new("dfe3ea"), 'g' => new("8d99b0"), 'y' => new("c98a2c"), _ => rim ? new("1d2433") : Colors.Transparent });
                }
        return ImageTexture.CreateFromImage(image);
    }

    void AddBirds()
    {
        _wings ??= WingPictures();
        const float wide = .74f, tall = wide * 9 / 13;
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

    const float Climb = .13f;

    /// <summary>So many cells above or below the middle of the view they pass over the fewest figures.</summary>
    float FreeWay(Vector2 m)
    {
        const float width = 1.6f, sight = 9;
        var there = figures().Where(f => Math.Abs(f.X - m.X) < sight).ToList();
        return new[] { -3.2f, -1.6f, 0, 1.6f, 3 }.MinBy(way => there.Count(f => Math.Abs(f.Y - (m.Y + way) + _way * (f.X - m.X) * Climb / 1.41421f) < width));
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
            _start = new Vector3(m.X - _way * wayOut, FlightHeight, (m.Y + FreeWay(m)) * 1.41421f + wayOut * Climb + FlightHeight);
        }
        float since = (float)(_time - First - flight * Between);
        foreach (var ((bird, shadow, place), i) in _birds.Select((b, i) => (b, i)))
        {
            float along = since * FlightSpeed;
            var at = _start + new Vector3(_way * (along + place.X), place.Y + .25f * Mathf.Sin(since * 1.6f + i), place.Z - along * Climb);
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
        const float thin = .22f, change = 3;            // a third of a second
        _thickness = Mathf.MoveToward(_thickness, _choosing ? thin : 1, (float)delta * change);
        foreach (var look in _mists)
            look.SetShaderParameter("strength", mood.Mist * _thickness);
        _rain?.SetShaderParameter("strength", RainStrength * (.4f + .6f * _thickness));
        var m = middle();
        foreach (var look in _following)
            look.SetShaderParameter("middle", new Vector3(m.X, 0, (m.Y + 1) * 1.41421f));
        if (_birds.Count > 0)
            MoveBirds();
    }
}
