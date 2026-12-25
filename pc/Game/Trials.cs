using System.Reflection;
using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// For checks, the script's actions `trials`, `hiring` and `opening` beside --measure: opens every window with the longest names, classes, things and
/// spells of the whole game and the largest numbers, so that <see cref="Measure"/> can see what does not fit. Keeps a picture of each.
/// </summary>
public partial class Trials(Main game, string folder) : Node
{
    public Trials() : this(null!, "") { }

    readonly GameTables _tables = GameTables.Load(Assets.Original);
    Theatre Stage => game.Theatre!;
    Battle Battle => Stage.Scene.Battle;
    int _shots;

    static float Wide(string s) => Skin.Font.GetStringSize(s, fontSize: 16).X;
    static string LongestOf(IEnumerable<string> all) => all.MaxBy(Wide)!;

    List<ScenarioFile> Files => field ??= [.. Enumerable.Range(1, ScenarioFile.LastPlayed).Where(ScenarioFile.IsPlayed).Select(n => ScenarioFile.Load(Assets.Original, n))];
    int[] Party => [.. Files.SelectMany(f => f.Party).Distinct()];

    /// <summary>The words that are the longest of their kind; with those of the player's own people only if the window shows no others.</summary>
    void Stretch(bool own)
    {
        Traces.Longest.Clear();
        var t = new Texts(_tables, 1);
        var troops = Files.SelectMany(f => f.Placed).SelectMany(r => Enumerable.Range(1, 6).Select(r.TroopClass)).Where(c => c != Unit.NoClass)
            .Concat(Enumerable.Range(HeroRecord.FirstTroopClass, 69));
        var classes = own ? Party.SelectMany(ClassesOf) : Files.SelectMany(f => f.Placed).Select(r => r.Class).Concat(troops).Concat(Party.SelectMany(ClassesOf));
        var (name, cls) = (LongestOf((own ? Party : [.. Files.SelectMany(f => f.Placed).Select(r => r.Id), .. Party]).Select(t.Name)), LongestOf(classes.Where(c => c < 256).Distinct().Select(t.Class)));
        var item = LongestOf(Enumerable.Range(1, Trade.LastItem).Select(t.Item));
        var spell = LongestOf([.. Enumerable.Range(0, Spells.Count).Select(t.Spell), .. Enumerable.Range(0, 9).Select(t.Monster)]);
        var (troop, title) = (LongestOf(Enumerable.Range(0, 12).Select(t.Troop)), LongestOf(Enumerable.Range(1, ScenarioFile.LastPlayed).Select(t.Title)));
        (Traces.Longest["name"], Traces.Longest["class"], Traces.Longest["item"], Traces.Longest["spell"], Traces.Longest["troop"], Traces.Longest["title"]) = (name, cls, item, spell, troop, title);
        GD.Print($"longest ({(own ? "own" : "all")}): {string.Join(", ", Traces.Longest.Values)}");
    }

    /// <summary>What a hero can become (0x0607527C).</summary>
    IEnumerable<int> ClassesOf(int id)
    {
        for (int row = (int)_tables.U32(0x0607527C + 4 * id); _tables.U8(row) != 0xFF; row += 3)
            for (int k = 0; k < 3; k++)
                if (_tables.U8(row + k) != 0xFF)
                    yield return _tables.U8(row + k);
    }

