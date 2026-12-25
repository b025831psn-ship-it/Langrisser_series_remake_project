namespace Langrisser.Rules;

// Commands that move, change or replace units.
public sealed partial class ScenarioEvents
{
    const int AllEnemies = 0xF3;

    /// <summary>Langrisser I: he has no place, so nothing can appear there.</summary>
    bool IsNowhere(Unit u) => Battle.IsFirst && !u[0].HasPlace;

    bool IsOnMap(int id) => Battle.Find(id) is { OnMap: true };
    Unit? UnitOrTrigger(int id) => id == TriggerUnit ? State.Trigger : Battle.Find(id);

    /// <summary>10 to 12 can mean one unit, the trigger, or every enemy on the map.</summary>
    IEnumerable<Unit> UnitsMeant(int id) => id == AllEnemies
        ? Battle.Units.Where(u => u.OnMap && (u.HomeSide & 12) != 0)
        : UnitOrTrigger(id) is { } one ? [one] : [];

    // --- coming and going

    /// <summary>0D: a hidden unit comes with its living troops. Without a cell (255) it comes to where its record says.</summary>
    IEnumerable<Show> EnterWithTroops(Command c)
    {
        if (Battle.Find(c[1]) is not { } u || (u.Status & UnitStatus.OffMap) == 0)
            return [];
        TakeCell(u, c);
        Battle.Cells.Refresh();
        u[0].Set(MemberState.Fallen, false);
        var (x, y) = SignedCell(u[0]);
        Placement.SetDownUnit(Battle, u, x, y);
        Placement.Enter(Battle, u);
        return [new Appear(u, [.. u.All.Where(m => m.Alive)])];
    }

    static void TakeCell(Unit u, Command c)
    {
        if (c[2] != 255)
            (u[0].X, u[0].Y) = (c[2], c[3]);
    }

    /// <summary>
    /// 36: the commander comes alone, onto exactly this cell even if it is taken. In the opening his troops wait for
    /// command 1E.
    /// </summary>
    IEnumerable<Show> EnterAlone(Command c)
    {
        if (Battle.Find(c[1]) is not { } u)
            return [];
        TakeCell(u, c);
        if (IsNowhere(u))
        {
            foreach (var m in u.All)
                m.Set(MemberState.Fallen);
            return [];
        }
        u.Status &= ~UnitStatus.OffMap;
        u[0].Set(MemberState.Fallen, false);
        var cells = Battle.Cells;
        int at = cells.Index(u[0]);
        (cells.Owner[at], cells.Slot[at], cells.Side[at]) = ((byte)Array.IndexOf(Battle.Units, u), 0, (byte)u.Side);
        if (State.InOpening)
            foreach (var m in u.All.Skip(1))
                m.Set(MemberState.Fallen);
        return [new Appear(u, [u[0]])];
    }

    /// <summary>1E: the troops come around their commander. Fallen ones are back as well, but with the HP they had.</summary>
    IEnumerable<Show> EnterTroops(int id)
    {
        if (Battle.Find(id) is not { } u || IsNowhere(u))
            return [];
        foreach (var m in u.All.Skip(1))
            m.Set(MemberState.Fallen, false);
        var (x, y) = SignedCell(u[0]);
        Placement.SetDownUnit(Battle, u, x, y, troopsOnly: true);
        Placement.Enter(Battle, u);
        return [new Appear(u, [.. u.All.Skip(1).Where(m => m.Alive)])];
    }

    /// <summary>0E: leaves the map. Without HP this counts as defeated, otherwise he may come again.</summary>
    IEnumerable<Show> Leave(int id)
    {
        if (Battle.Find(id) is not { OnMap: true } u)
            return [];
        bool fell = u[0].Hp == 0 && State.Hidden == null;
        if (!fell)
            u.Status |= UnitStatus.OffMap;
        foreach (var m in u.All.Where(m => m.Alive))
        {
            int at = Battle.Cells.Index(m);
            bool his = Battle.Cells.IsAt(m, at);
            Battle.Cells.Empty(at);
            if (his && fell)
                m.Set(MemberState.Fallen);
        }
        return [new Vanish(u, fell)];
    }

    /// <summary>37: hides units without any effect, or only their soldiers.</summary>
    IEnumerable<Show> Hide(int id, bool troopsOnly)
    {
        foreach (var u in Battle.Units.Where(u => u.Id == id))
            if (troopsOnly)
                foreach (var m in u.All.Skip(1).Take(Unit.Monster - 1))
                    m.Set(MemberState.Fallen);
            else
                u.Status |= UnitStatus.OffMap;
        return [new RedrawUnits()];
    }

