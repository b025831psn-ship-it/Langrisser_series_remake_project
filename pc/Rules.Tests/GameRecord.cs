using System.Globalization;

namespace Langrisser.Rules.Tests;

/// <summary>
/// One game of scenario 1, written down line by line in the form tools/verify/check_game.py uses for the original:
/// the state before each order, every command of the scripts, every text, walk, fight and level.
/// Lines of the player's orders begin with "&gt;".
/// </summary>
sealed class GameRecord
{
    const int Number = 1, MostTurns = 40;

    readonly Battle _battle;
    readonly ScenarioEvents _events;
    readonly TurnFlow _flow;
    readonly Func<int> _answer;

    public List<string> Lines { get; } = [];
    public TurnFlow Flow => _flow;

    GameRecord(Battle battle, Func<int> answer)
    {
        _battle = battle;
        _events = new ScenarioEvents(battle, GameData.Scenario(Number)) { CommandStarts = a => Lines.Add($"command {a:X4}") };
        _flow = new TurnFlow(battle, _events);
        _answer = answer;
    }

    static string State(Battle b) =>
        $"{Convert.ToHexString([.. b.Units.SelectMany(u => u.Bytes)])} {Convert.ToHexString(b.Save.Bytes)} {b.Rng.Value:X4}";

    void WriteState() => Lines.Add("state " + State(_battle));

    // ------------------------------------------------------------ playing

    /// <summary>A new game with a player who follows a plan drawn from the seed.</summary>
    public static GameRecord Play(int seed, Fixes fixes)
    {
        var random = new Random(seed);
        var file = GameData.Scenario(Number);
        var battle = ScenarioStart.Create(GameData.Tables, ScenarioStart.NewGame(GameData.Tables), file, new Rng(random.Next(0x10000)), fixes);
        var created = "created " + State(battle);
        int hired = random.Next(4);
        for (int i = 0; i < file.StartCells.Count; i++)
        {
            var choice = Trade.Hirable(battle, battle.Units[i]);
            for (int n = 0; n < (hired == 0 ? random.Next(7) : 6) && Trade.Hire(battle, battle.Units[i], choice[random.Next(choice.Count)]); n++) { }
            ScenarioStart.Deploy(battle, battle.Units[i], file.StartCells[i]);
        }
        // without this nobody would ever see how the scenario is won; the original gets the same units
        int gift = (seed % 4) switch { 0 => 0, 1 => 12, 2 => 25, _ => 45 };
        foreach (var u in battle.Units.Where(u => u[0].Exists && (u.Side == 1 || seed % 8 == 7 && u.Side == 3)))
            (u.At, u.Df) = (u.At + gift, u.Df + gift);
        MakeRareThingsLikely(battle, seed);
        for (int n = seed % 5; n > 0; n--)
        {
            var u = battle.Units[random.Next(Battle.UnitCount)];
            (u.At, u.Df) = (random.Next(60), random.Next(60));
        }
        var game = new GameRecord(battle, () => random.Next(2));
        game.Lines.Add(created);
        game.Lines.Add("start " + State(battle));
        var plan = new GamePlan(game, random);
        game.Show(ScenarioStart.Begin(game._events).Concat(game._flow.BeginTurn()));
        while (!game._flow.Over && battle.Save.Turn < MostTurns)
            plan.Turn();
        game.WriteState();
        game.Lines.Add($"end {(int)game._events.Outcome.Kind} {game._events.Outcome.Next}");
        return game;
    }