    async Task Frames(int n = 3)
    {
        for (int i = 0; i < n; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async Task Wait(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    async Task Keep(string name)
    {
        await Frames();
        if (DisplayServer.GetName() == "headless" || name == "")
            return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{folder}/w{_shots++:D2}_{name}.png");
    }

    static void Press(Key key)
    {
        foreach (var down in new[] { true, false })
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });
    }

    async Task Keys(string name, params Key[] keys)
    {
        foreach (var key in keys)
        {
            Press(key);
            await Wait(.25);
        }
        await Keep(name);
    }

    /// <summary>A window that lives for itself: begun, looked at with some keys, and taken away.</summary>
    async Task Window(string name, Control window, Action run, params Key[][] keys)
    {
        Measure.Doing = name;
        Stage.Windows.AddChild(window);
        run();
        await Wait(.3);
        await Keep(name);
        for (int i = 0; i < keys.Length; i++)
            await Keys($"{name}{i + 1}", keys[i]);
        window.QueueFree();
        await Frames();
        Measure.Doing = "";
    }

    static void Greatest(Unit u, bool troops = true)
    {
        (u.At, u.Df, u.Mp, u.MaxMp, u.ABonus, u.DBonus, u.Level, u.CommandRange, u.Move) = (77, 77, 99, 99, 30, 30, 10, 9, 14);
        u.Exp = 127;
        u[0].Hp = 10;
        (u.Item1, u.Item2) = (1, 20);
    }

    /// <summary>Everything that opens over the map, at the player's turn; `part` (people, lists, goals, notices, screens) only some of it, so that several games can share the work.</summary>
    public async Task Run(string part = "")
    {
        bool Wanted(string p) => part == "" || part == p;
        while (!game.WaitsForInput)
            await Wait(.05);
        game.SetProcessUnhandledInput(false);           // the keys are for the windows, not for the map
        var battle = Battle;
        var hero = battle.Units[0];
        var enemy = battle.Units.First(u => u.Side != 1 && u.OnMap && u[1].Alive);
        battle.Save.Money = 65535;
        battle.Save.Turn = 188;
        var kept = (hero.Bytes.ToArray(), enemy.Bytes.ToArray());
        Greatest(hero);
        Greatest(enemy);

        foreach (bool own in new[] { false, true })
        {
            Stretch(own);
            if (!Wanted("lists"))
                break;
            await Forecasts(hero, enemy);
            foreach (var (u, name) in new[] { (hero, "hero"), (enemy, "enemy") })
                await Window($"commander_{name}", new CommanderWindow(battle, u, Stage.Texts), () => { });
        }
        Traces.Longest.Clear();
        if (Wanted("people"))
            await Everybody(hero, enemy);
        Stretch(own: true);
        if (Wanted("lists"))
            await Lists(hero);
        if (Wanted("goals"))
            await Goals();
        if (Wanted("notices"))
            await Notices(hero, enemy);
        if (Wanted("screens"))
            await Screens(hero);
        Traces.Longest.Clear();
        kept.Item1.CopyTo(hero.Bytes, 0);
        kept.Item2.CopyTo(enemy.Bytes, 0);
        GD.Print("trials over");
    }

    async Task Forecasts(Unit hero, Unit enemy)
    {
        var scene = Stage.Scene;
        foreach (var (a, d, hp) in new[] { (hero[0], enemy[0], 10), (hero[0], enemy[1], 1), (hero[1], enemy[0], 10), (enemy[1], hero[1], 1), (enemy[1], hero[0], 1) })
        {
            if (!a.Exists || !d.Exists)
                continue;
            Measure.Doing = "forecast";
            int before = d.Hp;
            d.Hp = hp;
            (scene.Attack, scene.Cursor) = ((a, [d]), new Cell(d.X, d.Y));
            await Keep("forecast");
            d.Hp = before;
            scene.Attack = null;
            await Frames();
        }
        Measure.Doing = "";
    }

    /// <summary>Status bar, commander's window, and the panel of fights with everybody there is in the game as he is.</summary>
    async Task Everybody(Unit hero, Unit enemy)
    {
        var (scene, texts) = (Stage.Scene, Stage.Texts);
        var all = Files.SelectMany(f => f.Placed).Select(r => (r.Id, r.Class, Troop: r.TroopClass(1)))
            .Concat(Party.SelectMany(id => ClassesOf(id).Distinct().Select(c => (Id: id, Class: c, Troop: HeroRecord.FirstTroopClass)))).Distinct()
            .Where(x => x.Class < 0xFF00).DistinctBy(x => (texts.Name(x.Id), texts.Class(x.Class), _tables.TroopType(x.Class), x.Troop == Unit.NoClass ? "" : texts.Class(x.Troop))).ToList();
        GD.Print($"{all.Count} kinds of people");
        var panel = new FightPanel(_tables, texts);
        foreach (var (id, cls, troop) in all)
        {
            Measure.Doing = "everybody";
            foreach (var u in new[] { hero, enemy })
            {
                (u.Id, u[0].Class, u[1].Class) = (id, cls, troop);
                u.Status = UnitStatus.Attack1 | UnitStatus.Protection1 | UnitStatus.Resist | UnitStatus.Quick | UnitStatus.Zone | UnitStatus.Decline;
                for (int k = 0; k < 2; k++)
                    if (u[k].Alive && u[k].Hp > 0)
                    {
                        scene.Cursor = new Cell(u[k].X, u[k].Y);
                        await Frames(2);
                    }
                u.Status = 0;
            }
            var about = new CommanderWindow(Battle, enemy, texts);
            Stage.Windows.Layer.AddChild(about);
            await Frames(2);
            about.QueueFree();
            Stage.Windows.AddChild(panel);
            for (int k = 0; k < 2; k++)
                if (enemy[k].Exists)
                {
                    panel.Show(GetViewport().GetVisibleRect().Size, Battle.Save.Scenario, PanelSide.Of(Battle, hero[k], 10), PanelSide.Of(Battle, enemy[k], 10));
                    await Frames(2);
                }
            Stage.Windows.RemoveChild(panel);
        }
        panel.QueueFree();
        Measure.Doing = "";
    }

    static Task Private(object of, string method, params object[] with) =>
        (Task)of.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)!.Invoke(of, with)!;

