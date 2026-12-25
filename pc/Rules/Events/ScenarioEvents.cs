namespace Langrisser.Rules;

/// <summary>What to look for (0x0609FC4C). Several at once are done in the order of the original, not of the bits.</summary>
[Flags]
public enum EventRequests
{
    UnitActs = 1, BeforeFight = 2, AfterFight = 4, Place = 8, PhaseStarts = 0x10,
    /// <summary>Only the lists of defeated units in the table <see cref="ConditionTable.AfterFight"/>.</summary>
    Fallen = 0x20,
    Loot = 0x40, Opening = 0x80,
}

/// <summary>Whose phase it is, as the conditions count.</summary>
public enum Phase { Player = 1, Enemy = 4 }

public enum EndKind { GoesOn = 0, Cleared = 2, Lost = -1 }

/// <param name="Next">After a victory the next scenario, or in the last chapter the ending (80 to 94).</param>
public readonly record struct Outcome(EndKind Kind, int Next = 0);

/// <summary>
/// The events of the running scenario. They alone decide about victory and defeat: after every call look at
/// <see cref="Outcome"/>. Each call returns an iterator that does its work while it is gone through (see <see cref="Show"/>).
/// </summary>
public sealed partial class ScenarioEvents
{
    readonly EventScript _script;

    public ScenarioEvents(Battle battle, ScenarioFile scenario, EventScript? script = null)
    {
        (Battle, Scenario) = (battle, scenario);
        _script = script ?? scenario.Events;
        if (battle.IsFirst)
        {
            if (battle.Fixes[Fixes.UnderTheSpell])
                _script = ScriptRepairs.UnderTheSpell(scenario.Number, _script);
            return;                 // the other repairs are for scripts of Langrisser II
        }
        if (battle.Fixes[Fixes.ImpossibleScenarios])
            _script = ScriptRepairs.Apply(scenario.Number, _script);
        if (battle.Fixes[Fixes.WrongFaces])
            _script = ScriptRepairs.RightFaces(scenario.Number, _script);
    }

    public Battle Battle { get; }
    public ScenarioFile Scenario { get; }
    /// <summary>What the scripts remember from one call to the next. It is not part of the original's save.</summary>
    public EventState State { get; } = new();
    public Outcome Outcome { get; private set; }
    bool Ended => Outcome.Kind != EndKind.GoesOn;

    /// <summary>
    /// Whether the player can see a cell. The original turns a speaker around only then, or when the script moves the view to
    /// him anyway. That view is the small one of the original (<see cref="MapCursor.View"/>), also if the screen shows more.
    /// Replaced only by tests.
    /// </summary>
    internal Func<Cell, bool>? IsVisible { get; set; }

    // --- when to look

    /// <summary>The script of the scenario's start; use <see cref="ScenarioStart.Begin"/>.</summary>
    public IEnumerable<Show> Opening() => Check(EventRequests.Opening);

    /// <summary>
    /// A side's phase begins: conditions for the turn, then for defeated units, then the defeated are cleared away. Not after
    /// loading a battle from a save.
    /// </summary>
    public IEnumerable<Show> PhaseStarts(Phase phase)
    {
        State.Phase = phase;
        return Check(EventRequests.PhaseStarts).Concat(Check(EventRequests.Fallen)).Concat(ClearUnlessEnded());
    }

    /// <summary>The player picked a commander of side 1, even if he has acted; or a commander of the computer's begins.</summary>
    public IEnumerable<Show> UnitActs(Unit unit)
    {
        SetActing(unit[0], null);
        return Check(EventRequests.UnitActs);
    }

    /// <summary>Before a fight, and before the spells 2, 14 and 19 if there is somebody on the chosen cell.</summary>
    public IEnumerable<Show> BeforeFight(Member attacker, Member defender)
    {
        SetActing(attacker, defender);
        return Check(EventRequests.BeforeFight);
    }

    /// <summary>
    /// After a fight, when <see cref="Aftermath.AfterFight"/> has given the experience and before
    /// <see cref="Aftermath.ClearFallen"/>. Places are looked at only after a fight of the player's.
    /// After the spells named above call it as well, with byPlayer false, and then <see cref="AfterSpell"/>.
    /// </summary>
    public IEnumerable<Show> AfterFight(Member attacker, Member defender, bool byPlayer)
    {
        SetActing(attacker, defender);
        return Check(EventRequests.Loot | EventRequests.AfterFight | (byPlayer ? EventRequests.Place : 0));
    }

