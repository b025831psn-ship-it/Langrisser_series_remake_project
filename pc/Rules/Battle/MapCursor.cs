namespace Langrisser.Rules;

/// <summary>
/// The cursor of the map and the command range that is shown because of it (0x0601D90C, 0x0601778C, 0x06017A4C). This is no
/// mere decoration: the original marks the shown range in the same table the computer looks at when it chooses between the
/// cells of a way (<see cref="Ai"/>), so where the cursor passed decides where some units stop.
/// Kept by <see cref="TurnFlow"/> and <see cref="ScenarioEvents"/>; the screen can draw the cursor and the range from it.
/// </summary>
public sealed class MapCursor(Battle battle)
{
    const int Nobody = Occupancy.Nobody;

    public Cell At { get; private set; }
    public bool Hidden { get; private set; }
    /// <summary>The cells of the range that is shown.</summary>
    public IReadOnlySet<Cell> Range => _range;
    /// <summary>The unit whose range was shown last (0x0609432C).</summary>
    public Unit? Shown => _focus < battle.Units.Length ? battle.Units[_focus] : null;

    /// <summary>
    /// The top left cell of the original's view of 15 by 10 cells. It decides which speakers are looked at, so it is kept
    /// even if the screen shows more of the map.
    /// </summary>
    public Cell View { get; private set; }

    const int ViewWidth = 14, ViewHeight = 9;
    Cell MostView => new(battle.Ground.Width - ViewWidth, battle.Ground.Height - ViewHeight);

    readonly HashSet<Cell> _range = [];
    int _focus, _chosen;
    bool _dark, _follows = true;
    /// <summary>During events the cursor shows no ranges on its way.</summary>
    internal bool InEvent { get; set; }

    /// <summary>
    /// For tools that compare a loaded battle with the one it was saved from. A saved game does not hold the cursor nor the
    /// marks in the table of cells: the original forgets them as well, so the computer may choose other cells after loading.
    /// </summary>
    internal void TakeOver(Battle other)
    {
        var c = other.Cursor;
        (At, View, Hidden, _focus, _chosen, _dark, _follows) = (c.At, c.View, c.Hidden, c._focus, c._chosen, c._dark, c._follows);
        _range.Clear();
        _range.UnionWith(c._range);
        battle.Cells.WayMarks = [.. other.Cells.WayMarks];
        battle.Cells.LeftMarks.Clear();
        battle.Cells.LeftMarks.UnionWith(other.Cells.LeftMarks);
    }

    int Owner()
    {
        if (!InEvent)               // events keep the tables by themselves
            battle.Cells.Follow();
        return battle.Cells.Owner[battle.Cells.Index(At.X, At.Y)];
    }

    /// <summary>
    /// Goes cell by cell, first aslant, then straight. Whoever is met on the way shows his range, and keeps showing it until
    /// the next one is met.
    /// </summary>
    public void MoveTo(Cell goal)
    {
        if (!_follows)
        {
            if (goal.X > View.X && goal.X < View.X + 10 && goal.Y > View.Y && goal.Y < View.Y + 7)
                At = goal;
            return;
        }
        while (At != goal)
            Step(goal);
    }

    void Step(Cell goal)
    {
        var next = new Cell(At.X + Math.Sign(goal.X - At.X), At.Y + Math.Sign(goal.Y - At.Y));
        View = new(Scroll(At.X, next.X, View.X, MostView.X, 11), Scroll(At.Y, next.Y, View.Y, MostView.Y, 7));
        At = next;
        if (!InEvent && Owner() is var owner && owner != Nobody && owner != _focus)
            ShowRange(owner);
    }

    internal void MoveTo(Member m) => MoveTo(Combat.Of(m));

    /// <summary>0x06017200: the view moves when the cursor would come nearer than three cells to its edge.</summary>
    static int Scroll(int from, int to, int view, int most, int last) =>
        to < from && from - view < 3 && view > 0 ? view - 1 : to > from && from - view >= last && view != most ? view + 1 : view;

    /// <summary>0x06017438: the view is moved at once, and the cursor with it.</summary>
    void Jump(Cell to)
    {
        At = to;
        View = new(Math.Min(Math.Max(0, to.X - 7), MostView.X), Math.Min(Math.Max(0, to.Y - 4), MostView.Y));
    }

    /// <summary>Whether a speaker is near enough to be shown without moving the view (0x060247E4).</summary>
    internal bool Sees(Cell c) => c.X >= View.X && c.X < View.X + 11 && c.Y >= View.Y && c.Y < View.Y + 9;

