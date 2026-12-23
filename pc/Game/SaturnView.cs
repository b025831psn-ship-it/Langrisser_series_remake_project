using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The original screen: the Saturn's own map and dots, enlarged by a whole number.</summary>
public partial class SaturnView : Node2D, IMapView
{
    const int Dots = 24;

    readonly MapScene _scene;
    Texture2D _map = null!;
    Vector2 _center;
    int _scale = 3;

    int _step;

    public SaturnView(MapScene scene) => _scene = scene;
    public SaturnView() : this(null!) { }

    public Vector2 Center => _center;
    public bool Shown { set => Visible = value; }

    public override void _Ready()
    {
        _map = Assets.Texture($"maps/{_scene.Battle.Save.Scenario:D3}.png");
        TextureFilter = TextureFilterEnum.Nearest;
    }

    public void Focus(Vector2 cell)
    {
        var view = GetViewport().GetVisibleRect().Size;
        var map = new Vector2(_scene.Battle.Ground.Width, _scene.Battle.Ground.Height);
        var half = view / 2 / (Dots * _scale);
        _center = new Vector2(half.X * 2 >= map.X ? map.X / 2 : Mathf.Clamp(cell.X, half.X, map.X - half.X),
            half.Y * 2 >= map.Y ? map.Y / 2 : Mathf.Clamp(cell.Y, half.Y, map.Y - half.Y));
        Scale = Vector2.One * _scale;
        Position = (view / 2 - _center * Dots * _scale).Round();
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

    static readonly Dictionary<Mark, Color> Colours = new()
    {
        [Mark.Command] = new(1, .9f, .3f, .2f), [Mark.Move] = new(.2f, .5f, 1, .4f),
        [Mark.Attack] = new(1, .2f, .1f, .4f), [Mark.Area] = new(.9f, .3f, 1, .4f),
    };

    public override void _Draw()
    {
        DrawTexture(_map, Vector2.Zero);
        foreach (var (mark, cells) in _scene.Marks)
            foreach (var c in cells)
                DrawRect(Box(new Vector2(c.X, c.Y)), Colours[mark]);
        foreach (var m in _scene.Visible.OrderBy(m => m.Y))
        {
            var facing = _scene.FacingOf(m);
            var box = Box(_scene.PlaceOf(m));
            if (m == _scene.Selected)
                DrawRect(box.Grow(-.5f), Colors.White, false, 1);
            if (facing == Facing.Left)
                box.Size = new Vector2(-Dots, Dots);   // a negative width mirrors the picture in place
            DrawTextureRectRegion(_scene.Figures.Strip(m, fine: false), box, new Rect2(Figures.Frame(facing, _scene.PoseOf(m).Foot ?? _step) * Dots, 0, Dots, Dots),
                _scene.IsDone(m) ? new Color(.55f, .55f, .6f) : Colors.White + new Color(3, 3, 3, 0) * _scene.PoseOf(m).Flash);
        }
        if (_scene.Cursor is { } k)
            DrawRect(Box(new Vector2(k.X, k.Y)).Grow(-.5f), new Color(1, .95f, .5f), false, 1);
    }

    static Rect2 Box(Vector2 cell) => new((cell * Dots).Round(), Dots, Dots);
}
