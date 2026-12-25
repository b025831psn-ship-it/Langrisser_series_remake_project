using System.Globalization;

namespace Langrisser.Rules.Tests;

/// <summary>
/// One game of any scenario, written down line by line in the form tools/verify/check_game.py uses for the original:
/// the state before each order, every command of the scripts, every text, walk, fight and level.
/// Lines of the player's orders begin with "&gt;".
/// </summary>
sealed class GameRecord
{
    const int MostTurns = 40;
    /// <summary>In games from this seed on the player's side can hardly lose, so that the late events are seen as well.</summary>
    const int Unbeaten = 1000;
    /// <summary>From here on most enemies fall at the first blow as well, and the player hunts them without rest.</summary>
    const int Conquering = 2000;

    readonly Battle _battle;
    readonly ScenarioEvents _events;
    readonly TurnFlow _flow;
    readonly Func<int, int> _answer;
    bool _computers;

    public List<string> Lines { get; } = [];
    public TurnFlow Flow => _flow;

    GameRecord(GameFiles files, Battle battle, Func<int, int> answer)
    {
        _battle = battle;
        _events = new ScenarioEvents(battle, files.Scenario(battle.Save.Scenario)) { CommandStarts = a => Lines.Add($"command {a:X4}") };
        _flow = new TurnFlow(battle, _events);
        _answer = answer;
    }

    static string State(Battle b) =>
        $"{Convert.ToHexString([.. b.Units.SelectMany(u => u.Bytes)])} {Convert.ToHexString(b.Save.Bytes)} {b.Rng.Value:X4}";

    /// <summary>LANG_GROUND=1 writes down the map as well, here and in check_game.py: "ground" and a sum over tiles and terrain.</summary>
    static readonly bool WithGround = Environment.GetEnvironmentVariable("LANG_GROUND") != null;

    static string Odds(FightSide side) => $"{side.Hit} {side.Base} {(side.CanStrike ? 1 : 0)}";

    void WriteState()
    {
        if (WithGround)
        {
            var g = _battle.Ground;
            Lines.Add($"ground {g.Width} {g.Height} {Enumerable.Range(0, g.Width * g.Height).Aggregate(0L, (sum, i) => (sum * 31 + g.Tile[i] * 256 + g.Terrain[i]) % 1000003)}");
            var t = _battle.Cells;
            t.Follow();
            Lines.Add($"cells {string.Join(' ', Enumerable.Range(0, g.Width * g.Height).Where(i => t.Owner[i] != 255 || t.Side[i] != 0).Select(i => $"{i % g.Width},{i / g.Width}:{t.Owner[i]}.{t.Slot[i]}.{t.Side[i]}"))}");
        }
        Lines.Add("state " + State(_battle));
    }

    /// <summary>The marks of the command range and of the last way, which the computer looks at.</summary>
    void WriteMarks(Unit u)
    {
        if (!WithMarks)
            return;
        var g = _battle.Ground;
        var all = Enumerable.Range(0, g.Width * g.Height).Select(i => new Cell(i % g.Width, i / g.Width)).ToList();
        Lines.Add($"marks {Array.IndexOf(_battle.Units, u)} cursor {_battle.Cursor.At.X},{_battle.Cursor.At.Y} view {_battle.Cursor.View.X},{_battle.Cursor.View.Y}");
        _battle.Cells.Follow();
        Lines.Add($"sides {string.Join(' ', all.Where(c => _battle.Cells.Side[_battle.Cells.Index(c.X, c.Y)] != 0 || _battle.Cells.Owner[_battle.Cells.Index(c.X, c.Y)] != 255).Select(c => $"{c.X},{c.Y}:{_battle.Cells.Owner[_battle.Cells.Index(c.X, c.Y)]}.{_battle.Cells.Slot[_battle.Cells.Index(c.X, c.Y)]}.{_battle.Cells.Side[_battle.Cells.Index(c.X, c.Y)]}"))}".TrimEnd());
        Lines.Add($"range {string.Join(' ', all.Where(_battle.Cursor.Range.Contains).Select(c => $"{c.X},{c.Y}"))}".TrimEnd());
        Lines.Add($"ways {string.Join(' ', all.Where(_battle.Cells.WayMarks.Contains).Select(c => $"{c.X},{c.Y}"))}".TrimEnd());
    }
    static readonly bool WithMarks = Environment.GetEnvironmentVariable("LANG_MARKS") != null;

    // ------------------------------------------------------------ playing

