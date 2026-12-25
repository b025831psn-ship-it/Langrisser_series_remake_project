using System.Text.Json;
using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The remastered screen: original dots standing on a lit 3D stage. One unit of length = the width of one cell.</summary>
public partial class StageView : Node3D, IMapView
{
    const float FigureSize = 1.15f;
    const float Pitch = 45;
    /// <summary>
    /// The slanted view shortens depth and height to sin and cos of 45 degrees. The stage is stretched by as much, so
    /// that its cells and walls look as square and as tall as they are drawn.
    /// </summary>
    static readonly float Stretch = Mathf.Sqrt2;
    const float MinDistance = 16, MaxDistance = 38;

    /// <summary>0x0607077C: what the command range of player, friends and enemies is painted with.</summary>
    static readonly Color[] RangeColours = [new(.25f, .25f, .82f), new(0, .97f, 0), new(.97f, 0, 0)];

    static Shader Look(string name) => GD.Load<Shader>($"res://look/{name}.gdshader");

    /// <summary>Soft shadows in corners and finer edges; a weak graphics card is spared them.</summary>
    public static bool Rich
    {
        get => _rich;
        set
        {
            _rich = value;
            _shown?.ApplyQuality();
        }
    }
    static bool _rich = !OS.GetCmdlineUserArgs().Contains("--plain");
    static StageView? _shown;

    readonly MapScene _scene;
    StageInfo _info = null!;
    Godot.Environment _air = null!;
    readonly Dictionary<Member, MeshInstance3D> _figures = [];
    readonly CanvasLayer _grade = new() { Layer = 1 };
    readonly Node3D _ground = new() { Scale = new Vector3(1, Stretch, Stretch) };     // measured in cells
    Camera3D _camera = null!;
    DirectionalLight3D _sun = null!;
    Vector2 _center;
    float _distance = 26;

    readonly List<ShaderMaterial> _surfaces = [];
    Image _layers = null!;
    ImageTexture _layerPicture = null!;
    (int Version, Unit? Led, Cell Leader, int Range) _layersShown = (-1, null, default, 0);

    public StageView(MapScene scene) => _scene = scene;
    public StageView() : this(null!) { }

    public Vector2 Center => _center;

    public bool Shown
    {
        set
        {
            Visible = value;
            _grade.Visible = value;
            _camera.Current = value;
            ProcessMode = value ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        }
    }

    public override void _Ready()
    {
        AddLight();
        AddChild(_ground);
        BuildGround();
        _camera = new Camera3D { Fov = UsualFov, Near = UsualNear, Far = 200, Current = true };
        AddChild(_camera);
        AddGrade();
        _shown = this;
        ApplyQuality();
    }

    public override void _ExitTree()
    {
        if (_shown == this)
            _shown = null;
    }

    string Folder { get; set; } = "";

    void BuildGround()
    {
        _roofs.Clear();
        _hidden.Clear();
        _pictures.Clear();
        Folder = StageInfo.FolderOf(_scene.Battle.Save.Map);
        _info = StageInfo.Load(Folder);
        var ground = _scene.Battle.Ground;
        _layers = Image.CreateEmpty(ground.Width, ground.Height, false, Image.Format.Rgba8);
        _layerPicture = ImageTexture.CreateFromImage(_layers);
        _layersShown = (-1, null, default, 0);
        _air.BackgroundColor = Beyond;
        AddStage();
        AddWater();
        SetMood();
        TilesChanged(from y in Enumerable.Range(0, ground.Height) from x in Enumerable.Range(0, ground.Width) select new Cell(x, y));
        GC.Collect();                           // what was read is several times as large as what is kept
    }

    public void MapChanged()
    {
        foreach (var part in _ground.GetChildren())
        {
            _ground.RemoveChild(part);
            part.QueueFree();
        }
        _surfaces.Clear();
        _beyond.Clear();
        _trees.Clear();
        (_patches, _patchPicture, _tiles, _roof) = (null, null, null, null);
        _wentBeyond = false;
        BuildGround();
    }

    /// <summary>The stage of scenario 8: under the sky, but without shadows of clouds.</summary>
    const int Bridge = 10;
    MapMood? _mood;

    /// <summary>The settings were changed, or another map is there.</summary>
    public static void MoodChanged() => _shown?.SetMood();

    /// <summary>Time of day, weather, wind and lamps of this scenario; with none everything is as without them.</summary>
    void SetMood()
    {
        _mood?.QueueFree();
        var weather = Settings.Now.MapMood ? Weather.Of(_scene.Battle.Save.Scenario, _info.Indoor && _info.Map != Bridge) : null;
        Weather.Now = weather;
        _mood = weather == null ? null : new MapMood(weather, _info, Folder, _layerPicture, () => _center);
        MapMood.Shine(weather, _mood, _sun, _air, _surfaces);
        (_sunEnergy, _airEnergy) = (_sun.LightEnergy, _air.AmbientLightEnergy);
        if (_mood != null)
            AddChild(_mood);
    }

    public void DrawSky(CanvasItem on)
    {
        if (_dim <= 0)
            _mood?.DrawBirds(on, _camera);
    }

    float _dim;

    /// <summary>What lies beyond the edge of the map, as dark as the map itself.</summary>
    Color Beyond => _info.Indoor ? Colors.Black           // as the art between the rooms, so no edge is seen
        : new(Math.Max(_night.R - _dim, 0), Math.Max(_night.G - _dim, 0), Math.Max(_night.B - _dim, 0));

    public void Dim(float amount)
    {
        _dim = amount;
        _surfaces.ForEach(m => m.SetShaderParameter("dim", amount));
        _air.BackgroundColor = Beyond;
    }

    // ------------------------------------------------------------ cells that look different now

    const int CellDots = 48, TilesAcross = 16;
    Image? _patches, _tiles;
    ImageTexture? _patchPicture;

