using System.Text.Json;
using System.Text.RegularExpressions;

namespace Langrisser.Rules.Tests;

/// <summary>Langrisser I: its way from the first scenario to the ending, its own rules, and that its files fit together.</summary>
public partial class FirstGameTests
{
    static readonly Edition First = Edition.First;
    static GameTables Tables => GameData.First.Tables;
    static readonly int[] Scenarios = [.. Enumerable.Range(1, First.LastPlayed)];

    // --- from the beginning to the end

    [FirstGameFact]
    public void ANewGameHasTheTenHeroes()
    {
        var save = ScenarioStart.NewGame(Tables);
        Assert.Equal((1, 50), (save.Scenario, save.Money));
        for (int id = 1; id <= First.HeroCount; id++)
            Assert.True(save.Hero(id) is { Class: > 0, Level: > 0 }, $"hero {id}");
        for (int id = First.HeroCount + 1; id <= SaveData.HeroCount; id++)
            Assert.Equal(0, save.Hero(id).Class);
    }

    [FirstGameFact]
    public void TheWayLeadsFromTheFirstScenarioToTheEnding()
    {
        const int games = 20, tries = 60;
        Parallel.For(0, games, seed =>
        {
            var save = ScenarioStart.NewGame(Tables);
            for (int scenario = 1; scenario <= First.LastPlayed;)
            {
                var game = Enumerable.Range(0, tries).Select(i =>
                {
                    var g = new Playthrough(scenario, seed * tries + i, Fixes.Decided, new SaveData(save.Bytes), GameData.First);
                    g.Play();
                    return g;
                }).FirstOrDefault(g => g.Events.Outcome.Kind == EndKind.Cleared);
                Assert.True(game != null, $"scenario {scenario} was not won");
                bool last = scenario == First.LastChapter;
                Assert.Equal(last, ScenarioEnd.Finish(game.Events) == null);
                Assert.Equal(scenario + 1, game.Events.Outcome.Next);       // after the last one always the same ending
                scenario = game.Events.Outcome.Next;
                game.Battle.Save.Scenario = scenario;
                var saved = SavedGame.Read(SavedGame.Of(game.Battle.Save, DateTime.Now, First).Write())!;
                Assert.Equal(1, saved.Game);
                save = saved.Save;
            }
        });
    }

    [FirstGameFact]
    public void ABattleGoesOnAfterLoading()
    {
        foreach (int scenario in Scenarios)
        {
            var began = ScenarioStart.NewGame(Tables);
            var game = new Playthrough(scenario, 7, Fixes.Decided, new SaveData(began.Bytes), GameData.First);
            var saved = SavedGame.Read(SavedGame.Of(game.Battle, game.Events, began, DateTime.Now).Write())!;
            Assert.Equal(1, saved.Game);
            var (battle, _) = saved.Resume(Tables, GameData.First.Scenario(scenario), new Rng(1), Fixes.Decided);
            for (int i = 0; i < Battle.UnitCount; i++)
                Assert.Equal(game.Battle.Units[i].Bytes, battle.Units[i].Bytes);
            Assert.Equal(game.Battle.Ground.Tile, battle.Ground.Tile);
        }
    }

    // --- its own rules

    static Battle Fight(Fixes fixes, int scenario = 1) => new Playthrough(scenario, 3, fixes, files: GameData.First).Battle;

    [FirstGameFact]
    public void MoneyForAVictory()
    {
        int[] Of(Fixes fixes) => [.. Scenarios.Take(First.LastPlayed - 1).Select(s =>
        {
            var battle = Fight(fixes, s);
            int before = battle.Save.Money;             // nobody has fallen, so only the victory itself counts
            var settled = ScenarioEnd.Settle(battle);
            Assert.Equal(before + settled.Bonus, settled.Money);
            return settled.Bonus;
        })];
        int[] original = Of(Fixes.None), meant = Of(Fixes.Of(Fixes.ClearMoney));
        Assert.All(meant, m => Assert.InRange(m, 10, 1000));
        for (int s = 1; s <= original.Length; s++)
            Assert.Equal(s % 2 == 1 ? 0 : meant[s / 2 - 1], original[s - 1]);
    }

