using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>What the player did on the map.</summary>
public abstract record Act
{
    public sealed record Pick(Cell Cell) : Act;
    public sealed record Cancel : Act;
    public sealed record EndTurn : Act;
    public sealed record Menu : Act;
    public sealed record Next : Act;
    /// <summary>A line of the open command window.</summary>
    public sealed record Command(int Line) : Act;
}

/// <summary>Leads the player through one phase: choose a figure, move, attack, cast, end the turn.</summary>
public sealed class PlayerTurn(Theatre stage, Director director, TurnFlow flow, Func<Task<Act>> input, Func<SavedGame> now)
{
    enum Order { Attack, Magic, Summon, Rest, Orders, Stay }

    Battle Battle => flow.Battle;
    MapScene Scene => stage.Scene;

    /// <summary>For the figure that is choosing its target: from which cell; the screen shows the forecast.</summary>
    public (Member Member, Func<Member, Cell?> From)? Aiming { get; private set; }
    /// <summary>Cells to show around the cursor while a spell with an area is aimed.</summary>
    public Func<Cell, IEnumerable<Cell>>? AreaAt { get; private set; }
    public string Hint { get; private set; } = "";
    /// <summary>The ground counts and not the bodies standing in front of it.</summary>
    public bool GroundOnly { get; private set; }

    static Cell Of(Member m) => new(m.X, m.Y);

    /// <summary>Until the player ends the turn or the scenario is over.</summary>
    public async Task Run()
    {
        while (!flow.Over)
        {
            Rest();
            Hint = "아군 클릭: 명령   N: 다음 부대\nEnter: 턴 종료   Ctrl 누르기: 빨리 넘기기";
            switch (await input())
            {
                case Act.Pick(var c) when Battle.At(c) is { } m: await Chosen(m); break;
                case Act.Next when NextReady() is { } m:
                    await director.LookAt(Of(m), always: true);
                    await Chosen(m);
                    break;
                case Act.EndTurn when await SureToEnd(): return;
                case Act.Menu:
                    if (await OpenMenu())
                        return;
                    break;
            }
        }
    }

    void Rest()
    {
        Scene.Selected = null;
        Scene.ClearMarks();
        (Aiming, AreaAt, GroundOnly, Hint) = (null, null, false, "");
        stage.Hud.ShowForecast(null);
    }

    Member? _last;

    Member? NextReady()
    {
        var ready = Battle.Units.SelectMany(u => u.All).Where(TurnFlow.CanAct).ToList();
        if (ready.Count == 0)
            return null;
        return _last = ready[(ready.IndexOf(_last!) + 1) % ready.Count];
    }

    async Task<bool> SureToEnd()
    {
        int waiting = Battle.Units.SelectMany(u => u.All).Count(TurnFlow.CanAct);
        if (waiting == 0)
            return true;
        return await stage.Windows.Ask($"아직 움직이지 않은 부대원이 {waiting}명 있습니다.\n용병은 지시에 따라 스스로 움직입니다.\n턴을 끝내시겠습니까?",
            "턴 종료", "계속하기") == 0;
    }

    /// <summary>The player chose to go on from here instead; the running battle is to be left.</summary>
    public SavedGame? Loaded { get; private set; }

    /// <summary>True if the turn is to end.</summary>
    async Task<bool> OpenMenu()
    {
        string scenes = $"전투 장면: {(director.FightScenes ? "보기" : "끄기")}";
        switch (await stage.Windows.Ask("", "저장", "불러오기", "승리 조건", scenes, $"소리 크기: {(Sounds.Volume == 0 ? "끔" : Sounds.Volume + "%")}",
            $"화질: {(StageView.Rich ? "높음" : "보통")}", "턴 종료", "게임 끝내기"))
        {
            case 0:
                await Saves.Report(stage.Windows, Saves.Write(Saves.InBattle, now()));
                break;
            case 1:
                Loaded = await Saves.AskLoad(stage.Windows, stage.Texts, Battle.Tables);
                return Loaded != null;
            case 2: await stage.Windows.Tell(Objectives(stage.Texts), WindowColour.Dark, seconds: 0); break;
            case 3: director.FightScenes = !director.FightScenes; break;
            case 4: Sounds.Volume = Sounds.Volume == 0 ? 100 : Sounds.Volume - 25; break;
            case 5: StageView.Rich = !StageView.Rich; break;
            case 6: return await SureToEnd();
            case 7 when await stage.Windows.Ask("정말 끝내시겠습니까?\n이번 턴의 처음은 자동으로 저장되어 있습니다.", "끝내기", "계속하기") == 0:
                stage.Hud.GetTree().Quit();
                break;
        }
        new Settings(director.FightScenes, Sounds.Volume, StageView.Rich).Save();
        return false;
    }

