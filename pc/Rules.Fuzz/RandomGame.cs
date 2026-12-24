using System.Diagnostics;

namespace Langrisser.Rules.Fuzz;

sealed record World(GameTables Tables, ScenarioFile Scenario, ScenarioFile Questions);

/// <summary>Something that should not be: what kind of thing, and the details.</summary>
sealed record Problem(string Kind, string Text);

/// <summary>One game from the goddess's questions to the end of scenario 1, all decisions by chance.</summary>
sealed class RandomGame(World world, int seed, bool wild = false)
{
    const int MostTurns = 80, MostShows = 20000, MostFightSteps = 20000;

    readonly Random _dice = new(seed);
    readonly Fixes _fixes = Fixes.Decided;

    public Action<string>? Log { get; init; }
    public List<Problem> Problems { get; } = [];
    public HashSet<string> Fired { get; } = [];
    public string End { get; private set; } = "?";
    /// <summary>Who is on the map at the end.</summary>
    public string Standing => string.Join(" ", _flow.Battle.Units.Where(u => u.OnMap).Select(u => $"{Name(u[0])}+{u.All.Skip(1).Count(m => m.Alive)}"));
    public int Steps { get; private set; }

    TurnFlow _flow = null!;
    string _doing = "";
    /// <summary>How bent on fighting the player is, how often he does odd things, how strong his heroes are.</summary>
    int _brave, _odd;
    /// <summary>A place all commanders walk to in some games; the scenario has something hidden at two of them.</summary>
    Cell? _wish;
    static readonly Cell[] _wishes = [new(24, 5), new(18, 25), new(12, 42), new(4, 18)];

    public static string NameOf(EventCondition c) => $"{c.Table} {string.Join(" ", c.Values.Select(v => v.ToString("X2")))}";

    void Report(string kind, string text)
    {
        if (Problems.Count < 50)
            Problems.Add(new(kind, $"turn {_flow?.Battle.Save.Turn}, {_doing}: {text}"));
        Log?.Invoke($"PROBLEM {kind}: {text}");
    }

    public void Play()
    {
        try
        {
            (_brave, _odd) = (_dice.Next(101), _dice.Next(30));
            var battle = Prepare(Begin(), out var start);
            var events = new ScenarioEvents(battle, world.Scenario);
            _flow = new TurnFlow(battle, events);
            if (_dice.Next(4) * 30 is > 0 and var strong)       // so that some games last long and are won
                foreach (var u in battle.Units.Where(u => u.Side == 1))
                    (u.At, u.Df) = (strong, strong);
            _wish = _dice.Next(5) == 0 ? _wishes[_dice.Next(_wishes.Length)] : null;
            if (wild)                               // more than scenario 1 offers: every spell and monster, and any things
                foreach (var u in battle.Units.Where(u => u.Side == 1))
                {
                    (u.Spells, u.Mp, u.MaxMp, u.Level) = (uint.MaxValue, 99, 99, _dice.Next(1, 10));
                    battle.Save.Hero(u.Id).MaxMp = 99;
                }
            Do("opening", _flow, ScenarioStart.Begin(events), _dice);
            Do("first turn", _flow, _flow.BeginTurn(), _dice);
            while (!_flow.Over && battle.Save.Turn < MostTurns)
            {
                if (_dice.Next(40) == 0)
                    Reload(start);
                Step(_flow, _dice);
                Steps++;
                battle = _flow.Battle;
                if (!_flow.Over)
                    Check(battle);
            }
            foreach (var c in _flow.Events.State.Fired)
                Fired.Add(NameOf(c));
            End = _flow.Events.Outcome.Kind switch { EndKind.Cleared => "won", EndKind.Lost => "lost", _ => "goes on for ever" } + $" by turn {(_flow.Battle.Save.Turn - 1) / 5 * 5 + 5}";
            if (_flow.Events.Outcome.Kind == EndKind.Cleared)
                Finish();
        }
        catch (Exception e)
        {
            End = "exception";
            var at = (e.StackTrace ?? "").Split('\n').Where(l => l.Contains("Langrisser")).Take(4).Select(l => l.Trim().Split(" in ")[0]);
            Report($"{e.GetType().Name} {at.FirstOrDefault()}", $"{e.Message} | {string.Join(" < ", at)}");
        }
    }