    [FirstGameFact]
    public void ThePetrifiedStandAsideOfTheFight()
    {
        const int bolt = 1;
        var battle = Fight(Fixes.None);
        var stone = battle.Units.First(u => u.OnMap && (u.Side & 12) != 0)[0];
        var hero = battle.Units.First(u => u.OnMap && u.Side == 1)[0];
        (stone.X, stone.Y) = (hero.X + 1, hero.Y);
        battle.Cells.Rebuild();
        Assert.True(Combat.CanAnswer(battle, stone, distance: 1));
        Assert.Contains(stone, Combat.Targets(battle, hero, Combat.Of(hero)));

        stone.Set(MemberState.Petrified);
        battle.Cells.Rebuild();
        Assert.Equal(15, battle.Cells.Side[battle.Cells.Index(stone)]);
        Assert.False(Combat.CanAnswer(battle, stone, distance: 1));
        Assert.DoesNotContain(stone, Combat.Targets(battle, hero, Combat.Of(hero)));
        int hp = stone.Hp;
        hero.Unit.Mp = 50;
        Spells.Cast(battle, bolt, hero, Combat.Of(stone), byPlayer: true);
        Assert.Equal(hp, stone.Hp);

        hero.Set(MemberState.Acted, false);
        Assert.True(TurnFlow.CanAct(hero));
        hero.Set(MemberState.Petrified);
        Assert.False(TurnFlow.CanAct(hero));
    }

    const int Naam = 2, Chris = 3;

    /// <summary>Scenario 17: whoever is not there cannot be put under the spell, so it is the other one.</summary>
    [FirstGameTheory]
    [InlineData(Naam)]
    [InlineData(Chris)]
    public void TheSpellEndsWithWhoCastIt(int missing)
    {
        const int scenario = 17, sorcerer = 0x10, enemy = 4, games = 20;
        int Kept(Fixes fixes) => Enumerable.Range(0, games).Count(seed =>
        {
            var file = GameData.First.Scenario(scenario);
            var battle = ScenarioStart.Create(Tables, ScenarioStart.NewGame(Tables), file, new Rng(seed), fixes);
            var events = new ScenarioEvents(battle, file);
            for (int i = 0; i < file.StartCells.Count; i++)
                if (battle.Units[i].Id != missing)
                    ScenarioStart.Deploy(battle, battle.Units[i], file.StartCells[i]);
            ScenarioStart.Begin(events).Run();
            var (hit, caster) = (battle.Find(Naam + Chris - missing)!, battle.Find(sorcerer)![0]);
            Assert.Equal(enemy, hit.Side);
            caster.Hp = 0;
            events.AfterFight(battle.Units[0][0], caster, byPlayer: true).Run();
            return hit.Side == enemy;
        });
        Assert.InRange(Kept(Fixes.None), 1, games - 1);
        Assert.Equal(0, Kept(Fixes.Of(Fixes.UnderTheSpell)));
    }

    /// <summary>Scenario 13.</summary>
    [FirstGameFact]
    public void WhoIsStoneCountsAsDefeated()
    {
        const int scenario = 13;
        EndKind After(Fixes fixes, bool everybody)
        {
            var game = new Playthrough(scenario, 1, fixes, files: GameData.First);
            var ours = game.Battle.Units.Where(u => u.OnMap && u.Side == 1).ToList();
            foreach (var u in everybody ? ours : ours.Where(u => u.Id == 1))
                u[0].Set(MemberState.Petrified);
            var enemy = game.Battle.Units.First(u => u.OnMap && (u.Side & 12) != 0);
            game.Events.AfterFight(enemy[0], ours[0][0], byPlayer: false).Run();
            return game.Events.Outcome.Kind;
        }
        Assert.Equal(EndKind.Lost, After(Fixes.None, everybody: false));
        Assert.Equal(EndKind.GoesOn, After(Fixes.Of(Fixes.HeroOfStone), everybody: false));
        Assert.Equal(EndKind.Lost, After(Fixes.Of(Fixes.HeroOfStone), everybody: true));
    }

