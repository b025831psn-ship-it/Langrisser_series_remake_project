using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>What the map cursor carries (0x06071EF8, pictures of data/screen/cursor.png).</summary>
public enum CursorSign { Frame, Boots, Sword, Bow, Staff, Struck, Forbidden }

/// <summary>How a figure is shown while something happens to it; without one it stands where the battle has it.</summary>
public sealed class Pose
{
    public Vector2? Cell { get; set; }
    public Facing? Facing { get; set; }
    /// <summary>Which of the two walking pictures.</summary>
    public int? Foot { get; set; }
    public bool Hidden { get; set; }
    /// <summary>Of its 24 rows of dots so many have come out of the ground.</summary>
    public int Risen { get; set; } = 24;
    /// <summary>Drawn although it is not on the map any more.</summary>
    public bool StillThere { get; set; }
    /// <summary>0 to 1: turned white.</summary>
    public float Flash { get; set; }
}

/// <summary>A light over the map.</summary>
/// <param name="Cell">Where it would stand on the ground.</param>
/// <param name="Height">How high over it, in cells, as is the reach.</param>
public readonly record struct SpellShine(Vector2 Cell, float Height, Color Colour, float Strength, float Reach);

/// <summary>What both ways of showing the map draw: the battle and what is laid over it.</summary>
public sealed class MapScene(Battle battle, Figures figures)
{
    static readonly Pose Still = new();

    public Battle Battle => battle;
    public Figures Figures => figures;
    public Dictionary<Member, Pose> Poses { get; } = [];
    /// <summary>HP as they were before what is just being shown.</summary>
    public Dictionary<Member, int> HpBefore { get; } = [];
    public int HpOf(Member m) => HpBefore.GetValueOrDefault(m, m.Hp);
    public Cell? Cursor { get; set; }
    public CursorSign Shape { get; set; }

    /// <summary>The cells that can be chosen; all others are pale. Null: nothing is being chosen.</summary>
    public HashSet<Cell>? Open
    {
        get;
        set
        {
            field = value;
            LayerVersion++;
        }
    }
    /// <summary>The cells a spell reaches, in red while it is seen (measured in the running original).</summary>
    public HashSet<Cell>? Struck
    {
        get;
        set
        {
            field = value;
            LayerVersion++;
        }
    }
    public static readonly Color StruckColour = new(.96f, 0, 0, .375f);
    /// <summary>Not in the original: the cells that enemies can strike, if the player wants to see them.</summary>
    public HashSet<Cell>? Threat
    {
        get;
        set
        {
            field = value;
            LayerVersion++;
        }
    }
    public static readonly Color ThreatColour = new(1, .42f, 0, .34f);
    /// <summary>Hidden places that a search has found; they glitter.</summary>
    public IReadOnlyList<Cell> Secrets { get; set; } = [];
    /// <summary>0x0601AF20: start cells nobody has been given yet; a flag waves on each.</summary>
    public IReadOnlyList<Cell> Flags { get; set; } = [];
    /// <summary>While the player places the commanders: the original does not count them as standing there yet (0x0601DED0).</summary>
    public IReadOnlyList<Cell> PlacingOn { get; set; } = [];
    /// <summary>Pictures of data/screen/flags.png, one every 16 pictures.</summary>
    static readonly int[] Waving = [0, 1, 2, 1];
    public static int FlagPicture => Waving[Time.GetTicksMsec() * 60 / 1000 / 16 % 4];
    /// <summary>A flag stands this many dots beside the corner of its cell.</summary>
    public static readonly Vector2 FlagOffset = new(-1, -2);
    /// <summary>Who is about to attack, and whom he can reach.</summary>
    public (Member Attacker, HashSet<Member> Targets)? Attack { get; set; }
    /// <summary>The unit whose command range blinks and whose figures look out of the picture; it stays until the cursor meets another.</summary>
    public Unit? Led
    {
        get;
        set
        {
            if (field != value)
                RangeAge = 0;
            field = value;
        }
    }
    /// <summary>Seconds since the command range appeared.</summary>
    public double RangeAge { get; set; }
    /// <summary>An event is running: no numbers beside the figures, no command range (g_event_phase).</summary>
    public bool Story { get; set; }
    /// <summary>A menu is open: neither cursor nor command range is seen.</summary>
    public bool MenuOpen { get; set; }
    /// <summary>The story hides the cursor now and then.</summary>
    public bool CursorHidden { get; set; }
    /// <summary>A spell is seen: the original takes HP, sides, cursor and command range away.</summary>
    public bool Casting { get; set; }
    /// <summary>A spell shakes the screen: by so many dots it has moved over the map.</summary>
    public Vector2 Shake { get; set; }
    /// <summary>What a spell adds to the colours of the ground, 1 being full brightness.</summary>
    public Vector3 Tint { get; set; }
    /// <summary>Not in the original: what a spell lights up, and how much darker everything else is meanwhile (0 to 1).</summary>
    public IReadOnlyList<SpellShine> Shines { get; set; } = [];
    public float Gloom { get; set; }
    public bool ShowsCursor => Cursor != null && !MenuOpen && !CursorHidden && !Casting;
    public bool ShowsRange => Led is { OnMap: true } && PlacingOn.Count == 0 && !Story && !CursorHidden && !MenuOpen && !Casting;