    /// <summary>A game of one scenario with a player who follows a plan drawn from the seed.</summary>
    public static GameRecord Play(int scenario, int seed, Fixes fixes, int attempt = 0, GameFiles? files = null)
    {
        const int mostAttempts = 6;
        files ??= GameData.Second;
        var tables = files.Tables;
        var random = new Random(scenario * 100003 + seed + attempt * 7919);
        var file = files.Scenario(scenario);
        var save = ScenarioStart.NewGame(tables);
        if (scenario > 1)
            LivedThrough(tables, save, scenario, random);
        save.Scenario = scenario;
        int rng = random.Next(0x10000);
        var before = $"before {Convert.ToHexString(save.Bytes)} {rng:X4}";
        var battle = ScenarioStart.Create(tables, save, file, new Rng(rng), fixes);
        var created = "created " + State(battle);
        int hired = random.Next(4);
        Cell[] cells = [.. file.StartCells];
        if (!file.CellsAreFixed)
            random.Shuffle(cells);
        for (int i = 0; i < cells.Length; i++)
        {
            var choice = Trade.Hirable(battle, battle.Units[i]);
            for (int n = 0; choice.Count > 0 && n < (hired == 0 ? random.Next(7) : 6) && Trade.Hire(battle, battle.Units[i], choice[random.Next(choice.Count)]); n++) { }
            ScenarioStart.Deploy(battle, battle.Units[i], cells[i]);
        }
        // without this nobody would ever see how the scenario is won; the original gets the same units
        int gift = seed is >= Unbeaten and < FirstWish ? 99 : (seed % 4) switch { 0 => 0, 1 => 12, 2 => 25, _ => 45 };
        foreach (var u in battle.Units.Where(u => u[0].Exists && (u.Side == 1 || seed % 8 == 7 && u.Side == 3)))
            (u.At, u.Df) = (Math.Min(99, u.At + gift), Math.Min(99, u.Df + gift));
        MakeRareThingsLikely(battle, seed, random);
        if (seed >= Champions)
            MakeChampions(battle, seed);
        var wish = seed is >= FirstWish and < Champions && file.Events.Conditions is { Count: > 0 } all ? all[(seed - FirstWish) % all.Count] : null;
        if (wish != null && attempt < mostAttempts)
            WishFor(battle, wish, random);
        if (seed is >= Unbeaten and < FirstWish)
            foreach (var u in battle.Units)
                if (u.Side == 1)
                    (u.At, u.Df, u.Resistance) = (99, 99, 100);
                else
                    (u.At, u.Df) = (0, seed % 2 == 0 ? 0 : u.Df);
        bool hunts = seed is >= Conquering and < FirstWish;
        if (hunts)
            foreach (var u in battle.Units.Where(u => (u.Side & 12) != 0 && random.Next(5) > 0))
                foreach (var m in u.All.Where(m => m.Exists))
                    (u.Df, m.Hp) = (0, Math.Min(m.Hp, 1));
        var game = new GameRecord(files, battle, random.Next);
        game.Lines.AddRange([before, created, "start " + State(battle)]);
        var plan = new GamePlan(game, random, hunts, wish, careful: seed >= Champions, explorer: seed >= Champions && seed % 8 is (1 or 5 or 6));
        game.Show(ScenarioStart.Begin(game._events).Concat(game._flow.BeginTurn()));
        // a story that walks people to cells taken by the wish would set two on one cell, which no real game does
        if (wish != null && attempt < mostAttempts
            && battle.Units.Where(u => u.OnMap).SelectMany(u => u.All).Where(m => m.Alive).GroupBy(m => (m.X, m.Y)).Any(g => g.Count() > 1))
            return Play(scenario, seed, fixes, attempt + 1, files);
        while (!game._flow.Over && battle.Save.Turn < MostTurns)
            plan.Turn();
        game.WriteEnd();
        return game;
    }

    void WriteEnd()
    {
        WriteState();
        Lines.Add($"end {(int)_events.Outcome.Kind} {_events.Outcome.Next}");
    }