    /// <summary>After any spell.</summary>
    public IEnumerable<Show> AfterSpell() => Check(EventRequests.Loot | EventRequests.Fallen | EventRequests.Place);

    /// <summary>A figure has moved for good: the player confirmed it without attacking, or the computer moved it.</summary>
    public IEnumerable<Show> AfterMove() => Check(EventRequests.Place);

    public void SetActing(Member? acting, Member? target) => (State.Acting, State.Target) = (acting, target);

    IEnumerable<Show> ClearUnlessEnded()
    {
        if (Ended)
            yield break;
        foreach (var show in Aftermath.ClearFallen(Battle))
            yield return show;
    }

    // --- 0x060244CC

    static readonly (EventRequests Request, ConditionTable? Table)[] Order =
    [
        (EventRequests.Opening, null), (EventRequests.Loot, null), (EventRequests.UnitActs, ConditionTable.UnitActs),
        (EventRequests.BeforeFight, ConditionTable.BeforeFight), (EventRequests.AfterFight, ConditionTable.AfterFight),
        (EventRequests.Fallen, ConditionTable.AfterFight), (EventRequests.Place, ConditionTable.Place),
        (EventRequests.PhaseStarts, ConditionTable.PhaseStarts),
    ];

    /// <summary>Does one request after the other. Once the scenario has ended it does nothing.</summary>
    public IEnumerable<Show> Check(EventRequests requests)
    {
        if (Ended)
            yield break;
        Battle.Cells.Follow();
        State.Calls.Clear();
        State.InOpening &= requests.HasFlag(EventRequests.Opening);
        Battle.Cursor.InEvent = true;
        foreach (var (request, table) in Order)
        {
            if (!requests.HasFlag(request))
                continue;
            State.Trigger = null;
            var work = request switch
            {
                EventRequests.Opening => RunOpening(),
                EventRequests.Loot => Aftermath.Loot(Battle),
                _ => RunConditions(table!.Value, fallenOnly: request == EventRequests.Fallen),
            };
            foreach (var show in work)
            {
                Battle.Cursor.See(show);
                yield return show;
            }
            if (Ended)
                break;
        }
        Battle.Cells.Remember();
        Battle.Cursor.EventsDone();
    }

    IEnumerable<Show> RunOpening()
    {
        State.InOpening = true;
        for (int i = 0; i < Battle.UnitCount; i++)
            State.StartCells[i] = new Cell(Battle.Units[i][0].X, Battle.Units[i][0].Y);
        foreach (var show in Run(_script.Opening))
            yield return show;
        State.InOpening = false;
    }

    /// <summary>
    /// Goes through one table. The flag of a row is set after its script, so that switching it off in the script has no
    /// effect, and later rows already see what the scripts of earlier ones changed.
    /// </summary>
    IEnumerable<Show> RunConditions(ConditionTable table, bool fallenOnly)
    {
        var flags = Battle.Save.Progress;
        foreach (var row in _script.Conditions)
        {
            if (row.Table != table || flags[row.Flag] || fallenOnly && row.Values[1] == Anybody || !Matches(row))
                continue;
            State.Fired.Add(row);
            if (table == ConditionTable.UnitActs && State.Acting is { } acting)
                Battle.Cursor.MoveTo(acting.Unit[0]);
            foreach (var show in Run(row.Script))
                yield return show;
            if (Ended)
                yield break;
            flags[row.Flag] = true;
        }
    }

    // --- conditions

    const int Anybody = 255, Except = 255, Golem = 0xEF, GolemClass = 0x8F;

    bool Matches(EventCondition row)
    {
        var r = row.Values;
        return row.Table switch
        {
            ConditionTable.UnitActs => UnitMatches(r[1], r[2]),
            ConditionTable.BeforeFight => IsMeant(r[1], r[2], State.Acting) && IsMeant(r[3], r[4], State.Target),
            ConditionTable.AfterFight when r[1] == Anybody =>
                IsMeant(r[2], r[3], State.Acting, golems: true) && IsMeant(r[4], r[5], State.Target, golems: true),
            ConditionTable.AfterFight => AllFallen(r.AsSpan(2)),
            ConditionTable.PhaseStarts => r[1] == (int)State.Phase && (r[2] | r[3] << 8) is var turn && (turn == 0 || turn == Battle.Save.Turn),
            _ => PlaceMatches(r),
        };
    }

    /// <summary>0x060238BC</summary>
    bool UnitMatches(int id, int turn)
    {
        var acting = State.Acting?.Unit;
        if (id != Anybody && (acting?.Id != id || turn != 0 && turn != Battle.Save.Turn))
            return false;
        State.Trigger = acting;
        return true;
    }