    async Task Lists(Unit hero)
    {
        var (battle, texts) = (Battle, Stage.Texts);
        var classes = ClassesOf(hero.Id).Distinct().ToList();
        var lines = Enumerable.Range(0, 11).Select(i => new SpellList.Line(texts.Spell(i), 40)).ToList();
        foreach (var (mp, mute) in new[] { (99, false), (99, true), (3, false) })
        {
            var spells = new SpellList(texts, lines, mp, mute);
            await Window("spells", spells, () => _ = spells.Run(), [Key.Right], [Key.Enter]);
        }
        foreach (var some in classes.Chunk(3))
        {
            var ask = new ClassChange(battle, new AskClass(hero, some), Stage.Scene.Figures, texts);
            await Window("class", ask, async () => { await ask.Notice(); await ask.Choose(0); }, [Key.Enter], [Key.Enter], [Key.Escape, Key.Down, Key.Enter], [Key.Escape, Key.Down, Key.Enter]);
        }
        for (int i = 0; i < Bag.Size; i++)
            battle.Save.Bag[i] = (1 + i % Trade.LastItem, Bag.Nobody);
        for (int item = 1; item <= Trade.LastItem; item += 5)
        {
            var discard = new DiscardScreen(battle, new AskDiscard(item, [.. Enumerable.Range(item - 1, 5), -1]), texts);
            await Window("discard", discard, () => _ = discard.Run(), [Key.Enter], [Key.Enter], [Key.C], [Key.Enter, Key.Down, Key.C], [Key.Enter, Key.Down, Key.C], [Key.Enter, Key.Down, Key.C], [Key.Enter, Key.Down, Key.C],
                [Key.Enter, Key.Enter], [Key.Up, Key.Enter]);
        }
        // the menu of the map with saved games in every place
        var saved = new SavedGame[] { SavedGame.Of(battle, game.Flow!.Events, battle.Save, DateTime.Now) };
        for (int place = 0; place < Saves.Count; place++)
            Saves.Write(place, saved[0]);
        MapMenu Menu() => new(Stage, battle, game.Flow!, null!, () => saved[0]);
        foreach (var (name, keys) in new (string, Key[][])[]
        {
            ("save", [[Key.Enter], [Key.Up, Key.Enter]]), ("load", [[Key.Down, Key.Enter]]),
            ("goals", [[Key.Down, Key.Down, Key.Enter]]), ("settings", [[Key.Down, Key.Down, Key.Down, Key.Enter], [Key.Down, Key.Down, Key.Down, Key.Down, Key.Down], [Key.Enter],
                [Key.Down, Key.Down, Key.Down, Key.Down, Key.Down, Key.Down, Key.Enter], [Key.Escape, Key.Up, Key.Enter]]),
        })
        {
            var menu = Menu();
            await Window($"menu_{name}", menu, () => _ = menu.Run(), keys);
        }
        Measure.Doing = "";
    }