    // ------------------------------------------------------------ before the battle

    SaveData Begin()
    {
        var save = ScenarioStart.NewGame(world.Tables);
        var questions = ScenarioStart.Create(world.Tables, save, world.Questions, new Rng(0));
        ScenarioStart.Begin(new ScenarioEvents(questions, world.Questions)).Run(s => Answer(s, _dice, questions));
        (save.Scenario, save.Map) = (1, 1);
        return save;
    }

    Battle Prepare(SaveData save, out SaveData start)
    {
        start = new SaveData(save.Bytes);
        var battle = ScenarioStart.Create(world.Tables, new SaveData(save.Bytes), world.Scenario, new Rng(_dice.Next(65536)), _fixes);
        for (int i = 0; i < world.Scenario.StartCells.Count; i++)
            ScenarioStart.Deploy(battle, battle.Units[i], world.Scenario.StartCells[i]);
        var heroes = battle.Units.Where(u => u.Side == 1 && SaveData.IsHero(u.Id) && u[0].Exists).ToList();
        int worth = Wealth(battle);
        for (int n = _dice.Next(60); n > 0; n--)
        {
            var u = heroes[_dice.Next(heroes.Count)];
            _doing = "preparation";
            switch (_dice.Next(8))
            {
                case <= 2:
                    var kinds = Trade.Hirable(battle, u);
                    Trade.Hire(battle, u, kinds[_dice.Next(kinds.Count)]);
                    break;
                case 3: Trade.Dismiss(battle, u); break;
                case 4:
                    var goods = Trade.Goods(battle);
                    if (goods.Count > 0)
                        Trade.Buy(battle, goods[_dice.Next(goods.Count)]);
                    break;
                case 5: Trade.Sell(battle, battle.Save.Bag[_dice.Next(Bag.Size)].Item); break;
                default: Trade.Wear(battle, u, _dice.Next(2) == 0, _dice.Next(3) == 0 ? 0 : battle.Save.Bag[_dice.Next(Bag.Size)].Item); break;
            }
            ScenarioStart.Deploy(battle, u, world.Scenario.StartCells[world.Scenario.Party.ToList().IndexOf(u.Id)]);
            if (Wealth(battle) > worth)
                Report("money out of nothing", $"{worth} -> {Wealth(battle)}");
            CheckBag(battle);
        }
        return battle;
    }

    /// <summary>Money and all that it was spent on, things at full price.</summary>
    static int Wealth(Battle b) => b.Save.Money + b.Units.Where(u => u.Side == 1).Sum(u => u.All.Skip(1).Where(m => m.Exists).Sum(m => Trade.Price(b, m.Class)))
        + Enumerable.Range(0, Bag.Size).Sum(i => b.Save.Bag[i].Item is > 0 and <= Trade.LastItem and var item ? Trade.ItemPrice(b, item) : 0);

    // ------------------------------------------------------------ playing

    static Cell Of(Member m) => new(m.X, m.Y);
    static string Name(Member m) => $"{m.Unit.Id:X2}.{m.Index}({m.X},{m.Y} hp{m.Hp})";