    /// <summary>
    /// The art lies on the stage as it is drawn, so a cell gets another picture by laying it over everything that is seen
    /// there: walls, trees and ground.
    /// </summary>
    public void TilesChanged(IEnumerable<Cell> cells)
    {
        var ground = _scene.Battle.Ground;
        bool changed = false, burns = false;
        foreach (var c in cells)
        {
            int at = c.Y * ground.Width + c.X;
            if (at >= ground.Tile.Length)
                continue;
            var place = new Rect2I(c.X * CellDots, c.Y * CellDots, CellDots, CellDots);
            if (ground.Tile[at] == ground.Untouched[at])
            {
                if (_patches == null || _patches.GetPixel(place.Position.X, place.Position.Y).A == 0)
                    continue;
                _patches.FillRect(place, Colors.Transparent);
            }
            else
            {
                _patches ??= Image.CreateEmpty(ground.Width * CellDots, ground.Height * CellDots, false, Image.Format.Rgba8);
                _tiles ??= TileSheet();
                int tile = ground.Tile[at];
                burns |= tile == Fire;
                _patches.BlitRect(_tiles, new Rect2I(new Vector2I(tile % TilesAcross, tile / TilesAcross) * CellDots, place.Size), place.Position);
            }
            changed = true;
            if (_trees.TryGetValue(new Vector2I(c.X, c.Y), out var tree))
                tree.Visible = ground.Tile[at] == ground.Untouched[at];
        }
        if (!changed)
            return;
        LayRoof();
        if (burns)                              // the fire takes trees and rocks with it, as in the art
            foreach (var m in _surfaces)
                m.SetShaderParameter("falls", 2f);
        if (_patchPicture != null)
            _patchPicture.Update(_patches);
        else
        {
            _patchPicture = ImageTexture.CreateFromImage(_patches);
            foreach (var m in _surfaces)
                m.SetShaderParameter("patches", _patchPicture);
        }
    }

    /// <summary>
    /// Scenarios 17, 31 and 33: the closed rooms of the temple are covered with this picture until somebody opens them. It is a
    /// roof, so it lies on the walls instead of being painted over the walls and the floor inside.
    /// </summary>
    const int Fire = 0x80, TempleMap = 16, RoofTile = 255, RoofHeight = 3;
    MeshInstance3D? _roof;
    Material _walls = null!;

    void LayRoof()
    {
        if (Assets.IsFirst || _scene.Battle.Save.Map != TempleMap)
            return;
        _roof?.QueueFree();
        _roof = null;
        var ground = _scene.Battle.Ground;
        var covered = Enumerable.Range(0, ground.Tile.Length).Where(i => ground.Tile[i] == RoofTile && ground.Untouched[i] != RoofTile).ToList();
        if (covered.Count == 0)
            return;
        var solid = new Vector2(12.5f / ground.Width, 1.5f / ground.Height);       // any solid dot of a wall: the changed picture lies over it
        var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        foreach (int i in covered)
        {
            var corner = new Vector3(i % ground.Width, RoofHeight, i / ground.Width + RoofHeight);     // the art is slanted
            foreach (var (x, z) in new[] { (0, 0), (1, 0), (1, 1), (0, 0), (1, 1), (0, 1) })
            {
                mesh.SetNormal(Vector3.Up);
                mesh.SetUV(solid);
                mesh.AddVertex(corner + new Vector3(x, 0, z));
            }
        }
        _roof = new MeshInstance3D { Mesh = mesh.Commit(), MaterialOverride = _walls, CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided };
        _ground.AddChild(_roof);
    }

    /// <summary>All 256 pictures of the map, those too that only a spell or an event shows.</summary>
    Image TileSheet()
    {
        var sheet = Image.LoadFromFile(Assets.File($"{Folder}/tiles.webp"));
        sheet.Convert(Image.Format.Rgba8);
        return sheet;
    }

    void ApplyQuality()
    {
        _air.SsaoEnabled = Rich;
        GetViewport().Msaa3D = Rich ? Viewport.Msaa.Msaa4X : Viewport.Msaa.Msaa2X;
        RenderingServer.DirectionalSoftShadowFilterSetQuality(Rich ? RenderingServer.ShadowQuality.SoftHigh : RenderingServer.ShadowQuality.SoftLow);
    }