    /// <summary>The goals of every scenario.</summary>
    async Task Goals()
    {
        var battle = Battle;
        var saved = SavedGame.Of(battle, game.Flow!.Events, battle.Save, DateTime.Now);
        int scenario = battle.Save.Scenario;
        for (int n = 1; n <= ScenarioFile.LastPlayed; n++)
        {
            battle.Save.Scenario = n;
            foreach (bool changed in new[] { false, true })
            {
                foreach (int flag in new[] { 94, 96, 108, 109 })
                {
                    var story = battle.Save.Story;
                    story[flag] = changed;
                }
                var menu = new MapMenu(Stage with { Texts = new Texts(_tables, n) }, battle, game.Flow!, null!, () => saved);
                Measure.Doing = $"goals";
                Stage.Windows.AddChild(menu);
                _ = Private(menu, "Goals");
                await Frames();
                menu.QueueFree();
            }
        }
        battle.Save.Scenario = scenario;
        Measure.Doing = "";
    }

    async Task Notices(Unit hero, Unit enemy)
    {
        var (battle, texts) = (Battle, Stage.Texts);
        var director = new Director(Stage);
        AddChild(director);
        async Task Told(string name, params Show[] shows)
        {
            Measure.Doing = name;
            var over = director.Play(shows);
            for (int i = 0; i < 40 && !over.IsCompleted; i++)
            {
                await Wait(.3);
                if (i % 4 == 1)
                    await Keep(name);
                Press(Key.Enter);
            }
            Measure.Doing = "";
        }
        await Told("item", new ItemGained(1, enemy), new ItemEquipped(hero, 1), new LevelUp(hero, 1, 2, 4, [0, 1, 2]), new RiseAsVampire(hero));
        await Told("banner", new PhaseBanner(Phase.Player, 188));
        await Told("banner", new PhaseBanner(Phase.Enemy, 188));
        foreach (string chapter in new[] { "8", "31", "34" })
        {
            Measure.Doing = "banner";
            var banner = Stage.Hud.ScenarioBanner(int.Parse(chapter));
            await Keep("banner");
            Press(Key.Enter);
            await banner;
        }
        foreach (int n in new[] { 132, 133 })
            await Stage.Hud.Notice(texts.System(n), () => Keep("notice"));
        foreach (string s in new[] { "이미 찾아 놓았습니다", "숨은 장소가 없습니다" })
            await Line("search", () => OrderWindows.Tell(Stage.Windows, s, 9, 8, 22));
        await Line("summon", () => OrderWindows.Tell(Stage.Windows, texts.System(13), 5, 8, 22));
        int side = enemy.Side;
        foreach (int s in new[] { 3, 4 })
        {
            enemy.Side = s;
            await Line("who", () => PlayerTurn.Describe(Stage, enemy[1], own: false));
        }
        enemy.Side = side;
        await Line("who", () => PlayerTurn.Describe(Stage, hero[1], own: true));
        hero[1].Set(MemberState.Sleep);
        await Line("who", () => PlayerTurn.Describe(Stage, hero[1], own: true));
        hero[1].Set(MemberState.Sleep, false);
        await Line("saving", () => Saves.Report(Stage.Windows, done: false));
        await Line("orders", () => OrderWindows.Ask(Stage.Windows, ["이동", "공격", "마법", "소환", "치료", "지시"], 7, 4, 6), Key.Escape);
        await Line("orders", () => OrderWindows.Ask(Stage.Windows, ["전투", "돌격", "방어", "수동"], 9, 10, 6, 0, CommanderWindow.FaceEnds), Key.Escape);
        director.QueueFree();
        // spells for one and for many
        var panel = new FightPanel(_tables, texts);
        Stage.Windows.AddChild(panel);
        for (int spell = 0; spell < Spells.Count; spell++)
        {
            Measure.Doing = "spell scene";
            foreach (bool alone in new[] { true, false })
            {
                panel.Show(GetViewport().GetVisibleRect().Size, 1, PanelSide.Of(battle, hero[0], 10), alone ? null : PanelSide.Of(battle, enemy[0], 10), spell);
                await Frames();
                if (spell == 0)
                    await Keep("spell");
            }
        }
        panel.QueueFree();
        Measure.Doing = "";

        async Task Line(string name, Func<Task> tell, Key key = Key.Enter)
        {
            Measure.Doing = name;
            var over = tell();
            await Wait(.2);
            await Keep(name);
            Press(key);
            await over;
            Measure.Doing = "";
        }
    }