    /// <summary>What a player may bring from the scenarios before: classes, values, spells, things, money and what was decided.</summary>
    static void LivedThrough(GameTables t, SaveData save, int scenario, Random random)
    {
        const int classRows = 0x0607527C, noClass = 0xFF, lastItem = 35, storyFlags = 80;
        int chapter = Math.Clamp(t.Chapter(scenario), 1, t.Edition.LastChapter);
        save.Money = random.Next(200, 3000);
        int decided = random.Next(3) * 30;
        var story = save.Story;
        for (int f = 0; f < storyFlags; f++)
            story[f] = random.Next(100) < decided;
        for (int i = 0, things = random.Next(4) switch { 0 => 0, 1 => Bag.Size, _ => random.Next(chapter + 3) }; i < things; i++)
            save.Bag[i] = (random.Next(1, lastItem + 1), Bag.Nobody);
        for (int id = 1; id <= t.Edition.HeroCount; id++)
        {
            var h = save.Hero(id);
            for (int step = random.Next(chapter / 4 + 2); step > 0; step--)
            {
                int row = t.Pointer(t.At(classRows) + 4 * id);
                while (row != 0 && t.U8(row) != noClass && t.U8(row) != (h.Class & 0xFF))
                    row += 3;
                if (row == 0 || t.U8(row) == noClass)
                    break;
                h.Class = t.U8(row + 2) == noClass ? t.U8(row + 1) : t.U8(row + 1 + random.Next(2));
                h.HireLimit = Math.Clamp(h.HireLimit + (sbyte)t.Class(h.Class, 12), 3, 6);
                var troops = h.Troops;
                for (int column = 18; column < 24; column += 2)
                    if ((t.Class(h.Class, column) << 8 | t.Class(h.Class, column + 1)) is > 0 and var troop)
                        troops[troop - HeroRecord.FirstTroopClass] = true;
                for (int column = 24; column < 28; column++)
                    if (t.Class(h.Class, column) is var spell && spell != noClass)
                        h.Spells |= 1u << spell;
            }
            h.Level = random.Next(1, Growth.MaxLevel);
            h.At = Math.Min(99, h.At + random.Next(chapter + 1));
            h.Df = Math.Min(99, h.Df + random.Next(chapter + 1));
            h.MaxMp = Math.Min(99, h.MaxMp + random.Next(2 * chapter + 1));
            if (random.Next(5) == 0)
                h.Spells |= 1u << random.Next(32);
        }
    }

    /// <summary>Many events hardly ever come up by themselves: some are far weaker or stronger than they should be.</summary>
    static void MakeRareThingsLikely(Battle battle, int seed, Random random)
    {
        int weak = (seed % 5) switch { 0 => 0, 1 => 10, 2 => 25, 3 => 50, _ => 15 };
        foreach (var u in battle.Units.Where(u => u[0].Exists || !u.OnMap))
        {
            if (u.Side != 1 && random.Next(100) < weak)
                (u.Df, u[0].Hp) = (0, random.Next(1, 3));
            else if (random.Next(100) < 8)
                (u.At, u.Df) = (random.Next(60), random.Next(60));
            if (u.Side != 1 && random.Next(100) < weak / 3)
                u.AiBits &= ~0x80;
        }
    }

    /// <summary>From this seed on the player's side nearly always wins, so that the ends of the stories are seen.</summary>
    const int Champions = 10000;

    static void MakeChampions(Battle battle, int seed)
    {
        foreach (var u in battle.Units.Where(u => u[0].Exists))
            if ((u.Side & 3) != 0)
            {
                (u.At, u.Df) = (99, 99);
                if (u.Side == 1)
                    u.Bytes[85] = (byte)(u.Bytes[85] + 2 * (seed % 5));       // walks farther
            }
            else if (seed % 8 == 5)
                foreach (var m in u.All.Where(m => m.Exists))
                    (u.At, u.Df, m.Hp) = (0, 0, 1);
            else if (seed % 8 >= 4)
                (u.At, u.Df, u.Order) = (0, 0, seed % 8 == 7 ? 2 : u.Order);       // his troops only defend
            else if (seed % 3 != 0)
                (u.At, u.Df) = (u.At / 2, u.Df / (1 + seed % 3));
    }

    /// <summary>From this seed on every game is set up for one of the scenario's conditions: 3000 the first, 3001 the second...</summary>
    const int FirstWish = 3000;

