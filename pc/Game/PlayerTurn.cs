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
        try
        {
            await Orders();
        }
        finally
        {
            (_threat, Scene.Threat) = (null, null);
        }
    }

    /// <summary>The enemies whose reach is shown; not in the original.</summary>
    List<Unit>? _threat;

    /// <summary>Shows how far the enemy under the cursor could strike, or all of them; once more takes it away.</summary>
    public void SwitchThreat()
    {
        bool Hostile(Unit u) => u.OnMap && MapScene.SideOf(u) == WindowColour.Enemy;
        if (_threat != null || !Settings.Now.ShowsThreat)
            _threat = null;
        else
            _threat = Scene.Cursor is { } c && Battle.At(c) is { } m && Hostile(m.Unit) ? [m.Unit] : [.. Battle.Units.Where(Hostile)];
        Sounds.Effect(Sounds.Choose);
        ShowThreat();
    }

    void ShowThreat()
    {
        if (_threat != null || Scene.Threat != null)
            Scene.Threat = _threat == null ? null : Combat.Threatened(Battle, _threat);
    }

    async Task<Act> NextOrder()
    {
        ShowThreat();
        Scene.Secrets = flow.Events.State.Searched && Settings.Now.Searches ? [.. flow.Events.HiddenPlaces()] : [];
        return await input();
    }

    async Task Orders()
    {
        while (!flow.Over)
            switch (await NextOrder())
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

    /// <summary>True if the turn is to end.</summary>
    Task<bool> OpenMenu() => InWindows(async () =>
    {
        var menu = new MapMenu(stage, Battle, flow, director, now);
        stage.Windows.AddChild(menu);
        bool ends = await menu.Run();
        Loaded = menu.Loaded;
        menu.QueueFree();
        return ends;
    });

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
                stage.Windows.Layer.AddChild(about);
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

    /// <summary>0x0603956C, narrower than there for the shorter words, but up to the commander's portrait as there; the soldiers' orders are given beside the open window (0x06039454).</summary>
    async Task<Order?> AskOrder(Member m, List<Order> orders)
    {
        int line = 0;
        while (true)
        {
            line = await OrderWindows.Ask(stage.Windows, [.. orders.Select(NameOf)], 7, 4, 6, line);
            if (line < 0)
                return null;
            if (orders[line] != Order.Orders)
                return orders[line];
            int order = await OrderWindows.Ask(stage.Windows, ["전투", "돌격", "방어", "수동"], 9, 10, 6, m.Unit.Order, CommanderWindow.FaceEnds);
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
            return await OrderWindows.Say(stage.Windows, Sentence(m.Has(MemberState.Petrified) ? "석화된" : m.Has(MemberState.Sleep) ? "잠든" : stage.Texts.System(done)), WindowColour.Player, 5, 30);
        return m.Unit.Side == 3 ? await OrderWindows.Say(stage.Windows, Sentence(stage.Texts.System(friend)), WindowColour.Friend, 7, 26)
            : await OrderWindows.Say(stage.Windows, Sentence(stage.Texts.System(enemy)), WindowColour.Enemy, 9, 22);
    }

    // ------------------------------------------------------------ walking and attacking

    /// <summary>0x06020918: choose a cell, walk there, then attack somebody from it, stay, or take the walk back.</summary>
    async Task Move(Member m)
    {
        var from = Of(m);
        flow.BeginMove();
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
        Scene.Attack = (m, targets);
        try
        {
            return await Pick(m, targets);
        }
        finally
        {
            Scene.Attack = null;
        }
    }

    async Task<Member?> Pick(Member m, HashSet<Member> targets)
    {
        while (true)
            switch (await input())
            {
                case Act.Cancel: return null;
                case Act.Pick(var c) when c == Of(m): return m;
                case Act.Pick(var c) when Battle.At(c) is { } t && targets.Contains(t):
                    Sounds.Effect(Sounds.Decide);
                    Rest();
                    Scene.Attack = null;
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
        List<SpellList.Line> lines = [.. known.Select(s => new SpellList.Line(stage.Texts.Spell(s), Battle.Tables.Spell(s).Mp))];
        if (Settings.Now.Searches && caster.IsCommander)
            lines.Add(new("탐색", TurnFlow.SearchMp));
        int line = await FromList(lines, caster, Spells.Mp(caster));
        if (line < 0)
            return;
        if (line == known.Count)
        {
            await Search(caster.Unit);
            return;
        }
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
            await director.Depart(caster, sent);            // 0x060465E4: first it is gone, then it is asked where to
            sent.Status |= UnitStatus.OffMap;               // 0x06022488: its own cells are free, and it leads nobody meanwhile
            var goal = await Destination(caster, sent);
            sent.Status &= ~UnitStatus.OffMap;
            if (goal is { } to)
                await director.Play(flow.Send(caster, sent, to));
            else
            {
                director.TakeBack(sent);
                await BackTo(caster);
            }
            return;
        }
    }

    /// <summary>If there is nothing to find, or no longer, it costs nothing.</summary>
    async Task Search(Unit by)
    {
        string? why = flow.Events.State.Searched && flow.Events.HiddenPlaces().Any() ? "이미 찾아 놓았습니다"
            : flow.Events.HiddenPlaces().Any() ? null : "숨은 장소가 없습니다";
        if (why == null)
            await director.Play(flow.Search(by));
        else
            await InWindows(async () =>
            {
                await OrderWindows.Tell(stage.Windows, why, 9, 8, 22);
                return true;
            });
    }

    Task<int> FromList(IReadOnlyList<SpellList.Line> lines, Member caster, int mp) => InWindows(async () =>
    {
        var list = new SpellList(stage.Texts, lines, mp, caster.Unit[0].Has(MemberState.Mute));
        stage.Windows.AddChild(list);
        int line = await list.Run();
        list.QueueFree();
        return line;
    });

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

    /// <summary>0x06022488: a place, then the command range there; a second press confirms it.</summary>
    async Task<Cell?> Destination(Member caster, Unit sent)
    {
        HashSet<Cell> cells = [.. Spells.TeleportCells(Battle, caster, sent)];
        int range = Combat.CommandRange(Battle, sent);
        while (true)
        {
            (Scene.Open, Scene.Shape) = (cells, CursorSign.Staff);
            switch (await input())
            {
                case Act.Pick(var c) when cells.Contains(c):
                    Sounds.Effect(Sounds.Decide);
                    Scene.Open = [.. CellsAround(c, range - 1).Where(o => Movement.Playable(Battle, o))];
                    Act act;
                    do
                        act = await input();
                    while (act is not (Act.Pick or Act.Cancel));
                    if (act is Act.Pick)
                    {
                        Sounds.Effect(Sounds.Decide);
                        Rest();
                        return c;
                    }
                    Sounds.Effect(Sounds.Cancel);
                    break;
                case Act.Pick: Sounds.Effect(Sounds.Mistake); break;
                case Act.Cancel: Rest(); return null;
            }
        }
    }

    async Task Summon(Member m)
    {
        var list = Summoning.Choices(Battle, m.Unit);
        if (!Summoning.HasRoom(Battle))
        {
            const int tooMany = 13;
            await InWindows(async () =>
            {
                await OrderWindows.Tell(stage.Windows, stage.Texts.System(tooMany), 5, 8, 22);
                return true;
            });
            return;
        }
        int line = await FromList([.. list.Select(n => new SpellList.Line(stage.Texts.Monster(n), Summoning.Monster(Battle.Tables, n).Mp))], m, m.Unit.Mp);
        if (line >= 0)
            await director.Play(flow.Summon(m.Unit, list[line]));
    }
}