    /// <summary>45: whole again, but not on the map until a script brings it.</summary>
    IEnumerable<Show> Revive(int id)
    {
        if (Battle.Find(id) is not { } u)
            return [];
        u.Status = UnitStatus.OffMap;
        foreach (var m in u.All.Where(m => m.Exists))
            (m.State, m.Hp, m.X) = (0, 10, Battle.IsFirst ? m.X : 255);
        return [new RedrawUnits()];
    }

    /// <summary>39: empties the tables of the cells; the units stay as they are.</summary>
    IEnumerable<Show> EmptyMap()
    {
        Battle.Cells.Clear();
        return [new RedrawUnits()];
    }

    IEnumerable<Show> RefreshCells()
    {
        Battle.Cells.Refresh();
        return [new RedrawUnits()];
    }

    /// <summary>56, in Langrisser I 50: the first eight (there nine) units, the player's, step aside for a closing scene.</summary>
    IEnumerable<Show> HidePlayers()
    {
        State.Hidden = [];
        foreach (var u in Battle.Units.Take(Battle.Edition.HiddenByScene))
        {
            State.Hidden.Add((u[0].State, u.Status));
            u[0].Set(MemberState.Fallen, false);
            u.Status |= UnitStatus.OffMap;
        }
        return [new RedrawUnits()];
    }

    /// <summary>
    /// 2E: the unit becomes the one of another record of the scenario, as good as new, and is hidden. If that one is
    /// already there it is wiped out first, even if there is no such record.
    /// </summary>
    IEnumerable<Show> ReplaceUnit(int id, int by)
    {
        if (Battle.Find(id) is not { } u)
            return [];
        if (Battle.Find(by) is { } old)
            (old.Id, old[0].Class) = (0, Unit.NoClass);
        if (Scenario.Placed.FirstOrDefault(r => r.Id == by) is not { } record)
            return [new RedrawUnits()];
        UnitLoader.Fill(Battle.Tables, u, record, Battle.Save);
        u.Status |= UnitStatus.OffMap;
        u.Kills = 0;
        foreach (var m in u.All)
            (m.State, m.Hp) = (0, 10);
        return [new RedrawUnits()];
    }

    // --- directions and walking

    IEnumerable<Show> TurnUnit(int id, int direction)
    {
        if (Battle.Find(id) is not { } u)
            return [];
        Face(u, direction);
        return [new Turn(u, u.Facing)];
    }

    /// <summary>
    /// 0x060270A8: F4 up, F5 down, F6 left, F7 right; a smaller number is the unit to look at. If that does not exist the
    /// original reads the console's ROM; here he looks towards the corner of the map.
    /// </summary>
    void Face(Unit u, int direction)
    {
        const int up = 0xF4, down = 0xF5, left = 0xF6, right = 0xF7;
        if (direction < up)
        {
            var (x, y) = SignedCell(u[0]);
            var (a, b) = Battle.Find(direction) is { } other ? SignedCell(other[0]) : (0, 0);
            direction = Math.Abs(x - a) < Math.Abs(y - b) ? y >= b ? up : down : x >= a ? left : right;
        }
        u.Facing = (Facing)(0x10 << direction - up);
        u.Bytes[101] = 0;
    }

    /// <summary>
    /// 3F: the commander walks to the nearest free cell, 255 means home: the cell of his record, or for the player's where he
    /// stood before the opening. His old cell always counts as taken, so walking to it leads beside it.
    /// Original bug: the new cell keeps the mark 15 instead of the side until the marks are written anew.
    /// </summary>
    IEnumerable<Show> WalkUnit(Command c)
    {
        if (Battle.Find(c[1]) is not { } u)
            return [];
        var goal = c.Cell(2);
        if (goal.X == 255)
        {
            if (u.Side == 1)
                goal = State.StartCells[Array.IndexOf(Battle.Units, u)];
            else if (Scenario.Placed.FirstOrDefault(r => r.Id == u.Id) is { } record)
                goal = new(record.X, record.Y);
            else
                return [];
        }
        var cells = Battle.Cells;
        var from = SignedCell(u[0]);
        int before = cells.Index(u[0]);
        Placement.SetDown(Battle, u[0], goal.X, goal.Y);
        var to = SignedCell(u[0]);
        State.SceneFrom = new(to.X, to.Y);
        (u[0].X, u[0].Y) = (from.X, from.Y);
        var way = Movement.StoryPath(Battle, u[0], new(to.X, to.Y), ref State.LastWalk);
        (u[0].X, u[0].Y) = (to.X, to.Y);
        int after = cells.Index(u[0]);
        byte mark = cells.Side[before];
        cells.Side[before] = 0;
        cells.Side[after] |= mark;
        (cells.Owner[before], cells.Owner[after]) = (cells.Owner[after], cells.Owner[before]);
        (cells.Slot[before], cells.Slot[after]) = (cells.Slot[after], cells.Slot[before]);
        return [new Walk(u[0], new(from.X, from.Y), new(to.X, to.Y), way)];
    }