    /// <summary>0x06028CCC: a unit under the cursor that is not yet the shown one shows its range.</summary>
    internal void Look()
    {
        int before = _focus, owner = Owner();
        if (owner < 128)
            _focus = owner;
        if (_focus != before)
            ShowRange(owner);
    }

    internal void Hide()
    {
        if (Hidden)
            return;
        Hidden = true;
        _range.Clear();
    }

    /// <summary>0x06020760: with nobody under it, the cursor shows the range of the unit chosen last.</summary>
    internal void Show()
    {
        if (!Hidden)
            return;
        Hidden = false;
        ShowRange(Owner() is var owner && owner != Nobody ? owner : _chosen);
    }

    /// <summary>The player chooses a unit, or (null) opens the menu of the map.</summary>
    internal void Choose(Unit? unit) => _chosen = unit != null ? Array.IndexOf(battle.Units, unit) : _focus;

    /// <summary>0x06017A1C, when a commander falls, until the next range is shown.</summary>
    internal void ClearRange() => _range.Clear();

    internal void ShowRange(Unit u) => ShowRange(Array.IndexOf(battle.Units, u));
    /// <summary>0x060381D0, after a fight.</summary>
    internal void ShowRangeHere() => ShowRange(Owner());

    void ShowRange(int unit)
    {
        _range.Clear();
        if (unit != Nobody)
            _focus = unit;
        if (Shown is not { OnMap: true } u || (u.Status & (UnitStatus)0x40) != 0)
            return;
        // unlike in Combat.CommandRange, a unit in a Zone still marks its own cell
        int range = (u.Status & UnitStatus.Zone) != 0 ? 1 : Combat.CommandRange(battle, u);
        var center = Combat.Of(u[0]);
        for (int y = center.Y - range + 1; y < center.Y + range; y++)
            for (int x = center.X - range + 1; x < center.X + range; x++)
                if (new Cell(x, y) is var c && c.Distance(center) < range && Movement.Playable(battle, c))
                    _range.Add(c);
    }

    // ------------------------------------------------------------ events

    /// <summary>What a record of an event does with the cursor.</summary>
    internal void See(Show show)
    {
        switch (show)
        {
            case Say s: See(s.Speaker); break;
            case AskYesNo s: See(s.Speaker); break;
            case AskOfThree s: See(s.Speaker); break;
            case MoveCursor m: MoveTo(m.To); break;
            case Camera c: Jump(c.To); break;
            case Appear a: MoveTo(a.Unit[0]); break;
            case Vanish v: MoveInside(v.Unit); break;
            case Walk w: MoveTo(w.To); break;
            case Freed f: MoveTo(f.Member); break;
            case EventSpell e:
                MoveInside(e.Caster);
                MoveTo(e.Target);
                HideAnew();
                break;
            case Teleport: HideAnew(); break;       // the command has moved it
            case CursorFollow f: _follows = f.Follows; break;
            case Fade f: _dark = f.ToBlack; break;
            case WhiteScreen { On: true } or EventFight or StoryWindow or ItemGained or ClearBanner or GameOver or AskDiscard: Hide(); break;
            case LevelUp or AskClass: SeeGrowth(show); break;
        }
    }

    /// <summary>The cursor goes to whoever rises, and is hidden while the message is read.</summary>
    /// <param name="stopped">the cursor comes no further than one step</param>
    internal void SeeGrowth(Show show, bool stopped = false)
    {
        if (((show as LevelUp)?.Unit ?? (show as AskClass)?.Unit) is not { } u)
            return;
        if (stopped && _follows)
            Step(Combat.Of(u[0]));
        else
            MoveTo(u[0]);
        HideAnew();
        Show();
    }

    void See(Speaker speaker)
    {
        Hide();
        if (speaker.At is not { } at)
            return;
        if (battle.Cells.Owner[battle.Cells.Index(at.X, at.Y)] == speaker.Unit!.Slot)
            MoveTo(at);
        At = at;
    }

    internal void MoveInside(Unit u)
    {
        if (Movement.Playable(battle, Combat.Of(u[0])))
            MoveTo(u[0]);
    }

    /// <summary>Hides also what counts as hidden already.</summary>
    internal void HideAnew()
    {
        Hidden = false;
        Hide();
    }

    /// <summary>0x060244CC: after all events the cursor comes back, unless the screen is dark.</summary>
    internal void EventsDone()
    {
        InEvent = false;
        if (!_dark)
            Show();
    }
}