    /// <summary>Some events hardly ever come up by themselves: the villager, the couple of the watch and the officer must fall.</summary>
    static void MakeRareThingsLikely(Battle battle, int seed)
    {
        const int villager = 0x25, officer = 0x2F, husband = 0x7F, wife = 0x80, general = 0xD5, major = 0xDB;
        switch (seed % 7)
        {
            case 0 when seed % 4 == 3:      // the dragon knights are beaten without help
                foreach (int id in (int[])[officer, general, major])
                    (battle.Find(id)!.Df, battle.Find(id)![0].Hp) = (0, 1);
                foreach (int id in (int[])[1, 5])
                    battle.Find(id)!.At = 90;
                break;
            case 2:
                foreach (var u in battle.Units.Where(u => (u.Side & 12) != 0))
                    u.AiBits &= ~0x80;
                battle.Find(villager)!.Df = 0;
                battle.Find(villager)![0].Hp = 1;
                break;
            case 3:
                battle.Find(officer)![0].Hp = 0;
                break;
            case 6:
                battle.Find(major)![0].Hp = 1;
                battle.Find(major)!.Df = 0;
                battle.Find(husband)!.At = 60;
                if (seed % 2 == 0)
                    (battle.Find(general)!.Df, battle.Find(general)![0].Hp) = (0, 1);
                battle.Find(1)!.At = 90;
                break;
            case 4 or 5:
                var (weak, strong) = seed % 7 == 4 ? (wife, husband) : (husband, wife);
                battle.Find(weak)!.Df = battle.Find(weak)!.At = 0;
                battle.Find(strong)!.Df = 60;
                if (seed % 3 == 0)
                    battle.Find(general)![0].Hp = 0;
                break;
        }
    }

    /// <summary>The same orders as in a record of the original.</summary>
    public static GameRecord Repeat(IReadOnlyList<string> lines, Fixes fixes)
    {
        var parts = lines.First(l => l.StartsWith("start ")).Split(' ');
        var (units, save) = (Convert.FromHexString(parts[1]), new SaveData(Convert.FromHexString(parts[2])));
        var file = GameData.Scenario(Number);
        var battle = new Battle(GameData.Tables, save, [.. Enumerable.Range(0, Battle.UnitCount).Select(i => new Unit(units.AsSpan(i * Unit.Size)))],
            file.Map().NewGround(), new Rng(int.Parse(parts[3], NumberStyles.HexNumber)), fixes);
        var answers = new Queue<int>(lines.Where(l => l.StartsWith("> answer")).Select(l => int.Parse(l.Split(' ')[2])));
        var game = new GameRecord(battle, answers.Dequeue);
        game.Lines.AddRange(lines.Where(l => l.StartsWith("created ") || l.StartsWith("start ")));
        game.Show(ScenarioStart.Begin(game._events).Concat(game._flow.BeginTurn()));
        foreach (var order in lines.Where(l => l.StartsWith("> ") && !l.StartsWith("> answer")))
        {
            if (game._flow.Over)
                break;
            game.Order(order[2..].Split(' '));
        }
        game.WriteState();
        game.Lines.Add($"end {(int)game._events.Outcome.Kind} {game._events.Outcome.Next}");
        return game;
    }

    /// <summary>
    /// "end", or a figure "unit member" with what it does: "none", "rest", "move x y", "attack x y unit member",
    /// "cast spell x y".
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
                Go(m, new Cell(N(1), N(2)));
                Show(_flow.Attack(m, _battle.Units[N(3)][N(4)]));
                break;
            case "cast":
                Show(_flow.Cast(m, N(1), new Cell(N(2), N(3))));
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

    void Write(Show show)
    {
        switch (show)
        {
            case Say say:
                Lines.Add("say " + Talk(say.Speaker, say.Text, say.Voices));
                break;
            case AskYesNo ask:
                ask.Answer = _answer();
                Lines.Add($"> answer {ask.Answer}");
                Lines.Add("ask " + Talk(ask.Speaker, ask.Text, ask.Voices));
                break;
            case AskClass ask:
                Lines.Add($"class {ask.Unit.Slot} {string.Join(' ', ask.Classes)}");
                ask.Answer = 0;
                break;
            case Question q:
                Lines.Add("unexpected " + q.GetType().Name);
                q.Answer = 0;
                break;
            case PhaseBanner b:
                Lines.Add($"phase {(int)b.Phase} {b.Turn}");
                break;
            case Walk w:
                Walked(w.Member, w.From, w.Way);
                break;
            case Marched w:
                Walked(w.Member, w.From, w.Way);
                break;
            case FightScene f:
                Lines.Add($"fight {Name(f.Attacker)} {Name(f.Defender)} hp {f.Attacker.Hp} {f.Defender.Hp} rng {_battle.Rng.Value:X4}");
                break;
            case FightResultShown f:
                Lines.Add($"result hp {f.Attacker.Hp} {f.Defender.Hp} rng {_battle.Rng.Value:X4}");
                break;
            case SpellCast c:
                Lines.Add($"spell {c.Spell} {Name(c.Caster)} {c.At.X} {c.At.Y}");
                break;
            case EventSpell c:
                Lines.Add($"spell {c.Spell} {c.Caster.Slot} 0 {c.Target.X} {c.Target.Y}");
                break;
            case LevelUp up:
                Lines.Add($"level {up.Unit.Slot} {up.At} {up.Df} {up.Mp} {string.Join(',', up.Spells)}");
                break;
            case ItemGained item:
                Lines.Add($"item {item.Item}");
                break;
        }
    }
}