    IEnumerable<Show> KeepCell(int id)
    {
        if (Battle.Find(id) is { } u)
            State.KeptCells.Add((id, u[0].X, u[0].Y));
        return [];
    }

    IEnumerable<Show> RestoreKeptCells()
    {
        foreach (var (id, x, y) in Enumerable.Reverse(State.KeptCells))
            if (Battle.Find(id) is { } u)
                (u[0].X, u[0].Y) = (x, y);
        return [new RedrawUnits()];
    }

    /// <summary>
    /// 26, the spell Teleport in a story: the target vanishes, is carried to another place, or appears. Emptying and filling the
    /// cells is done by the scenes (0x06046670, 0x0604669C, 0x060466F4) and not by the command itself (0x06025EB0).
    /// </summary>
    IEnumerable<Show> TeleportUnit(Command c)
    {
        const int bernhardt = 22, teleport = 20;
        var kind = (TeleportKind)c[3];
        var caster = Battle.Find(c[1]);
        State.Acting = caster?[0];
        if (caster == null)
            yield break;
        Battle.CommanderTakesOver = true;
        var target = Battle.Find(c[2]) ?? caster;
        State.Target = target[0];
        if (kind == TeleportKind.Vanish)
        {
            if (caster[0].Has(MemberState.Fallen))
                yield break;
            Battle.Cursor.MoveInside(caster);
            State.SceneFrom = State.SceneTo = Combat.Of(caster[0]);
            VanishFrom(Battle.Cells.Index(target[0]));
            if (target[0].Hp != 0 || State.Hidden != null)
                target.Status |= UnitStatus.OffMap;
            else
                foreach (var m in target.All.Where(m => m.Class < 0xFF00))
                    m.Set(MemberState.Fallen);
            yield return new Teleport(caster, target, kind);
            yield break;
        }
        if (kind == TeleportKind.Appear)
        {
            target.Status &= ~UnitStatus.OffMap;
            target[0].Set(MemberState.Fallen, false);
            if (Placement.SetDown(Battle, target[0], c[4], c[5]))
                Battle.Cells.Side[Battle.Cells.Index(target[0])] = 0;
            Battle.Cursor.MoveInside(target);
            State.SceneFrom = State.SceneTo = Battle.Cursor.At;
            AppearAt(target, c.Cell(4), target);
        }
        else if (kind == TeleportKind.Move)
        {
            Battle.Cursor.MoveInside(caster);
            State.SceneFrom = State.SceneTo = Combat.Of(caster[0]);
            yield return new Teleport(caster, target, kind);        // still in the old place
            AppearAt(target, c.Cell(4), VanishFrom(Battle.Cells.Index(target[0])));
        }
        if (Battle.IsFirst || caster.Id != bernhardt)
            PayForSpell(caster, teleport);
        yield return kind == TeleportKind.Move ? new Arrived(caster[0], target) : new Teleport(caster, target, kind);
    }

    /// <summary>0x060463AC: whoever the tables have on the cell; after command 56 the commander alone.</summary>
    Unit? VanishFrom(int cell)
    {
        if (Battle.Cells.Owner[cell] >= Battle.UnitCount)       // the original goes on with whatever lies behind the units
            return null;
        var there = Battle.Units[Battle.Cells.Owner[cell]];
        Battle.Cells.Vanish(there, State.Hidden != null && !Battle.IsFirst ? 1 : Unit.Members);
        return there;
    }