    [FirstGameFact]
    public void WhoKnowsOnlyStoneCanCastIt()
    {
        foreach (bool on in new[] { false, true })
        {
            var battle = Fight(on ? Fixes.Of(Fixes.StoneInMenu) : Fixes.None);
            var hero = battle.Units.First(u => u.OnMap && u.Side == 1);
            (hero.Spells, hero.Mp) = (1u << Spells.Stone, 50);
            Assert.Equal(on, Spells.Known(battle, hero[0]).Contains(Spells.Stone));
        }
    }

    // --- its files

    [GeneratedRegex(@"^(?:\d+,)?([a-z_]+),(\d+),", RegexOptions.Multiline)]
    private static partial Regex Row();

    static HashSet<(string Block, int Index)> Lines(string file)
    {
        string path = Path.Combine(GameData.First.Folder, "text", file);
        Assert.True(File.Exists(path), path);
        return [.. Row().Matches(File.ReadAllText(path)).Select(m => (m.Groups[1].Value, int.Parse(m.Groups[2].Value)))];
    }

    static bool Has(params string[] path) => File.Exists(Path.Combine([GameData.First.Folder, .. path]));
    static T Json<T>(params string[] path) => JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine([GameData.First.Folder, .. path])))!;

    /// <summary>Only with the files made from the shared folder, not with the disc's alone.</summary>
    static bool HasArt => Has("text", "common.csv");

    /// <summary>The goddess's questions and what she says after them.</summary>
    static void Scene(int number, int seed, Action<Show> watch)
    {
        var (file, random) = (GameData.First.Scenario(number), new Random(seed));
        var battle = ScenarioStart.Create(Tables, ScenarioStart.NewGame(Tables), file, new Rng(seed));
        int parts = 0;
        ScenarioStart.Begin(new ScenarioEvents(battle, file)).Run(show =>
        {
            parts++;
            watch(show);
            if (show is Question q)
                q.Answer = random.Next(q is AskOfThree ? 3 : 2);
        });
        Assert.True(parts > 0, $"scene {number}");
    }

    [FirstGameFact]
    public void EverythingShownHasItsFile()
    {
        if (!HasArt)
            return;
        var faces = Json<Dictionary<string, string?[]>>("portraits", "scenarios.json");
        var points = Json<Dictionary<string, int[]>>("portraits", "points.json");
        var common = Lines("common.csv");
        var faults = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        var shown = new System.Collections.Concurrent.ConcurrentDictionary<int, bool>();
        Parallel.ForEach([.. Scenarios, First.Questions, First.AfterQuestions], scenario =>
        {
            var file = GameData.First.Scenario(scenario);
            var lines = Lines($"scenario{Math.Min(scenario, First.Questions):D2}.csv");
            string block = scenario == First.AfterQuestions ? "objectives" : "dialogue";
            void Need(bool there, string what)
            {
                if (!there)
                    faults[$"scenario {scenario}: {what}"] = true;
            }
            void Spoken(Speaker who, IEnumerable<int> texts, IEnumerable<int> voices)
            {
                foreach (int text in texts)
                {
                    Need(lines.Contains((block, text - 1)), $"text {text}");
                    Need(file.Text(file.DialogueBlock, text).Length > 0, $"text {text} of the disc");
                }
                foreach (int voice in voices.Where(v => v >= 0))
                {
                    Need(Has("audio", "voice", $"v{voice:D4}.ogg"), $"voice {voice}");
                    shown[voice] = true;
                }
                if (who.Id > 0)
                    Need(common.Contains(("names", ScenarioFile.NameLine(Tables, who.Id) - 1)), $"name of {who.Id}");
                if (who.Face <= 0)
                    return;
                var list = faces.GetValueOrDefault($"{scenario}");
                string? face = list != null && who.Face <= list.Length ? list[who.Face - 1] : null;
                Need(face != null && Has("portraits", face + ".png") && points.ContainsKey(face), $"face {who.Face} of {who.Id}");
            }
            void Watch(Show show)
            {
                switch (show)
                {
                    case Say s: Spoken(s.Speaker, [s.Text], s.Voices); break;
                    case AskYesNo q: Spoken(q.Speaker, [q.Text], q.Voices); break;
                    case AskOfThree q: Spoken(q.Speaker, q.Texts, []); break;
                    case Movie m: Need(Has("movies", $"{m.Number}.ogv"), $"movie {m.Number}"); break;
                }
            }
            for (int seed = 0; seed < 60; seed++)
                if (scenario >= First.Questions)
                    Scene(scenario, seed, Watch);
                else
                    new Playthrough(scenario, seed, Fixes.None, files: GameData.First, watch: Watch).Play();
        });
        Assert.Empty(faults.Keys.Order());
        Assert.InRange(shown.Count, 500, 765);
    }

    [FirstGameFact]
    public void EveryScenarioHasItsMapAndTitle()
    {
        var titles = HasArt ? Lines("common.csv") : [];
        foreach (int scenario in Scenarios)
        {
            var file = GameData.First.Scenario(scenario);
            int map = Fight(Fixes.None, scenario).Save.Map;
            Assert.True(Has("maps", $"tiles{map:D2}.png"), $"tiles of map {map}");
            if (!HasArt)
                continue;
            Assert.Contains(("scenario_titles", scenario - 1), titles);
            var stage = Json<JsonElement>("stages", $"map{map:D2}", "info.json");
            Assert.Contains($"{file.Map().Width}", stage.ToString());
            Assert.Contains($"{file.Map().Height}", stage.ToString());
        }
    }

    /// <summary>The picture of every class on the map (0x0601C154), and the class' name.</summary>
    [FirstGameFact]
    public void EveryClassOnAMapHasItsPicture()
    {
        const int pictures = 0x06071A30, firstEntry = 32, firstName = 226;
        var names = HasArt ? Lines("common.csv") : [];
        var classes = Scenarios.SelectMany(s => Fight(Fixes.None, s).Units).SelectMany(u => u.All).Where(m => m.Exists).Select(m => m.Class).ToHashSet();
        foreach (int cls in classes)
        {
            int entry = firstEntry + (Tables.U16(Tables.At(pictures) + 2 * cls) & 0xFF);
            Assert.True(Has("original", "figures", $"{entry:D3}.bin"), $"class {cls}: figure {entry}");
            if (!HasArt)
                continue;
            Assert.True(Has("units", $"{entry:D3}.bin"), $"class {cls}: dots {entry}");
            Assert.Contains(("sound_test_and_classes", firstName + cls), names);
        }
    }

    [FirstGameFact]
    public void TheEpilogueTellsOfEverybody()
    {
        const int lines = 50;
        var text = HasArt ? Lines("epilogue.csv") : [];
        var told = new HashSet<int>();
        foreach (var role in Epilogue.RolesOf(Tables, First.FirstEnding))
            foreach (int kills in new[] { 0, 60, 250 })
                foreach (int defeats in new[] { 0, 1, 3 })
                    foreach (int naam in new[] { 0, 1 })
                    {
                        var save = new SaveData();
                        save.Hero(2).Defeats = naam;
                        (save.Hero(role.UnitId).Kills, save.Hero(role.UnitId).Defeats) = (kills, defeats);
                        var found = Epilogue.Lines(Tables, save, First.FirstEnding, role).ToList();
                        Assert.NotEmpty(found);
                        told.UnionWith(found);
                    }
        Assert.All(told, l => Assert.InRange(l, 1, lines));
        if (HasArt)
            Assert.All(told, l => Assert.Contains(("epilogue", l - 1), text));
        Assert.InRange(told.Count, 30, lines);
    }
}