    async Task Screens(Unit hero)
    {
        var (battle, texts) = (Battle, Stage.Texts);
        var party = Party.Take(8).ToList();
        var units = battle.Units.Where(u => u[0].Exists).Take(8).ToList();
        foreach (int id in Party)
        {
            var h = battle.Save.Hero(id);
            (h.GuardSteps, h.SavedSoldiers, h.Kills, h.Defeats, h.At, h.Df, h.MaxMp, h.Level) = (8, 15, 99, 99, 77, 77, 99, 10);
        }
        var saved = units.Select((u, i) => new SavedTroops(new Unit(u.Bytes) { Id = party[i] }, 6, 0)).ToList();
        var settled = new SettlementScreen(battle, new Settlement(0, saved, [.. battle.Units.Where(u => u.Side != 1 && u[0].Exists).Select(u => new Prize(u[0], 99))], 65535), Stage.Scene.Figures, texts);
        await Window("settlement", settled, () => _ = settled.Run());
        for (int i = 0; i < 2; i++)
        {
            var again = new SettlementScreen(battle, new Settlement(0, saved, [], 65535), Stage.Scene.Figures, texts);
            Measure.Doing = "settlement";
            Stage.Windows.AddChild(again);
            var over = again.Run();
            await Wait(i == 0 ? 25 : 60);
            await Keep("settled");
            again.QueueFree();
        }
        var save = new SaveScreen(battle.Save, texts, _tables);
        await Window("saving", save, () => _ = save.Run(), [Key.Enter]);
        var load = new LoadScreen(texts, _tables);
        await Window("loading", load, () => _ = load.Run(), [Key.Down], [Key.Enter]);
        Traces.On = true;
        foreach (var (id, i) in Party.Select((id, i) => (id, i)))
        {
            Measure.Doing = "epilogue";
            var told = new EpilogueScreen(_tables, battle.Save, 80);
            Stage.Windows.AddChild(told);
            var sheet = (Sheet)typeof(MapWindows).GetMethod("Open", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(told, [15, 3, 18, 13, (Action<Sheet>)(s => typeof(EpilogueScreen).GetMethod("Record", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(told, [s, id])), true])!;
            await Frames();
            told.QueueFree();
        }
        Measure.Doing = "";
    }

    /// <summary>The preparation of this scenario, which has just opened.</summary>
    public async Task Hiring()
    {
        Traces.Longest.Clear();
        Stretch(own: true);
        await Wait(.5);
        foreach (var u in Battle.Units.Where(u => u.Side == 1 && u[0].Exists))
        {
            Greatest(u);
            var h = Battle.Save.Hero(u.Id);
            h.HireLimit = 6;
            var troops = h.Troops;
            for (int i = 0; i < 12; i++)
                troops[i] = true;
        }
        Battle.Save.Money = 65000;
        for (int i = 0; i < Bag.Size - 1; i++)
            Battle.Save.Bag[i] = (1 + i % Trade.LastItem, Bag.Nobody);
        Measure.Doing = "hiring";
        await Keep("hiring");
        await Keys("hiring", Key.Escape);
        await Keys("hiring", Key.Enter, Key.Enter);
        await Wait(1);
        await Keep("hiring_who");
        await Keys("hiring_kinds", Key.Enter);
        await Keys("hiring_kinds", Key.Right);
        await Keys("hiring_one", Key.Enter);
        await Keys("hiring_six", Key.Enter, Key.Enter, Key.Enter, Key.Enter, Key.Enter, Key.Enter);
        await Keys("hiring_back", Key.Escape, Key.Escape, Key.Escape);
        await Wait(1.5);
        await Keep("hiring_done");
        Measure.Doing = "things";
        game.Screen.GetChildren().OfType<Preparation>().First().ProcessMode = ProcessModeEnum.Disabled;
        var things = new ItemScreen(Battle, [.. Battle.Units.Where(u => u.Side == 1 && u[0].Exists)], Stage.Scene.Figures, Stage.Texts);
        Stage.Windows.AddChild(things);
        _ = things.Run(0);
        await Wait(1);
        await Keep("things_menu");
        await Keys("things_buy", Key.Down, Key.Enter);
        for (int i = 0; i < 5; i++)
            await Keys("things_buy", Key.Enter);
        await Keys("things_buy", Key.Enter, Key.Escape);
        await Keys("things_sell", Key.Down, Key.Down, Key.Enter);
        await Keys("things_sell", Key.Enter);
        await Keys("things_sell", Key.Enter);
        await Keys("things_menu", Key.Enter, Key.Escape);
        await Keys("things_wear", Key.Enter);
        await Keys("things_about", Key.C);
        await Keys("things_wear", Key.Enter, Key.Enter);
        Traces.Longest.Clear();
        // what is told about each thing, in the same window
        Measure.Doing = "about";
        var screen = things;
        for (int item = 1; item <= Trade.LastItem; item++)
        {
            _ = Private(screen, "Say", 8, 8, true, true, Stage.Texts.About(item).Split('\n'));
            await Frames();
            await (item % 7 == 1 ? Keys("about", Key.Enter) : Keys("", Key.Enter));
        }
        Measure.Doing = "";
        GD.Print("hiring over");
    }

    /// <summary>What comes before the first scenario: the title's menu and the goddess, first every line she has, then her questions at their own pace.</summary>
    public async Task Opening()
    {
        Traces.Longest.Clear();
        game.SetProcessUnhandledInput(false);
        Measure.Doing = "title";
        var title = new Title(game.Screen, new Texts(_tables, 1)).Show(_tables);
        await Wait(1);
        await Keep("title");
        await Keys("title", Key.Down);
        await Keys("title", Key.Down);
        await Keys("", Key.Enter);
        await title;

        Measure.Doing = "goddess";
        var goddess = new Questions(_tables);
        game.Screen.AddChild(goddess);
        T Of<T>(string field) => (T)typeof(Questions).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(goddess)!;
        var (talk, windows) = (Of<TalkWindow>("_talk"), Of<Windows>("_windows"));
        var single = new List<string>();
        foreach (int scenario in new[] { ScenarioFile.Questions, ScenarioFile.AfterQuestions })
        {
            var texts = new Texts(_tables, scenario);
            int told = 0;
            for (int line = 1; line <= 200; line++)
                foreach (var page in texts.Pages("dialogue", line))
                {
                    if (!page.Contains('\n'))
                        single.Add(page);
                    _ = talk.Page(scenario, new Speaker(null, 0, 0, default, null), "", page);
                    await Frames();
                    typeof(TalkWindow).GetField("_letters", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(talk, (double)int.MaxValue);
                    await Frames(4);
                    if (told++ % 12 == 0 || page.Count(c => c == '\n') > 2)
                        await Keep("goddess");
                    talk.GoOn();
                }
            GD.Print($"goddess {scenario}: {told} pages");
        }
        talk.Close();
        var answers = OrderWindows.AskOfThree(windows, [.. single.Where(t => Wide(t) < 16 * 18).OrderByDescending(Wide).Take(3)], talk.Corner);
        await Wait(.3);
        await Keep("answers");
        await Keys("answers", Key.Down, Key.Down);
        await Keys("", Key.Enter);
        await answers;

        Measure.Doing = "hero";
        Stretch(own: true);
        var hero = Battle.Units.First(u => u.Side == 1 && u[0].Exists);
        Greatest(hero);
        var likes = (Task<bool>)typeof(Questions).GetMethod("Likes", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(goddess, [Battle, hero])!;
        await Wait(.5);
        await Keep("hero");
        await Keys("", Key.Enter);
        await likes;
        Traces.Longest.Clear();

        Measure.Doing = "goddess at play";
        var run = goddess.Run();
        for (int step = 0; step < 90 && !run.IsCompleted; step++)
        {
            await Wait(.6);
            await Keys(step % 6 == 0 || goddess.FindChildren("*", "PanelContainer", true, false).OfType<Menu>().Any() ? "play" : "", Key.Enter);
        }
        goddess.QueueFree();
        Measure.Doing = "";
        GD.Print("opening over");
    }
}
