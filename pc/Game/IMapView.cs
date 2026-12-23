using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>One way of showing the battlefield. Both are fed from the same state.</summary>
public interface IMapView
{
    bool Shown { set; }

    /// <summary>The cell under a point of the window. With figures, a figure's body counts as its cell.</summary>
    Cell? CellAt(Vector2 point, bool figures);

    void Focus(Vector2 cell);
    Vector2 Center { get; }
    void Pan(Vector2 pixels);
    void Zoom(int steps);

    void ShowRange(IEnumerable<Cell> cells, bool enemy);
    void ShowCursor(Cell? cell);
    void ShowSelected(Member? member);

    /// <summary>Draws every figure where it stands; walking overrides one of them for the time of a move.</summary>
    void Paint(Battlefield field, int step, (Member Member, Vector2 Cell, Facing Facing)? walking);
}