/// <summary>Orders for the player's side. Every unit has an aim drawn at the start, so that many games see many events.</summary>
sealed class GamePlan(GameRecord game, Random random)
{
    readonly Battle _battle = game.Flow.Battle;
    readonly Dictionary<Unit, int> _aims = [];
    /// <summary>0: hardly anybody moves, 1: only the commanders fight, 2: everybody.</summary>
    readonly int _spirit = random.Next(6) switch { 0 => 0, 1 => 1, _ => 2 };
    readonly int _restless = random.Next(3) * 10;

    static readonly Cell[] Secrets = [new(24, 5), new(18, 25)];

    public void Turn()
    {
        foreach (var m in _battle.Units.SelectMany(u => u.All.Reverse()).ToList())
            if (!game.Flow.Over && TurnFlow.CanAct(m) && !(_spirit == 0 && random.Next(5) > 0) && !(_spirit == 1 && !m.IsCommander))
                game.Do(m, () => Choose(m));
        if (!game.Flow.Over)
            game.EndTurn();
    }

    string[] Choose(Member m)
    {
        if (random.Next(40) == 0)
            return ["none"];
        if (m.IsCommander && (m.Hp < random.Next(8) || m.Unit.Mp < m.Unit.MaxMp && random.Next(4) == 0))
            return ["rest"];
        if (m.IsCommander && random.Next(2) == 0 && Spell(m) is { } cast)
            return cast;
        var cells = Movement.Range(_battle, m).Cells.ToList();
        if (random.Next(100) < _restless)
            return Move(cells[random.Next(cells.Count)]);
        var hits = cells.SelectMany(c => Combat.Targets(_battle, m, c).Select(t => (c, t))).ToList();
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

    static string[] Move(Cell c) => ["move", $"{c.X}", $"{c.Y}"];

    string[]? Spell(Member m)
    {
        var known = Spells.Known(_battle, m).Where(s => s != Spells.Teleport && Spells.CanPay(_battle, m, s)).ToList();
        if (known.Count == 0)
            return null;
        int spell = known[random.Next(known.Count)], range = Spells.Range(_battle, spell, m);
        var places = Enumerable.Range(0, _battle.Ground.Width * _battle.Ground.Height)
            .Select(i => new Cell(i % _battle.Ground.Width, i / _battle.Ground.Width))
            .Where(c => Movement.Playable(_battle, c) && c.Distance(new Cell(m.X, m.Y)) <= range && Spells.Reached(_battle, spell, m, c).Count > 0).ToList();
        if (places.Count == 0)
            return null;
        var at = places.MaxBy(c => Spells.Reached(_battle, spell, m, c).Count);
        return ["cast", $"{spell}", $"{at.X}", $"{at.Y}"];
    }

    /// <summary>A secret place, or a unit: friend, enemy or the captive.</summary>
    Cell? Goal(Member m)
    {
        if (!_aims.TryGetValue(m.Unit, out int aim))
            _aims[m.Unit] = aim = random.Next(10);
        if (aim < 2 && m.IsCommander && _battle.Save.Turn < 15)
        {
            if (new Cell(m.X, m.Y) != Secrets[aim])
                return Secrets[aim];
            _aims[m.Unit] = 9;
        }
        int[] ids = [0x02, 0x02, 0x02, 0x19, 0x2F, 0xD5, 0xDB, 0x19, 0x19, 0x19];
        if (_battle.Find(ids[aim]) is { OnMap: true } u)
            return new Cell(u[0].X, u[0].Y);
        var others = _battle.Units.Where(e => e.OnMap && (e.Side & 12) != 0).ToList();
        return others.Count == 0 ? null : others.Select(e => new Cell(e[0].X, e[0].Y)).MinBy(c => c.Distance(new Cell(m.X, m.Y)));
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
