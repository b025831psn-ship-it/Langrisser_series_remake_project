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
    static readonly Vector3 SunOffset = new(-12, 17, 10);

    static readonly Dictionary<Mark, Color> Colours = new()
    {
        [Mark.Command] = new(1, .9f, .3f, .2f), [Mark.Move] = new(.25f, .6f, 1, .38f),
        [Mark.Attack] = new(1, .25f, .15f, .42f), [Mark.Area] = new(.9f, .35f, 1, .42f),
    };

    readonly MapScene _scene;
    readonly Dictionary<Member, MeshInstance3D> _figures = [];
    readonly CanvasLayer _grade = new() { Layer = 1 };
    readonly Node3D _ground = new() { Scale = new Vector3(1, Stretch, Stretch) };     // measured in cells
    Camera3D _camera = null!;
    DirectionalLight3D _sun = null!;
    Node3D _range = null!;
    MeshInstance3D _cursor = null!, _selected = null!;
    Vector2 _center;
    float _distance = 26;

    int _marksShown = -1;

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
        AddStage();
        AddWater();
        _camera = new Camera3D { Fov = 20, Near = 1, Far = 200 };
        AddChild(_camera);
        _range = new Node3D();
        _ground.AddChild(_range);
        _cursor = Tile(new Color(1, .95f, .6f, .95f), .06f, .035f);
        _selected = Tile(new Color(1, 1, 1, .9f), .09f, .03f);
        _ground.AddChild(_cursor);
        _ground.AddChild(_selected);
        _cursor.Visible = _selected.Visible = false;
        AddGrade();
    }

    void AddLight()
    {
        // Lambert surfaces divide by pi in the scene this stage was designed in, so 3.6 and 1.9 become these.
        _sun = new DirectionalLight3D
        {
            LightColor = new Color("ffdfae"), LightEnergy = 1.15f, ShadowEnabled = true, ShadowBias = .03f,
            ShadowNormalBias = .6f, ShadowBlur = .8f, DirectionalShadowMaxDistance = 110,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits, LightAngularDistance = 0,
        };
        AddChild(_sun);
        _sun.LookAtFromPosition(SunOffset, Vector3.Zero);
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("0b1622"),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color("aebadb"), AmbientLightEnergy = .56f,
                TonemapMode = Godot.Environment.ToneMapper.Linear,
                GlowEnabled = true, GlowIntensity = .25f, GlowStrength = .9f, GlowHdrThreshold = .85f, GlowBloom = 0,
                GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive,
            },
        });
    }

    void AddStage()
    {
        var cut = Assets.Texture("stage01/cut.png", true);
        var ground = Assets.Texture("stage01/ground.png", true);
        var materials = new Dictionary<string, Material>
        {
            ["ground"] = Surface(ground),
            ["edge"] = Surface(ground, new Color("4a5058")),
            ["cut"] = Surface(cut),
            ["tree"] = Surface(Assets.Texture("stage01/tree.png", true)),
        };
        var mountain = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode specular_disabled, cull_disabled, diffuse_lambert;
                    uniform sampler2D picture : source_color, filter_linear_mipmap_anisotropic;
                    varying float height;
                    void vertex() { height = VERTEX.y; }
                    void fragment() {
                        if (height < 0.06) discard;
                        ALBEDO = texture(picture, UV).rgb;
                        ROUGHNESS = 1.0;
                    }
                    """,
            },
        };
        mountain.SetShaderParameter("picture", cut);
        materials["mountain"] = mountain;

        using var json = JsonDocument.Parse(File.ReadAllBytes(Assets.File("stage01/scene.json")));
        foreach (var part in json.RootElement.EnumerateObject())
        {
            float[] Floats(string key) => [.. part.Value.GetProperty(key).EnumerateArray().Select(x => x.GetSingle())];
            float[] p = Floats("p"), n = Floats("n"), u = Floats("u");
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
                    : part.Name == "tree" ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
                    : GeometryInstance3D.ShadowCastingSetting.DoubleSided,
            });
            if (part.Name == "tree")
                AddTrees(p, materials["tree"]);
        }
    }

    // ------------------------------------------------------------ trees

    readonly Dictionary<Vector2I, MeshInstance3D> _trees = [];
    Material _tree = null!, _seeThrough = null!;

    /// <summary>Each tree is a picture of its own (four corners in the stage's list), so that it can fade in front of a figure.</summary>
    void AddTrees(float[] corners, Material solid)
    {
        _tree = solid;
        var faded = (StandardMaterial3D)solid.Duplicate();
        faded.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        faded.AlbedoColor = new Color(1, 1, 1, .4f);
        _seeThrough = faded;
        foreach (var t in corners.Chunk(4 * 3))
        {
            var (left, right, top, bottom) = (t[0], t[3], t[1], t[7]);
            var at = new Vector3((left + right) / 2, (top + bottom) / 2, t[2]);
            var tree = new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(right - left, top - bottom) }, Position = at, MaterialOverride = solid,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _trees[new Vector2I(Mathf.FloorToInt(at.X), Mathf.FloorToInt(at.Z))] = tree;
            _ground.AddChild(tree);
        }
    }

    /// <summary>A tree covers its own cell and most of the one behind it.</summary>
    void FadeTrees()
    {
        var taken = _scene.Visible.Select(m => (Vector2I)_scene.PlaceOf(m).Round()).ToHashSet();
        foreach (var (cell, tree) in _trees)
            tree.MaterialOverride = taken.Contains(cell) || taken.Contains(cell + Vector2I.Up) ? _seeThrough : _tree;
    }

    static StandardMaterial3D Surface(Texture2D picture, Color? tint = null) => new()
    {
        AlbedoTexture = picture, AlbedoColor = tint ?? Colors.White,
        Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor, AlphaScissorThreshold = .5f,
        TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled, SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Lambert, Roughness = 1,
    };

    void AddWater() => _ground.AddChild(new MeshInstance3D
    {
        Mesh = new PlaneMesh { Size = new Vector2(60, 60) }, Position = new Vector3(13.5f, -.22f, 8),
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        MaterialOverride = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode unshaded;
                    varying vec3 p;
                    void vertex() { p = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz / vec3(1.0, 1.41421, 1.41421); }
                    float h(vec2 i) { return fract(sin(dot(i, vec2(127.1, 311.7))) * 43758.5); }
                    float n(vec2 x) {
                        vec2 i = floor(x), f = fract(x);
                        f = f * f * (3.0 - 2.0 * f);
                        return mix(mix(h(i), h(i + vec2(1.0, 0.0)), f.x),
                            mix(h(i + vec2(0.0, 1.0)), h(i + vec2(1.0, 1.0)), f.x), f.y);
                    }
                    void fragment() {
                        vec2 q = floor(p.xz * 24.0) / 24.0;   // keeps the ripples as coarse as the dots
                        float a = n(q * vec2(1.6, 4.0) + vec2(TIME * 0.5, TIME * 0.2));
                        float b = n(q * vec2(3.0, 8.0) - vec2(TIME * 0.6, 0.0));
                        float k = a * 0.6 + b * 0.4;
                        ALBEDO = mix(vec3(0.0, 0.010, 0.085), vec3(0.006, 0.045, 0.19), smoothstep(0.3, 0.7, k))
                            + vec3(0.9, 0.95, 1.0) * smoothstep(0.74, 0.82, k) * 0.22;
                    }
                    """,
            },
        },
    });

    /// <summary>Slight blur at the upper and lower edge, warmer colours and darker corners.</summary>
    void AddGrade()
    {
        var rect = new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = new ShaderMaterial
            {
                Shader = new Shader
                {
                    Code = """
                        shader_type canvas_item;
                        uniform sampler2D screen : hint_screen_texture, filter_linear_mipmap;
                        void fragment() {
                            float k = 2.6 * (smoothstep(0.80, 1.0, 1.0 - SCREEN_UV.y) + smoothstep(0.86, 1.0, SCREEN_UV.y));
                            vec3 c = textureLod(screen, SCREEN_UV, 0.0).rgb;
                            if (k > 0.05) {
                                c = vec3(0.0);
                                for (int i = 0; i < 16; i++) {
                                    float r = sqrt((float(i) + 0.5) / 16.0), t = float(i) * 2.399963;
                                    c += textureLod(screen, SCREEN_UV + vec2(cos(t), sin(t)) * r * k * SCREEN_PIXEL_SIZE, 0.0).rgb;
                                }
                                c /= 16.0;
                            }
                            c = mix(vec3(dot(c, vec3(0.3, 0.59, 0.11))), c, 0.86) * vec3(1.05, 1.0, 0.95);
                            vec2 d = SCREEN_UV - 0.5;
                            COLOR = vec4(c * (1.06 - 0.7 * dot(d, d)), 1.0);
                        }
                        """,
                },
            },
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
        var material = new ShaderMaterial { Shader = FigureShader };
        var s = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(FigureSize, FigureHeight) }, MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided,
        };
        AddChild(s);
        return s;
    }

    static readonly float FigureHeight = FigureSize / Mathf.Cos(Mathf.DegToRad(Pitch));

    static readonly Shader FigureShader = new()
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, cull_disabled;
            uniform sampler2D picture : source_color, filter_linear;
            uniform float frame = 0.0;
            uniform float side = 24.0;                      // dots across one frame
            uniform float mirror = 0.0;
            uniform vec3 tint = vec3(1.0);
            uniform float flash = 0.0;
            void fragment() {
                vec2 p = vec2(mix(UV.x, 1.0 - UV.x, mirror), UV.y) * side;
                vec2 w = max(fwidth(p), vec2(0.0001));
                // solid dots whose borders are blended over one pixel, so that all look equally large
                vec2 line = floor(p + 0.5);
                p = clamp(line + clamp((p - line) / w, -0.5, 0.5), vec2(0.5), vec2(side - 0.5));
                vec4 c = texture(picture, (p + vec2(side * frame, 0.0)) / vec2(6.0 * side, side));
                if (c.a < 0.5) discard;
                ALBEDO = mix(c.rgb / c.a * tint, vec3(1.0), flash);
            }
            """,
    };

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
            look.SetShaderParameter("side", strip.GetHeight());
            look.SetShaderParameter("frame", Figures.Frame(facing, _scene.PoseOf(m).Foot ?? step));
            look.SetShaderParameter("mirror", facing == Facing.Left ? 1 : 0);
            look.SetShaderParameter("tint", _scene.IsDone(m) ? new Vector3(.45f, .45f, .5f) : Vector3.One);
            look.SetShaderParameter("flash", _scene.PoseOf(m).Flash);
            s.Position = Feet(_scene.PlaceOf(m)) + new Vector3(0, FigureHeight * (.5f - 1 / 24f), 0);
        }
        FadeTrees();
        _selected.Visible = _scene.Selected is not null;
        if (_scene.Selected is { } chosen)
            _selected.Position = Corner(_scene.PlaceOf(chosen));
        _cursor.Visible = _scene.Cursor is not null;
        if (_scene.Cursor is { } c)
            _cursor.Position = new Vector3(c.X, 0, c.Y);
        if (_marksShown != _scene.MarksVersion)
            PaintMarks();
    }

    static Vector3 Corner(Vector2 cell) => new(cell.X, 0, cell.Y);
    /// <summary>In the world, not in cells: figures are not stretched with the ground.</summary>
    static Vector3 Feet(Vector2 cell) => new(cell.X + .5f, 0, (cell.Y + .8f) * Stretch);

    void PaintMarks()
    {
        _marksShown = _scene.MarksVersion;
        foreach (var child in _range.GetChildren())
            child.QueueFree();
        var mesh = new PlaneMesh { Size = new Vector2(.94f, .94f) };
        foreach (var (mark, cells) in _scene.Marks)
        {
            var fill = Flat(Colours[mark]);
            foreach (var c in cells)
                _range.AddChild(new MeshInstance3D
                {
                    Mesh = mesh, MaterialOverride = fill, Position = new Vector3(c.X + .5f, .015f + .005f * (int)mark, c.Y + .5f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
        }
    }

    static StandardMaterial3D Flat(Color color) => new()
    {
        AlbedoColor = color, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    /// <summary>A frame around the cell at the node's position.</summary>
    static MeshInstance3D Tile(Color color, float width, float height)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        void Bar(float x0, float z0, float x1, float z1)
        {
            foreach (var (x, z) in new[] { (x0, z0), (x1, z0), (x1, z1), (x0, z0), (x1, z1), (x0, z1) })
                st.AddVertex(new Vector3(x, height, z));
        }
        Bar(0, 0, 1, width);
        Bar(0, 1 - width, 1, 1);
        Bar(0, width, width, 1 - width);
        Bar(1 - width, width, 1, 1 - width);
        return new MeshInstance3D
        {
            Mesh = st.Commit(), MaterialOverride = Flat(color), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    public void Focus(Vector2 cell)
    {
        _center = cell.Clamp(new Vector2(6, 7), new Vector2(_scene.Battle.Ground.Width - 6, _scene.Battle.Ground.Height - 4));
        float a = Mathf.DegToRad(Pitch);
        var target = new Vector3(_center.X, 0, _center.Y * Stretch);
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
