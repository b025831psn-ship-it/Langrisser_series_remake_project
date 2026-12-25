using System.Diagnostics;
using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Plays a list of actions for checks without a person: `Game -- --script "start; cell 20,32; shot a.png"`.
/// Actions: start (only as the first; on to the player's first turn, with all soldiers hired), settle (waits until the player can move), hurry 0/1 (nobody has to click texts away),
/// open (the same up to the opening scene), story (up to the world map before the scenario), prepare (up to the preparation; with `--scenario N` that of another scenario), cell x,y (as if that cell were clicked), over x,y (mouse over that cell), line n (of the open menu),
/// put member,x,y (stands somebody elsewhere), learn unit,spell, wear unit,thing,thing, become member,class, might unit,AT,DF, times FILE (writes down when everything begins and ends, see <see cref="Timeline"/>), smash x,y,x,y... (as a meteor smashes these cells), units (prints who is on the map by those numbers), fight a,b (the scene of a fight between members a and b: ten times the unit plus the slot; then, if wanted, the terrain under each, their distance and the first random number), scenery 0/1 (light and dust in fights), dive 0/1 (the camera's way into fights), descend x,y,x,y,part (that way between two cells, 0 to 1), mood 0/1 (time of day, weather and wind of the map), glide x,y,seconds,
/// spell n,a,b (only the pictures of spell n, cast by member a at where member b stands; with a fourth number every picture is kept), strike FILE and magic FILE (the first possible attack or spell, by mouse, with a picture of the forecast), click x,y and point x,y (window pixels), key NAME, look x,y, zoom n, view, turn,
/// movie n (as the story shows it), finale n (what follows the last chapter with ending n, 80 to 94; with a second number the story flag 3E, 3F or 56 to set, in decimal),
/// burden (prints how much memory the game takes and how much is drawn),
/// dives (whether walls are in the way of the camera that dives into fights, for the whole map),
/// play NAME (one of the records of <see cref="RecordsOf"/>, while the script goes on), event HEX (commands of the original's event language, docs/FORMATS.md), ending (settlement and what follows), win N (the scenario is won once the turn ends, and leads to N),
/// campaign SEED (the whole game to an ending without anybody, the enemies falling one after the other; begins with `--scenario N` if given),
/// auto SEED FOLDER [strong] [quick] (plays the scenario to its end and takes pictures; strong: with heroes who win; quick: without fight scenes), wait seconds, shot file, quit.
/// </summary>
public static class Script
{
    public static string[]? FromCommandLine()
    {
        var args = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(args, "--script");
        return i >= 0 && i + 1 < args.Length ? args[i + 1].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : null;
    }
}

public partial class ScriptPlayer(Main game, string[] actions) : Node
{
    public ScriptPlayer() : this(null!, []) { }

