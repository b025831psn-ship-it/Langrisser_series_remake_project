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
    /// <summary>Show how far whoever is under the cursor can walk.</summary>
    public sealed record Range : Act;
}

/// <summary>
/// Leads the player through one phase as the original does (0x0602043C): the cursor picks a figure or an empty cell, a window
/// asks for the order, then the cells that can be chosen stay bright and all others turn pale.
/// </summary>
public sealed class PlayerTurn(Theatre stage, Director director, TurnFlow flow, Func<Task<Act>> input, Func<SavedGame> now)
{
    enum Order { Move, Attack, Magic, Summon, Rest, Orders }

    const int Longbow = 0x10, Arbalest = 0x11, Archers = 15, Ballista = 16;

    Battle Battle => flow.Battle;
    MapScene Scene => stage.Scene;

    static Cell Of(Member m) => new(m.X, m.Y);

    /// <summary>Until the player ends the turn or the scenario is over.</summary>
    public async Task Run()
    {
        while (!flow.Over)
            switch (await input())
            {
                case Act.Pick(var c):
                    Rest();
                    if (Battle.At(c) is { } m)
                        await Chosen(m);
                    else if (await OpenMenu())
                        return;
                    break;
                case Act.Cancel: Rest(); break;
                case Act.Range when Scene.Cursor is { } c: ShowRange(Battle.At(c)); break;
                case Act.Next:
                    Rest();
                    if (NextReady() is { } next)
                        await director.CursorTo(Of(next));
                    break;
                case Act.EndTurn: Rest(); return;
                case Act.Menu:
                    Rest();
                    if (await OpenMenu())
                        return;
                    break;
            }
    }

    void Rest() => (Scene.Open, Scene.Shape, Scene.MenuOpen) = (null, CursorSign.Frame, false);

    /// <summary>0x06020678: how far somebody can walk, until the next order.</summary>
    void ShowRange(Member? m)
    {
        Rest();
        if (m != null)
            (Scene.Open, Scene.Shape) = ([.. Movement.Range(Battle, m).Cells, Of(m)], CursorSign.Forbidden);
    }

    /// <summary>0x06020760: somebody of the next unit after the one last looked at who has not acted.</summary>
    Member? NextReady()
    {
        int from = Scene.Led is { Side: 1 } led ? Array.IndexOf(Battle.Units, led) + 1 : 0;
        return Enumerable.Range(from, Battle.Units.Length).Select(i => Battle.Units[i % Battle.Units.Length])
            .SelectMany(u => u.All).FirstOrDefault(TurnFlow.CanAct);
    }

    /// <summary>For a choice in windows: cursor and command range are gone from the map meanwhile.</summary>
    async Task<T> InWindows<T>(Func<Task<T>> choose)
    {
        Scene.MenuOpen = true;
        try
        {
            return await choose();
        }
        finally
        {
            Scene.MenuOpen = false;
        }
    }

    /// <summary>The player chose to go on from here instead; the running battle is to be left.</summary>
    public SavedGame? Loaded { get; private set; }

    /// <summary>0x0603C624. True if the turn is to end.</summary>
    Task<bool> OpenMenu() => InWindows(async () =>
    {
        const int column = 5, row = 4, across = 16;
        int line = 0;
        while (true)
            switch (line = await OrderWindows.Ask(stage.Windows, ["저장", "불러오기", "승리 조건", "게임 설정", "페이즈 종료"], column, row, across, line))
            {
                case 0: await Saves.Report(stage.Windows, Saves.Write(Saves.InBattle, now())); break;
                case 1:
                    Loaded = await Saves.AskLoad(stage.Windows, stage.Texts, Battle.Tables);
                    if (Loaded != null)
                        return true;
                    break;
                case 2: await stage.Windows.Tell(Objectives(stage.Texts), seconds: 0); break;
                case 3: await ChangeSettings(); break;
                case 4: return true;
                default: return false;
            }
    });