    /// <summary>The lines of the goals; empty places in the original's table are skipped.</summary>
    public static string Objectives(Texts texts)
    {
        const int won = 1, lost = 2, hero = 3, first = 4, last = 8;
        string Lines(params int[] n) => string.Join("\n", n.Select(i => texts.Line("objectives", i)).Where(l => l.Trim() != ""));
        // 0x0603BDE8: 1, a, a+1, a+2, 2, 3, a+3, a+4 with a = 4
        return Lines(won, first, first + 1, first + 2) + "\n\n" + Lines(lost, hero, last - 1, last);
    }

    // ------------------------------------------------------------ one figure

    async Task Chosen(Member m)
    {
        Scene.Selected = m;
        if (m.Unit.Side != 1 || (m.Unit.Status & UnitStatus.Vampire) != 0)
        {
            await JustLook(m);
            return;
        }
        await director.Play(flow.Select(m));
        if (flow.Over || !m.Unit.OnMap || !m.Alive)
            return;
        Scene.Selected = m;
        if (!TurnFlow.CanAct(m))
        {
            if (m.IsCommander)
                await ChooseOrders(m);
            else
                await JustLook(m);
            return;
        }
        while (!flow.Over && await Lead(m)) { }
    }

    /// <summary>The range of somebody else, until the next click.</summary>
    async Task JustLook(Member m)
    {
        Scene.SetMark(Mark.Command, CommandCells(m));
        Scene.SetMark(Mark.Attack, Movement.Range(Battle, m).Cells);
        Hint = "이동할 수 있는 범위";
        await input();
    }

    IEnumerable<Cell> CommandCells(Member m)
    {
        var (leader, range) = (Of(m.Unit[0]), Combat.CommandRange(Battle, m.Unit));
        return m.Unit[0].Alive ? CellsAround(leader, range - 1) : [];
    }

    IEnumerable<Cell> CellsAround(Cell c, int radius)
    {
        for (int y = c.Y - radius; y <= c.Y + radius; y++)
            for (int x = c.X - radius; x <= c.X + radius; x++)
                if (new Cell(x, y) is var o && o.Distance(c) <= radius && Battle.Ground.Inside(o))
                    yield return o;
    }

    /// <summary>One go at giving an order. True if the player came back to choose again.</summary>
    async Task<bool> Lead(Member m)
    {
        var from = Of(m);
        var range = Movement.Range(Battle, m);
        var reachable = Reachable(m, range);
        Scene.SetMark(Mark.Command, CommandCells(m));
        Scene.SetMark(Mark.Move, range.Cells);
        Scene.SetMark(Mark.Attack, reachable.Keys.Select(Of));
        Aiming = (m, t => reachable.TryGetValue(t, out var c) ? c : null);
        Hint = "파란 칸: 이동   빨간 적: 다가가서 공격\n오른쪽 클릭: 취소";
        GroundOnly = true;
        var commands = CommandsOf(m, moved: false);
        var answer = commands.Count == 0 ? await input() : await WithCommands(m, commands);
        GroundOnly = false;
        Aiming = null;
        stage.Hud.ShowForecast(null);
        Scene.ClearMarks();
        switch (answer)
        {
            case Act.Command(var line): return await Do(m, commands[line], from);
            case Act.Pick(var c) when Battle.At(c) is { } other && reachable.TryGetValue(other, out var stand):
                await Go(m, stand);
                await director.Play(flow.Attack(m, other));
                return false;
            case Act.Pick(var c) when c == from || range.Contains(c):
                await Go(m, c);
                return await AfterMove(m, from);
            case Act.Pick(var c) when Battle.At(c) is { } other && other != m:
                await Chosen(other);
                return false;
            case Act.Next when NextReady() is { } next:
                await director.LookAt(Of(next), always: true);
                await Chosen(next);
                return false;
            default: return false;
        }
    }