    public override async void _Ready()
    {
        if (actions.FirstOrDefault(a => a.StartsWith("auto")) is { } auto)
            Prepare(auto.Split(' '));
        else if (actions.FirstOrDefault(a => a.StartsWith("campaign")) is { } campaign)
            PrepareCampaign(int.Parse(campaign.Split(' ')[1]));
        else if (actions.FirstOrDefault() is "start" or "open" or "story" or "prepare")       // before the title asks
            (Pace.Automatic, Windows.Automatic) = (true, (_, _) => 0);
        if (actions.FirstOrDefault() == "start")
            RenderingServer.RenderLoopEnabled = false;
        await Wait(.5);
        foreach (var action in actions)
        {
            var (verb, rest) = action.Split(' ', 2) is [var v, var r] ? (v, r) : (action, "");
            float[] n = verb is "draw" or "cell" or "over" or "line" or "point" or "click" or "look" or "zoom" or "wait" or "hurry" or "fight" or "duel" or "spell" or "cast" or "hp" or "level" or "show" or "put" or "learn" or "wear" or "become" or "might" or "movie" or "finale" or "smash" or "last" or "scenery" or "sparks" or "sky" or "lights" or "seed" or "dive" or "descend" or "mood" or "glide" or "talk" ? [.. rest.Split(',').Select(float.Parse)] : [];
            switch (verb)
            {
                case "start":
                    RenderingServer.RenderLoopEnabled = false;      // nobody looks: much quicker without a graphics card
                    await Settle();
                    RenderingServer.RenderLoopEnabled = true;
                    (Pace.Automatic, Windows.Automatic) = (false, null);
                    break;
                case "open":            // through the preparation, then the opening scene at its own pace
                    while (game.Flow == null)
                        await Wait(.05);
                    (Pace.Automatic, Windows.Automatic, Pace.Shown) = (false, null, true);
                    break;
                case "story":           // from the world map on, at its own pace
                    var reached = new TaskCompletionSource();
                    RenderingServer.RenderLoopEnabled = false;
                    game.BeforeStory = () =>
                    {
                        (Pace.Automatic, Windows.Automatic) = (false, null);
                        reached.TrySetResult();
                    };
                    await reached.Task;
                    RenderingServer.RenderLoopEnabled = true;
                    break;
                case "prepare":         // the screen before the battle, at its own pace
                    RenderingServer.RenderLoopEnabled = false;
                    game.BeforeStory = () => Windows.Automatic = null;
                    while (game.Theatre is not { Scene.MenuOpen: true })
                        await Wait(.05);
                    RenderingServer.RenderLoopEnabled = true;
                    Pace.Automatic = false;
                    break;
                case "show": Pace.Shown = n[0] != 0; break;
                case "settle": await Settle(); break;
                case "cell": await Settle(); game.PickCell(new Cell((int)n[0], (int)n[1])); break;
                case "click": Click(new Vector2(n[0], n[1])); break;
                case "point": Move(new Vector2(n[0], n[1])); break;
                case "key": Press(Enum.Parse<Key>(rest)); break;
                case "pad": Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = Enum.Parse<JoyButton>(rest), Pressed = true }); await Wait(.1);
                    Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = Enum.Parse<JoyButton>(rest) }); break;
                case "look": game.View.Focus(new Vector2(n[0], n[1]), n.Length > 2); break;     // a third number: as far down as for somebody who talks
                case "zoom": game.View.Zoom((int)n[0]); break;
                case "mood":            // time of day, weather and wind of the map
                    Settings.Change(Settings.Now with { MapMood = n[0] != 0 });
                    break;
                case "glide":           // the view moves to a cell: x, y, seconds
                    var begin = game.View.Center;
                    for (double since = 0; since < n[2]; since += GetProcessDeltaTime())
                    {
                        game.View.Focus(begin.Lerp(new Vector2(n[0], n[1]), Mathf.SmoothStep(0, 1, (float)(since / n[2]))));
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    }
                    break;
                case "over": Move(GetViewport().GetScreenTransform() * (game.View.PointOf(new Vector2(n[0], n[1])) - new Vector2(0, 8 * game.View.DotSize))); break;
                case "line":
                    await Line((int)n[0]);
                    break;
                case "read": await Read(); break;
                case "put":             // stands somebody elsewhere: member by the numbers of "units", then the cell
                    await Settle();
                    var moved = game.Flow!.Battle.Units[(int)n[0] / 10][(int)n[0] % 10];
                    (moved.X, moved.Y) = ((byte)n[1], (byte)n[2]);
                    break;
                case "learn":           // a unit by its number, and a spell, or 26 and more for a monster to call
                    await Settle();
                    var pupil = game.Flow!.Battle.Units[(int)n[0]];
                    (pupil.Spells, pupil.Mp) = (pupil.Spells | 1u << (int)n[1], 30);
                    break;
                case "wear":            // a unit by its number, then its two things
                    await Settle();
                    var bearer = game.Flow!.Battle.Units[(int)n[0]];
                    (bearer.Item1, bearer.Item2) = ((int)n[1], (int)n[2]);
                    break;
                case "might":           // a unit by its number, then its AT and DF
                    await Settle();
                    (game.Flow!.Battle.Units[(int)n[0]].At, game.Flow.Battle.Units[(int)n[0]].Df) = ((byte)n[1], (byte)n[2]);
                    break;
                case "become":          // a member by the numbers of "units", then his class
                    await Settle();
                    game.Flow!.Battle.Units[(int)n[0] / 10][(int)n[0] % 10].Class = (byte)n[1];
                    break;
                case "talk":            // a portrait by its number in this scenario, with as many words as there is room for
                    await Settle();
                    game.Theatre!.Talk.Close();
                    _ = game.Theatre.Talk.Page(game.Flow!.Battle.Save.Scenario, new Speaker(null, 1, (int)n[0], (SpeakerColour)(n.Length > 1 ? (int)n[1] : 0), null),
                        "이름", "첫째 줄에 놓이는 말입니다.\n둘째 줄에 놓이는 말입니다.\n셋째 줄에 놓이는 말입니다.");
                    await Wait(.3);
                    Press(Key.Space);
                    break;
                case "smash":           // cells, as a meteor would do it
                    await Settle();
                    Cell[] cells = [.. n.Chunk(2).Select(c => new Cell((int)c[0], (int)c[1]))];
                    Array.ForEach(cells, game.Flow!.Battle.Ground.Break);
                    game.Theatre!.EachView(v => v.TilesChanged(cells));
                    break;
                case "units": ListUnits(); break;
                case "spell": await ShowSpell((int)n[0], (int)n[1], (int)n[2], n.Length > 3); break;
                case "cast": await Cast((int)n[0], (int)n[1], new Cell((int)n[2], (int)n[3]), n.Length > 4 ? (int)n[4] : 0); break;
                case "hp": game.Flow!.Battle.Units[(int)n[0] / 10][(int)n[0] % 10].Hp = (int)n[1]; break;
                case "level": game.Flow!.Battle.Units[(int)n[0]].Level = (byte)n[1]; break;
                case "strike": await Strike(rest); break;
                case "fight": _ = ShowFight([.. n.Select(f => (int)f)]); break;
                case "duel": await ShowFight([.. n.Select(f => (int)f)]); break;       // the same, and waits for its end
                case "scenery": Settings.Change(Settings.Now with { FightScenery = n[0] != 0 }); break;
                case "sparks": Settings.Change(Settings.Now with { FightLights = n[0] != 0 }); break;
                case "sky": Scenery.FollowsMap = n[0] != 0; break;      // fights in the map's time and weather
                case "seed": SpellPictures.Seed = (int)n[0]; break;
                case "lights": Settings.Change(Settings.Now with { SpellLights = n[0] != 0 }); break;
                case "dive": Settings.Change(Settings.Now with { Dives = n[0] != 0 }); break;
                case "descend": ((StageView)game.View).Dive(new(n[0], n[1]), new(n[2], n[3]))(n[4]); break;
                case "burden": Burden(); break;
                case "dives": CountDives(); break;
                case "play": PlayRecords(rest); break;
                case "event": PlayCommands(rest); break;
                case "ending": ShowEnding(); break;
                case "win": game.Win(int.Parse(rest)); break;
                case "demo": ShowDemo(); break;
                case "last": ShowLastPages((int)n[0], n.Length > 1 ? (int)n[1] : 0); break;
                case "movie": ShowMovie((int)n[0]); break;
                case "finale": ShowFinale((int)n[0], [.. n.Skip(1).Select(f => (int)f)]); break;
                case "magic": await Magic(rest); break;
                case "view": game.SwitchView(); break;
                case "clock": GD.Print($"clock {rest}: picture {Engine.GetProcessFrames()}, {_watch.Elapsed.TotalSeconds:0.0} s"); break;
                case "times": Timeline.Begin(rest); break;
                case "patches":         // cells whose picture differs from the map's own
                    await Settle();
                    var land = game.Flow!.Battle.Ground;
                    GD.Print($"patches {game.Flow.Battle.Save.Map}: " + string.Join(" ", Enumerable.Range(0, land.Tile.Length).Where(i => land.Tile[i] != land.Untouched[i])
                        .Select(i => $"{i % land.Width},{i / land.Width}:{land.Tile[i]}")));
                    break;
                case "draw": RenderingServer.RenderLoopEnabled = n[0] != 0; break;      // without drawing the way to a scene is quick
                case "turn": game.Give(new Act.EndTurn()); break;
                case "hurry": Pace.Automatic = n[0] != 0; break;
                case "trials" or "hiring" or "opening":    // every window with the longest words, for --measure; the second after "prepare"
                    var (folder, part) = rest.Split(',') is [var f, var p] ? (f, p) : (rest, "");
                    var trials = new Trials(game, folder);
                    AddChild(trials);
                    await (verb switch { "trials" => trials.Run(part), "hiring" => trials.Hiring(), _ => trials.Opening() });
                    break;
                case "wait": await Wait(n[0]); break;
                case "shot": await Shot(rest); break;
                case "later":           // a picture some seconds from now, while the next actions go on: seconds, file
                    _ = Later(rest.Split(','));
                    break;
                case "auto" or "campaign": return;
                case "quit": GetTree().Quit(); return;
                default: GD.PushError($"unknown action: {action}"); break;
            }
            await Wait(.05);
        }
    }

    /// <summary>Until the game waits for the player on the map.</summary>
    async Task Settle()
    {
        while (!game.WaitsForInput)
            await Wait(.05);
    }

    /// <summary>With the mouse: the first figure that has somebody in reach attacks; a picture of the forecast is taken.</summary>
    async Task Strike(string file)
    {
        await Settle();
        var battle = game.Flow!.Battle;
        var pair = (from m in battle.Units.SelectMany(u => u.All) where TurnFlow.CanAct(m)
                    from c in Movement.Range(battle, m).Cells from t in Combat.Targets(battle, m, c) select (m, t)).FirstOrDefault();
        if (pair.m == null)
        {
            GD.Print("strike: nobody in reach");
            return;
        }
        var from = Movement.Range(battle, pair.m).Cells.First(c => Combat.Targets(battle, pair.m, c).Contains(pair.t));
        await ClickCell(pair.m);
        await Line(0);
        await Settle();
        game.PickCell(from);
        await ClickCell(pair.t, file);
    }

    static void Burden()
    {
        long Info(RenderingServer.RenderingInfo what) => (long)RenderingServer.GetRenderingInfo(what);
        GD.Print($"burden: engine {OS.GetStaticMemoryUsage() >> 20} MB, program {GC.GetTotalMemory(false) >> 20} MB, all {System.Environment.WorkingSet >> 20} MB, "
            + $"pictures on the card {Info(RenderingServer.RenderingInfo.TextureMemUsed) >> 20} MB, shapes {Info(RenderingServer.RenderingInfo.BufferMemUsed) >> 20} MB, "
            + $"{Info(RenderingServer.RenderingInfo.TotalObjectsInFrame)} objects, {Info(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draws, {Info(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)} triangles");
    }

    /// <summary>For all neighbouring cells of the map: whether walls hide a fight between them from the camera that dives.</summary>
    void CountDives()
    {
        var (battle, stage) = (game.Flow!.Battle, (StageView)game.View);
        var ground = battle.Ground;
        int type = battle.TroopType(battle.Units[0][0]);
        bool Walks(Cell c) => battle.Tables.MoveCost(type, ground.TerrainAt(c)) is >= 0 and < 20;
        var found = (from y in Enumerable.Range(0, ground.Height) from x in Enumerable.Range(0, ground.Width) from right in new[] { true, false }
                     let a = new Cell(x, y) let b = right ? new Cell(x + 1, y) : new Cell(x, y + 1)
                     where ground.Inside(b) && Movement.Playable(battle, a) && Movement.Playable(battle, b)
                         && Walks(a) && Walks(b)
                     select (a, b, Bad: stage.DiveBlocked(new(a.X, a.Y), new(b.X, b.Y)))).ToList();
        const int pairs = 0x060744C9;                         // the common background of two neighbouring cells
        var backgrounds = found.Where(f => f.Bad <= 4 && f.a.Y == f.b.Y).GroupBy(f => battle.Tables.U8(battle.Tables.At(pairs) + 29 * ground.TerrainAt(f.a) + ground.TerrainAt(f.b)) % 50).OrderByDescending(g => g.Count())
            .Select(g => $"{g.Key} x{g.Count()} at {string.Join(" ", g.Where((_, i) => i % (g.Count() / 4 + 1) == 0).Select(f => $"{f.a.X},{f.a.Y}"))}");
        GD.Print($"backgrounds: {string.Join("; ", backgrounds)}");
        var worst = found.OrderByDescending(f => f.Bad).Take(3).Select(f => $"{f.a.X},{f.a.Y}-{f.b.X},{f.b.Y}: {f.Bad}");
        GD.Print($"dives: map {battle.Save.Map}, {found.Count} places, free {found.Count(f => f.Bad == 0)}, up to 4: {found.Count(f => f.Bad is > 0 and <= 4)}, more: {found.Count(f => f.Bad > 4)}; {string.Join("; ", worst)}");
    }

    void ListUnits()
    {
        var units = game.Flow!.Battle.Units;
        GD.Print($"map {game.Flow.Battle.Save.Map}");
        for (int i = 0; i < units.Length; i++)
            foreach (var m in units[i].All.Where(m => m.Alive && units[i].OnMap))
                GD.Print($"{10 * i + m.Index}: unit {units[i].Id} side {units[i].Side} class {m.Class} type {game.Flow!.Battle.TroopType(m)} at {m.X},{m.Y}");
    }

    /// <summary>Only the scene of a fight between two figures, by unit and as if they stood side by side; nothing comes of it.</summary>
    async Task ShowSpell(int spell, int caster, int target, bool film)
    {
        var battle = game.Flow!.Battle;
        var (c, t) = (battle.Units[caster / 10][caster % 10], battle.Units[target / 10][target % 10]);
        var at = new Cell(t.X, t.Y);
        Sounds.Call(spell, c);
        var pictures = new SpellPictures(game.Theatre!);
        async Task Sent()
        {
            await pictures.Depart(c, t.Unit);
            await pictures.Arrive(c, t.Unit);
        }
        var show = spell == Spells.Teleport ? Sent()
            : pictures.Play(SpellShow.Of(battle, spell), c, at, spell == SpellShow.Summon ? [t] : [.. Spells.Reached(battle, spell, c, at)]);
        for (int i = 0; film && !show.IsCompleted; i++)
            await Shot($"spell{spell:D2}_{i:D3}.png");
        await show;
    }

    /// <summary>Really casts a spell (26 and more: calls a monster; 20: sends the unit of the fifth number), member by the
    /// numbers of "units", with what it does to all it reaches, but without the events that could follow.</summary>
    async Task Cast(int spell, int caster, Cell at, int sent)
    {
        await Settle();
        var flow = game.Flow!;
        var m = flow.Battle.Units[caster / 10][caster % 10];
        m.Unit.Mp = 99;
        m.State &= ~MemberState.Acted;      // he may have cast one just before
        foreach (var u in flow.Battle.Units)
            u.Status = 0;                       // a stronger protection would not take the place of a weaker one
        var director = new Director(game.Theatre!);
        AddChild(director);
        GD.Print($"cast {spell} from {Engine.GetProcessFrames()}");
        if (spell == Spells.Teleport)
            await director.Depart(m, flow.Battle.Units[sent]);
        await director.Play(spell >= flow.Battle.Edition.SpellCount ? flow.Summon(m.Unit, spell - flow.Battle.Edition.SpellCount).Take(1)
            : spell == Spells.Teleport ? flow.Send(m, flow.Battle.Units[sent], at).Take(1)
            : Enumerable.Repeat<Show>(Spells.Cast(flow.Battle, spell, m, at, byPlayer: true), 1).Concat(Aftermath.ClearFallen(flow.Battle)));
        director.QueueFree();
        GD.Print($"cast {spell} to {Engine.GetProcessFrames()}: {string.Join(" ", flow.Battle.Units.SelectMany(u => u.All).Where(x => x.Exists && x.Hp < 10).Select(x => $"{x.X},{x.Y}:{x.Hp}"))}");
    }

    async void PlayRecords(string name)
    {
        await Settle();
        var director = new Director(game.Theatre!);
        AddChild(director);
        await director.Play(RecordsOf(name, game.Flow!.Battle));
        director.QueueFree();
    }

    /// <summary>The seven fights that the title shows to who waits.</summary>
    async void ShowDemo()
    {
        await Demo.Play(game.Screen, Assets.Tables());
    }

    async void PlayCommands(string bytes)
    {
        const int start = 13;
        byte[] noConditions = [12, 0, 12, 0, 12, 0, 12, 0, 12, 0, 0, 0, EventScript.End];
        await Settle();
        var flow = game.Flow!;
        byte[] script = [.. noConditions, .. Convert.FromHexString(bytes.Replace(" ", "")), EventScript.End];
        var director = new Director(game.Theatre!);
        AddChild(director);
        var events = new ScenarioEvents(flow.Battle, flow.Events.Scenario, new EventScript(script));
        events.State.Layer = flow.Events.State.Layer;
        var began = _watch.Elapsed;
        await director.Play(events.Run(start));
        flow.Events.State.Layer = events.State.Layer;           // or a saved game would name the wrong map
        director.QueueFree();
        GD.Print($"event over after {(_watch.Elapsed - began).TotalSeconds:0.0} s");
    }

    static IEnumerable<Show> RecordsOf(string name, Battle battle)
    {
        var (hero, enemy) = (battle.Units[0], battle.Units[10]);
        Member[] soldiers = [.. enemy.All.Where(m => m.Alive)];
        return name switch
        {
            "turn" => [new PhaseBanner(Phase.Player, 12)],
            "enemy" => [new PhaseBanner(Phase.Enemy, 1)],
            "sleep" or "mute" => [new SpellCast(enemy[0], name == "sleep" ? Spells.Sleep : Spells.Mute, new Cell(hero[0].X, hero[0].Y),
                [.. hero.All.Where(m => m.Alive).Select((m, i) => new SpellHit(m, m.Hp, m.Hp, i % 2 == 0, m.State, m.Unit.Status, i % 2 == 1))], [])],
            "level" => [new LevelUp(hero, 1, 0, 1, [Spells.Fireball])],
            "item" => [new ItemGained(1, enemy)],
            "fall" => [new Fall(soldiers)],
            "enter" => [new Appear(hero, [.. hero.All.Skip(1).Where(m => m.Alive)])],
            "heal" => [new Recovered([.. hero.All.Where(m => m.Alive)], [.. hero.All.Where(m => m.Alive).Select(_ => 7)])],
            "class" => NewClass(battle, hero),
            "bag" => FullBag(battle),
            "rod" => [new ItemEquipped(hero, 14)],
            "clear" => [new ClearBanner()],
            "over" => [new GameOver()],
            _ => new Show[0],
        };
    }

    /// <summary>Over whatever is there, the title too: the way through a battle would take long.</summary>
    async void ShowLastPages(int ending, int skipped)
    {
        var tables = Assets.Tables();
        await LastPages.Show(game.Screen, tables, ScenarioStart.NewGame(tables), ending, skipped);
        GD.Print("last pages over");
    }

    static IEnumerable<Show> NewClass(Battle battle, Unit hero)
    {
        hero.Level = Growth.MaxLevel;
        return Growth.LevelUps(battle, hero);
    }

    static IEnumerable<Show> FullBag(Battle battle)
    {
        const int things = 30, gained = 5;
        for (int i = 0; i < Bag.Size; i++)
            battle.Save.Bag[i] = (1 + i % things, Bag.Nobody);
        return Bag.Add(battle, gained);
    }

    async void ShowEnding()
    {
        await Settle();
        var flow = game.Flow!;
        foreach (var m in flow.Battle.Units[10].All.Where(m => m.Alive))
            (m.Hp, m.State) = (0, m.State | MemberState.Fallen);
        await game.ShowEnding();
    }

    async void ShowMovie(int number)
    {
        double from = _watch.Elapsed.TotalSeconds;
        bool broken = await Movies.Play(game, number);
        GD.Print($"movie {number} {(broken ? "broken off" : "over")} after {_watch.Elapsed.TotalSeconds - from:0.0} s");
    }

    async void ShowFinale(int ending, int[] flags)
    {
        var save = ScenarioStart.NewGame(Assets.Tables());
        foreach (int flag in flags)
        {
            var story = save.Story;
            story[flag] = true;
        }
        await Settle();
        await game.Finale(save, ending);
        GD.Print($"finale {ending} over; not shown: {string.Join(", ", Director.Missing)}");
    }

    /// <param name="n">Attacker, defender; if wanted the terrain under each, how many cells lie between them, and the first random number.</param>
    async Task ShowFight(int[] n)
    {
        var (attacker, defender) = (n[0], n[1]);
        await Settle();
        var battle = game.Flow!.Battle;
        var (a, d) = (battle.Units[attacker / 10][attacker % 10], battle.Units[defender / 10][defender % 10]);
        var place = (d.X, d.Y);
        (d.X, d.Y) = (a.X + (n.Length > 4 ? n[4] : 1), a.Y);            // side by side as in the game; from afar everybody throws his weapon
        var under = new[] { a, d }.Select(m => battle.Ground.Index(new Cell(m.X, m.Y))).ToArray();
        var ground = under.Select(i => battle.Ground.Terrain[i]).ToArray();
        for (int i = 0; i < 2 && n.Length > 3; i++)
            battle.Ground.Terrain[under[i]] = (byte)n[2 + i];
        var scene = new FightScene(a, d, Combat.Begin(battle, a, d, animation: true, dice: n.Length > 5 ? new Rng(n[5]) : null));
        GD.Print($"fight from picture {Engine.GetProcessFrames()}");
        await game.Theatre!.Fight(scene);
        GD.Print($"fight over at picture {Engine.GetProcessFrames()}: {scene.Fight.Attacker.Lost} and {scene.Fight.Defender.Lost} lost after {scene.Fight.Time} steps");
        for (int i = 0; i < 2; i++)
            battle.Ground.Terrain[under[i]] = ground[i];
        (d.X, d.Y) = place;
    }

    /// <summary>The first figure that can hit somebody with its first spell from where it stands does so.</summary>
    async Task Magic(string file)
    {
        await Settle();
        var battle = game.Flow!.Battle;
        foreach (var m in battle.Units.SelectMany(u => u.All).Where(TurnFlow.CanAct))
        {
            if (Spells.Known(battle, m) is not [var spell, ..])
                continue;
            var goal = battle.Units.SelectMany(u => u.All).FirstOrDefault(t => t.Alive && t.Unit.OnMap && t.Unit.Side != 1
                && new Cell(t.X, t.Y).Distance(new Cell(m.X, m.Y)) <= Spells.Range(battle, spell, m) && Spells.Reached(battle, spell, m, new Cell(t.X, t.Y)).Count > 0);
            if (goal == null)
                continue;
            await ClickCell(m);
            await Line(2);
            await Wait(.5);
            Choose(0);
            await ClickCell(goal, file);
            await ClickCell(goal);
            return;
        }
        GD.Print("magic: nobody in reach");
    }

    async Task ClickCell(Member m, string? file = null)
    {
        await Settle();
        game.View.Focus(new Vector2(m.X, m.Y));
        await Wait(.6);
        var at = game.View.PointOf(new Vector2(m.X, m.Y)) - new Vector2(0, 8 * game.View.DotSize);
        at = GetViewport().GetScreenTransform() * at;
        Move(at);
        await Wait(.4);
        if (file != null)
            await Shot(file);
        Click(at);
        await Wait(.2);
    }

    Menu? OpenMenu => GetTree().Root.FindChildren("*", nameof(PanelContainer), true, false).OfType<Menu>()
        .LastOrDefault(m => !m.IsQueuedForDeletion() && !m.Chosen.IsCompleted);

    async Task Line(int line)
    {
        while (OpenMenu == null)
            await Wait(.05);
        Choose(line);
    }

    void Choose(int line) => OpenMenu!.Choose(line);

    /// <summary>Goes through pages until there is something to choose or it is the player's turn.</summary>
    async Task Read()
    {
        while (OpenMenu == null && !game.WaitsForInput)
        {
            Press(Key.Space);
            await Wait(.1);
        }
    }

    static void Move(Vector2 at) => Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });

    static void Click(Vector2 at)
    {
        Move(at);
        foreach (var down in new[] { true, false })
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at });
    }

    static void Press(Key key)
    {
        foreach (var down in new[] { true, false })
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });
    }

    async Task Shot(string file)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(file);
    }

    async Task Later(string[] what)
    {
        await Wait(double.Parse(what[0]));
        await Shot(what[1]);
    }

    async Task Wait(double seconds) =>
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    // ------------------------------------------------------------ a whole scenario

    string _folder = "";
    bool _strong, _quick;
    readonly Stopwatch _watch = Stopwatch.StartNew();

    /// <summary>Pictures of fights, spells and windows, each at most a few times and in their full time.</summary>
    async void TakePictures()
    {
        const int most = 6;
        int fights = 0, windows = 0;
        while (true)
        {
            await Wait(.02);
            if (game.Theatre is not { } t)
                continue;
            if (t.Fights.Visible && fights < most)
            {
                Pace.Held = true;
                for (int i = 0; i < 4 && t.Fights.Visible; i++)
                {
                    await Wait(1.2);
                    await Shot($"{_folder}/fight{fights}{(char)('a' + i)}.png");
                }
                fights++;
                Pace.Held = false;
                while (IsInstanceValid(t.Fights) && t.Fights.Visible)
                    await Wait(.1);
            }
            else if (t.Overlay.GetChildren().OfType<SpellLayer>().Any(l => l.Busy) || t.Windows.GetChildCount() > 0)
            {
                if (windows < 3 * most)
                    await Shot($"{_folder}/window{windows++:D2}.png");
                await Wait(.5);
            }
        }
    }

    void Prepare(string[] args)
    {
        game.Seed = int.Parse(args[1]);
        (_folder, _strong) = (args[2], args.Contains("strong"));
        Pace.Automatic = true;
        _quick = args.Contains("quick");
        if (!_quick)
            TakePictures();
        game.Autopilot = Lead;
        Windows.Automatic = (_, _) => 0;
        Ending.Finished = async won =>
        {
            GD.Print($"end: {(won ? "won" : "lost")} in turn {game.Flow!.Battle.Save.Turn} after {_watch.Elapsed.TotalSeconds:F0} s; "
                + $"not shown: {string.Join(", ", Director.Missing)}");
            (Pace.Automatic, Windows.Automatic) = (false, null);
            foreach (int n in Enumerable.Range(1, 3))
            {
                await Wait(2.5);
                await Shot($"{_folder}/end{n}.png");
                Press(Key.Space);
            }
            GetTree().Quit();
        };
    }

    /// <summary>All screens between title and ending one after the other; prints every scenario, and what the memory does.</summary>
    void PrepareCampaign(int seed)
    {
        const int most = 40;            // so often a scenario may be lost
        var random = new Random(seed);
        int begun = 0, tries = 0;
        bool over = false;
        game.Seed = seed;
        Pace.Automatic = true;
        Windows.Automatic = (_, choices) => begun == 0 || over ? 0 : random.Next(choices.Count);       // a new game at the title
        game.Autopilot = (director, flow) => Sweep(director, flow, random);
        game.BeforeStory = () =>
        {
            if (over)
            {
                GD.Print($"campaign: back at the beginning after {begun} scenarios, {_watch.Elapsed.TotalSeconds:F0} s; not shown: {string.Join(", ", Director.Missing)}");
                Main.Leave(GetTree());
            }
            begun++;
        };
        game.Again = () => !over && ++tries < most;
        Ending.Finished = won =>
        {
            var save = game.Flow!.Battle.Save;
            GD.Print($"scenario {save.Scenario}: {(won ? "won" : "lost")} in turn {save.Turn}, {_watch.Elapsed.TotalSeconds:F0} s, "
                + $"{OS.GetStaticMemoryUsage() >> 20} MB, {Performance.GetMonitor(Performance.Monitor.ObjectNodeCount)} nodes");
            if (won)
                (tries, over) = (0, game.IsLastChapter);
        };
    }

    /// <summary>Every commander stands beside an enemy at once, who has hardly any HP left; what the events make of it is real.</summary>
    static async Task Sweep(Director director, TurnFlow flow, Random random)
    {
        const int strong = 200;
        var battle = flow.Battle;
        if (battle.Save.Turn % 50 == 0)
            GD.Print($"scenario {battle.Save.Scenario}, turn {battle.Save.Turn}: "
                + string.Join(" ", battle.Units.Where(u => u.OnMap).Select(u => $"{u.Id:X2}/{u.Side}({u[0].X},{u[0].Y})")));
        director.FightScenes = false;
        foreach (var u in battle.Units.Where(u => u is { OnMap: true } && (u.Side & 12) == 0 && u[0].Alive))
            (u.At, u.Df, u[0].Hp) = (strong, strong, 10);
        foreach (var u in battle.Units.Where(u => u is { Side: 1, OnMap: true }).ToList())
        {
            if (flow.Over || !TurnFlow.CanAct(u[0]))
                continue;
            await director.Play(flow.Select(u[0]));
            if (flow.Over || !TurnFlow.CanAct(u[0]))
                continue;
            var enemies = battle.Units.Where(e => e.OnMap && (e.Side & 12) != 0 && e[0].Alive).ToList();
            var target = enemies.Count > 0 && random.Next(3) > 0 ? enemies[random.Next(enemies.Count)][0] : null;
            IEnumerable<Cell> Beside(Member m) =>
                Movement.Around(new Cell(m.X, m.Y)).Where(c => Movement.Playable(battle, c) && battle.At(c) == null);
            if (target != null && !Beside(target).Any())        // his own troops stand all around him
                target = target.Unit.All.FirstOrDefault(m => m.Alive && Beside(m).Any());
            var place = target == null ? new Cell(random.Next(1, battle.Ground.Width - 1), random.Next(1, battle.Ground.Height - 1))
                : Beside(target).First();
            if (battle.At(place) == null)
                TurnFlow.Put(u[0], place);
            if (target != null && place.Distance(new Cell(target.X, target.Y)) == 1)
            {
                target.Hp = 1;
                await director.Play(flow.Attack(u[0], target));
            }
            else
                await director.Play(flow.Stay(u[0]));
        }
    }

    /// <summary>The same simple plan as in WholeScenarioTests: attack what is worth it, otherwise walk to the enemy.</summary>
    async Task Lead(Director director, TurnFlow flow)
    {
        var battle = flow.Battle;
        director.FightScenes = !_quick;
        if (_strong)
            foreach (var u in battle.Units.Where(u => u.Side == 1))
                (u.At, u.Df) = (60, 60);
        GD.Print($"turn {battle.Save.Turn}, {_watch.Elapsed.TotalSeconds:F0} s");
        await Shot($"{_folder}/turn{battle.Save.Turn:D2}.png");
        foreach (var m in battle.Units.SelectMany(u => u.All.Reverse()).ToList())
        {
            if (flow.Over || !TurnFlow.CanAct(m))
                continue;
            await director.Play(flow.Select(m));
            if (flow.Over || !TurnFlow.CanAct(m))
                continue;
            var cells = Movement.Range(battle, m).Cells.ToList();
            var hit = cells.SelectMany(c => Combat.Targets(battle, m, c).Select(t => (Cell: c, Target: t)))
                .OrderByDescending(x => Combat.Forecast(battle, m, x.Cell, x.Target) is var (a, d) ? a.Expected - d.Expected : 0).FirstOrDefault();
            if (hit.Target != null && m.Hp > 5)
            {
                flow.BeginMove();
                await Go(director, battle, m, hit.Cell);
                await director.Play(flow.Attack(m, hit.Target));
            }
            else if (m.IsCommander && m.Hp < 8)
                await director.Play(flow.Rest(m.Unit));
            else
            {
                var enemies = battle.Units.Where(u => u.OnMap && (u.Side & 12) != 0).SelectMany(u => u.All).Where(e => e.Alive).ToList();
                if (enemies.Count > 0)
                    await Go(director, battle, m, cells.MinBy(c => enemies.Min(e => c.Distance(new Cell(e.X, e.Y)))));
                await director.Play(flow.Stay(m));
            }
        }
    }

    static async Task Go(Director director, Battle battle, Member m, Cell to)
    {
        var from = new Cell(m.X, m.Y);
        var way = Movement.Path(battle, m, to);
        TurnFlow.Put(m, to);
        await director.Walk(m, from, way);
    }
}