    /// <summary>Puts those together whom an event is about, and lets the player last long enough to see it.</summary>
    static void WishFor(Battle battle, EventCondition wish, Random random)
    {
        const int anybody = 255, noAttack = 0x10, charge = 1;
        foreach (var u in battle.Units.Where(u => u[0].Exists && u.Side == 1))
            (u.At, u.Df) = (Math.Max(u.At, 60), Math.Max(u.Df, 60));
        var v = wish.Values;
        var players = battle.Units.Where(u => u.OnMap && u.Side == 1).ToList();
        if (players.Count == 0)
            return;
        Unit Player() => players[random.Next(players.Count)];
        Unit? Who(int id) => id == anybody ? Player() : battle.Find(id) is { OnMap: true } u ? u : null;
        void Meet(Unit? a, Unit? b)
        {
            if (a == null || b == null || a == b)
                return;
            var (goes, stays) = b.Side == 1 && random.Next(4) > 0 ? (a, b) : (b, a);
            SetNear(battle, goes, Combat.Of(stays[0]), random);
            foreach (var u in new[] { a, b }.Where(u => u.Side != 1))
            {
                (u.Df, u[0].Hp) = (Math.Max(u.Df, 40), 10);
                if (random.Next(2) == 0)
                    (u.AiBits, u.Order) = (u.AiBits & ~noAttack, charge);
            }
        }
        switch (wish.Table)
        {
            case ConditionTable.BeforeFight:
                Meet(Who(v[1]), Who(v[3]));
                break;
            case ConditionTable.AfterFight when v[1] == anybody:
                Meet(Who(v[2]), Who(v[4]));
                break;
            case ConditionTable.AfterFight:
                foreach (var u in v.Skip(2).Where(id => id != 0).Select(id => battle.Find(id)).OfType<Unit>())
                {
                    (u.Df, u[0].Hp) = (0, 1);
                    if (u.OnMap)
                        SetNear(battle, u, Combat.Of(u.Side == 1 && battle.Units.FirstOrDefault(e => e.OnMap && (e.Side & 12) != 0) is { } enemy ? enemy[0] : Player()[0]), random);
                }
                break;
            case ConditionTable.Place when v[2] != 0:
                Meet(Who(v[1]), Who(v[2]));
                break;
            case ConditionTable.Place:
                var goes = v[1] is 0xF0 or 0xF1 ? Player() : v[1] >= 0xF2 ? battle.Units.FirstOrDefault(e => e.OnMap && (e.Side & 12) != 0) : Who(v[1]);
                if (goes != null)
                    SetNear(battle, goes, new Cell((v[4] + v[6]) / 2, (v[5] + v[7]) / 2), random);
                break;
        }
    }

    /// <summary>A commander, and sometimes his troops, on free ground beside a cell.</summary>
    static void SetNear(Battle battle, Unit u, Cell to, Random random)
    {
        bool all = random.Next(2) == 0;
        foreach (var m in u.All.Where(m => m.Alive && (all || m.IsCommander)))
        {
            var taken = battle.Units.Where(x => x.OnMap).SelectMany(x => x.All).Where(x => x.Alive && x != m).Select(Combat.Of).ToHashSet();
            int type = battle.TroopType(m);
            var free = Enumerable.Range(0, battle.Ground.Width * battle.Ground.Height).Select(i => new Cell(i % battle.Ground.Width, i / battle.Ground.Width))
                .Where(c => c != to && Movement.Playable(battle, c) && !taken.Contains(c) && battle.Tables.MoveCost(type, battle.Ground.TerrainAt(c)) > 0)
                .OrderBy(c => c.Distance(to)).FirstOrDefault();
            if (free != default)
                TurnFlow.Put(m, free);
        }
    }

    /// <summary>The same orders as in a record of the original.</summary>
    public static GameRecord Repeat(IReadOnlyList<string> lines, Fixes fixes, GameFiles? files = null)
    {
        files ??= GameData.Second;
        var parts = lines.First(l => l.StartsWith("start ")).Split(' ');
        var (units, save) = (Convert.FromHexString(parts[1]), new SaveData(Convert.FromHexString(parts[2])));
        var file = files.Scenario(save.Scenario);
        var battle = new Battle(files.Tables, save, [.. Enumerable.Range(0, Battle.UnitCount).Select(i => new Unit(units.AsSpan(i * Unit.Size)))],
            file.Map().NewGround(), new Rng(int.Parse(parts[3], NumberStyles.HexNumber)), fixes);
        var answers = new Queue<int>(lines.Where(l => l.StartsWith("> answer")).Select(l => int.Parse(l.Split(' ')[2])));
        var game = new GameRecord(files, battle, _ => answers.Dequeue());
        game.Lines.AddRange(lines.Where(l => l.StartsWith("before ") || l.StartsWith("created ") || l.StartsWith("start ")));
        game.Show(ScenarioStart.Begin(game._events).Concat(game._flow.BeginTurn()));
        foreach (var order in lines.Where(l => l.StartsWith("> ") && !l.StartsWith("> answer")))
        {
            if (game._flow.Over)
                break;
            game.Order(order[2..].Split(' '));
        }
        game.WriteEnd();
        return game;
    }

