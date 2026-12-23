using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>Connects mouse and keyboard, the rules and the two screens.</summary>
public partial class Main : Node
{
    const float WalkSpeed = 7;      // cells per second
    const float StepTime = .3f;     // seconds each of the two walking frames is shown
    const float PanSpeed = 900;     // pixels per second

    Battlefield _field = null!;
    IMapView _stage = null!, _saturn = null!, _view = null!;
    Hud _hud = null!;

    Member? _selected;
    MoveRange? _range;
    IReadOnlyList<Cell> _path = [];
    Member? _walker;
    float _walked;
    double _time;
    Vector2? _drag;

    public override void _Ready()
    {
        _field = new Battlefield(Scenario.Load(Assets.File("scenario01.json")), RuleTables.Load(Assets.File("rules.json")));
        var stage = new StageView(_field);
        var saturn = new SaturnView(_field);
        AddChild(stage);
        AddChild(saturn);
        (_stage, _saturn) = (stage, saturn);
        _hud = new Hud();
        AddChild(_hud);
        _hud.EndTurn += EndTurn;
        _hud.Undo += Undo;
        _hud.SwitchView += SwitchView;
        _saturn.Shown = false;
        _view = _stage;
        var hero = _field.Members.First();
        _view.Focus(new Vector2(hero.X + .5f, hero.Y - 2));
        Refresh();
        if (Script.FromCommandLine() is { } script)
            AddChild(new ScriptPlayer(this, script));
    }

    public override void _Process(double delta)
    {
        _time += delta;
        Walk((float)delta);
        var dir = Input.GetVector("ui_left", "ui_right", "ui_up", "ui_down");
        dir += new Vector2(Held(Key.D) - Held(Key.A), Held(Key.S) - Held(Key.W));
        if (dir != Vector2.Zero)
            _view.Pan(dir.LimitLength() * PanSpeed * (float)delta);
        _view.Paint(_field, (int)(_time / StepTime) % 2, Walking());
    }

    static float Held(Key key) => Input.IsPhysicalKeyPressed(key) ? 1 : 0;

    void Walk(float delta)
    {
        if (_walker is null)
            return;
        _walked += delta * WalkSpeed;
        if (_walked < _path.Count - 1)
            return;
        _walker = null;
        Refresh();
    }

    (Member, Vector2, Facing)? Walking()
    {
        if (_walker is null)
            return null;
        int i = Math.Min((int)_walked, _path.Count - 2);
        Cell a = _path[i], b = _path[i + 1];
        return (_walker, new Vector2(a.X, a.Y).Lerp(new Vector2(b.X, b.Y), _walked - i), Battlefield.Direction(a, b));
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } b:
                Click(b.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }:
                Cancel();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle } b:
                _drag = b.Pressed ? b.Position : null;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }:
                _view.Zoom(1);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }:
                _view.Zoom(-1);
                break;
            case InputEventMouseMotion m when _drag is { } from:
                _view.Pan(from - m.Position);
                _drag = m.Position;
                break;
            case InputEventMouseMotion m:
                Hover(m.Position);
                break;
            case InputEventKey { Pressed: true, Echo: false } k:
                Press(k.Keycode);
                break;
        }
    }

    void Press(Key key)
    {
        switch (key)
        {
            case Key.Tab: SwitchView(); break;
            case Key.Escape: Cancel(); break;
            case Key.Enter or Key.KpEnter: EndTurn(); break;
            case Key.Z: Undo(); break;
            case Key.F11:
                var full = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen;
                DisplayServer.WindowSetMode(full ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
                break;
        }
    }

    // While someone is ready to move, the ground counts and not the bodies standing in front of it.
    Cell? Point(Vector2 at) => _view.CellAt(at, _selected is null || !_field.CanMove(_selected));

    void Hover(Vector2 at)
    {
        var cell = Point(at);
        _view.ShowCursor(cell);
        ShowInfo(cell);
    }

    void ShowInfo(Cell? cell)
    {
        var who = cell is { } c ? _field.MemberAt(c) : null;
        _hud.ShowUnit(who ?? _selected, _field);
        _hud.ShowTerrain(cell is { } t ? _field.TerrainName(t) : "");
    }

    internal void Click(Vector2 at)
    {
        if (Point(at) is { } cell)
            Choose(cell);
    }

    internal void Choose(Cell cell)
    {
        if (_walker is not null)
            return;
        if (_field.MemberAt(cell) is { } who)
            Select(who == _selected ? null : who);
        else if (_selected is { } m && _field.Move(m, cell) is { Count: > 0 } path)
        {
            (_walker, _path, _walked) = (m, path, 0);
            Select(null);
        }
        else
            Select(null);
    }

    void Select(Member? m)
    {
        _selected = m;
        _range = m is null || m.Moved ? null : _field.Reach(m);
        Refresh();
    }

    void Cancel()
    {
        if (_selected is not null)
            Select(null);
        else
            Undo();
    }

    void Undo()
    {
        if (_walker is not null || _field.Undo() is not { } m)
            return;
        Select(m);
    }

    internal void EndTurn()
    {
        if (_walker is not null)
            return;
        _field.EndTurn();
        Select(null);
    }

    internal void SwitchView()
    {
        var center = _view.Center;
        _view.Shown = false;
        _view = _view == _stage ? _saturn : _stage;
        _view.Shown = true;
        _view.Focus(center);
        Refresh();
    }

    internal IMapView View => _view;
    internal bool Idle => _walker is null;

    void Refresh()
    {
        IEnumerable<Cell> cells = _range is null ? [] : _range.Stops.Where(c => c != _range.Start);
        _view.ShowRange(cells, _selected is { } s && !s.Unit.AlliedWith(_field.Members.First().Unit));
        _view.ShowSelected(_selected);
        _hud.ShowState(_field, _view == _saturn);
        _hud.ShowUnit(_selected, _field);
    }
}