    /// <summary>One thing the player does on the map. The same dice give the same order in the same battle.</summary>
    void Step(TurnFlow flow, Random dice)
    {
        var battle = flow.Battle;
        var ready = battle.Units.SelectMany(u => u.All).Where(TurnFlow.CanAct).ToList();
        if (ready.Count == 0 || dice.Next(1000) < 5)
        {
            Do("end of turn", flow, flow.EndTurn(), dice);
            return;
        }
        if (dice.Next(100) < _odd)                  // looks at anybody of his, also at those who have acted
        {
            var own = battle.Units.Where(u => u.OnMap && u.Side == 1).ToList();
            var u = own[dice.Next(own.Count)];
            Do($"select {Name(u[0])}", flow, flow.Select(u[0]), dice);
            if (!flow.Over && u.OnMap)
                u.Order = dice.Next(4);
            return;
        }
        var m = ready[dice.Next(ready.Count)];
        Do($"select {Name(m)}", flow, flow.Select(m), dice);
        if (flow.Over || !TurnFlow.CanAct(m))
            return;
        var range = Movement.Range(battle, m);
        var cells = range.Cells.ToList();
        var (from, here) = (Of(m), Of(m));
        if (!cells.Contains(from))
            Report("own cell not in range", Name(m));
        if (dice.Next(100) < _odd)                  // walks, thinks better of it and goes back
        {
            TurnFlow.Put(m, cells[dice.Next(cells.Count)]);
            _ = Combat.Targets(battle, m, Of(m)).ToList();
            TurnFlow.Put(m, from);
        }
        var known = Spells.Known(battle, m).Where(s => Spells.CanPay(battle, m, s)).ToList();
        if (known.Count > 0 && dice.Next(100) < 40)
        {
            int spell = known[dice.Next(known.Count)];
            int reach = Spells.Range(battle, spell, m);
            var good = (from x in Enumerable.Range(0, battle.Ground.Width) from y in Enumerable.Range(0, battle.Ground.Height)
                        let c = new Cell(x, y) where c.Distance(here) <= reach && Movement.Playable(battle, c)
                            && Spells.Reached(battle, spell, m, c).Count > 0 select c).ToList();
            if (good.Count > 0)
            {
                var at = good[dice.Next(good.Count)];
                if (spell != Spells.Teleport)
                    Do($"{Name(m)} casts {spell} at {at}", flow, flow.Cast(m, spell, at), dice);
                else if (Spells.TeleportCells(battle, m, battle.At(at)!.Unit).ToList() is { Count: > 0 } to)
                    Do($"{Name(m)} sends {at}", flow, flow.Send(m, battle.At(at)!.Unit, to[dice.Next(to.Count)]), dice);
                return;
            }
        }
        if (m.IsCommander && Summoning.Choices(battle, m.Unit) is { Count: > 0 } monsters && Summoning.HasRoom(battle) && dice.Next(3) == 0)
        {
            int n = monsters[dice.Next(monsters.Count)];
            if (Summoning.CanCall(battle, m.Unit, n))
            {
                Do($"{Name(m)} calls {n}", flow, flow.Summon(m.Unit, n), dice);
                return;
            }
        }
        if (m.IsCommander && dice.Next(100) < (m.Hp < 6 ? 60 : 4))
        {
            Do($"{Name(m)} rests", flow, flow.Rest(m.Unit), dice);
            return;
        }
        if (m.IsCommander && known.Count > 0 && m.Unit.Mp >= TurnFlow.SearchMp && !flow.Events.State.Searched && dice.Next(15) == 0 && flow.Events.HiddenPlaces().Any())
        {
            Do($"{Name(m)} searches", flow, flow.Search(m.Unit), dice);
            return;
        }
        var hits = cells.SelectMany(c => Combat.Targets(battle, m, c).Select(t => (Cell: c, Target: t))).ToList();
        if (hits.Count > 0 && dice.Next(100) < _brave)
        {
            var (c, t) = hits[dice.Next(hits.Count)];
            CheckWay(battle, m, from, c, Movement.Path(battle, m, c));
            flow.BeginMove();
            TurnFlow.Put(m, c);
            Aids(flow, m, t);
            Do($"{Name(m)} attacks {Name(t)}", flow, flow.Attack(m, t), dice);
            return;
        }
        var goal = cells[dice.Next(cells.Count)];
        var enemies = battle.Units.Where(u => u.OnMap && (u.Side & 12) != 0).Select(u => Of(u[0])).ToList();
        if (enemies.Count > 0 && dice.Next(100) < _brave)
            goal = cells.MinBy(c => enemies.Min(e => e.Distance(c)));
        if (_wish is { } wish && m.IsCommander)
            goal = cells.MinBy(c => c.Distance(wish));
        CheckWay(battle, m, from, goal, Movement.Path(battle, m, goal));
        TurnFlow.Put(m, goal);
        Do($"{Name(m)} stays", flow, flow.Stay(m), dice);
    }

