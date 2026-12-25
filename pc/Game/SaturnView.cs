using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The original screen: the Saturn's own map and dots, enlarged by a whole number.</summary>
public partial class SaturnView : Node2D, IMapView
{
    const int Dots = 24;

    readonly MapScene _scene;
    Texture2D _flags = null!;
    Vector2 _center;
    int _scale = 3;

    int _step;
    Vector2 _home;
    /// <summary>The map lies behind the figures, with a colour of its own.</summary>
    readonly Sprite2D _ground = new()
    {
        Centered = false, ShowBehindParent = true, Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://look/tint.gdshader") },
    };

    public SaturnView(MapScene scene) => _scene = scene;
    public SaturnView() : this(null!) { }

    public Vector2 Center => _center;
    public bool Shown { set => Visible = value; }

    public override void _Ready()
    {
        _flags = Assets.Texture("screen/flags.png");
        TextureFilter = TextureFilterEnum.Nearest;
        AddChild(_ground);
        MapChanged();
    }

    public Vector2 Inside(Vector2 cell, bool beyond) => cell;

    public void Focus(Vector2 cell, bool beyond = false)
    {
        var view = GetViewport().GetVisibleRect().Size;
        view.Y -= StatusBar.Height;
        var half = view / 2 / (Dots * _scale);
        var (first, last) = (_inner.Position, _inner.End);
        _center = new Vector2(Between(cell.X, first.X + half.X, last.X - half.X), Between(cell.Y, first.Y + half.Y, last.Y - half.Y));
        Scale = Vector2.One * _scale;
        _home = (view / 2 - _center * Dots * _scale).Round();
        Shake();
        static float Between(float at, float low, float high) => low > high ? (low + high) / 2 : Mathf.Clamp(at, low, high);
    }

    /// <summary>The map without the bricks around it: the original's view ends there, only the lowest bricks lie behind the status bar.</summary>
    Rect2 _inner;

    void Shake() => Position = _home - _scene.Shake * _scale;

    public void Pan(Vector2 pixels) => Focus(_center + pixels / (Dots * _scale));

    public void Zoom(int steps)
    {
        _scale = Mathf.Clamp(_scale + Math.Sign(steps), 2, 5);
        Focus(_center);
    }

    public Cell? CellAt(Vector2 point, bool figures)
    {
        var p = (point - Position) / (Dots * _scale);
        var c = new Cell(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y));
        return _scene.Battle.Ground.Inside(c) ? c : null;
    }

    public float DotSize => _scale;
    public float Row => Dots * _scale;
    public Vector2 PointOf(Vector2 cell) => Position + (cell + new Vector2(.5f, 1)) * Dots * _scale;

    public void Paint(int step)
    {
        _step = step;
        Shake();
        ((ShaderMaterial)_ground.Material).SetShaderParameter("tint", _scene.Tint - Vector3.One * _dim);
        QueueRedraw();
    }

    const int TilesAcross = 16;
    Image _tiles = null!, _map = null!;
    float _dim;

    /// <summary>The map is put together from its 256 pictures (tools/pcdata.py, saturn_tiles).</summary>
    public void MapChanged()
    {
        var ground = _scene.Battle.Ground;
        var inner = StageInfo.Load(StageInfo.FolderOf(_scene.Battle.Save.Map)).Inner;
        _inner = new Rect2(inner[0], inner[1], inner[2] - inner[0], inner[3] - inner[1]);
        _tiles = Image.LoadFromFile(Assets.File($"maps/tiles{_scene.Battle.Save.Map:D2}.png"));
        _tiles.Convert(Image.Format.Rgba8);
        _map = Image.CreateEmpty(ground.Width * Dots, ground.Height * Dots, false, _tiles.GetFormat());
        for (int i = 0; i < ground.Tile.Length; i++)
            Put(new Cell(i % ground.Width, i / ground.Width));
        _ground.Texture = ImageTexture.CreateFromImage(_map);
    }

    public void TilesChanged(IEnumerable<Cell> cells)
    {
        foreach (var c in cells.Where(_scene.Battle.Ground.Inside))
            Put(c);
        ((ImageTexture)_ground.Texture).Update(_map);
    }

    void Put(Cell c)
    {
        if (c.X < _inner.Position.X || c.X >= _inner.End.X || c.Y < _inner.Position.Y)
            return;
        int tile = _scene.Battle.Ground.TileAt(c);
        _map.BlitRect(_tiles, new Rect2I(tile % TilesAcross * Dots, tile / TilesAcross * Dots, Dots, Dots), new Vector2I(c.X, c.Y) * Dots);
    }

    public void Dim(float amount) => _dim = amount;

    // 0x0607077C
    static readonly Color[] RangeColours = [Color.Color8(64, 64, 208), Color.Color8(0, 248, 0), Color.Color8(248, 0, 0)];

    public override void _Draw()
    {
        var ground = _scene.Battle.Ground;
        if (_scene.Open is { } open)
            for (int y = 0; y < ground.Height; y++)
                for (int x = 0; x < ground.Width; x++)
                    if (!open.Contains(new Cell(x, y)))
                        DrawRect(Box(new Vector2(x, y)), new Color(.925f, .925f, .925f, .5f));
        foreach (var c in _scene.Threat ?? [])
            DrawRect(Box(new Vector2(c.X, c.Y)), MapScene.ThreatColour);
        foreach (var c in _scene.Struck ?? [])
            DrawRect(Box(new Vector2(c.X, c.Y)), MapScene.StruckColour);
        if (_scene.ShowsRange)
            foreach (var c in _scene.CommandCells(_scene.Led!))
                DrawRect(Box(new Vector2(c.X, c.Y)), RangeColours[(int)MapScene.SideOf(_scene.Led!)] with { A = _scene.RangeStrength });
        foreach (var c in _scene.Flags)
            DrawTextureRectRegion(_flags, new Rect2(new Vector2(c.X, c.Y) * Dots + MapScene.FlagOffset, Dots, Dots),
                new Rect2(MapScene.FlagPicture * Dots, 0, Dots, Dots));
        foreach (var m in _scene.Visible.OrderBy(m => m.Y))
        {
            var facing = _scene.FacingOf(m);
            int rows = _scene.PoseOf(m).Risen;
            var box = Box(_scene.PlaceOf(m) + new Vector2(0, 1 - rows / (float)Dots));
            box.Size = new Vector2(facing == Facing.Left ? -Dots : Dots, rows);   // a negative width mirrors the picture in place
            DrawTextureRectRegion(_scene.Figures.Strip(m, fine: false), box,
                new Rect2(Figures.Frame(facing, _scene.PoseOf(m).Foot ?? (_scene.LooksOut(m) ? _step : 0)) * Dots, 0, Dots, rows),
                _scene.IsDone(m) ? new Color(.55f, .55f, .6f) : Colors.White + new Color(3, 3, 3, 0) * _scene.PoseOf(m).Flash);
        }
    }

    public Rect2 BoxOf(Cell cell) => new(Position + new Vector2(cell.X, cell.Y) * Dots * _scale, Vector2.One * Dots * _scale);

    static Rect2 Box(Vector2 cell) => new((cell * Dots).Round(), Dots, Dots);
}