    /// <summary>
    /// Mode 255 means everybody EXCEPT this unit, any other this unit. After a fight the number EF also means any golem (not in Langrisser I).
    /// </summary>
    bool IsMeant(int id, int mode, Member? who, bool golems = false)
    {
        if (id == Anybody)
            return true;
        if (who == null)
            return false;
        return mode == Except ? who.Unit.Id != id : who.Unit.Id == id || golems && !Battle.IsFirst && id == Golem && who.Class == GolemClass;
    }

    /// <summary>
    /// 0x06023B84: all are defeated. Whoever never came or left alive does not count as defeated. The unit that set off the
    /// event is the last one that has no HP but is still on the map, even if the condition as a whole is not met.
    /// In scenario 13 of Langrisser I, where "Stone" is what the enemy lives by, the petrified count as well; with
    /// <see cref="Fixes.HeroOfStone"/> only where several are asked for, not for one alone.
    /// There is room for six of the eight commanders, so with it those who were not placed do not matter there.
    /// </summary>
    bool AllFallen(ReadOnlySpan<byte> ids)
    {
        const int stoneScenario = 13;
        bool any = false, stones = Battle.IsFirst && Battle.Save.Scenario == stoneScenario;
        bool several = stones && Battle.Fixes[Fixes.HeroOfStone] && ids.Length - ids.Count((byte)0) > 1;
        stones &= several || !Battle.Fixes[Fixes.HeroOfStone];
        foreach (int id in ids)
        {
            if (id == 0)
                continue;
            if (Battle.Find(id) is not { } u || (u.Status & UnitStatus.OffMap) != 0)
            {
                if (several && Battle.IsHero(id))
                    continue;
                return false;
            }
            if (!u[0].Has(MemberState.Fallen) && !(stones && u[0].Has(MemberState.Petrified)))
            {
                if (u[0].Hp != 0)
                    return false;
                State.Trigger = u;
            }
            any = true;
        }
        return any;
    }

    /// <summary>0x06023F38</summary>
    bool PlaceMatches(byte[] r)
    {
        const int playerCommander = 0xF0, enemyCommander = 0xF2, enemy = 0xF3;
        int id = r[1], partner = r[2];
        if (id is >= playerCommander and <= enemy)
            return FindInArea(r, enemies: id >= enemyCommander, commandersOnly: (id & 1) == 0);
        if (Battle.Find(id) is not { } u)
            return false;
        var (x, y) = SignedCell(u[0]);
        bool ok;
        if (partner != 0)
        {
            // original bug: nobody asks whether the first unit is still there; its old place counts
            if (Battle.Fixes[Fixes.FallenSpeakers] && u.FellHere)
                return false;
            if (Battle.Find(partner) is not { OnMap: true } other)
                return false;
            var (a, b) = SignedCell(other[0]);
            ok = Math.Abs(a - x) + Math.Abs(b - y) <= r[3];
        }
        else
            ok = u.OnMap && r[4] <= x && x <= r[6] && r[5] <= y && y <= r[7];
        if (ok)
            State.Trigger = u;
        return ok;
    }

    /// <summary>
    /// Goes by the marks of the cells, not by the units: only side 1 counts as the player's, and nobody whom a script has
    /// walked there (his mark is 15) until the marks are written anew.
    /// </summary>
    bool FindInArea(byte[] r, bool enemies, bool commandersOnly)
    {
        var cells = Battle.Cells;
        for (int y = r[5]; y <= r[7]; y++)
            for (int x = r[4]; x <= r[6]; x++)
            {
                int c = cells.Index(x, y);
                if (!(enemies ? (cells.Side[c] & 12) != 0 : cells.Side[c] == 1) || commandersOnly && cells.Slot[c] != 0)
                    continue;
                if (cells.Owner[c] >= Battle.UnitCount || cells.Slot[c] >= Unit.Members)
                    continue;
                var u = Battle.Units[cells.Owner[c]];
                bool here = (u.Status & UnitStatus.OffMap) == 0 && !u[0].Has(MemberState.Fallen) && u[0].Hp != 0;
                if (!here || u[cells.Slot[c]].Has(MemberState.Fallen))
                    continue;
                State.Trigger = u;
                return true;
            }
        return false;
    }

    /// <summary>Coordinates are signed bytes: 255, "nowhere", is -1.</summary>
    static (int X, int Y) SignedCell(Member m) => ((sbyte)m.X, (sbyte)m.Y);
}