    /// <summary>What helps the player to decide must not change anything. Tells also how a fight was foreseen.</summary>
    void Aids(TurnFlow flow, Member m, Member t)
    {
        var battle = flow.Battle;
        int State() => battle.Units.SelectMany(u => u.Bytes).Concat(battle.Save.Bytes).Aggregate(battle.Rng.Value * 31 + 7, (h, b) => h * 31 + b);
        int before = State();
        var end = Combat.Foresee(battle, m, t, flow.FightScenes);
        if (end.Attacker.Hp > m.Hp || end.Defender.Hp > t.Hp || end.Attacker.Hp < 0 || end.Defender.Hp < 0)
            Report("forecast out of range", $"{Name(m)} {Name(t)} {end}");
        var struck = Combat.Threatened(battle, battle.Units.Where(u => (u.Side & 12) != 0));
        if (struck.Any(c => !battle.Ground.Inside(c)))
            Report("threatened cell outside the map", "");
        foreach (var c in flow.Events.HiddenPlaces())
            if (!battle.Ground.Inside(c))
                Report("hidden place outside the map", $"{c}");
        if (State() != before)
            Report("an aid changes the game", Name(m));
        Foreseen.Add((end, m, t, null));
    }

    /// <summary>Forecasts and what came of them: HP left of both.</summary>
    public List<(Outlook Foreseen, Member Attacker, Member Defender, (int, int)? Left)> Foreseen { get; } = [];

    void Do(string what, TurnFlow flow, IEnumerable<Show> shows, Random dice)
    {
        _doing = what;
        Log?.Invoke($"[{flow.Battle.Save.Turn}] {what}");
        int n = 0;
        var watch = Stopwatch.StartNew();
        foreach (var show in shows)
        {
            Answer(show, dice, flow.Battle);
            Look(show, flow.Battle);
            if (++n > MostShows)
                throw new TimeoutException($"more than {MostShows} records");
        }
        if (watch.ElapsedMilliseconds > 3000)
            Report("slow", $"{watch.ElapsedMilliseconds} ms, {n} records");
    }

    void Answer(Show show, Random dice, Battle battle)
    {
        Log?.Invoke($"      {show.GetType().Name} {Tell(show)}");
        switch (show)
        {
            case Question { Answered: false } q:
                q.Answer = dice.Next(q switch { AskOfThree => 3, AskClass c => c.Classes.Count, AskDiscard d => d.Rows.Count, _ => 2 });
                break;
            case EventFight f:
                f.HpAfter = (f.Attacker.Hp, dice.Next(f.Defender.Hp + 1));
                break;
            case FightScene f:
                Watch(f, dice);
                break;
        }
    }

    static string Tell(Show s) => s switch
    {
        Marched m => $"{Name(m.Member)} from {m.From} by {m.Way.Count}", Walk w => $"{Name(w.Member)} {w.From} -> {w.To}",
        FightScene f => $"{Name(f.Attacker)} {Name(f.Defender)}", FightResultShown f => $"{Name(f.Attacker)} {Name(f.Defender)}",
        Appear a => string.Join(" ", a.Members.Select(Name)), Vanish v => $"{v.Unit.Id:X2} fell {v.Fell}", Fall f => string.Join(" ", f.Members.Select(Name)),
        Say t => $"{t.Speaker.Id:X2} line {t.Text} at {t.Speaker.At}", _ => "",
    };

    /// <summary>Goes through a fight as the screen does and stops looking at some moment, like a player who clicks.</summary>
    void Watch(FightScene f, Random dice)
    {

        int left = dice.Next(3) switch { 0 => 0, 1 => dice.Next(400), _ => int.MaxValue }, n = 0;
        bool Goes() => left-- > 0 && (++n < MostFightSteps ? true : throw new TimeoutException("a fight without end"));
        while (Goes() && f.Fight.MarchIn()) { }
        while (Goes() && !f.Fight.Over)
            f.Fight.Step();
        var result = f.Fight.Play();
        while (Goes() && f.Fight.WalkHome()) { }
        if (!result.Ended)
            Report("fight stopped by the limit of steps", $"{Name(f.Attacker)} {Name(f.Defender)}");
        if (result != f.Fight.Play())
            Report("fight changes its result", $"{result}");
        if (result.AttackerLost < 0 || result.DefenderLost < 0 || result.AttackerLost > f.Attacker.Hp || result.DefenderLost > f.Defender.Hp)
            Report("fight takes more than there is", $"{result}: {Name(f.Attacker)} {Name(f.Defender)}");
    }