    /// <summary>Whom the figure can attack this turn, and the best cell for it.</summary>
    Dictionary<Member, Cell> Reachable(Member m, Steps range)
    {
        var from = Of(m);
        var best = new Dictionary<Member, (Cell Cell, int Worth)>();
        foreach (var c in range.Cells)
            foreach (var t in Combat.Targets(Battle, m, c))
            {
                var (give, take) = Combat.Forecast(Battle, m, c, t);
                int worth = 100 * (Math.Min(t.Hp, give.Expected) - Math.Min(m.Hp, take.Expected)) - c.Distance(from);
                if (!best.TryGetValue(t, out var b) || worth > b.Worth)
                    best[t] = (c, worth);
            }
        return best.ToDictionary(b => b.Key, b => b.Value.Cell);
    }

    async Task Go(Member m, Cell to)
    {
        var from = Of(m);
        if (from == to)
            return;
        var way = Movement.Path(Battle, m, to);
        TurnFlow.Put(m, to);
        await director.Walk(m, from, way, ordered: true);
    }

    /// <summary>Standing on the new cell: attack, stay, or go back.</summary>
    async Task<bool> AfterMove(Member m, Cell from)
    {
        var targets = Combat.Targets(Battle, m, Of(m)).ToList();
        while (true)
        {
            Scene.SetMark(Mark.Attack, targets.Select(Of));
            Aiming = (m, t => targets.Contains(t) ? Of(m) : null);
            Hint = targets.Count > 0 ? "빨간 적: 공격\n오른쪽 클릭: 되돌리기" : "오른쪽 클릭: 되돌리기";
            var answer = await WithCommands(m, [Order.Stay]);
            Aiming = null;
            stage.Hud.ShowForecast(null);
            switch (answer)
            {
                case Act.Pick(var c) when Battle.At(c) is { } t && targets.Contains(t):
                    Scene.ClearMarks();
                    await director.Play(flow.Attack(m, t));
                    return false;
                case Act.Command:
                case Act.Pick(var here) when here == Of(m):
                    Scene.ClearMarks();
                    await director.Play(flow.Stay(m));
                    return false;
                case Act.Cancel:
                    Scene.ClearMarks();
                    TurnFlow.Put(m, from);
                    return true;
            }
        }
    }

    // ------------------------------------------------------------ commands

    List<Order> CommandsOf(Member m, bool moved)
    {
        var list = new List<Order>();
        if (Combat.Targets(Battle, m, Of(m)).Any())
            list.Add(Order.Attack);
        if (Spells.Known(Battle, m).Count > 0)
            list.Add(Order.Magic);
        if (m.IsCommander && Summoning.Choices(Battle, m.Unit).Count > 0)
            list.Add(Order.Summon);
        if (m.IsCommander)
            list.AddRange([Order.Rest, Order.Orders]);
        list.Add(Order.Stay);
        return list;
    }

    static string NameOf(Order o) => o switch
    {
        Order.Attack => "공격", Order.Magic => "마법", Order.Summon => "소환", Order.Rest => "치료", Order.Orders => "지시", _ => "대기",
    };

    /// <summary>The map and a command window side by side: whichever is used first counts.</summary>
    async Task<Act> WithCommands(Member m, List<Order> commands)
    {
        var menu = new Menu([.. commands.Select(o => new Choice(NameOf(o)))], "", mayCancel: false) { Keys = false };
        stage.Windows.AddChild(menu);
        await Pace.Frame(menu);
        var screen = stage.Windows.GetViewportRect().Size;
        menu.Position = new Vector2(screen.X - menu.Size.X - 16, 100);
        var map = input();
        var first = await Task.WhenAny(map, menu.Chosen);
        menu.QueueFree();
        return first == map ? await map : new Act.Command(await menu.Chosen);
    }

