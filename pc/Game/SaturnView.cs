using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The original screen: the Saturn's own map and dots, enlarged by a whole number.</summary>
public partial class SaturnView : Node2D, IMapView
{
    const int Dots = 24;

    readonly Battlefield _field;
    Texture2D _map = null!;
    Vector2 _center;
    int _scale = 3;

    Cell? _cursor;
    Member? _selected;
    List<Cell> _range = [];
    bool _enemyRange;
    int _step;
    (Member Member, Vector2 Cell, Facing Facing)? _walking;

    public SaturnView(Battlefield field) => _field = field;

    public Vector2 Center => _center;
    public bool Shown { set => Visible = value; }

    public override void _Ready()
    {
        _map = Assets.Texture("map01.png");
        TextureFilter = TextureFilterEnum.Nearest;
    }

    public void Focus(Vector2 cell)
    {
        var view = GetViewport().GetVisibleRect().Size;
        var map = new Vector2(_field.Scenario.Width, _field.Scenario.Height);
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
        return _field.Inside(c) ? c : null;
    }

    public void ShowRange(IEnumerable<Cell> cells, bool enemy) => (_range, _enemyRange) = ([.. cells], enemy);
    public void ShowCursor(Cell? cell) => _cursor = cell;
    public void ShowSelected(Member? member) => _selected = member;

    public void Paint(Battlefield field, int step, (Member Member, Vector2 Cell, Facing Facing)? walking)
    {
        (_step, _walking) = (step, walking);
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawTexture(_map, Vector2.Zero);
        var fill = _enemyRange ? new Color(1, .2f, .1f, .35f) : new Color(.2f, .5f, 1, .4f);
        foreach (var c in _range)
            DrawRect(Box(new Vector2(c.X, c.Y)), fill);
        foreach (var m in _field.Members.OrderBy(m => m.Y))
        {
            var walks = _walking is { } w && w.Member == m;
            var cell = walks ? _walking!.Value.Cell : new Vector2(m.X, m.Y);
            var facing = walks ? _walking!.Value.Facing : m.Facing;
            var box = Box(cell);
            var frame = new Rect2(Assets.Frame(facing, _step) * Dots, 0, Dots, Dots);
            if (facing == Facing.Left)
                box.Size = new Vector2(-Dots, Dots);   // a negative width mirrors the picture in place
            DrawTextureRectRegion(Assets.Sprite(m.Sprite), box, frame,
                m.Moved && !walks ? new Color(.55f, .55f, .6f) : Colors.White);
            if (m == _selected)
                DrawRect(Box(cell).Grow(-.5f), Colors.White, false, 1);
        }
        if (_cursor is { } k)
            DrawRect(Box(new Vector2(k.X, k.Y)).Grow(-.5f), new Color(1, .95f, .5f), false, 1);
    }

    static Rect2 Box(Vector2 cell) => new((cell * Dots).Round(), Dots, Dots);
}