    /// <summary>What the screen would have trouble with.</summary>
    void Look(Show show, Battle battle)
    {
        if (show is FightResultShown r && Foreseen.Count > 0 && Foreseen[^1] is { Left: null } last && last.Attacker == r.Attacker && last.Defender == r.Defender)
            Foreseen[^1] = last with { Left = (Math.Max(0, r.Attacker.Hp), Math.Max(0, r.Defender.Hp)) };
        bool Bad(Cell c) => !battle.Ground.Inside(c);
        switch (show)
        {
            case Marched m:
                CheckWay(battle, m.Member, m.From, m.Way[^1], m.Way);
                break;
            case Walk w when Bad(w.From) || Bad(w.To): Report("story walk outside the map", Tell(w)); break;
            case Appear a when a.Members.Any(m => Bad(Of(m))): Report("appears outside the map", Tell(a)); break;
            case MoveCursor c when Bad(c.To): Report("cursor outside the map", $"{c.To}"); break;
            case Camera c when Bad(c.To): Report("view outside the map", $"{c.To}"); break;
            case Say { Speaker.At: { } at } s when Bad(at): Report("speaker outside the map", Tell(s)); break;
            case Say { Speaker.Unit: { } u } s when !u.OnMap: Report("somebody speaks who is not there", Tell(s)); break;
            case LookAt l when !l.Unit.OnMap: Report("view goes to somebody who is not there", $"{l.Unit.Id:X2}"); break;
            case FightScene f when f.Attacker.Hp == 0 || f.Defender.Hp == 0: Report("fight of the dead", Tell(f)); break;
        }
    }

    void CheckWay(Battle battle, Member m, Cell from, Cell to, IReadOnlyList<Cell> way)
    {
        if (from == to && way.Count == 0)
            return;
        var at = from;
        foreach (var c in way)
        {
            if (c.Distance(at) != 1)
            {
                Report("jumps instead of walking", $"{Name(m)} {from} -> {to}: {string.Join(" ", way.Select(w => $"{w.X},{w.Y}"))}");
                return;
            }
            at = c;
        }
        if (at != to)
            Report("way ends elsewhere", $"{Name(m)} {from} -> {to}");
    }

    // ------------------------------------------------------------ saving

    /// <summary>
    /// Saves, reads it again and plays both battles on with the same dice: they must stay the same. The game then goes on
    /// from the file.
    /// </summary>
    void Reload(SaveData start)
    {
        const int together = 25;
        _doing = "saving";
        var (battle, events) = (_flow.Battle, _flow.Events);
        byte[] file = SavedGame.Of(battle, events, start, new DateTime(2026, 1, 1)).Write();
        var saved = SavedGame.Read(file) ?? throw new InvalidDataException("own file not read");
        if (!saved.FromTheStart.Save.Bytes.AsSpan().SequenceEqual(start.Bytes))
            Report("beginning of the scenario changed in the file", "");
        var (again, more) = saved.Resume(world.Tables, world.Scenario, new Rng(battle.Rng.Value), _fixes);
        var loaded = new TurnFlow(again, more);
        Do("loaded", loaded, loaded.BeginTurn(loaded: true), _dice);
        foreach (var c in events.State.Fired)
            more.State.Fired.Add(c);
        again.Cursor.TakeOver(battle);          // not in the file, as in the original, but the computer looks at it
        int numbers = _dice.Next();
        var (a, b) = (new Random(numbers), new Random(numbers));
        for (int i = 0; i < together && !_flow.Over; i++)
        {
            Step(_flow, a);
            Step(loaded, b);
            string? other = !battle.Save.Bytes.AsSpan().SequenceEqual(again.Save.Bytes) ? "save"
                : Enumerable.Range(0, battle.Units.Length).Where(k => !battle.Units[k].Bytes.AsSpan().SequenceEqual(again.Units[k].Bytes))
                    .Select(k => $"unit {battle.Units[k].Id:X2} bytes {string.Join(",", Enumerable.Range(0, Unit.Size).Where(n => battle.Units[k].Bytes[n] != again.Units[k].Bytes[n]))}").FirstOrDefault()
                ?? (battle.Rng.Value != again.Rng.Value ? "random numbers" : _flow.Over != loaded.Over ? "end" : null);
            if (other == null)
                continue;
            Report("loaded game goes on differently", $"after {i + 1} orders: {other}");
            break;
        }
        _flow = loaded;
    }