    async Task<bool> Do(Member m, Order order, Cell from)
    {
        switch (order)
        {
            case Order.Attack: return await AfterMove(m, from);
            case Order.Magic: return !await CastSpell(m);
            case Order.Summon: return !await Summon(m);
            case Order.Rest:
                await director.Play(flow.Rest(m.Unit));
                return false;
            case Order.Orders:
                await ChooseOrders(m);
                return true;
            default:
                await director.Play(flow.Stay(m));
                return false;
        }
    }

    async Task ChooseOrders(Member m)
    {
        string[] notes = ["가까운 적과 싸움", "적에게 달려듦", "지휘관 곁을 지킴", "움직이지 않음"];
        int choice = await stage.Windows.Ask("턴을 끝낼 때 남은 용병에게 지시",
            [.. Hud.Orders.Select((o, i) => new Choice(o, Note: notes[i]))], start: m.Unit.Order);
        if (choice >= 0)
            m.Unit.Order = choice;
    }

    // ------------------------------------------------------------ magic

    async Task<bool> CastSpell(Member caster)
    {
        var known = Spells.Known(Battle, caster);
        int line = await stage.Windows.Ask($"마법   MP {Spells.Mp(caster)}",
            [.. known.Select(s => new Choice(stage.Texts.Spell(s), Spells.CanPay(Battle, caster, s), $"MP {Battle.Tables.Spell(s).Mp}"))]);
        if (line < 0)
            return false;
        int spell = known[line];
        while (true)
        {
            var at = await Aim(caster, spell);
            if (at is not { } c)
                return false;
            if (spell != Spells.Teleport)
            {
                await director.Play(flow.Cast(caster, spell, c));
                return true;
            }
            var sent = Battle.At(c)!.Unit;
            if (await Destination(caster, sent) is { } to)
            {
                await director.Play(flow.Send(caster, sent, to));
                return true;
            }
        }
    }

    /// <summary>Where to: any cell in range for an area, otherwise one of the figures it can be cast on.</summary>
    async Task<Cell?> Aim(Member caster, int spell)
    {
        bool area = Spells.IsAreaSpell(Battle, spell);
        int radius = area ? Spells.Radius(Battle, spell, caster) : 0;
        var inRange = CellsAround(Of(caster), Spells.Range(Battle, spell, caster)).Where(c => Movement.Playable(Battle, c)).ToList();
        var good = inRange.Where(c => Spells.Reached(Battle, spell, caster, c).Count > 0).ToHashSet();
        Scene.SetMark(Mark.Move, inRange);
        if (area)
            AreaAt = c => inRange.Contains(c) ? CellsAround(c, radius) : [];
        else
            Scene.SetMark(Mark.Area, good);
        Hint = good.Count == 0 ? "닿는 상대가 없습니다.\n오른쪽 클릭: 취소" : "대상을 클릭하십시오.\n오른쪽 클릭: 취소";
        GroundOnly = area;
        try
        {
            while (true)
                switch (await input())
                {
                    case Act.Pick(var c) when good.Contains(c): return c;
                    case Act.Cancel: return null;
                }
        }
        finally
        {
            Rest();
            Scene.Selected = caster;
        }
    }

    async Task<Cell?> Destination(Member caster, Unit sent)
    {
        var cells = Spells.TeleportCells(Battle, caster, sent).ToHashSet();
        Scene.SetMark(Mark.Move, cells);
        Hint = "보낼 곳을 클릭하십시오.\n오른쪽 클릭: 취소";
        GroundOnly = true;
        while (true)
            switch (await input())
            {
                case Act.Pick(var c) when cells.Contains(c): Rest(); return c;
                case Act.Cancel: Rest(); return null;
            }
    }

    async Task<bool> Summon(Member m)
    {
        if (!Summoning.HasRoom(Battle))
        {
            await stage.Windows.Tell(stage.Texts.System(13));
            return false;
        }
        var list = Summoning.Choices(Battle, m.Unit);
        int line = await stage.Windows.Ask($"소환   MP {m.Unit.Mp}", [.. list.Select(n =>
            new Choice(stage.Texts.Monster(n), Summoning.CanCall(Battle, m.Unit, n), $"MP {Summoning.Monster(Battle.Tables, n).Mp}"))]);
        if (line < 0)
            return false;
        await director.Play(flow.Summon(m.Unit, list[line]));
        return true;
    }
}