    /// <summary>
    /// "end", or a figure "unit member" with what it does: "none", "rest", "move x y", "attack x y unit member",
    /// "cast spell x y", "send unit x y", "summon monster".
    /// </summary>
    void Order(string[] words)
    {
        if (words[0] == "end")
        {
            EndTurn();
            return;
        }
        var m = _battle.Units[int.Parse(words[0])][int.Parse(words[1])];
        Do(m, () => words[2..]);
    }

    public void EndTurn()
    {
        WriteState();
        Lines.Add("> end");
        _computers = true;
        Show(_flow.EndTurn());
    }

    /// <summary>`choose` is asked after the events of choosing the figure.</summary>
    public void Do(Member m, Func<string[]> choose)
    {
        WriteState();
        int place = Lines.Count;
        string who = $"> {m.Unit.Slot} {m.Index}";
        Show(_flow.Select(m));
        string[] order = _flow.Over || !TurnFlow.CanAct(m) ? ["none"] : choose();
        Lines.Insert(place, $"{who} {string.Join(' ', order)}");
        int N(int k) => int.Parse(order[k]);
        switch (order[0])
        {
            case "move":
                Go(m, new Cell(N(1), N(2)));
                Show(_flow.Stay(m));
                break;
            case "attack":
                _flow.BeginMove();
                Go(m, new Cell(N(1), N(2)));
                Show(_flow.Attack(m, _battle.Units[N(3)][N(4)]));
                break;
            case "cast":
                Show(_flow.Cast(m, N(1), new Cell(N(2), N(3))));
                break;
            case "send":
                Show(_flow.Send(m, _battle.Units[N(1)], new Cell(N(2), N(3))));
                break;
            case "summon":
                Show(_flow.Summon(m.Unit, N(1)));
                break;
            case "rest":
                Show(_flow.Rest(m.Unit));
                break;
        }
    }

    void Go(Member m, Cell to)
    {
        var from = new Cell(m.X, m.Y);
        Walked(m, from, Movement.Path(_battle, m, to));
        TurnFlow.Put(m, to);
    }

    // ------------------------------------------------------------ writing down

    void Walked(Member m, Cell from, IReadOnlyList<Cell> way)
    {
        if (way.Count > 0)
            Lines.Add($"walk {m.Unit.Slot} {m.Index} {string.Join(' ', way.Prepend(from).Select(c => $"{c.X},{c.Y}"))}");
    }

    void Show(IEnumerable<Show> shows)
    {
        foreach (var show in shows)
            Write(show);
    }

    static string Name(Member m) => $"{m.Unit.Slot} {m.Index}";

    static string Talk(Speaker s, int text, IReadOnlyList<int> voices) =>
        $"{s.Id} face {s.Face} colour {(int)s.Colour} text {text} voices {string.Join(',', voices)}";

    void Reply(Question ask, int answers)
    {
        ask.Answer = _answer(answers);
        Lines.Add($"> answer {ask.Answer}");
    }

