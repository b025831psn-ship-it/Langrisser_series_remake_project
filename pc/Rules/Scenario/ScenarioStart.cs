namespace Langrisser.Rules;

/// <summary>
/// From a new game or the end of a scenario to the first turn of the next one.
/// A new game (0x06010FEC) is: <see cref="NewGame"/>, the opening of scenario 99, "is this you?"; if not, all of it again;
/// then the opening of scenario 100, a movie, and scenario 1. The save's hero records are what the questions change.
/// </summary>
public static class ScenarioStart
{
    /// <summary>0x0601FC64: what a new game begins with. The opening questions (scenario 99) then change the hero's record.</summary>
    public static SaveData NewGame(GameTables tables)
    {
        int records = tables.At(0x06071C30);
        const int recordSize = 20, startMoney = 50;
        var save = new SaveData { Scenario = 1, Map = 1, Money = startMoney };
        foreach (int option in new[] { 0x0C, 0x10, 0x14, 0x20 })    // walking speed, fight scenes, unknown, voices
            save.Bytes[option + 3] = 1;
        for (int id = 1; id <= tables.Edition.HeroCount; id++)
        {
            int a = records + recordSize * (id - 1);
            var h = save.Hero(id);
            (h.Class, h.MaxMp, h.Level, h.Exp) = (tables.U16(a), tables.U8(a + 2), tables.U8(a + 3), tables.U8(a + 4));
            (h.At, h.Df, h.Spells) = (tables.U8(a + 5), tables.U8(a + 6), tables.U32(a + 8));
            (h.Status, h.SmallFace, h.HireLimit) = ((UnitStatus)tables.U16(a + 12), tables.U8(a + 14), tables.U8(a + 15));
            var troops = h.Troops;
            troops[tables.U16(a + 16) - HeroRecord.FirstTroopClass] = true;
        }
        for (int i = 0; i < Bag.Size; i++)
            save.Bag[i] = (0, Bag.Nobody);
        return save;
    }

    /// <summary>
    /// 0x0601FD78: a battle for a scenario, before the preparations: the player's units have no troops yet, the others stand
    /// with theirs around them. The turn is 0.
    /// </summary>
    public static Battle Create(GameTables tables, SaveData save, ScenarioFile scenario, Rng rng, Fixes? fixes = null)
    {
        (save.Scenario, save.Map, save.Turn) = (scenario.Number, tables.U8(tables.At(0x060709B3) + scenario.Number), 0);
        (save.PlayerMusic, save.EnemyMusic) = (scenario.PlayerMusic, scenario.EnemyMusic);
        save.ClearProgress();
        bool hasMap = scenario.MapCount > 0;
        var ground = hasMap ? scenario.Map().NewGround() : new Ground(0, 0, [], []);
        var battle = new Battle(tables, save, UnitLoader.Load(tables, save, scenario), ground, rng, fixes);
        if (hasMap)
            Placement.SetDownAll(battle);
        return battle;
    }

    /// <summary>
    /// 0x0601BEF4, on the preparation screen: puts a unit of the player's with the troops it has onto a start cell. Call it
    /// again after hiring. A unit that stood there must be taken away first (<see cref="TakeAway"/>).
    /// </summary>
    public static void Deploy(Battle battle, Unit unit, Cell cell)
    {
        TakeAway(battle, unit);
        Placement.SetDownUnit(battle, unit, cell.X, cell.Y);
        Placement.Enter(battle, unit);
        battle.Cells.Remember();
    }

    /// <summary>
    /// 0x06041800: the player puts a commander onto a start cell. Whoever holds it changes places with him, or has none if
    /// the newcomer had none. A soldier holds a cell like his commander does. False if he stands there already.
    /// </summary>
    public static bool PlaceAt(Battle battle, Unit unit, Cell cell)
    {
        var before = IsPlaced(unit) ? new Cell(unit[0].X, unit[0].Y) : (Cell?)null;
        if (before == cell)
            return false;
        TakeAway(battle, unit);
        if (battle.At(cell)?.Unit is { Side: 1 } other)
        {
            TakeAway(battle, other);
            if (before is { } free)
                Deploy(battle, other, free);
        }
        Deploy(battle, unit, cell);
        return true;
    }

    /// <summary>Before the first turn: has this commander got a cell?</summary>
    public static bool IsPlaced(Unit unit) => unit[0].X != 255;

    /// <param name="inBattle">By a teleport. On the preparation screen Langrisser I forgets the places of the troops, too.</param>
    public static void TakeAway(Battle battle, Unit unit, bool inBattle = false)
    {
        foreach (var m in unit.All)
            if (battle.Cells.IsAt(m, battle.Cells.Index(m)))
                battle.Cells.Empty(battle.Cells.Index(m));
        (unit[0].X, unit[0].Y) = (255, 255);
        if (battle.IsFirst && !inBattle)
            foreach (var m in unit.All)
                m.X = 255;
        battle.Cells.Remember();
    }

    /// <summary>
    /// The preparations are over: turn 1 begins, everybody is hidden (0x0601FD2C), and the opening script brings in who
    /// belongs to the start. Whoever it does not bring is not there. In the scenes from the questions on (99) nobody is hidden.
    /// </summary>
    public static IEnumerable<Show> Begin(ScenarioEvents events)
    {
        ClearStage(events.Battle);
        return events.Opening();
    }

    internal static void ClearStage(Battle battle)
    {
        if (battle.Save.Scenario < battle.Edition.Questions)
        {
            battle.Save.Turn = 1;
            foreach (var u in battle.Units)
            {
                u.Status |= UnitStatus.OffMap;
                foreach (var m in u.All)
                    m.Set(MemberState.Shown, false);
            }
        }
        battle.Cells.Clear();
        battle.Cells.Remember();
    }
}