    void AddLight()
    {
        _sun = new DirectionalLight3D
        {
            ShadowEnabled = true, ShadowBias = .03f,
            ShadowNormalBias = .6f, ShadowBlur = 2.2f, DirectionalShadowMaxDistance = 110,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits, LightAngularDistance = 0,
        };
        AddChild(_sun);
        _air = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = _night,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            TonemapMode = Godot.Environment.ToneMapper.Linear,
            GlowEnabled = true, GlowIntensity = .25f, GlowStrength = .9f, GlowHdrThreshold = .85f, GlowBloom = 0,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive,
            SsaoRadius = .8f, SsaoIntensity = 3.2f, SsaoPower = 1.4f, SsaoLightAffect = .35f,
        };
        AddChild(new WorldEnvironment { Environment = _air });
    }

    void AddStage()
    {
        var materials = new Dictionary<string, ShaderMaterial>
        {
            ["ground"] = Surface("ground"),
            ["edge"] = Surface("ground", new Color(.26f, .29f, .34f)),       // the dim land around the map
            ["cut"] = Surface("cut"),
            ["mountain"] = Surface("cut"),
            ["side"] = Surface("cut", new Color(.42f, .42f, .46f) * _info.Gain),
            ["crag"] = Surface("cut"),              // rock that also reaches below the ground
            ["rock"] = Surface("tree"),
            ["around"] = Surface("cut", new Color(.26f, .29f, .34f)),        // cliffs of the dim land
        };
        materials["mountain"].SetShaderParameter("low_cut", .06f);
        if (Cave)
        {
            materials["mountain"].SetShaderParameter("cave", 1f);
            materials["mountain"].SetShaderParameter("bump", 1.6f);
            materials["side"].SetShaderParameter("cave", 1f);
            materials["side"].SetShaderParameter("bump", 0f);
            materials["ground"].SetShaderParameter("cave", 2f);
        }
        _walls = materials["cut"];
        materials["cut"].SetShaderParameter("falls", _info.Map == Bridge ? 1f : 0f);
        var pictureSizes = new[] { "cut", "rock", "around" }.ToDictionary(n => n, n => materials[n].GetShaderParameter("picture").As<Texture2D>().GetSize());

        using var json = JsonDocument.Parse(File.ReadAllBytes(Assets.File($"{Folder}/scene.json")));
        _landAround = json.RootElement.TryGetProperty("edge", out var around) && around.GetProperty("p").GetArrayLength() > 0;
        foreach (var part in json.RootElement.EnumerateObject())
        {
            T[] Numbers<T>(string key, Func<JsonElement, T> read)
            {
                var list = part.Value.GetProperty(key);
                var all = new T[list.GetArrayLength()];
                int at = 0;
                foreach (var number in list.EnumerateArray())
                    all[at++] = read(number);
                return all;
            }
            float[] Floats(string key) => Numbers(key, x => x.GetSingle());
            if (part.Value.GetProperty("p").GetArrayLength() == 0)
                continue;
            bool replaced = EdgeLook > 0 && LandBeyond;
            if (replaced && part.Name is "edge" or "around")
                continue;                                   // the land beyond is made of the map's own
            float[] p = Floats("p"), u = Floats("u");
            if (part.Name == "tree")
            {
                AddTrees(p, u);
                continue;
            }
            var n = Floats("n");
            var corners = Numbers("i", x => x.GetInt32());
            var quads = corners.Length / 6 * 4 == p.Length / 3;     // cliffs and boulders are curved shapes whose parts share their corners
            if (quads && part.Name is ("cut" or "rock" or "around"))
                KeepInside(u, pictureSizes[part.Name]);
            if (Cave && quads && part.Name == "cut" && json.RootElement.TryGetProperty("mountain", out var rock))
            {
                (var sides, corners) = RockSides(p, u, corners, [.. rock.GetProperty("u").EnumerateArray().Select(x => x.GetSingle())], pictureSizes["cut"] / 48);
                AddShape(new Shape(p, n, u, sides), materials["side"], shadow: true);
                MeasureRoofs(p, sides);
            }
            if (replaced && Valley && part.Name == "cut")
                corners = WithoutSideFloors(p, corners);
            if (replaced)
                AddBeyond(part.Name, p, n, u, corners);
            var shape = new Shape(p, n, u, corners);
            if (part.Name is not ("ground" or "edge"))
                MeasureRoofs(p, corners);
            AddShape(shape, materials[part.Name], shadow: part.Name is not ("ground" or "edge"));
            if (EdgeLook == 0 && part.Name is ("ground" or "edge"))
                AddMirrored(p, n, shape.Arrays(shape.Corners), materials["edge"]);
        }
    }

    /// <summary>
    /// Corners of triangles. The stage was made with counter-clockwise front faces, Godot's are clockwise.
    /// </summary>
    sealed class Shape
    {
        public readonly Vector3[] Places, Slants;
        public readonly Vector2[] Pictures;
        public readonly int[] Corners;

        public Shape(Vector3[] places, Vector3[] slants, Vector2[] pictures, int[] corners) =>
            (Places, Slants, Pictures, Corners) = (places, slants, pictures, corners);

        public Shape(float[] p, float[] n, float[] u, int[] corners)
        {
            (Places, Slants, Pictures, Corners) = (new Vector3[p.Length / 3], new Vector3[p.Length / 3], new Vector2[p.Length / 3], new int[corners.Length]);
            for (int k = 0; k < Places.Length; k++)
            {
                Places[k] = new Vector3(p[3 * k], p[3 * k + 1], p[3 * k + 2]);
                Slants[k] = new Vector3(n[3 * k], n[3 * k + 1], n[3 * k + 2]);
                Pictures[k] = new Vector2(u[2 * k], u[2 * k + 1]);
            }
            for (int t = 0; t < corners.Length; t += 3)
                (Corners[t], Corners[t + 1], Corners[t + 2]) = (corners[t], corners[t + 2], corners[t + 1]);
        }

        public Godot.Collections.Array Arrays(int[] corners)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = Places;
            arrays[(int)Mesh.ArrayType.Normal] = Slants;
            arrays[(int)Mesh.ArrayType.TexUV] = Pictures;
            arrays[(int)Mesh.ArrayType.Index] = corners;
            return arrays;
        }

        /// <summary>The part of it made of these triangles, with no corners but its own.</summary>
        public Shape Part(List<int> triangles)
        {
            var known = new Dictionary<int, int>();
            var mine = new int[triangles.Count];
            for (int t = 0; t < mine.Length; t++)
            {
                if (!known.TryGetValue(triangles[t], out mine[t]))
                    known[triangles[t]] = mine[t] = known.Count;
            }
            var (places, slants, pictures) = (new Vector3[known.Count], new Vector3[known.Count], new Vector2[known.Count]);
            foreach (var (from, to) in known)
                (places[to], slants[to], pictures[to]) = (Places[from], Slants[from], Pictures[from]);
            return new(places, slants, pictures, mine);
        }
    }

    /// <summary>Large shapes are cut into squares of cells: only what the camera or the light sees of them is drawn.</summary>
    void AddShape(Shape shape, Material look, bool shadow)
    {
        const int square = 8, small = 500;
        IEnumerable<Shape> pieces = [shape];
        if (shape.Corners.Length > 3 * small)
        {
            var squares = new Dictionary<Vector2I, List<int>>();
            for (int t = 0; t < shape.Corners.Length; t += 3)
            {
                var middle = (shape.Places[shape.Corners[t]] + shape.Places[shape.Corners[t + 1]] + shape.Places[shape.Corners[t + 2]]) / 3;
                var at = new Vector2I(Mathf.FloorToInt(middle.X / square), Mathf.FloorToInt(middle.Z / square));
                if (!squares.TryGetValue(at, out var list))
                    squares[at] = list = [];
                list.AddRange([shape.Corners[t], shape.Corners[t + 1], shape.Corners[t + 2]]);
            }
            pieces = squares.Values.Select(shape.Part);
        }
        foreach (var piece in pieces)
        {
            var mesh = new ArrayMesh();
            using (var arrays = piece.Arrays(piece.Corners))
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            _ground.AddChild(new MeshInstance3D
            {
                Mesh = mesh, MaterialOverride = look,
                CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.DoubleSided : GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
    }

    /// <summary>The stage has dim land beside the map, the map's own ground mirrored.</summary>
    bool _landAround;

    /// <summary>
    /// That land goes on above and below the map too: the leaning camera sees a little above it, and the view goes further down
    /// when somebody at the lower edge talks. Harbours, ships and castles by the water have none in the stage and get it here on
    /// all sides.
    /// </summary>
    void AddMirrored(float[] p, float[] n, Godot.Collections.Array arrays, Material dim)
    {
        if (!_landAround && _info.Water == null)
            return;
        var (left, top, right, bottom) = (_info.Inner[0], _info.Inner[1], _info.Inner[2], _info.Inner[3]);
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var turned = indices.Chunk(3).SelectMany(t => new[] { t[0], t[2], t[1] }).ToArray();
        foreach (float? x in _landAround ? new float?[] { null } : [null, left, right])
            foreach (float? z in new float?[] { null, top, bottom })
            {
                if (x == null && z == null)
                    continue;
                arrays[(int)Mesh.ArrayType.Vertex] = p.Chunk(3)
                    .Select(v => new Vector3(x is { } a ? 2 * a - v[0] : v[0], v[1] - .01f, z is { } b ? 2 * b - v[2] : v[2])).ToArray();
                arrays[(int)Mesh.ArrayType.Normal] = n.Chunk(3).Select(v => new Vector3(x == null ? v[0] : -v[0], v[1], z == null ? v[2] : -v[2])).ToArray();
                arrays[(int)Mesh.ArrayType.Index] = x == null || z == null ? turned : indices;
                var beyond = new ArrayMesh();
                beyond.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                _ground.AddChild(new MeshInstance3D { Mesh = beyond, MaterialOverride = dim, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            }
    }

    /// <summary>
    /// Four corners after four corners: each picture ends in the middle of its outermost dots. Otherwise a trace of the
    /// neighbouring picture shows as a thin line along the edge.
    /// </summary>
    static void KeepInside(float[] uv, Vector2 size)
    {
        for (int q = 0; q + 8 <= uv.Length; q += 8)
            for (int axis = 0; axis < 2; axis++)
            {
                var at = Enumerable.Range(0, 4).Select(k => uv[q + 2 * k + axis] * size[axis]).ToArray();
                float low = Mathf.Round(at.Min()) + .5f, high = Mathf.Round(at.Max()) - .5f;
                if (high > low)
                    for (int k = 0; k < 4; k++)
                        uv[q + 2 * k + axis] = Mathf.Clamp(at[k], low, high) / size[axis];
            }
    }

    // ------------------------------------------------------------ trees

    readonly Dictionary<Vector2I, MeshInstance3D> _trees = [];
    ShaderMaterial _tree = null!;

    /// <summary>Each tree is a shape of its own (four corners in the stage's list), so that it can go when its cell changes.</summary>
    void AddTrees(float[] corners, float[] pictures)
    {
        _tree = Surface("tree");
        _tree.SetShaderParameter("sway", .05f);
        var picture = Image.LoadFromFile(Assets.File($"{Folder}/tree.webp"));
        var shapes = new Dictionary<Rect2, ArrayMesh>();
        foreach (var (t, u) in corners.Chunk(4 * 3).Zip(pictures.Chunk(4 * 2)))
        {
            var (left, right, top, bottom, z) = (t[0], t[3], t[1], t[7], t[2]);
            var part = new Rect2(u[0], u[1], u[2] - u[0], u[5] - u[1]);
            if (!shapes.TryGetValue(part, out var shape))
                shapes[part] = shape = TreeShape.Make(picture, part);
            var tree = new MeshInstance3D
            {
                Mesh = shape, Position = new Vector3((left + right) / 2, bottom, z - .05f),
                Scale = new Vector3(right - left, top - bottom, right - left), MaterialOverride = _tree,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided,
            };
            // the art is slanted: what stands higher is drawn further up, and its place in the stage lies nearer by as much
            _trees[new Vector2I(Mathf.FloorToInt(tree.Position.X), Mathf.FloorToInt(z - Mathf.Max(bottom, 0)))] = tree;
            if (EdgeLook > 0 && LandBeyond)
                AddTreesBeyond(tree);
            _ground.AddChild(tree);
        }
    }

    /// <summary>Many surfaces share the stage's few large pictures.</summary>
    readonly Dictionary<string, Texture2D> _pictures = [];

    Texture2D Picture(string name, bool height = false) =>
        _pictures.TryGetValue(name, out var p) ? p : _pictures[name] = Assets.Texture($"{Folder}/{name}.webp", true, height ? Image.Format.R8 : null);

    /// <summary>In caves the rock is calmer, its sides lie in shade and the floor is a little lighter. Started with --cave 0: as before, for comparing.</summary>
    static readonly bool CaveLook = !(OS.GetCmdlineUserArgs() is var a && Array.IndexOf(a, "--cave") is >= 0 and var i && a[i + 1] == "0");
    bool Cave => CaveLook && _info.Map is (19 or 34 or 37);

    /// <summary>
    /// Walls of rock that face left or right are seen at a slant, which presses their stones into upright lines: they get a
    /// look of their own, in shade. Returned are the corners of all other walls. Rock is what the curved walls are painted with.
    /// </summary>
    static (int[] Sides, int[] Others) RockSides(float[] p, float[] u, int[] corners, float[] rock, Vector2 cells)
    {
        var stones = rock.Chunk(2).Select(c => ((int)(c[0] * cells.X), (int)(c[1] * cells.Y))).ToHashSet();
        bool IsSide(int[] quad) => quad.Max(k => p[3 * k]) - quad.Min(k => p[3 * k]) < .05f
            && stones.Contains(((int)(quad.Average(k => u[2 * k]) * cells.X), (int)(quad.Average(k => u[2 * k + 1]) * cells.Y)));
        var quads = corners.Chunk(6).ToLookup(q => IsSide([.. q.Distinct()]));
        return ([.. quads[true].SelectMany(q => q)], [.. quads[false].SelectMany(q => q)]);
    }

    /// <summary>A picture of the stage and how high its paint stands, which the light then catches.</summary>
    ShaderMaterial Surface(string picture, Color? tint = null)
    {
        var m = new ShaderMaterial { Shader = Look("surface") };
        m.SetShaderParameter("picture", Picture(picture));
        m.SetShaderParameter("relief", Picture($"{picture}_h", height: true));
        m.SetShaderParameter("bump", picture == "ground" ? 4.7f : 3.4f);
        m.SetShaderParameter("crisp", 1f);
        m.SetShaderParameter("calm", .1f);
        m.SetShaderParameter("clouds", _info.Indoor ? 0f : 1f);
        if (picture is "cut" or "ground" && _info.Water is { } water && water.Color[2] > 40)
            m.SetShaderParameter("sea", new Vector3(water.Color[0], water.Color[1], water.Color[2]) / 255);
        m.SetShaderParameter("bridge_map", _info.Map == Bridge);
        m.SetShaderParameter("tint", tint ?? new Color(1.22f, 1.2f, 1.2f) * _info.Gain);
        return WithLayers(m);
    }

    /// <summary>Everything the map is made of shows the pale cells and the command range (look/layers.gdshaderinc).</summary>
    ShaderMaterial WithLayers(ShaderMaterial m)
    {
        m.SetShaderParameter("layers", _layerPicture);
        m.SetShaderParameter("threat_color", MapScene.ThreatColour);
        m.SetShaderParameter("layers_size", new Vector2(_layers.GetWidth(), _layers.GetHeight()));
        SetEdge(m);
        _surfaces.Add(m);
        return m;
    }

    void AddWater()
    {
        if (_info.Water is not { } water)
            return;
        var m = WithLayers(new ShaderMaterial { Shader = Look("water") });
        var tone = Color.Color8((byte)water.Color[0], (byte)water.Color[1], (byte)water.Color[2]).SrgbToLinear();
        m.SetShaderParameter("better", 1f);
        m.SetShaderParameter("own", false);
        m.SetShaderParameter("dots", 24f);
        m.SetShaderParameter("shore", Assets.Texture($"{Folder}/shore.webp"));
        m.SetShaderParameter("clouds", _info.Indoor ? 0f : 1f);
        m.SetShaderParameter("tone", new Vector3(tone.R, tone.G, tone.B));
        m.SetShaderParameter("area", new Vector4(0, 0, _info.Width, _info.Height));
        m.SetShaderParameter("inner", new Vector4(_info.Inner[0], _info.Inner[1], _info.Inner[2], _info.Inner[3]));
        const int far = 9;
        var (x0, z0, x1, z1) = (Math.Min(water.Area[0], _info.Inner[0] - far), Math.Min(water.Area[1], _info.Inner[1] - far),
            Math.Max(water.Area[2], _info.Inner[2] + far), water.Area[3] + far);
        _ground.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(x1 - x0, z1 - z0) }, MaterialOverride = m,
            Position = new Vector3((x0 + x1) / 2, water.Height, (z0 + z1) / 2),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    /// <summary>Slight blur at the upper and lower edge, warmer colours and darker corners.</summary>
    void AddGrade()
    {
        var rect = new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = new ShaderMaterial { Shader = Look("grade") },
        };
        rect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _grade.AddChild(rect);
        AddChild(_grade);
    }

    /// <summary>
    /// The dots keep their original colours, so figures take no light, only cast a shadow. They stand upright and are
    /// stretched by as much as the slanted view shortens them, which leaves every dot a square on the screen.
    /// </summary>
    MeshInstance3D AddFigure()
    {
        var material = new ShaderMaterial { Shader = _figureLook };
        material.SetShaderParameter("outline", .42f);
        material.SetShaderParameter("bright", 1.1f);
        var s = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(FigureSize, FigureHeight) * Rim }, MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided,
        };
        AddChild(s);
        // dark under the feet; the quad above is not stretched with the ground, so neither is this
        s.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(1.05f, .62f * Stretch) }, MaterialOverride = new ShaderMaterial { Shader = _blobLook },
            Position = new Vector3(0, .012f - Lift, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        return s;
    }

    static readonly float FigureHeight = FigureSize / Mathf.Cos(Mathf.DegToRad(Pitch));

    /// <summary>From the feet to the middle of the picture, whose lowest row of dots is empty.</summary>
    static readonly float Lift = FigureHeight * (.5f - 1 / 24f);
    /// <summary>The picture has one empty dot around it for the outline.</summary>
    const float Rim = 26 / 24f;
    readonly Shader _figureLook = Look("figure"), _blobLook = Look("blob");

    public void Paint(int step)
    {
        foreach (var s in _figures.Values)
            s.Visible = false;
        foreach (var m in _scene.Visible)
        {
            if (!_figures.TryGetValue(m, out var s))
                _figures[m] = s = AddFigure();
            s.Visible = true;
            var facing = _scene.FacingOf(m);
            var look = (ShaderMaterial)s.MaterialOverride;
            var strip = _scene.Figures.Strip(m, Figures.Fine);
            look.SetShaderParameter("picture", strip);
            look.SetShaderParameter("cell", strip.GetHeight());
            look.SetShaderParameter("frame", Figures.Frame(facing, _scene.PoseOf(m).Foot ?? (_scene.LooksOut(m) ? step : 0)));
            look.SetShaderParameter("mirror", facing == Facing.Left ? 1 : 0);
            look.SetShaderParameter("grey", _scene.IsDone(m) ? 1 : 0);
            look.SetShaderParameter("flash", _scene.PoseOf(m).Flash);
            look.SetShaderParameter("tint", _mood?.Figures ?? Vector3.One);
            look.SetShaderParameter("rows", _scene.PoseOf(m).Risen);
            s.Position = Feet(_scene.PlaceOf(m)) + new Vector3(0, Lift * _upright, 0);
            s.Scale = new Vector3(1, _upright, 1);
            s.Rotation = new Vector3(0, _yaw, 0);
        }
        const float cellsPerDot = FigureSize / 24;
        (_camera.HOffset, _camera.VOffset) = (_scene.Shake.X * cellsPerDot, -_scene.Shake.Y * cellsPerDot);
        PaintFlags();
        PaintLayers();
        PaintShines();
    }

    // ------------------------------------------------------------ the light of spells

    const int MostShines = 8, WithShadow = 2;
    float _sunEnergy, _airEnergy;            // without a spell
    readonly OmniLight3D[] _shines = new OmniLight3D[MostShines];
    bool _shone;

    /// <summary>Real lights for the ground, walls and trees; water and figures take no light and are told.</summary>
    void PaintShines()
    {
        var lights = _scene.Shines;
        bool any = lights.Count > 0 || _scene.Gloom > 0;
        if (!any && !_shone)
            return;
        _shone = any;
        float left = 1 - _scene.Gloom;
        (_sun.LightEnergy, _air.AmbientLightEnergy) = (_sunEnergy * left, _airEnergy * left);
        var at = new Vector4[MostShines];
        var colours = new Vector3[MostShines];
        for (int i = 0; i < MostShines; i++)
        {
            if (i >= lights.Count)
            {
                if (_shines[i] != null)
                    _shines[i].Visible = false;
                continue;
            }
            var (cell, height, colour, strength, reach) = lights[i];
            if (_shines[i] == null)
                AddChild(_shines[i] = new OmniLight3D { ShadowEnabled = i < WithShadow, ShadowBias = .06f, OmniAttenuation = 1.1f, LightSpecular = 0 });
            var place = Feet(cell) + new Vector3(0, height * Stretch + .25f, .1f);
            (_shines[i].Visible, _shines[i].Position, _shines[i].LightColor, _shines[i].LightEnergy, _shines[i].OmniRange) = (true, place, colour, strength, reach * 1.25f);
            at[i] = new(place.X, place.Y, place.Z, reach * 1.25f);
            colours[i] = new Vector3(colour.R, colour.G, colour.B) * strength;
        }
        foreach (var m in _surfaces)
        {
            m.SetShaderParameter("shine_at", at);
            m.SetShaderParameter("shine_colour", colours);
            m.SetShaderParameter("gloom", _scene.Gloom);
        }
        foreach (var s in _figures.Values.Where(s => s.Visible))
        {
            const float share = .22f, kept = .45f;              // they stay easier to see than the ground
            var shine = Vector3.One * -_scene.Gloom * kept;
            for (int i = 0; i < Math.Min(lights.Count, MostShines); i++)
            {
                float far = Mathf.Clamp(1 - s.Position.DistanceTo(new Vector3(at[i].X, at[i].Y, at[i].Z)) / at[i].W, 0, 1);
                shine += colours[i] * far * far * share;
            }
            float most = Mathf.Max(shine.X, Mathf.Max(shine.Y, shine.Z));
            if (most > 0)
                shine /= 1 + most * 1.5f;                        // never so much that the dots are lost in white
            ((ShaderMaterial)s.MaterialOverride).SetShaderParameter("shine", shine);
        }
    }

    readonly List<MeshInstance3D> _flags = [];
    Texture2D? _flagPictures;

    void PaintFlags()
    {
        if (_scene.Flags.Count > 0)
            _flagPictures ??= Assets.Texture("screen/flags.png");
        while (_flags.Count < _scene.Flags.Count)
        {
            var flag = AddFigure();
            ((ShaderMaterial)flag.MaterialOverride).SetShaderParameter("picture", _flagPictures!);
            _flags.Add(flag);
        }
        for (int i = 0; i < _flags.Count; i++)
        {
            _flags[i].Visible = i < _scene.Flags.Count;
            if (!_flags[i].Visible)
                continue;
            ((ShaderMaterial)_flags[i].MaterialOverride).SetShaderParameter("frame", MapScene.FlagPicture);
            _flags[i].Position = Feet(new Vector2(_scene.Flags[i].X, _scene.Flags[i].Y)) + new Vector3(0, Lift, 0);
        }
    }

    /// <summary>
    /// The art is slanted: a cell that lies higher by h is drawn further up by h. Its place in the stage is higher and
    /// nearer by h, so that it is seen where it is drawn.
    /// </summary>
    Vector3 Corner(Vector2 cell)
    {
        float h = _info.HeightAt(cell);
        return new Vector3(cell.X, h, cell.Y + h);
    }
    /// <summary>In the world, not in cells: figures are not stretched with the ground. They stand on the lower edge of the cell, where the
    /// original's 24 x 24 dots end, so that the cursor frames them.</summary>
    Vector3 Feet(Vector2 cell) => (Corner(cell) + new Vector3(.5f, 0, 1)) * new Vector3(1, Stretch, Stretch);

    /// <summary>Not among the bricks around the original's map, where the dim land lies.</summary>
    bool Within(int x, int y) => x >= _info.Inner[0] && x < _info.Inner[2] && y >= _info.Inner[1] && y < _info.Inner[3];

    void PaintLayers()
    {
        var led = _scene.ShowsRange ? _scene.Led : null;
        var now = (_scene.LayerVersion, led, led == null ? default : new Cell(led[0].X, led[0].Y), led == null ? 0 : Combat.CommandRange(_scene.Battle, led));
        if (now != _layersShown)
        {
            _layersShown = now;
            HashSet<Cell> range = _scene.Struck ?? (led == null ? [] : [.. _scene.CommandCells(led)]);
            for (int y = 0; y < _layers.GetHeight(); y++)
                for (int x = 0; x < _layers.GetWidth(); x++)
                    _layers.SetPixel(x, y, new Color(_scene.Open is { } open && Within(x, y) && !open.Contains(new Cell(x, y)) ? 1 : 0, range.Contains(new Cell(x, y)) ? 1 : 0, _scene.Threat?.Contains(new Cell(x, y)) == true ? 1 : 0));
            _layerPicture.Update(_layers);
        }
        var colour = _scene.Struck != null ? MapScene.StruckColour : led == null ? Colors.Transparent : RangeColours[(int)MapScene.SideOf(led)] with { A = _scene.RangeStrength };
        _mood?.Follow(colour, MapScene.ThreatColour, _dim, _scene.Open != null);
        foreach (var m in _surfaces)
        {
            m.SetShaderParameter("range_color", colour);
            m.SetShaderParameter("ground_tint", _scene.Tint);
            m.SetShaderParameter("choosing", _scene.Open != null);
        }
    }

    /// <summary>Like the original's, the view ends where the map ends; only for somebody who talks it goes further: so that
    /// he is lifted above the window at the lower edge, and at the left one stands beside his portrait and not behind it.</summary>
    public Vector2 Inside(Vector2 cell, bool beyond) => Inside(cell, beyond, talker: cell.X);

    /// <param name="talker">The column that has to be seen beside the portrait.</param>
    Vector2 Inside(Vector2 cell, bool beyond, float talker)
    {
        var (ground, screen) = (_scene.Battle.Ground, GetViewport().GetVisibleRect().Size);
        var first = new Vector2(screen.X, screen.Y - StatusBar.Height) / 2 * CellsPerPixel;
        const float slant = .6f;            // so much more the leaning camera sees below
        var last = new Vector2(ground.Width, ground.Height - slant) - first;
        float left = first.X;
        if (beyond)
        {
            last.Y = ground.Height - 2;
            left = Math.Min(left, talker + (screen.X / 2 - TalkWindow.BesideFace(screen.X)) * CellsPerPixel);
        }
        return new Vector2(first.X > last.X ? Math.Min((first.X + last.X) / 2, Math.Max(left, cell.X)) : Between(cell.X, left, last.X), Between(cell.Y, first.Y, last.Y));
        static float Between(float at, float low, float high) => low > high ? (low + high) / 2 : Mathf.Clamp(at, low, high);
    }

    // ------------------------------------------------------------ the camera's flight into a fight

    const float UsualFov = 20, UsualNear = 1;
    static readonly Color _night = new("0b1622"), _day = new("a9c4d8");

    /// <summary>While the camera flies, figures turn to it and are only as tall as its slant asks for.</summary>
    float _yaw, _upright = 1;

    /// <summary>What the camera looks at and from where; angles in degrees.</summary>
    readonly record struct Shot(Vector3 Target, float Pitch, float Yaw, float Distance, float Fov)
    {
        public Vector3 Eye
        {
            get
            {
                var (a, yaw) = (Mathf.DegToRad(Pitch), Mathf.DegToRad(Yaw));
                return Target + new Vector3(Mathf.Sin(yaw) * Mathf.Cos(a), Mathf.Sin(a), Mathf.Cos(yaw) * Mathf.Cos(a)) * Distance;
            }
        }

        public float[] Numbers => [Target.X, Target.Y, Target.Z, Pitch, Yaw, Distance, Fov];
        public static Shot Of(float[] n) => new(new Vector3(n[0], n[1], n[2]), n[3], n[4], n[5], n[6]);
    }

    void Take(Shot s)
    {
        _camera.Fov = s.Fov;
        _camera.LookAtFromPosition(s.Eye, s.Target);
        (_yaw, _upright) = (Mathf.DegToRad(s.Yaw), Mathf.Cos(Mathf.DegToRad(Pitch)) / Mathf.Max(Mathf.Cos(Mathf.DegToRad(s.Pitch)), .6f));
    }

    Shot Usual => new(Target, Pitch, 0, _distance, UsualFov);
    Vector3 BodyOf(Vector2 cell) => Feet(cell) + new Vector3(0, .5f, 0);

    /// <summary>
    /// Up over the two, down to the defender, round to the attacker's side and on over their heads, until the open ground
    /// lies ahead as it does in the fight's picture. The function that comes back shows the moment 0 to 1 and says how much
    /// the picture is drawn out.
    /// </summary>
    public Action<float> Dive(Vector2 attacker, Vector2 defender)
    {
        var (a, d) = (BodyOf(attacker), BodyOf(defender));
        var shots = Flights(a, d).MinBy(f => Blocked(f, a, d))!;
        if (Blocked(shots, a, d) > Bearable)
            shots = Above(a, d);
        var middle = (a + d) / 2;
        var hiding = _trees.Values.Where(tree => Hides(tree, middle)).ToList();
        _hidden.AddRange(hiding);
        _air.BackgroundColor = _info.Indoor ? _night : _mood?.Sky ?? _day;        // what lies beyond the edge of the map comes into view
        _camera.Near = .05f;
        return t =>
        {
            foreach (var tree in hiding)
                tree.Visible = t < .32f;                    // they go while the picture is drawn out
            DarkenEdge(1 - Mathf.SmoothStep(0, .3f, t));
            Take(shots(t));
        };
    }

    /// <summary>Low ones first, and round to the attacker's side.</summary>
    IEnumerable<Func<float, Shot>> Flights(Vector3 a, Vector3 d)
    {
        float side = a.X <= d.X ? -1 : 1;
        return from raised in new[] { 0, 9, 18, 28 } from way in new[] { side, -side } select PathTo(a, d, way, raised);
    }

    /// <summary>For checks: how badly walls are in the way of the best flight between two cells.</summary>
    internal int DiveBlocked(Vector2 attacker, Vector2 defender)
    {
        var (a, d) = (BodyOf(attacker), BodyOf(defender));
        return Flights(a, d).Min(f => Blocked(f, a, d));
    }

    Func<float, Shot> PathTo(Vector3 a, Vector3 d, float side, float raised)
    {
        var middle = (a + d) / 2;
        const float last = 9.5f, reach = 4;                 // so far down it looks in the end: the horizon is where the fight's is
        float slant = Mathf.DegToRad(last);
        var end = middle + new Vector3(0, 1.25f - Mathf.Sin(slant) * reach + raised * .03f, -1.1f - Mathf.Cos(slant) * reach);
        return Smooth([0, .2f, .47f, .72f, 1],
            [Usual, new(middle, 64, 0, 23, 26), new(d, 25 + raised, side * 7, 4.4f, 40), new(a.Lerp(d, .4f), 20 + raised, side * 32, 4.2f, 42), new(end, last, 0, reach, 42)]);
    }

    /// <summary>
    /// A curve through all shots that never stands still in between and never swings beyond a shot (Fritsch and Carlson);
    /// it starts and ends at rest.
    /// </summary>
    static Func<float, Shot> Smooth(float[] at, Shot[] shots)
    {
        var y = shots.Select(s => s.Numbers).ToArray();
        int last = at.Length - 1, count = y[0].Length;
        var speed = new float[at.Length, count];
        for (int k = 0; k < count; k++)
            for (int i = 1; i < last; i++)
            {
                float before = (y[i][k] - y[i - 1][k]) / (at[i] - at[i - 1]), after = (y[i + 1][k] - y[i][k]) / (at[i + 1] - at[i]);
                speed[i, k] = before * after <= 0 ? 0 : 2 * before * after / (before + after);
            }
        return t =>
        {
            int i = 0;
            while (i < last - 1 && t > at[i + 1])
                i++;
            float h = at[i + 1] - at[i], u = Mathf.Clamp((t - at[i]) / h, 0, 1), v = 1 - u;
            var now = new float[count];
            for (int k = 0; k < count; k++)
                now[k] = v * v * (1 + 2 * u) * y[i][k] + u * u * (3 - 2 * u) * y[i + 1][k] + h * u * v * (v * speed[i, k] - u * speed[i + 1, k]);
            return Shot.Of(now);
        };
    }

    /// <summary>How high walls, roofs and rocks stand in each cell, measured in cells.</summary>
    readonly Dictionary<Vector2I, float> _roofs = [];

    void MeasureRoofs(float[] p, int[] corners)
    {
        foreach (var t in corners.Chunk(3))
        {
            float x0 = t.Min(i => p[3 * i]), x1 = t.Max(i => p[3 * i]), z0 = t.Min(i => p[3 * i + 2]), z1 = t.Max(i => p[3 * i + 2]), top = t.Max(i => p[3 * i + 1]);
            const float within = .01f;
            for (int x = Mathf.FloorToInt(x0 + within); x <= Mathf.FloorToInt(Math.Max(x0, x1 - within)); x++)
                for (int z = Mathf.FloorToInt(z0 + within); z <= Mathf.FloorToInt(Math.Max(z0, z1 - within)); z++)
                    _roofs[new(x, z)] = Math.Max(top, _roofs.GetValueOrDefault(new(x, z), -99));
        }
    }

    float RoofAt(Vector3 place) => _roofs.GetValueOrDefault(new(Mathf.FloorToInt(place.X), Mathf.FloorToInt(place.Z / Stretch)), -99) * Stretch;

    /// <summary>In how many moments the camera is inside a wall or a wall stands between it and the two.</summary>
    /// <summary>So much may be in the way for a moment.</summary>
    const int Bearable = 4;

    /// <summary>Between high walls the camera only comes down as steeply as it looks at the map anyway, where nothing hides the two.</summary>
    Func<float, Shot> Above(Vector3 a, Vector3 d)
    {
        var middle = (a + d) / 2;
        return Smooth([0, .2f, .6f, 1], [Usual, new(middle, 62, 0, 23, 26), new(middle, 50, 0, 8.5f, 34), new(middle, 44, 0, 6, 34)]);
    }

    int Blocked(Func<float, Shot> flight, Vector3 a, Vector3 d)
    {
        const float air = .3f;
        int bad = 0;
        for (float t = .3f; t <= 1; t += .05f)
        {
            var eye = flight(t).Eye;
            if (eye.Y < RoofAt(eye) + air)
                bad += 4;
            if (t > .8f)                                    // past them
                continue;
            foreach (var who in new[] { a, d })
                for (float way = .1f; way < .8f; way += .1f)
                    if (eye.Lerp(who, way) is var p && p.Y < RoofAt(p))
                    {
                        bad++;
                        break;
                    }
        }
        return bad;
    }

    /// <summary>Trees between the low camera and the two; they come back with <see cref="Focus"/>.</summary>
    readonly List<MeshInstance3D> _hidden = [];

    static bool Hides(MeshInstance3D tree, Vector3 middle)
    {
        const float near = 6.5f, beyond = 2.5f, beside = 3.5f;
        var at = tree.Position * new Vector3(1, Stretch, Stretch) - middle;
        return at.Z > -beyond && Math.Abs(at.X) < (at.Z > 0 ? near : beside) && at.Z < near;
    }

    /// <summary>The view shows more than it may when nobody talks.</summary>
    bool _wentBeyond;

    public void Focus(Vector2 cell, bool beyond = false)
    {
        _hidden.ForEach(tree => tree.Visible = true);
        _hidden.Clear();
        DarkenEdge(1);
        (_yaw, _upright, _camera.Fov, _camera.Near, _air.BackgroundColor) = (0, 1, UsualFov, UsualNear, Beyond);
        var middle = Inside(cell, beyond, talker: 1.5f);        // the first column inside the map's frame
        if (!beyond && _wentBeyond)             // back from there without a jump: not further out than it is
        {
            if (cell.X < middle.X && _center.X < middle.X)
                middle.X = Math.Max(cell.X, _center.X);
            if (cell.Y > middle.Y && _center.Y > middle.Y)
                middle.Y = Math.Min(cell.Y, _center.Y);
        }
        _center = middle;
        _wentBeyond = middle != Inside(middle, false);
        float a = Mathf.DegToRad(Pitch);
        var target = Target;
        _camera.LookAtFromPosition(target + new Vector3(0, Mathf.Sin(a), Mathf.Cos(a)) * _distance, target);
    }

    /// <summary>The status bar covers the lower part: the middle of what is left lies higher. Above the floors of a high castle the
    /// camera rises, else figures up there would be twice as large and leave the window.</summary>
    Vector3 Target => new Vector3(_center.X, FloorHeight, _center.Y + FloorHeight + StatusBar.Height / 2f * CellsPerPixel) * new Vector3(1, Stretch, Stretch);

    /// <summary>How high the floor is around the middle of the view, in cells; what is no higher than usual counts as the ground.</summary>
    float FloorHeight
    {
        get
        {
            const int around = 3;
            float sum = 0;
            for (int y = -around; y <= around; y++)
                for (int x = -around; x <= around; x++)
                    sum += _info.HeightAt(_center + new Vector2(x - .5f, y - .5f));
            sum /= (2 * around + 1) * (2 * around + 1);
            return sum * Mathf.SmoothStep(1.5f, 4.5f, sum);
        }
    }

    public float Row
    {
        get
        {
            Vector2 At(float y) => _camera.UnprojectPosition(new Vector3(_center.X, FloorHeight, y + FloorHeight) * new Vector3(1, Stretch, Stretch));
            return (At(_center.Y) - At(_center.Y - 2)).Y / 2;
        }
    }

    public void Pan(Vector2 pixels)
    {
        Focus(_center + pixels * CellsPerPixel);
    }

    public void Zoom(int steps)
    {
        _distance = Mathf.Clamp(_distance * Mathf.Pow(1.12f, -steps), MinDistance, MaxDistance);
        Focus(_center);
    }

    float CellsPerPixel => 2 * _distance * Mathf.Tan(Mathf.DegToRad(_camera.Fov / 2)) / GetViewport().GetVisibleRect().Size.Y;
    public float DotSize => FigureSize / 24 / CellsPerPixel;
    public Vector2 PointOf(Vector2 cell) => _camera.UnprojectPosition(Feet(cell));

    public Rect2 BoxOf(Cell cell)
    {
        var world = new Vector3(1, Stretch, Stretch);
        var corner = Corner(new Vector2(cell.X, cell.Y));
        var (a, b) = (_camera.UnprojectPosition(corner * world), _camera.UnprojectPosition((corner + new Vector3(1, 0, 1)) * world));
        return new Rect2(a, b - a);
    }

    public Cell? CellAt(Vector2 point, bool figures)
    {
        if (figures)
        {
            Member? hit = null;
            foreach (var (m, s) in _figures.Where(f => f.Value.Visible))
            {
                var top = _camera.UnprojectPosition(s.Position + new Vector3(-.4f, FigureHeight * .45f, 0));
                var foot = _camera.UnprojectPosition(s.Position + new Vector3(.4f, -FigureHeight * .45f, 0));
                if (new Rect2(top, foot - top).HasPoint(point) && (hit is null || m.Y > hit.Y))
                    hit = m;
            }
            if (hit is not null)
                return new Cell(hit.X, hit.Y);
        }
        var from = _camera.ProjectRayOrigin(point);
        var dir = _camera.ProjectRayNormal(point);
        if (dir.Y >= 0)
            return null;
        var p = from - dir * (from.Y / dir.Y);
        var c = new Cell(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Z / Stretch));
        // that holds for flat ground; the eye sees high cells further out, by up to a cell
        const int around = 2;
        var cells = from y in Enumerable.Range(c.Y - around, 2 * around + 1) from x in Enumerable.Range(c.X - around, 2 * around + 1) select new Cell(x, y);
        var seen = cells.Where(_scene.Battle.Ground.Inside).Where(at => _info.HeightAt(new Vector2(at.X, at.Y)) != 0 || at == c)
            .Select(at => (Cell: at, Box: BoxOf(at))).Where(at => at.Box.HasPoint(point)).ToList();
        if (seen.Count > 0)
            return seen.MinBy(at => at.Box.GetCenter().DistanceSquaredTo(point)).Cell;
        return _scene.Battle.Ground.Inside(c) ? c : null;
    }
}