    void Write(Show show)
    {
        switch (show)
        {
            case Say say:
                Lines.Add("say " + Talk(say.Speaker, say.Text, say.Voices));
                break;
            case AskYesNo ask:
                Reply(ask, 2);
                Lines.Add("ask " + Talk(ask.Speaker, ask.Text, ask.Voices));
                break;
            case AskClass ask:
                Reply(ask, ask.Classes.Count);
                Lines.Add($"class {ask.Unit.Slot} {string.Join(' ', ask.Classes)}");
                break;
            case AskOfThree ask:
                Reply(ask, 3);
                Lines.Add("choice");
                break;
            case AskDiscard ask:
                Reply(ask, ask.Rows.Count);
                Lines.Add($"discard {ask.Item} {string.Join(' ', ask.Rows)}");
                break;
            case Question q:
                Lines.Add("unexpected " + q.GetType().Name);
                q.Answer = 0;
                break;
            case PhaseBanner b:
                _computers &= b.Phase != Phase.Player;
                Lines.Add($"phase {(int)b.Phase} {b.Turn}");
                break;
            case Walk w:
                Walked(w.Member, w.From, w.Way);
                break;
            case LookAt l when _computers && l.Unit.Side != 1:      // a unit of the computer begins; not a charmed hero as the player's turn starts
                WriteMarks(l.Unit);
                break;
            case Marched w:
                Walked(w.Member, w.From, w.Way);
                break;
            case FightScene f:
                Lines.Add($"fight {Name(f.Attacker)} {Name(f.Defender)} hp {f.Attacker.Hp} {f.Defender.Hp} rng {_battle.Rng.Value:X4}");
                if (WithGround)
                    Lines.Add($"odds {Odds(f.Fight.Attacker.Side)} {Odds(f.Fight.Defender.Side)}");
                break;
            case FightResultShown f:
                Lines.Add($"result hp {f.Attacker.Hp} {f.Defender.Hp} rng {_battle.Rng.Value:X4}");
                break;
            case EventFight f:
                Lines.Add($"fight {Name(f.Attacker)} {Name(f.Defender)} hp {f.Attacker.Hp} {f.Defender.Hp} rng {_battle.Rng.Value:X4}");
                var fight = Combat.Begin(_battle, f.Attacker, f.Defender, animation: true);
                if (WithGround)
                    Lines.Add($"odds {Odds(fight.Attacker.Side)} {Odds(fight.Defender.Side)}");
                var result = fight.Play();
                f.HpAfter = (Math.Max(0, f.Attacker.Hp - result.AttackerLost), Math.Max(0, f.Defender.Hp - result.DefenderLost));
                Lines.Add($"result hp {f.HpAfter.Attacker} {f.HpAfter.Defender} rng {_battle.Rng.Value:X4}");
                break;
            case SpellCast c:
                Lines.Add($"spell {c.Spell} {Name(c.Caster)} {c.At.X} {c.At.Y}");
                break;
            case Summoned c:
                Lines.Add($"spell {_battle.Edition.SpellCount} {c.Monster.Unit.Slot} 0 {c.Monster.X} {c.Monster.Y}");
                break;
            case EventSpell c:
                Lines.Add($"spell {c.Spell} {c.Caster.Slot} 0 {c.Target.X} {c.Target.Y}");
                break;
            case LevelUp up:
                // original bug 25: with the Orb the message names one MP more than the step instead of twice as many
                int shown = up.Unit.Item1 == UnitLoader.Orb ? up.Mp / 2 + 1 : up.Mp;
                Lines.Add($"level {up.Unit.Slot} {up.At} {up.Df} {shown} {string.Join(',', up.Spells)}");
                break;
            case ItemEquipped item:
                Lines.Add($"holy rod face {item.Unit.Face * 256 + item.Unit.SmallFace}");
                break;
            case ItemGained item:
                Lines.Add($"item {item.Item}");
                break;
        }
    }
}

/// <summary>Orders for the player's side. Every unit has an aim drawn at the start, so that many games see many events.</summary>
/// <param name="wish">what the player tries to bring about</param>
sealed class GamePlan(GameRecord game, Random random, bool hunts, EventCondition? wish, bool careful, bool explorer)
{
    readonly Battle _battle = game.Flow.Battle;
    readonly Dictionary<Unit, Cell?> _places = [];
    readonly Dictionary<Unit, int> _aims = [];
    /// <summary>0: hardly anybody moves, 1: only the commanders fight, 2: everybody.</summary>
    readonly int _spirit = hunts || wish != null ? 2 : random.Next(6) switch { 0 => 0, 1 => 1, _ => 2 };
    readonly int _restless = hunts || wish != null ? 0 : random.Next(3) * 10;

    /// <summary>The areas in which something happens when somebody steps into them.</summary>
    readonly IReadOnlyList<EventCondition> _areas = [.. game.Flow.Events.Scenario.Events.Conditions.Where(c => c.Table == ConditionTable.Place)];

    public void Turn()
    {
        foreach (var m in _battle.Units.SelectMany(u => u.All.Reverse()).ToList())
            // a teleport may set a soldier down on the border of the map, where the cursor cannot reach him
            if (!game.Flow.Over && Movement.Playable(_battle, new Cell(m.X, m.Y)) && TurnFlow.CanAct(m) && UnderCursor(m) && !(_spirit == 0 && random.Next(5) > 0) && !(_spirit == 1 && !m.IsCommander))
                game.Do(m, () => Choose(m));
        if (!game.Flow.Over)
            game.EndTurn();
    }

    /// <summary>Where two share a cell, the player can only point at the one in the original's table.</summary>
    bool UnderCursor(Member m)
    {
        _battle.Cells.Follow();
        return _battle.Cells.Found(Combat.Of(m)) == m;
    }