    /// <summary>0x06027DEC, 0x060464E8: the commander comes to the nearest free cell and his living troops around the cursor.</summary>
    /// <param name="shown">Whose picture appears: whoever vanished before, which is the unit itself but for rare muddles.</param>
    void AppearAt(Unit unit, Cell to, Unit? shown)
    {
        var cells = Battle.Cells;
        if (Placement.SetDown(Battle, unit[0], to.X, to.Y))
            cells.Side[cells.Index(unit[0])] = 0;
        Battle.Cursor.MoveTo(unit[0]);
        Placement.SetDownUnit(Battle, unit, Battle.Cursor.At.X, Battle.Cursor.At.Y);
        cells.Refresh();
        foreach (var m in shown?.All.Where(m => m.Alive && cells.Counts(m)) ?? [])
        {
            cells.Put(m);
            m.Set(MemberState.Shown);
        }
    }

    // --- only in Langrisser I

    /// <summary>47: the unit with all its troops turns to stone.</summary>
    IEnumerable<Show> Petrify(int id)
    {
        State.Acting = Battle.Find(id)?[0];
        if (State.Acting is not { } a)
            return [];
        foreach (var m in a.Unit.All)
            m.Set(MemberState.Petrified | MemberState.Acted);
        return [new RedrawUnits()];
    }

    /// <summary>56: the cursor goes to everybody who is petrified, and he lives again.</summary>
    IEnumerable<Show> FreePetrified()
    {
        var freed = Battle.Units.SelectMany(u => u.All).Where(m => m.Exists && m.Has(MemberState.Petrified)).ToList();
        foreach (var m in freed)
        {
            m.Set(MemberState.Petrified | MemberState.Acted, false);
            yield return new Freed(m);
        }
    }

    /// <summary>57: the troops go, their commander stays.</summary>
    IEnumerable<Show> SendTroopsAway(int id)
    {
        if (Battle.Find(id) is not { OnMap: true } u)
            return [];
        foreach (var m in u.All.Skip(1).Where(m => m.Alive))
        {
            Battle.Cells.Empty(Battle.Cells.Index(m));
            m.Set(MemberState.Shown, false);
        }
        return [new RedrawUnits()];
    }

    // --- values

    /// <summary>
    /// 10: writes any byte of the record. The original also exchanges equipment if the field is 56 (0x38), surely meant to be
    /// 72 (0x48); no script uses it, so that is left out here.
    /// </summary>
    IEnumerable<Show> SetValue(Command c)
    {
        if (c[2] >= Unit.Size)
            return [];
        foreach (var u in UnitsMeant(c[1]))
            u.Bytes[c[2]] = (byte)c[3];
        return [new RedrawUnits()];
    }

    IEnumerable<Show> SetAiBits(Command c, bool on)
    {
        foreach (var u in UnitsMeant(c[1]))
            u.AiBits = on ? u.AiBits | c[2] : u.AiBits & ~c[2];
        return [];
    }

    /// <summary>3A: another side for a while, or (0) the own one again.</summary>
    IEnumerable<Show> ChangeSide(int id, int side)
    {
        if (Battle.Find(id) is not { } u)
            return [];
        if (side != 0)
        {
            u.CharmedFrom = u.HomeSide;
            u.Side = side;
        }
        else if (u.CharmedFrom != 0)
            (u.Side, u.CharmedFrom) = (u.CharmedFrom, 0);
        u[0].Set(MemberState.Charmed, side != 0);
        return [new RedrawUnits()];
    }

    /// <summary>
    /// 40: a gift for the unit that set off the event: 74 resistance, 83 AT, 84 DF, 85 movement, 86 MP.
    /// Original bug, put right by <see cref="Fixes.MpGiftMaximum"/>: MP come without a higher maximum, so the next rest takes
    /// them away again. The programmers seem to have mixed up 70 and 71 (0x46, 0x47) with 86 and 87 (0x56, 0x57): a gift to
    /// field 70 also raises 71. With the fix the gift works like the MP of a level.
    /// </summary>
    IEnumerable<Show> RaiseValue(int field, int by)
    {
        const int slot = 70, mp = 86;
        if (State.Trigger is not { } u || field >= Unit.Size)
            return [];
        if (field == mp && Battle.Fixes[Fixes.MpGiftMaximum])
            by = Growth.RaiseMp(Battle, u, by);
        else
        {
            u.Bytes[field] += (byte)by;
            if (field == slot)
                u.Id += by;
        }
        return [new ValueRaised(u, field, by)];
    }
}
