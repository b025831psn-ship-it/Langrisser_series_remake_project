using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The original screen: the Saturn's own map and dots, enlarged by a whole number.</summary>
public partial class SaturnView : Node2D, IMapView
{
    const int Dots = 24;

    readonly MapScene _scene;
    Texture2D? _loaded;
    /// <summary>Not read before somebody wants to see it.</summary>
    Texture2D Map => _loaded ??= Assets.Texture($"maps/{_scene.Battle.Save.Scenario:D3}.png");
    Vector2 _center;
    int _scale = 3;

    int _step;

    public SaturnView(MapScene scene) => _scene = scene;
    public SaturnView() : this(null!) { }

    public Vector2 Center => _center;
    public bool Shown { set => Visible = value; }

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
    }

    public Vector2 Inside(Vector2 cell, bool beyond) => cell;

    public void Focus(Vector2 cell, bool beyond = false)
    {
        var view = GetViewport().GetVisibleRect().Size;
        var map = new Vector2(_scene.Battle.Ground.Width, _scene.Battle.Ground.Height);
        var half = view / 2 / (Dots * _scale);
        _center = new Vector2(half.X * 2 >= map.X ? map.X / 2 : Mathf.Clamp(cell.X, half.X, map.X - half.X),
            half.Y * 2 >= map.Y ? map.Y / 2 : Mathf.Clamp(cell.Y, half.Y, map.Y - half.Y));
        Scale = Vector2.One * _scale;
        Position = ((view - new Vector2(0, StatusBar.Height)) / 2 - _center * Dots * _scale).Round();
    }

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
    public Vector2 PointOf(Vector2 cell) => Position + (cell + new Vector2(.5f, 1)) * Dots * _scale;

    public void Paint(int step)
    {
        _step = step;
        QueueRedraw();
    }

    // 0x0607077C
    static readonly Color[] RangeColours = [Color.Color8(64, 64, 208), Color.Color8(0, 248, 0), Color.Color8(248, 0, 0)];

    public override void _Draw()
    {
        DrawTexture(Map, Vector2.Zero);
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
        foreach (var m in _scene.Visible.OrderBy(m => m.Y))
        {
            var facing = _scene.FacingOf(m);
            var box = Box(_scene.PlaceOf(m));
            if (facing == Facing.Left)
                box.Size = new Vector2(-Dots, Dots);   // a negative width mirrors the picture in place
            DrawTextureRectRegion(_scene.Figures.Strip(m, fine: false), box,
                new Rect2(Figures.Frame(facing, _scene.PoseOf(m).Foot ?? (_scene.LooksOut(m) ? _step : 0)) * Dots, 0, Dots, Dots),
                _scene.IsDone(m) ? new Color(.55f, .55f, .6f) : Colors.White + new Color(3, 3, 3, 0) * _scene.PoseOf(m).Flash);
        }
    }

    public Rect2 BoxOf(Cell cell) => new(Position + new Vector2(cell.X, cell.Y) * Dots * _scale, Vector2.One * Dots * _scale);

    static Rect2 Box(Vector2 cell) => new((cell * Dots).Round(), Dots, Dots);
}