    string[] Choose(Member m)
    {
        if (random.Next(40) == 0)
            return ["none"];
        if (careful && m.IsCommander && m.Hp < 9)
            return ["rest"];
        if (Wished(m) is { } wished)
            return wished;
        if (!hunts && m.IsCommander && (m.Hp < random.Next(8) || m.Unit.Mp < m.Unit.MaxMp && random.Next(4) == 0))
            return ["rest"];
        if (m.IsCommander && random.Next(3) == 0 && Summon(m) is { } summon)
            return summon;
        if ((m.IsCommander || m.Index == Unit.Monster) && random.Next(2) == 0 && Spell(m) is { } cast)
            return cast;
        var cells = Movement.Range(_battle, m).Cells.ToList();
        if (random.Next(100) < _restless)
            return Move(cells[random.Next(cells.Count)]);
        var hits = cells.SelectMany(c => Combat.Targets(_battle, m, c).Where(UnderCursor).Select(t => (c, t))).ToList();
        var goal = Goal(m);
        var aimed = hits.Where(h => goal is { } g && h.t.IsCommander && new Cell(h.t.X, h.t.Y) == g).ToList();
        if (hits.Count > 0 && (aimed.Count > 0 || random.Next(4) > 0))
        {
            var (c, t) = aimed.Count > 0 ? aimed[random.Next(aimed.Count)] : random.Next(3) == 0 ? hits[random.Next(hits.Count)]
                : hits.MaxBy(x => Combat.Forecast(_battle, m, x.c, x.t) is var (a, d) ? a.Expected - d.Expected : 0);
            return ["attack", $"{c.X}", $"{c.Y}", $"{t.Unit.Slot}", $"{t.Index}"];
        }
        if (goal is not { } to)
            return Move(new Cell(m.X, m.Y));
        var far = Distances(m, to);
        return Move(cells.MinBy(c => far.GetValueOrDefault(c, 9999) * 100 + c.Distance(to)));
    }

    /// <summary>The order that brings about the event this game is for, if the figure can do something about it.</summary>
    string[]? Wished(Member m)
    {
        const int anybody = 255;
        if (wish == null || random.Next(8) == 0)
            return null;
        var v = wish.Values;
        bool Is(int id, Unit u) => id == anybody || u.Id == id;
        var cells = Movement.Range(_battle, m).Cells.ToList();
        string[]? Strike(Func<Unit, bool> whom)
        {
            var hits = cells.SelectMany(c => Combat.Targets(_battle, m, c).Where(t => whom(t.Unit) && UnderCursor(t)).Select(t => (c, t))).ToList();
            if (hits.Count > 0)
            {
                var (c, t) = hits.MaxBy(h => h.t.IsCommander ? 1 : 0);
                return ["attack", $"{c.X}", $"{c.Y}", $"{t.Unit.Slot}", $"{t.Index}"];
            }
            return _battle.Units.FirstOrDefault(u => u.OnMap && u != m.Unit && whom(u)) is { } far ? To(Combat.Of(far[0])) : null;
        }
        string[] To(Cell goal)
        {
            var far = Distances(m, goal);
            return Move(cells.MinBy(c => far.GetValueOrDefault(c, 9999) * 100 + c.Distance(goal)));
        }
        return wish.Table switch
        {
            ConditionTable.BeforeFight when Is(v[1], m.Unit) => Strike(u => v[3] != anybody && Is(v[3], u)),
            ConditionTable.AfterFight when v[1] == anybody && Is(v[2], m.Unit) => Strike(u => v[4] != anybody && Is(v[4], u)),
            ConditionTable.AfterFight when v[1] != anybody => Strike(u => v.AsSpan(2).Contains((byte)u.Id) && (u.Side & 12) != 0),
            ConditionTable.Place when v[2] != 0 && Is(v[1], m.Unit) && _battle.Find(v[2]) is { OnMap: true } other => To(Combat.Of(other[0])),
            ConditionTable.Place when v[2] == 0 && m.IsCommander && (v[1] is 0xF0 or 0xF1 || Is(v[1], m.Unit)) => To(new Cell((v[4] + v[6]) / 2, (v[5] + v[7]) / 2)),
            _ => null,
        };
    }

    string[]? Summon(Member m)
    {
        var able = Summoning.HasRoom(_battle) ? Summoning.Choices(_battle, m.Unit).Where(n => Summoning.CanCall(_battle, m.Unit, n)).ToList() : [];
        return able.Count == 0 ? null : ["summon", $"{able[random.Next(able.Count)]}"];
    }