    void Finish()
    {
        _doing = "settlement";
        var battle = _flow.Battle;
        int before = battle.Save.Money;
        var s = ScenarioEnd.Finish(_flow.Events);
        if (s == null || s.Money < before)
            Report("settlement", $"{before} -> {s?.Money}");
        battle.Save.Scenario = _flow.Events.Outcome.Next;
        var saved = SavedGame.Read(SavedGame.Of(battle.Save, DateTime.Now).Write());
        if (saved == null || !saved.Save.Bytes.AsSpan().SequenceEqual(battle.Save.Bytes) || saved.Save.Scenario != 2)
            Report("save after the scenario", $"next {saved?.Save.Scenario}");
        CheckBag(battle);
    }

    // ------------------------------------------------------------ what must always be so

    void Check(Battle battle)
    {
        var taken = new Dictionary<Cell, Member>();
        foreach (var u in battle.Units)
        {
            if (!u.OnMap)
                continue;
            if (u.Mp > u.MaxMp)
                Report("more MP than the greatest", $"{u.Id:X2} {u.Mp}/{u.MaxMp}");
            if (u.Level is < 1 or > 10 || u.At > 99 || u.Df > 99)
                Report("values", $"{u.Id:X2} level {u.Level} {u.At} {u.Df}");
            foreach (var m in u.All.Where(m => m.Alive))
            {
                var c = Of(m);
                if (m.Hp is < 1 or > 10)
                    Report("HP of somebody standing", Name(m));
                if (!battle.Ground.Inside(c))
                {
                    Report("stands outside the map", Name(m));
                    continue;
                }
                if (!Movement.Playable(battle, c))
                    Report("stands on the rim of the map", Name(m));
                if (battle.Tables.MoveCost(battle.TroopType(m), battle.Ground.TerrainAt(c)) < 0)
                    Report("stands where he cannot", $"{Name(m)} terrain {battle.Ground.TerrainAt(c)}");
                if (!taken.TryAdd(c, m))
                    Report("two on one cell", $"{Name(m)} {Name(taken[c])}");
            }
        }
        CheckBag(battle);
        CheckCells(battle);
    }

    /// <summary>
    /// The original's tables of the cells against the units themselves. A script's walk may leave the mark 15, as in the original;
    /// whatever else is wrong in them moves the next monster or reinforcement to another cell.
    /// </summary>
    void CheckCells(Battle battle)
    {
        battle.Cells.Follow();              // as every event does first
        var (cells, real) = (battle.Cells, new Occupancy(battle));
        for (int c = 0; c < Occupancy.Size; c++)
            if ((cells.Owner[c], cells.Slot[c]) != (real.Owner[c], real.Slot[c]) || cells.Side[c] != real.Side[c] && cells.Side[c] != Occupancy.Reserved)
                Report("table of the cells is wrong", $"({c % battle.Ground.Width},{c / battle.Ground.Width}) has {cells.Owner[c]}.{cells.Slot[c]} side {cells.Side[c]} instead of {real.Owner[c]}.{real.Slot[c]} side {real.Side[c]}");
    }

    void CheckBag(Battle battle)
    {
        var bag = battle.Save.Bag;
        foreach (var u in battle.Units.Where(u => u.HomeSide == 1 && SaveData.IsHero(u.Id)))
            foreach (int item in new[] { u.Item1, u.Item2 })
                if (item != 0 && bag.Find(item, u.Id) < 0)
                    Report("worn thing is not in the bag", $"{u.Id:X2} wears {item}");
        for (int i = 0; i < Bag.Size; i++)
            if (bag[i] is (not 0, not Bag.Nobody) thing && battle.Find(thing.Owner) is { } u && u.Item1 != thing.Item && u.Item2 != thing.Item)
                Report("bag says somebody wears it", $"{thing.Owner:X2} does not wear {thing.Item}");
    }
}