    /// <summary>Counts up when <see cref="Open"/> or <see cref="Struck"/> changes.</summary>
    public int LayerVersion { get; private set; }

    /// <summary>0x06017A4C: the cells in which this commander helps his soldiers.</summary>
    public IEnumerable<Cell> CommandCells(Unit u)
    {
        int range = Combat.CommandRange(battle, u);
        var (x0, y0) = (u[0].X, u[0].Y);
        for (int y = y0 - range + 1; y < y0 + range; y++)
            for (int x = x0 - range + 1; x < x0 + range; x++)
                if (new Cell(x, y) is var c && c.Distance(new Cell(x0, y0)) < range && Movement.Playable(battle, c))
                    yield return c;
    }

    /// <summary>
    /// 0x0601AB3C: how much of the colour is laid over the map, from half down to nothing and back; 21 pictures each way.
    /// </summary>
    public float RangeStrength
    {
        get
        {
            const int steps = 21, stride = 6;
            int step = (int)(RangeAge * 60) % (2 * steps), rate = 0x10 + (step < steps ? step : 2 * steps - step) * stride / 8;
            return (31 - rate) / 32f;
        }
    }

    public IEnumerable<Member> Visible => battle.Units.SelectMany(u => u.All).Where(m =>
        !PoseOf(m).Hidden && (PoseOf(m).StillThere || m.Unit.OnMap && m.Alive && m.X != 255));

    /// <summary>In the scenes after the last chapter nobody is seen until the script brings him (0x06010828).</summary>
    public void HideAll()
    {
        foreach (var m in battle.Units.SelectMany(u => u.All).Where(m => m.Exists))
            Poses[m] = new Pose { Hidden = true };
    }

    /// <summary>Who is seen on a cell.</summary>
    public Member? SeenAt(Cell c) => battle.At(c) is { } m && PoseOf(m).Hidden ? Visible.FirstOrDefault(v => v.X == c.X && v.Y == c.Y) : battle.At(c);

    public Pose PoseOf(Member m) => Poses.GetValueOrDefault(m, Still);
    public Vector2 PlaceOf(Member m) => PoseOf(m).Cell ?? new Vector2(m.X, m.Y);
    public Facing FacingOf(Member m)
    {
        if (PoseOf(m).Facing is { } walking)
            return walking;
        if (Story && m.IsCommander)
            return m.Unit.Facing is var f and (Facing.Up or Facing.Left or Facing.Right) ? f : Facing.Down;
        return LooksOut(m) ? Facing.Down : (m.Unit.Side & 1) != 0 ? Facing.Left : Facing.Right;
    }

    /// <summary>0x0601A58C: the unit under the cursor turns to the player and steps on the spot, as far as it has not acted.</summary>
    public bool LooksOut(Member m) => ShowsRange && m.Unit == Led && !m.Has(MemberState.Acted);

    /// <summary>Grey because it has acted; whoever is petrified is so in a story, too (0x06018980 of Langrisser I).</summary>
    public bool IsDone(Member m) => m.Has(MemberState.Petrified) || !Story && m.Has(MemberState.Acted) && PoseOf(m).Cell == null;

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
    /// <summary>A cell as it is seen in the window.</summary>
    Rect2 BoxOf(Cell cell);
    /// <summary>Pixels of the window per original dot.</summary>
    float DotSize { get; }
    /// <summary>Pixels of the window from one row of the map to the next, in the middle of the view.</summary>
    float Row { get; }
    /// <summary>What flies over the map and all who stand on it, drawn last on the layer of the signs.</summary>
    void DrawSky(CanvasItem on) { }

    /// <summary>By how many pixels a cell sticks out of what the window shows of the map; the status bar covers the lowest part.</summary>
    Vector2 Beyond(Cell cell, Vector2 window)
    {
        var box = BoxOf(cell);
        box.End += new Vector2(0, 3 * DotSize);         // the cursor's frame and the numbers reach a little further down
        return new Vector2(MathF.Min(box.Position.X, 0) + MathF.Max(box.End.X - window.X, 0),
            MathF.Min(box.Position.Y, 0) + MathF.Max(box.End.Y - (window.Y - StatusBar.Height), 0));
    }

    /// <summary>The nearest middle that the view may have.</summary>
    Vector2 Inside(Vector2 cell, bool beyond);
    /// <param name="beyond">It may go further down than the map's edge allows.</param>
    void Focus(Vector2 cell, bool beyond = false);
    Vector2 Center { get; }
    void Pan(Vector2 pixels);
    void Zoom(int steps);
    void Paint(int step);
    /// <summary>Another map is in the battle's ground (command 47).</summary>
    void MapChanged();
    /// <summary>These cells have other pictures now, by an event or a spell.</summary>
    void TilesChanged(IEnumerable<Cell> cells);
    /// <summary>How much darker the map is than the figures on it (command 42), 0 to 1.</summary>
    void Dim(float amount);
}
