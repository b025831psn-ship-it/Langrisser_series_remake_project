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
    static readonly Vector3 SunOffset = new(-12, 16, 9);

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
        _camera = new Camera3D { Fov = 20, Near = 1, Far = 200, Current = true };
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
        Folder = StageInfo.FolderOf(_scene.Battle.Save.Map);
        _info = StageInfo.Load(Folder);
        var ground = _scene.Battle.Ground;
        _layers = Image.CreateEmpty(ground.Width, ground.Height, false, Image.Format.Rgba8);
        _layerPicture = ImageTexture.CreateFromImage(_layers);
        _layersShown = (-1, null, default, 0);
        AddStage();
        AddWater();
        TilesChanged(from y in Enumerable.Range(0, ground.Height) from x in Enumerable.Range(0, ground.Width) select new Cell(x, y));
    }

    public void MapChanged()
    {
        foreach (var part in _ground.GetChildren())
        {
            _ground.RemoveChild(part);
            part.QueueFree();
        }
        _surfaces.Clear();
        _trees.Clear();
        (_patches, _patchPicture, _art) = (null, null, null);
        BuildGround();
    }

    public void Dim(float amount) => _surfaces.ForEach(m => m.SetShaderParameter("dim", amount));

    // ------------------------------------------------------------ cells that look different now

    const int CellDots = 48, Covered = 255;
    Image? _patches, _art;
    ImageTexture? _patchPicture;

    /// <summary>
    /// The art lies on the stage as it is drawn, so a cell gets another picture by laying it over everything that is seen
    /// there: walls, trees and ground.
    /// </summary>
    public void TilesChanged(IEnumerable<Cell> cells)
    {
        var ground = _scene.Battle.Ground;
        bool changed = false;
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
                PutTile(ground.Tile[at], place);
            }
            changed = true;
            if (_trees.TryGetValue(new Vector2I(c.X, c.Y), out var tree))
                tree.Visible = ground.Tile[at] == ground.Untouched[at];
        }
        if (!changed)
            return;
        if (_patchPicture != null)
            _patchPicture.Update(_patches);
        else
        {
            _patchPicture = ImageTexture.CreateFromImage(_patches);
            foreach (var m in _surfaces)
                m.SetShaderParameter("patches", _patchPicture);
        }
    }

    /// <summary>The picture of a tile: drawn for this (tools/pcdata.py, tiles), or as the map shows the same tile elsewhere.</summary>
    void PutTile(int tile, Rect2I place)
    {
        string own = Assets.File($"screen/tiles/{_scene.Battle.Save.Map:D2}_{tile:X2}.png");
        if (tile == Covered)
            _patches!.FillRect(place, Colors.Black);
        else if (File.Exists(own))
        {
            var picture = Image.LoadFromFile(own);
            picture.Convert(Image.Format.Rgba8);
            _patches!.BlitRect(picture, new Rect2I(Vector2I.Zero, place.Size), place.Position);
        }
        else if (Array.IndexOf(_scene.Battle.Ground.Untouched, (byte)tile) is >= 0 and var same)
        {
            _art ??= WholeArt();
            var at = new Vector2I(same % _info.Width, same / _info.Width) * CellDots;
            _patches!.BlitRect(_art, new Rect2I(at, place.Size), place.Position);
        }
    }

    Image WholeArt()
    {
        Image Part(string name)
        {
            var part = Image.LoadFromFile(Assets.File($"{Folder}/{name}.webp"));
            part.Convert(Image.Format.Rgba8);
            return part;
        }
        var art = Part("ground");
        var above = Part("cut");
        art.BlendRect(above, new Rect2I(Vector2I.Zero, above.GetSize()), Vector2I.Zero);
        return art;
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
            LightColor = new Color("ffe2b0"), LightEnergy = 1.55f, ShadowEnabled = true, ShadowBias = .03f,
            ShadowNormalBias = .6f, ShadowBlur = 2.2f, DirectionalShadowMaxDistance = 110,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits, LightAngularDistance = 0,
        };
        AddChild(_sun);
        _sun.LookAtFromPosition(SunOffset, Vector3.Zero);
        _air = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("0b1622"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("93a9e0"), AmbientLightEnergy = .56f,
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
            ["rock"] = Surface("tree"),
        };
        materials["mountain"].SetShaderParameter("low_cut", .06f);
        var pictureSizes = new[] { "cut", "rock" }.ToDictionary(n => n, n => materials[n].GetShaderParameter("picture").As<Texture2D>().GetSize());

        using var json = JsonDocument.Parse(File.ReadAllBytes(Assets.File($"{Folder}/scene.json")));
        foreach (var part in json.RootElement.EnumerateObject())
        {
            float[] Floats(string key) => [.. part.Value.GetProperty(key).EnumerateArray().Select(x => x.GetSingle())];
            float[] p = Floats("p"), n = Floats("n"), u = Floats("u");
            if (p.Length == 0)
                continue;
            if (part.Name == "tree")
            {
                AddTrees(p, u);
                continue;
            }
            if (part.Name is "cut" or "rock")
                KeepInside(u, pictureSizes[part.Name]);
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = p.Chunk(3).Select(v => new Vector3(v[0], v[1], v[2])).ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = n.Chunk(3).Select(v => new Vector3(v[0], v[1], v[2])).ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = u.Chunk(2).Select(v => new Vector2(v[0], v[1])).ToArray();
            // the stage was made with counter-clockwise front faces, Godot's are clockwise
            arrays[(int)Mesh.ArrayType.Index] = part.Value.GetProperty("i").EnumerateArray().Select(x => x.GetInt32())
                .Chunk(3).SelectMany(t => new[] { t[0], t[2], t[1] }).ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            _ground.AddChild(new MeshInstance3D
            {
                Mesh = mesh, MaterialOverride = materials[part.Name],
                CastShadow = part.Name is "ground" or "edge" ? GeometryInstance3D.ShadowCastingSetting.Off
                    : GeometryInstance3D.ShadowCastingSetting.DoubleSided,
            });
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
    ShaderMaterial _tree = null!, _seeThrough = null!;

    /// <summary>Each tree is a shape of its own (four corners in the stage's list), so that it can fade in front of a figure.</summary>
    void AddTrees(float[] corners, float[] pictures)
    {
        _tree = Surface("tree");
        _tree.SetShaderParameter("sway", .05f);
        _seeThrough = (ShaderMaterial)_tree.Duplicate();
        _seeThrough.Shader = Look("surface_faded");
        _surfaces.Add(_seeThrough);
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
            _ground.AddChild(tree);
        }
    }

    /// <summary>A tree covers its own cell and most of the one behind it.</summary>
    void FadeTrees()
    {
        var taken = _scene.Visible.Select(m => (Vector2I)_scene.PlaceOf(m).Round()).Concat(_scene.Flags.Select(c => new Vector2I(c.X, c.Y))).ToHashSet();
        foreach (var (cell, tree) in _trees)
            tree.MaterialOverride = taken.Contains(cell) || taken.Contains(cell + Vector2I.Up) ? _seeThrough : _tree;
    }

    /// <summary>A picture of the stage and how high its paint stands, which the light then catches.</summary>
    ShaderMaterial Surface(string picture, Color? tint = null)
    {
        var m = new ShaderMaterial { Shader = Look("surface") };
        m.SetShaderParameter("picture", Assets.Texture($"{Folder}/{picture}.webp", true));
        m.SetShaderParameter("relief", Assets.Texture($"{Folder}/{picture}_h.webp", true));
        m.SetShaderParameter("bump", picture == "ground" ? 4.7f : 3.4f);
        m.SetShaderParameter("crisp", 1f);
        m.SetShaderParameter("calm", .1f);
        m.SetShaderParameter("clouds", _info.Indoor ? 0f : 1f);
        m.SetShaderParameter("tint", tint ?? new Color(1.22f, 1.2f, 1.2f) * _info.Gain);
        return WithLayers(m);
    }

    /// <summary>Everything the map is made of shows the pale cells and the command range (look/layers.gdshaderinc).</summary>
    ShaderMaterial WithLayers(ShaderMaterial m)
    {
        m.SetShaderParameter("layers", _layerPicture);
        m.SetShaderParameter("threat_color", MapScene.ThreatColour);
        m.SetShaderParameter("layers_size", new Vector2(_layers.GetWidth(), _layers.GetHeight()));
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
        m.SetShaderParameter("dots", 24f);
        m.SetShaderParameter("shore", Assets.Texture($"{Folder}/shore.webp"));
        m.SetShaderParameter("clouds", _info.Indoor ? 0f : 1f);
        m.SetShaderParameter("tone", new Vector3(tone.R, tone.G, tone.B));
        m.SetShaderParameter("area", new Vector4(0, 0, _info.Width, _info.Height));
        m.SetShaderParameter("inner", new Vector4(_info.Inner[0], _info.Inner[1], _info.Inner[2], _info.Inner[3]));
        var (x0, z0, x1, z1) = (water.Area[0], water.Area[1], water.Area[2], water.Area[3]);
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
            look.SetShaderParameter("rows", _scene.PoseOf(m).Risen);
            s.Position = Feet(_scene.PlaceOf(m)) + new Vector3(0, Lift, 0);
        }
        const float cellsPerDot = FigureSize / 24;
        (_camera.HOffset, _camera.VOffset) = (_scene.Shake.X * cellsPerDot, -_scene.Shake.Y * cellsPerDot);
        PaintFlags();
        FadeTrees();
        PaintLayers();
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
    /// <summary>In the world, not in cells: figures are not stretched with the ground. They stand so near the lower edge that the cursor frames them.</summary>
    Vector3 Feet(Vector2 cell) => (Corner(cell) + new Vector3(.5f, 0, .8f)) * new Vector3(1, Stretch, Stretch);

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
                    _layers.SetPixel(x, y, new Color(_scene.Open is { } open && !open.Contains(new Cell(x, y)) ? 1 : 0, range.Contains(new Cell(x, y)) ? 1 : 0, _scene.Threat?.Contains(new Cell(x, y)) == true ? 1 : 0));
            _layerPicture.Update(_layers);
        }
        var colour = _scene.Struck != null ? MapScene.StruckColour : led == null ? Colors.Transparent : RangeColours[(int)MapScene.SideOf(led)] with { A = _scene.RangeStrength };
        foreach (var m in _surfaces)
        {
            m.SetShaderParameter("range_color", colour);
            m.SetShaderParameter("ground_tint", _scene.Tint);
        }
    }

    /// <summary>Like the original's, the view ends where the map ends; only somebody who talks at its lower edge is lifted higher.</summary>
    public Vector2 Inside(Vector2 cell, bool beyond)
    {
        var (ground, screen) = (_scene.Battle.Ground, GetViewport().GetVisibleRect().Size);
        var first = new Vector2(screen.X, screen.Y - StatusBar.Height) / 2 * CellsPerPixel;
        const float slant = .6f;            // so much more the leaning camera sees below
        var last = new Vector2(ground.Width, ground.Height - slant) - first;
        if (beyond)
            last.Y = ground.Height - 2;
        return new Vector2(Between(cell.X, first.X, last.X), Between(cell.Y, first.Y, last.Y));
        static float Between(float at, float low, float high) => low > high ? (low + high) / 2 : Mathf.Clamp(at, low, high);
    }

    public void Focus(Vector2 cell, bool beyond = false)
    {
        _center = Inside(cell, beyond);
        float a = Mathf.DegToRad(Pitch);
        // the status bar covers the lower part: the middle of what is left lies higher
        var target = new Vector3(_center.X, 0, (_center.Y + StatusBar.Height / 2f * CellsPerPixel) * Stretch);
        _camera.LookAtFromPosition(target + new Vector3(0, Mathf.Sin(a), Mathf.Cos(a)) * _distance, target);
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
        return _scene.Battle.Ground.Inside(c) ? c : null;
    }
}