    async Task ChangeSettings()
    {
        int line = 0;
        while (true)
        {
            line = await stage.Windows.Ask("게임 설정", [new($"전투 장면: {(director.FightScenes ? "보기" : "끄기")}"),
                new($"소리 크기: {(Sounds.Volume == 0 ? "끔" : Sounds.Volume + "%")}"), new($"화질: {(StageView.Rich ? "높음" : "보통")}"),
                new("음악과 음성", Enabled: Sounds.HasFx), new("게임 끝내기")], start: line);
            switch (line)
            {
                case 0: flow.FightScenes = director.FightScenes = !director.FightScenes; break;
                case 1: Sounds.Volume = Sounds.Volume == 0 ? 100 : Sounds.Volume - 25; break;
                case 2: StageView.Rich = !StageView.Rich; break;
                case 3: await ChangeSounds(); break;
                case 4 when await stage.Windows.Ask("정말 끝내시겠습니까?\n이번 턴의 처음은 자동으로 저장되어 있습니다.", "끝내기", "계속하기") == 0:
                    Main.Leave(stage.Hud.GetTree());
                    break;
                case Menu.Cancelled: return;
            }
            new Settings(director.FightScenes, Sounds.Volume, StageView.Rich, Sounds.Choice).Save();
        }
    }

