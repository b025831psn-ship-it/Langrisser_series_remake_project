using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>Coloured cells on the map, the later ones over the earlier ones.</summary>
public enum Mark { Command, Move, Attack, Area }

/// <summary>How a figure is shown while something happens to it; without one it stands where the battle has it.</summary>
public sealed class Pose
{
    public Vector2? Cell { get; set; }
    public Facing? Facing { get; set; }
    /// <summary>Which of the two walking pictures; without it everybody steps on the spot together.</summary>
    public int? Foot { get; set; }
    public bool Hidden { get; set; }
    /// <summary>Drawn although it is not on the map any more.</summary>
    public bool StillThere { get; set; }
    /// <summary>0 to 1: turned white.</summary>
    public float Flash { get; set; }
}

/// <summary>What both ways of showing the map draw: the battle and what is laid over it.</summary>
public sealed class MapScene(Battle battle, Figures figures)
{
    static readonly Pose Still = new();

    public Battle Battle => battle;
    public Figures Figures => figures;
    public Dictionary<Member, Pose> Poses { get; } = [];
    public Dictionary<Mark, HashSet<Cell>> Marks { get; } = [];
    /// <summary>Counts up when <see cref="Marks"/> change.</summary>
    public int MarksVersion { get; private set; }
    public Cell? Cursor { get; set; }
    public Member? Selected { get; set; }

    public void SetMark(Mark mark, IEnumerable<Cell>? cells)
    {
        if (cells == null)
            Marks.Remove(mark);
        else
            Marks[mark] = [.. cells];
        MarksVersion++;
    }

    public void ClearMarks()
    {
        Marks.Clear();
        MarksVersion++;
    }

    public IEnumerable<Member> Visible => battle.Units.SelectMany(u => u.All).Where(m =>
        !PoseOf(m).Hidden && (PoseOf(m).StillThere || m.Unit.OnMap && m.Alive && m.X != 255));

    public Pose PoseOf(Member m) => Poses.GetValueOrDefault(m, Still);
    public Vector2 PlaceOf(Member m) => PoseOf(m).Cell ?? new Vector2(m.X, m.Y);
    public Facing FacingOf(Member m)
    {
        var f = PoseOf(m).Facing ?? m.Unit.Facing;
        return f is Facing.Up or Facing.Left or Facing.Right ? f : Facing.Down;
    }

    /// <summary>Dark because it has acted; only while the player's side moves this tells something.</summary>
    public bool IsDone(Member m) => m.Has(MemberState.Acted) && PoseOf(m).Cell == null;

    public static WindowColour SideOf(Unit u) => (u.Side & 12) != 0 ? WindowColour.Enemy : u.Side == 1 ? WindowColour.Player : WindowColour.Friend;
}

/// <summary>One way of showing the battlefield. Both are fed from the same scene.</summary>
public interface IMapView
{
    bool Shown { set; }

    /// <summary>The cell under a point of the window. With figures, a figure's body counts as its cell.</summary>
    Cell? CellAt(Vector2 point, bool figures);
    /// <summary>The point of the window where somebody on this place has his feet.</summary>
    Vector2 PointOf(Vector2 cell);
    /// <summary>Pixels of the window per original dot.</summary>
    float DotSize { get; }

    void Focus(Vector2 cell);
    Vector2 Center { get; }
    void Pan(Vector2 pixels);
    void Zoom(int steps);
    void Paint(int step);
}