    string[]? Send(Member m)
    {
        int range = Spells.Range(_battle, Spells.Teleport, m);
        var ours = _battle.Units.Where(u => u.OnMap && u.Side == 1 && UnderCursor(u[0]) && Combat.Of(u[0]).Distance(Combat.Of(m)) <= range).ToList();
        if (ours.Count == 0)
            return null;
        var sent = ours[random.Next(ours.Count)];
        var cells = Spells.TeleportCells(_battle, m, sent).ToList();
        if (cells.Count == 0)
            return null;
        var to = cells[random.Next(cells.Count)];
        return ["send", $"{sent.Slot}", $"{to.X}", $"{to.Y}"];
    }

    static string[] Move(Cell c) => ["move", $"{c.X}", $"{c.Y}"];

    string[]? Spell(Member m)
    {
        var known = Spells.Known(_battle, m).Where(s => Spells.CanPay(_battle, m, s)).ToList();
        if (known.Count == 0)
            return null;
        int spell = known[random.Next(known.Count)], range = Spells.Range(_battle, spell, m);
        if (spell == Spells.Teleport)
            return Send(m);
        var places = Enumerable.Range(0, _battle.Ground.Width * _battle.Ground.Height)
            .Select(i => new Cell(i % _battle.Ground.Width, i / _battle.Ground.Width))
            .Where(c => Movement.Playable(_battle, c) && c.Distance(new Cell(m.X, m.Y)) <= range && Spells.Reached(_battle, spell, m, c).Count > 0).ToList();
        if (places.Count == 0)
            return null;
        var at = places.MaxBy(c => Spells.Reached(_battle, spell, m, c).Count);
        return ["cast", $"{spell}", $"{at.X}", $"{at.Y}"];
    }

    /// <summary>An area of an event, or a unit: friend or enemy, but mostly the next enemy.</summary>
    Cell? Goal(Member m)
    {
        if (!_aims.TryGetValue(m.Unit, out int aim))
        {
            _aims[m.Unit] = aim = random.Next(60);
            _places[m.Unit] = aim < 20 ? SomeArea(m) : null;
        }
        if (_places[m.Unit] is { } place)
        {
            if (new Cell(m.X, m.Y) != place)
                return place;
            _places[m.Unit] = random.Next(2) == 0 ? SomeArea(m) : null;
        }
        if (aim is >= 20 and < 40 && _battle.Units[aim - 20] is { OnMap: true, Side: not 1 } u && Inside(u))
            return new Cell(u[0].X, u[0].Y);
        var others = _battle.Units.Where(e => e.OnMap && (e.Side & 12) != 0 && Inside(e)).ToList();
        return others.Count == 0 ? null : others.Select(e => new Cell(e[0].X, e[0].Y)).MinBy(c => c.Distance(new Cell(m.X, m.Y)));
    }

    /// <summary>In the leftovers from 93 on some units stand nowhere.</summary>
    bool Inside(Unit u) => _battle.Ground.Inside(new Cell(u[0].X, u[0].Y));

    Cell? SomeArea(Member m)
    {
        if (_areas.Count == 0)
            return null;
        var single = _areas.Where(a => a.Values[4] == a.Values[6] && a.Values[5] == a.Values[7]).ToList();     // something is hidden
        var from = explorer && m.IsCommander && single.Count > 0 ? single : _areas;
        var v = from[random.Next(from.Count)].Values;           // flag, who, partner, distance, x1, y1, x2, y2
        if (v[6] < v[4] || v[7] < v[5])
            return null;
        var c = new Cell(random.Next(v[4], v[6] + 1), random.Next(v[5], v[7] + 1));
        return Movement.Playable(_battle, c) && _battle.Tables.MoveCost(_battle.TroopType(m), _battle.Ground.TerrainAt(c)) > 0 ? c : null;
    }

    /// <summary>Movement points from every cell to the goal, over ground the figure can walk.</summary>
    Dictionary<Cell, int> Distances(Member m, Cell goal)
    {
        int type = _battle.TroopType(m);
        var far = new Dictionary<Cell, int> { [goal] = 0 };
        var queue = new PriorityQueue<Cell, int>([(goal, 0)]);
        while (queue.TryDequeue(out var c, out int here))
        {
            if (here > far[c])
                continue;
            int cost = _battle.Tables.MoveCost(type, _battle.Ground.TerrainAt(c));
            foreach (var n in Movement.Around(c))
                if (Movement.Playable(_battle, n) && _battle.Tables.MoveCost(type, _battle.Ground.TerrainAt(n)) > 0
                    && here + Math.Max(cost, 1) < far.GetValueOrDefault(n, int.MaxValue))
                    queue.Enqueue(n, far[n] = here + Math.Max(cost, 1));
        }
        return far;
    }
}