    /// <summary>The recordings of both releases are there to choose (the user's wish, 2026-12-24).</summary>
    async Task ChangeSounds()
    {
        int line = 0;
        while (true)
        {
            var now = Sounds.Choice;
            line = await stage.Windows.Ask("음악과 음성", [new($"음악: {Release(now.FxMusic)}"), new($"대화 음성: {Release(now.FxVoices)}"),
                new($"마법 외치기: {(now.SpellCalls ? "PC-FX판" : "없음(원작)")}")], start: line);
            switch (line)
            {
                case 0: Sounds.Choice = now with { FxMusic = !now.FxMusic }; break;
                case 1: Sounds.Choice = now with { FxVoices = !now.FxVoices }; break;
                case 2: Sounds.Choice = now with { SpellCalls = !now.SpellCalls }; break;
                case Menu.Cancelled: return;
            }
        }

        static string Release(bool fx) => fx ? "PC-FX판" : "새턴판";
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

    /// <summary>0x06020530, 0x06039860: who he is, and for the player's own what he shall do.</summary>
    async Task Chosen(Member m)
    {
        bool own = m.Unit.Side == 1 && (m.Unit.Status & UnitStatus.Vampire) == 0;
        if (own && m.IsCommander)
        {
            await director.Play(flow.Select(m));
            if (flow.Over || !m.Unit.OnMap || !m.Alive)
                return;
        }
        var order = await InWindows<Order?>(async () =>
        {
            var about = m.IsCommander ? new CommanderWindow(Battle, m.Unit, stage.Texts) : null;
            if (about != null)
                stage.Windows.AddChild(about);
            try
            {
                if (own && OrdersOf(m) is { Count: > 0 } orders)
                    return await AskOrder(m, orders);
                if (!await Describe(stage, m, own))
                    ShowRange(m);
                return null;
            }
            finally
            {
                about?.QueueFree();
            }
        });
        switch (order)
        {
            case Order.Move: await Move(m); break;
            case Order.Attack: await Attack(m); break;
            case Order.Magic: await CastSpell(m); break;
            case Order.Summon: await Summon(m); break;
            case Order.Rest: await director.Play(flow.Rest(m.Unit)); break;
        }
    }

    /// <summary>0x06039190.</summary>
    List<Order> OrdersOf(Member m)
    {
        var list = new List<Order>();
        if (TurnFlow.CanAct(m))
        {
            list.AddRange([Order.Move, Order.Attack]);
            if (Spells.Known(Battle, m).Count > 0)
                list.Add(Order.Magic);
            if (m.IsCommander && Summoning.Choices(Battle, m.Unit).Count > 0)
                list.Add(Order.Summon);
            if (m.IsCommander)
                list.Add(Order.Rest);
        }
        if (m.IsCommander)
            list.Add(Order.Orders);
        return list;
    }

    static string NameOf(Order o) => o switch
    {
        Order.Move => "이동", Order.Attack => "공격", Order.Magic => "마법", Order.Summon => "소환", Order.Rest => "치료", _ => "지시",
    };

    /// <summary>0x0603956C; the soldiers' orders are given beside the open window (0x06039454).</summary>
    async Task<Order?> AskOrder(Member m, List<Order> orders)
    {
        int line = 0;
        while (true)
        {
            line = await OrderWindows.Ask(stage.Windows, [.. orders.Select(NameOf)], 5, 4, 8, line);
            if (line < 0)
                return null;
            if (orders[line] != Order.Orders)
                return orders[line];
            int order = await OrderWindows.Ask(stage.Windows, ["전투", "돌격", "방어", "수동"], 9, 10, 7, m.Unit.Order);
            if (order >= 0)
                m.Unit.Order = order;
        }
    }

    /// <summary>For whoever takes no orders. True if the player took back instead of going on.</summary>
    internal static async Task<bool> Describe(Theatre stage, Member m, bool own)
    {
        const int done = 70, enemy = 71, friend = 72, unit = 63;
        string troop = stage.Texts.Troop(stage.Scene.Battle.TroopType(m));
        string Sentence(string whose) => Texts.Fill(stage.Texts.System(unit), whose + " ", troop);
        if (own)
            return await OrderWindows.Say(stage.Windows, Sentence(m.Has(MemberState.Sleep) ? "잠든" : stage.Texts.System(done)), WindowColour.Player, 5, 30);
        return m.Unit.Side == 3 ? await OrderWindows.Say(stage.Windows, Sentence(stage.Texts.System(friend)), WindowColour.Friend, 7, 26)
            : await OrderWindows.Say(stage.Windows, Sentence(stage.Texts.System(enemy)), WindowColour.Enemy, 9, 22);
    }

    // ------------------------------------------------------------ walking and attacking

    /// <summary>0x06020918: choose a cell, walk there, then attack somebody from it, stay, or take the walk back.</summary>
    async Task Move(Member m)
    {
        var from = Of(m);
        while (true)
        {
            var range = Movement.Range(Battle, m);
            (Scene.Open, Scene.Shape) = ([.. range.Cells, from], CursorSign.Boots);
            Cell to;
            while (true)
            {
                var act = await input();
                if (act is Act.Cancel)
                {
                    await BackTo(m);
                    return;
                }
                if (act is not Act.Pick(var c))
                    continue;
                to = c;
                if (c == from || range.Contains(c))
                    break;
                Sounds.Effect(Sounds.Mistake);
            }
            Sounds.Effect(Sounds.Decide);
            if (to != from)
            {
                var way = Movement.Path(Battle, m, to);
                TurnFlow.Put(m, to);
                await director.Walk(m, from, way);
            }
            if (await FromHere(m))
                return;
            Sounds.Effect(Sounds.Cancel);
            TurnFlow.Put(m, from);
        }
    }

    /// <summary>On his new cell. False if the player takes the walk back.</summary>
    async Task<bool> FromHere(Member m)
    {
        var targets = Combat.Targets(Battle, m, Of(m)).ToHashSet();
        Scene.Open = CellsToAttack(m, targets);
        if (targets.Count > 0)
        {
            Scene.Shape = WeaponOf(m);
            switch (await Target(m, targets))
            {
                case null: return false;
                case { } t when t != m: return true;
            }
            Sounds.Effect(Sounds.Decide);
        }
        Scene.Shape = CursorSign.Boots;
        while (true)
            switch (await input())
            {
                case Act.Cancel: return false;
                case Act.Pick:
                    Sounds.Effect(Sounds.Decide);
                    Rest();
                    await director.Play(flow.Stay(m));
                    return true;
            }
    }

    /// <summary>0x06021A6C.</summary>
    async Task Attack(Member m)
    {
        var targets = Combat.Targets(Battle, m, Of(m)).ToHashSet();
        (Scene.Open, Scene.Shape) = (CellsToAttack(m, targets), WeaponOf(m));
        if (await Target(m, targets) is not { } t || t == m)
            await BackTo(m);
    }

    /// <summary>Lets the player pick somebody to attack and does it. The figure itself if its own cell is picked, null for taking back.</summary>
    async Task<Member?> Target(Member m, HashSet<Member> targets)
    {
        while (true)
            switch (await input())
            {
                case Act.Cancel: return null;
                case Act.Pick(var c) when c == Of(m): return m;
                case Act.Pick(var c) when Battle.At(c) is { } t && targets.Contains(t):
                    Sounds.Effect(Sounds.Decide);
                    Rest();
                    await director.Play(flow.Attack(m, t));
                    return t;
                case Act.Pick: Sounds.Effect(Sounds.Mistake); break;
            }
    }

    /// <summary>0x0601A170: all cells in reach but those of allies.</summary>
    HashSet<Cell> CellsToAttack(Member m, HashSet<Member> targets) =>
        [.. CellsAround(Of(m), Combat.Reach(Battle, m)).Where(c => c == Of(m) || Movement.Playable(Battle, c) && (Battle.At(c) is not { } other || targets.Contains(other)))];

    CursorSign WeaponOf(Member m) =>
        m.IsCommander && m.Unit.Item1 is Longbow or Arbalest || Battle.TroopType(m) is Archers or Ballista ? CursorSign.Bow : CursorSign.Sword;

    IEnumerable<Cell> CellsAround(Cell c, int radius)
    {
        for (int y = c.Y - radius; y <= c.Y + radius; y++)
            for (int x = c.X - radius; x <= c.X + radius; x++)
                if (new Cell(x, y) is var o && o.Distance(c) <= radius && Battle.Ground.Inside(o))
                    yield return o;
    }

    /// <summary>0x0602088C: the order is taken back, the cursor returns to the figure.</summary>
    async Task BackTo(Member m)
    {
        Sounds.Effect(Sounds.Cancel);
        Rest();
        await director.CursorTo(Of(m));
    }

    // ------------------------------------------------------------ magic

    async Task CastSpell(Member caster)
    {
        var known = Spells.Known(Battle, caster);
        int line = await InWindows(() => stage.Windows.Ask($"마법   MP {Spells.Mp(caster)}",
            [.. known.Select(s => new Choice(stage.Texts.Spell(s), Spells.CanPay(Battle, caster, s), $"MP {Battle.Tables.Spell(s).Mp}"))]));
        if (line < 0)
            return;
        int spell = known[line];
        while (true)
        {
            if (await Aim(caster, spell) is not { } c)
            {
                await BackTo(caster);
                return;
            }
            if (spell != Spells.Teleport)
            {
                await director.Play(flow.Cast(caster, spell, c));
                return;
            }
            var sent = Battle.At(c)!.Unit;
            if (await Destination(caster, sent) is { } to)
            {
                await director.Play(flow.Send(caster, sent, to));
                return;
            }
        }
    }

    /// <summary>0x06021CF4: first where to, then the cells it strikes are shown and the player confirms.</summary>
    async Task<Cell?> Aim(Member caster, int spell)
    {
        bool area = Spells.IsAreaSpell(Battle, spell);
        int radius = area ? Spells.Radius(Battle, spell, caster) : 0;
        HashSet<Cell> inRange = [.. CellsAround(Of(caster), Spells.Range(Battle, spell, caster)).Where(c => Movement.Playable(Battle, c))];
        while (true)
        {
            (Scene.Open, Scene.Shape) = (inRange, CursorSign.Staff);
            Cell at;
            switch (await input())
            {
                case Act.Cancel: return null;
                case Act.Pick(var c) when inRange.Contains(c) && Spells.Reached(Battle, spell, caster, c).Count > 0: at = c; break;
                case Act.Pick: Sounds.Effect(Sounds.Mistake); continue;
                default: continue;
            }
            Sounds.Effect(Sounds.Decide);
            (Scene.Open, Scene.Shape) = (area ? [.. CellsAround(at, radius)] : [.. Spells.Reached(Battle, spell, caster, at).Select(Of)], CursorSign.Struck);
            while (true)
            {
                var act = await input();
                if (act is Act.Cancel)
                    break;
                if (act is not Act.Pick)
                    continue;
                Sounds.Effect(Sounds.Decide);
                Rest();
                return at;
            }
            Sounds.Effect(Sounds.Cancel);
        }
    }

    async Task<Cell?> Destination(Member caster, Unit sent)
    {
        HashSet<Cell> cells = [.. Spells.TeleportCells(Battle, caster, sent)];
        (Scene.Open, Scene.Shape) = (cells, CursorSign.Staff);
        while (true)
            switch (await input())
            {
                case Act.Pick(var c) when cells.Contains(c): Rest(); return c;
                case Act.Pick: Sounds.Effect(Sounds.Mistake); break;
                case Act.Cancel: Rest(); return null;
            }
    }

    async Task Summon(Member m)
    {
        var list = Summoning.Choices(Battle, m.Unit);
        int line = await InWindows(async () =>
        {
            if (Summoning.HasRoom(Battle))
                return await stage.Windows.Ask($"소환   MP {m.Unit.Mp}", [.. list.Select(n =>
                    new Choice(stage.Texts.Monster(n), Summoning.CanCall(Battle, m.Unit, n), $"MP {Summoning.Monster(Battle.Tables, n).Mp}"))]);
            await stage.Windows.Tell(stage.Texts.System(13));
            return Menu.Cancelled;
        });
        if (line >= 0)
            await director.Play(flow.Summon(m.Unit, list[line]));
    }
}
